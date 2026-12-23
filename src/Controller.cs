using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Security;
using System.Threading;
using System.Threading.Tasks;

namespace ZapretSwitch
{
    public enum Power { Off, Busy, On }

    /// <summary>Everything the switch does. Raises Changed whenever the window should redraw.</summary>
    public sealed class Controller : IDisposable
    {
        public const string TaskName = "ZapretSwitch";

        readonly string _root, _lists;
        readonly HostsFile _hosts;
        readonly SemaphoreSlim _gate = new SemaphoreSlim(1);
        CancellationTokenSource _cts = new CancellationTokenSource();
        int _networkChanges;
        bool _offline;   // the sites could not be checked because there was no internet
        string _chatGpt; // server that ChatGPT goes through, or null
        bool _warp;      // Telegram goes through WARP
        string _warpProblem = ""; // why the last search failed
        int _warpMisses;
        DateTime _warpTried;
        readonly Timer _warpWatch;
#if TESTBUILD
        const int WarpPort = 18100; // a test cannot create a network adapter, so local ports lead into the tunnel
        const int WatchSeconds = 3, NetSeconds = 6;
#else
        const int WarpPort = 0;
        const int WatchSeconds = 60, NetSeconds = 60;
#endif

        public readonly Config Config;
        public readonly Engine Engine;
        public readonly List<Strategy> Strategies;
        public readonly Dictionary<string, Health> Health = new Dictionary<string, Health>();
        public Power Power { get; private set; }
        public string Status { get; private set; }
        public string Detail { get; private set; }
        public string Error { get; private set; }
        public string SeenAs { get; private set; } // country and address that sites see, only with the server
        public ServerKey Key { get; private set; }
        public bool TelegramConnecting { get; private set; }
        public bool CloudsChecking { get; private set; }
        public bool TikTokChecking { get; private set; }
        public List<string> CloudsClosed { get; private set; } // cloud services that stay cut off
        public Func<string, bool> Confirm = q => false;
        public event Action Changed = delegate { };

        public Controller(string root, string hostsPath)
        {
            _root = root;
            _lists = Path.Combine(root, "engine", "lists");
            Log.Path = Path.Combine(root, "log.txt");
            Log.Write("ZapretSwitch " + typeof(Controller).Assembly.GetName().Version.ToString(3) + ", Windows " + Environment.OSVersion.Version);
            Config = Config.Load(ConfigPath);
            Engine = new Engine(Path.Combine(root, "engine"));
            Strategies = Strategy.LoadAll(Path.Combine(root, "engine", "strategies"));
            _hosts = new HostsFile(hostsPath, Path.Combine(root, "hosts.backup"));
            Key = ServerKey.Parse(Config.ServerKey);
            Engine.ServerDied += async () =>
            {
                if (Power != Power.On) return;
                if (!Config.ForeignIp) { await RepairTelegram(true); return; }
                await TurnOff();
                Fail(T.ServerStopped);
            };
            _warpWatch = new Timer(o => { Task ignored = _offline ? ResumeOnline() : RepairTelegram(false); }, null, WatchSeconds * 1000, WatchSeconds * 1000);
            NetworkChange.NetworkAddressChanged += OnNetworkChanged;
            _hosts.Clear(); // left over if the PC lost power while switched on
            Say(Power.Off, T.Off, T.OffHint);
        }

        string ConfigPath { get { return Path.Combine(_root, "config.json"); } }
        public int Learned { get { return SiteLists.LearnedCount(_lists); } }
        public void Save() { Config.Save(ConfigPath); }

        void Say(Power p, string status, string detail) { Power = p; Status = status; Detail = detail; Changed(); }
        public void RefreshText()
        {
            Error = null;
            if (Power == Power.Off) Say(Power.Off, T.Off, T.OffHint);
            else if (Power == Power.On) SayOn();
            else Changed();
        }

        void SayOn() { Say(Power.On, T.On, SeenAs == null ? T.OnHint : T.SeenAs(SeenAs)); }

        void Fail(string message) { Error = message; Log.Write("Shown: " + message); Changed(); }

        public async Task TurnOn(bool retune = false)
        {
            CancellationToken ct = Restart();
            await _gate.WaitAsync();
            try { await Start(retune, ct); }
            finally { _gate.Release(); }
        }

        /// <summary>Does the work of switching on. The caller holds the gate.</summary>
        async Task Start(bool retune, CancellationToken ct)
        {
            try
            {
                Error = null;
                SeenAs = null;
                _offline = false;
                _chatGpt = null;
                _warp = false;
                CloudsClosed = null;
                if (Config.ForeignIp && Key == null) { await Shutdown(); Fail(T.NeedKey); return; }
                Say(Power.Busy, T.Starting, "");
                if (!await RemoveConflicts()) { await Shutdown(); return; }
                ct.ThrowIfCancellationRequested();
                if (Config.ForeignIp) { await ConnectServer(ct); return; }
                await Task.Run(() => Engine.StopServer());
                Probe.Proxy = null;
                await Task.Run(() => { SiteLists.Write(_lists, Config); EnableTimestamps(); });
                await ApplyPins();
                await StartTelegram();

                // The line is checked without the bypass first. A method that breaks every connection would look like a missing internet connection.
                Task ignored = LogLine(ct);
                await NeedOnline(ct);
                bool tuned = retune || Current() == null;
                if (!tuned)
                {
                    await Task.Run(() => Engine.StartBypass(Current(), ct));
                    Probe.Result r = await Probe.Online(ct);
                    Log.Write("Internet with " + Current().Name + ": " + (r.Ok ? r.Seconds.ToString("0.00") + " s" : "stops, curl code " + r.Code));
                    tuned = !r.Ok;
                }
                if (tuned) await Tune(retune, ct);
                await CheckAndRepair(ct);
                if (!tuned && Bad("discord") && Bad("youtube"))
                {
                    await Tune(false, ct); // the saved method stopped working
                    await CheckAndRepair(ct);
                }
                if (Bad("discord") && Bad("youtube"))
                {
                    if (!(await Probe.Online(ct)).Ok) { await NeedOnline(ct); throw new BreaksException(); }
                    Fail(T.NothingWorks);
                }
                await OpenChatGpt(ct);
                Config.WasOn = true;
                Save();
                SayOn();
                await OpenClouds(ct); // these come last: the sites already work meanwhile
                await OpenTikTok(ct);
                await OpenTelegram(ct);
            }
            catch (OperationCanceledException) { await Shutdown(); }
            catch (OfflineException)
            {
                _offline = true; // the bypass stays off until ResumeOnline finds the internet
                lock (Health) Health.Clear();
                Config.WasOn = true;
                Save();
                SayOn();
                Fail(T.NoInternet);
            }
            catch (BreaksException) { await Shutdown(); Fail(T.BypassBreaks); } // better no bypass than no internet
            catch (EngineException ex) { await Shutdown(); Fail(ex.MissingFile ? T.Missing(ex.Message) : T.EngineFailed(ex.Message)); }
            catch (Exception ex) { Log.Write(ex.ToString()); await Shutdown(); Fail(T.EngineFailed(ex.Message)); }
        }

        sealed class OfflineException : Exception { } // no internet, also without the bypass
        sealed class BreaksException : Exception { }  // no internet, but only with the bypass

        /// <summary>
        /// Switches the bypass off and makes sure that the internet works without it. Without the internet every check fails, which says nothing
        /// about the method. Waits up to a minute, for example while Windows starts or a VPN connects, and returns true if it had to wait.
        /// </summary>
        async Task<bool> NeedOnline(CancellationToken ct)
        {
            await Task.Run(() => Engine.PauseBypass());
            DateTime end = DateTime.UtcNow.AddSeconds(NetSeconds);
            for (bool said = false; ; await Task.Delay(2000, ct))
            {
                Probe.Result r = await Probe.Online(ct);
                if (r.Ok) { Log.Write("Internet without the bypass: " + r.Seconds.ToString("0.00") + " s"); return said; }
                if (!said) { said = true; Log.Write("No internet, also without the bypass, curl code " + r.Code); Say(Power.Busy, T.WaitingNet, ""); }
                if (DateTime.UtcNow > end) throw new OfflineException();
            }
        }

        static async Task LogLine(CancellationToken ct)
        {
            try { Log.Write("Line: " + await Probe.Line(ct)); }
            catch (OperationCanceledException) { }
        }

        async Task ResumeOnline()
        {
            if (Power != Power.On || !_offline || !_gate.Wait(0)) return;
            try
            {
                if (Power != Power.On || !_offline || !(await Probe.Online(_cts.Token)).Ok) return;
                Log.Write("The internet is back");
                await Start(false, _cts.Token);
            }
            catch (OperationCanceledException) { }
            finally { _gate.Release(); }
        }

        /// <summary>When another VPN connects or disconnects, starts again so that the bypass skips the right adapters and the sites are checked again.</summary>
        public async void OnNetworkChanged(object sender, EventArgs e)
        {
            int number = Interlocked.Increment(ref _networkChanges);
            await Task.Delay(700); // a VPN sets up its adapter in several steps
            if (number != _networkChanges) return;
            await _gate.WaitAsync(); // a start or stop that is under way finishes first
            try
            {
                if (Power != Power.On || Config.ForeignIp || !Engine.VpnChanged) return;
                Log.Write("Another VPN was connected or disconnected");
                await Start(false, _cts.Token);
            }
            finally { _gate.Release(); }
        }

        /// <summary>All traffic goes through the user's server, so the bypass and the pinned addresses are not needed.</summary>
        async Task ConnectServer(CancellationToken ct)
        {
            _chatGpt = null;
            await Task.Run(() => { Engine.StopBypass(); _hosts.Clear(); });
            await StartTelegram(); // Telegram stays set to this proxy in both modes
            foreach (bool spare in Key.Routes.OrderBy(r => r == Config.SpareRoute ? 0 : 1).ToList())
            {
                Say(Power.Busy, T.Connecting, spare ? T.SpareRoute : "");
#if TESTBUILD
                Probe.Proxy = "socks5h://127.0.0.1:18090";
                string config = Key.ClientConfig(spare, 18090);
#else
                string config = Key.ClientConfig(spare);
#endif
                await Task.Run(() => Engine.StartServer(config, ct));
                Tools.Run("ipconfig.exe", "/flushdns");
                string[] seen = null;
                for (int i = 0; i < 3 && seen == null && Engine.ServerRunning; i++) { await Task.Delay(i * 700, ct); seen = await Probe.SeenAs(ct); }
                Log.Write((spare ? "Spare" : "Main") + " route: " + (seen == null ? "no answer" : "sites see " + seen[0]));
                if (seen == null) continue;
                SeenAs = seen[0] + ", " + seen[1];
                Config.SpareRoute = spare;
                Config.WasOn = true;
                Save();
                Say(Power.Busy, T.Checking, "");
                await CheckAll(Service.All, ct);
                SayOn();
                await OpenTikTok(ct);
                return;
            }
            await Shutdown();
            Fail(T.ServerSilent);
        }

        public async Task SetForeign(bool on)
        {
            if (Config.ForeignIp == on) return;
            Config.ForeignIp = on;
            Save();
            Error = null;
            if (Power == Power.Off || (on && Key == null)) { if (Power != Power.Off) await TurnOff(); Changed(); return; }
            await TurnOn();
        }

        public bool SetKey(string text)
        {
            ServerKey k = ServerKey.Parse(text);
            if (k == null) return false;
            Key = k;
            Config.ServerKey = text.Trim();
            Config.SpareRoute = false;
            Error = null;
            Save();
            Changed();
            return true;
        }

        public async Task TurnOff()
        {
            Restart();
            Say(Power.Busy, T.Stopping, "");
            await _gate.WaitAsync();
            try { Error = null; Config.WasOn = false; await Shutdown(); Save(); }
            finally { _gate.Release(); }
        }

        public async Task Recheck()
        {
            if (Power != Power.On) return;
            CancellationToken ct = _cts.Token;
            await _gate.WaitAsync();
            try
            {
                Say(Power.Busy, T.Checking, "");
                if (!Config.ForeignIp && (_offline || !(await Probe.Online(ct)).Ok)) { await Start(false, ct); return; }
                if (Config.ForeignIp) await CheckAll(Service.All, ct); else { await CheckAndRepair(ct); await OpenChatGpt(ct); }
                SayOn();
                if (!Config.ForeignIp) await OpenClouds(ct);
                await OpenTikTok(ct);
                if (!Config.ForeignIp && !(_warp && await Warp.Works(WarpPort, ct))) await OpenTelegram(ct);
            }
            catch (OperationCanceledException) { }
            finally { _gate.Release(); }
        }

        CancellationToken Restart()
        {
            _cts.Cancel();
            _cts = new CancellationTokenSource();
            return _cts.Token;
        }

        async Task Shutdown()
        {
            await Task.Run(() => Clean());
            SeenAs = null;
            _offline = false;
            _chatGpt = null;
            _warp = false;
            Probe.Proxy = null;
            Health.Clear();
            Say(Power.Off, T.Off, T.OffHint);
        }

        void Clean()
        {
            Engine.StopBypass();
            Engine.StopServer();
            Engine.StopTelegram();
            _hosts.Clear();
            Tools.Run("ipconfig.exe", "/flushdns");
            if (Config.OldTimestamps != null)
            {
                Tools.Run("netsh.exe", "interface tcp set global timestamps=" + Config.OldTimestamps);
                Config.OldTimestamps = null;
            }
        }

        Strategy Current() { return Strategies.FirstOrDefault(s => s.Name == Config.Strategy); }
        bool Bad(string id) { Health h; return Health.TryGetValue(id, out h) && h == ZapretSwitch.Health.Fails; }

        async Task<bool> RemoveConflicts()
        {
            if (await Task.Run(() => Tools.ServiceExists("zapret")))
            {
                if (!Confirm(T.OldService)) { Fail(T.OldServiceKept); return false; }
                await Task.Run(() =>
                {
                    Tools.Run("sc.exe", "stop zapret");
                    Tools.Run("sc.exe", "delete zapret");
                    Thread.Sleep(1500);
                });
            }
            if (new[] { "winws", "winws2", "goodbyedpi" }.Any(n => System.Diagnostics.Process.GetProcessesByName(n).Length > 0) && !Engine.BypassRunning)
            {
                Fail(T.OtherRunning);
                return false;
            }
            return true;
        }

        // Several strategies rely on TCP timestamps, which Windows keeps off by default. The old value is put back later.
        void EnableTimestamps()
        {
            string o;
            if (Tools.Run("netsh.exe", "interface tcp show global", 15000, out o) != 0) return;
            string old = ReadTimestamps(o);
            if (old == null || old == "enabled") return;
            if (Tools.Run("netsh.exe", "interface tcp set global timestamps=enabled") == 0) { Config.OldTimestamps = old; Save(); }
        }

        /// <summary>Finds the "RFC 1323" line; the number and the value are not translated in localized Windows.</summary>
        public static string ReadTimestamps(string netshOutput)
        {
            var m = System.Text.RegularExpressions.Regex.Match(netshOutput, @"^.*1323.*:\s*([a-z]+)\s*$",
                System.Text.RegularExpressions.RegexOptions.Multiline | System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value.ToLowerInvariant() : null;
        }

        async Task StartTelegram()
        {
            try { await Task.Run(() => Engine.StartTelegram(Config)); Save(); }
            catch (EngineException ex) { Log.Write("Telegram helper: " + ex.Message); }
        }

        // Tried first, after the saved one. Users in Russia report that these two work there now.
        static readonly string[] Preferred = { "ALT9", "ALT14" };

        public static List<Strategy> Order(IEnumerable<Strategy> all, string saved)
        {
            List<string> first = new[] { saved }.Concat(Preferred).ToList();
            return all.OrderBy(s => first.Contains(s.Name) ? first.IndexOf(s.Name) : first.Count).ToList();
        }

        /// <summary>
        /// Tests methods in turn and returns the best one, or null if none could start. While this runs, sites open and close, so it ends early:
        /// at a perfect score, and unless the search is thorough also at a good one, or after the preferred methods if one of them opens Discord and YouTube.
        /// </summary>
        public static async Task<Strategy> Pick(IList<Strategy> order, bool thorough, Func<Strategy, int, Task<Probe.Score?>> test)
        {
            Strategy best = null;
            var top = new Probe.Score();
            int last = order.Select((s, i) => Preferred.Contains(s.Name) ? i : -1).DefaultIfEmpty(-1).Max();
            for (int i = 0; i < order.Count; i++)
            {
                Probe.Score? r = await test(order[i], i);
                if (r != null)
                {
                    Probe.Score x = r.Value;
                    if (best == null || (x.Main != top.Main ? x.Main : x.Passed != top.Passed ? x.Passed > top.Passed : x.Seconds < top.Seconds)) { best = order[i]; top = x; }
                    if (x.Passed == x.Total || (!thorough && x.Main && x.Passed * 4 >= x.Total * 3)) break;
                }
                if (!thorough && i == last && top.Main) break;
            }
            return best;
        }

        async Task Tune(bool thorough, CancellationToken ct)
        {
            List<Strategy> order = Order(Strategies, Config.Strategy);
            string error = null;
            int broken = 0;
            lock (Health) Health.Clear(); // the old results say nothing about the methods under test
            Strategy best = await Pick(order, thorough, async (s, i) =>
            {
                var r = new Probe.Score();
                for (bool again = false; ; again = true)
                {
                    Say(Power.Busy, T.Tuning(i + 1, order.Count), T.TuningHint);
                    try { await Task.Run(() => Engine.StartBypass(s, ct)); }
                    catch (EngineException ex) when (!ex.MissingFile) { Log.Write(s.Name + " skipped: " + ex.Message); error = ex.Message; return null; }
                    r = await Probe.Rate(ct);
                    if (r.Passed > 0 || (await Probe.Online(ct)).Ok) break;
                    if (await NeedOnline(ct) && !again) continue; // the internet had gone away, so this method gets another try
                    Log.Write(s.Name + " breaks the connection");
                    if (++broken >= 3 && broken == i + 1) throw new BreaksException(); // then the others will too
                    break;
                }
                Log.Write("Tested " + s.Name + ": " + r.Passed + "/" + r.Total + (r.Main ? "" : ", Discord or YouTube fails") + ", " + r.Seconds.ToString("0.0") + " s");
                return r;
            });
            if (best == null) throw new EngineException(error ?? T.NothingWorks);
            if (Config.Strategy != best.Name) // what opens with one method may not open with another
            {
                Config.Clouds.Clear();
                if (Config.TikTok == TikTok.Bypass) Config.TikTok = null;
            }
            Config.Strategy = best.Name;
            Save();
            await Task.Run(() => SiteLists.Write(_lists, Config));
            await Task.Run(() => Engine.StartBypass(best, ct));
        }

        async Task CheckAndRepair(CancellationToken ct)
        {
            Say(Power.Busy, T.Checking, "");
            await CheckAll(Service.All, ct);

            var broken = Service.All.Where(s => s.Pins.Length > 0 && Health[s.Id] != ZapretSwitch.Health.Works).ToList();
            if (broken.Count == 0) return;
            Say(Power.Busy, T.Finding, "");
            foreach (PinGroup g in broken.SelectMany(s => s.Pins))
            {
                string a = await Probe.FindAddress(g, ct);
                if (a == null) Config.Pins.Remove(g.Probe); else Config.Pins[g.Probe] = a;
                Log.Write("Address for " + g.Probe + ": " + (a ?? "none reachable"));
            }
            Save();
            await ApplyPins();
            Say(Power.Busy, T.Checking, "");
            await CheckAll(broken, ct);
        }

        async Task CheckAll(IEnumerable<Service> services, CancellationToken ct)
        {
            await Task.WhenAll(services.Select(async s =>
            {
                Health h = await Probe.Check(s, ct);
                lock (Health) Health[s.Id] = h;
            }));
            Log.Write("Health: " + string.Join(", ", Service.All.Where(s => Health.ContainsKey(s.Id)).Select(s => s.Id + "=" + Health[s.Id])));
            Changed();
        }

        async Task<bool> ApplyPins()
        {
            var entries = new List<KeyValuePair<string, string>>();
            foreach (PinGroup g in Service.All.SelectMany(s => s.Pins))
            {
                string a;
                if (Config.Pins.TryGetValue(g.Probe, out a) && g.Addresses.Contains(a))
                    entries.AddRange(g.Hosts.Select(h => new KeyValuePair<string, string>(h, a)));
            }
            if (_chatGpt != null) entries.AddRange(ChatGpt.Hosts.Select(h => new KeyValuePair<string, string>(h, _chatGpt)));
            // Not on the window's thread: an antivirus can hold up both steps for seconds.
            bool ok = await Task.Run(() => { bool done = _hosts.Apply(entries); Tools.Run("ipconfig.exe", "/flushdns"); return done; });
            if (!ok) Fail(T.HostsLocked);
            return ok;
        }

        /// <summary>Finds the cloud services that this provider cuts off, and keeps the bypass on for those that open with it. The bypass must be running.</summary>
        async Task OpenClouds(CancellationToken ct)
        {
            CloudsChecking = true;
            Changed();
            try
            {
                List<string> closed = await Cloud.CutOff(Cloud.All, ct), helped = new List<string>();
                if (closed.Count > 0) closed = await Cloud.CutOff(Cloud.All.Where(c => closed.Contains(c.Name)).ToList(), ct); // once more, for lines that lose packets
                if (closed.Count > 0 && !(await Probe.Online(ct)).Ok) return;
                List<string> tries = Config.WideMode || Vpn.Adapters().Length > 0 ? new List<string>() : closed.Except(Config.Clouds).ToList();
                if (tries.Count > 0)
                {
                    List<string> before = Config.Clouds;
                    try
                    {
                        Config.Clouds = before.Concat(tries).ToList();
                        await Task.Run(() => SiteLists.Write(_lists, Config)); // the engine reads it again by itself
                        await Task.Delay(1000, ct);
                        List<string> still = await Cloud.CutOff(Cloud.All.Where(c => tries.Contains(c.Name)), ct);
                        helped = tries.Except(still).ToList();
                    }
                    finally
                    {
                        Config.Clouds = before.Concat(helped).ToList();
                        Save();
                        SiteLists.Write(_lists, Config);
                    }
                    closed = closed.Except(helped).ToList();
                }
                Log.Write("Cloud services: bypass on for " + (Config.WideMode ? "all" : Config.Clouds.Count == 0 ? "none" : string.Join(", ", Config.Clouds)) +
                    (helped.Count == 0 ? "" : " (new: " + string.Join(", ", helped) + ")") + "; still cut off: " + (closed.Count == 0 ? "none" : string.Join(", ", closed)));
                CloudsClosed = closed;
                lock (Health) Health[Cloud.Id] = closed.Count == 0 ? ZapretSwitch.Health.Works : closed.Count == Cloud.All.Count(c => c.Probes.Length > 0) ? ZapretSwitch.Health.Fails : ZapretSwitch.Health.Partly;
            }
            finally { CloudsChecking = false; Changed(); }
        }

        /// <summary>Tries TikTok without the bypass and with it, and keeps what opens. Comes after the cloud services, because it needs some of them.</summary>
        async Task OpenTikTok(CancellationToken ct)
        {
            TikTokChecking = true;
            Changed();
            try
            {
                string before = Config.TikTok, kept = before;
                TikTok.Answer best = await TikTok.Check(ct);
                Log.Write("TikTok, " + (Config.ForeignIp ? "through the server" : before ?? "as other sites") + ": " + best.Details);
                if (best.Health != ZapretSwitch.Health.Works && !Config.ForeignIp && Vpn.Adapters().Length == 0) // the bypass does not touch a VPN
                {
                    if (!(await Probe.Online(ct)).Ok) return;
                    try
                    {
                        foreach (string way in new[] { TikTok.Direct, TikTok.Bypass, null }.Where(w => w != before))
                        {
                            Config.TikTok = way;
                            await Task.Run(() => SiteLists.Write(_lists, Config)); // the engine reads it again by itself
                            await Task.Delay(1000, ct);
                            TikTok.Answer a = await TikTok.Check(ct);
                            Log.Write("TikTok, " + (way ?? "as other sites") + ": " + a.Details);
                            if (a.Health < best.Health) { best = a; kept = way; }
                            if (best.Health == ZapretSwitch.Health.Works) break;
                        }
                    }
                    finally
                    {
                        Config.TikTok = kept;
                        Save();
                        SiteLists.Write(_lists, Config);
                    }
                }
                lock (Health) Health[TikTok.Id] = best.Health;
            }
            finally { TikTokChecking = false; Changed(); }
        }

        /// <summary>Sends ChatGPT through a foreign server if the switch is on and it does not load without one. The bypass must be running.</summary>
        async Task OpenChatGpt(CancellationToken ct)
        {
            var way = new ChatGpt.Way();
            if (Config.ChatGpt)
            {
                Say(Power.Busy, T.ChatGptFinding, "");
                way = await ChatGpt.Find(ct);
                ct.ThrowIfCancellationRequested();
            }
            bool written = true;
            if (way.Address != _chatGpt) { _chatGpt = way.Address; written = await ApplyPins(); }
            lock (Health)
            {
                if (Config.ChatGpt) Health[ChatGpt.Id] = way.Open && written ? ZapretSwitch.Health.Works : ZapretSwitch.Health.Fails;
                else Health.Remove(ChatGpt.Id);
            }
        }

        public async Task SetChatGpt(bool on)
        {
            Config.ChatGpt = on;
            SitesChanged();
            await _gate.WaitAsync(); // a start or stop that is under way finishes first
            try
            {
                if (Power != Power.On || Config.ForeignIp || _offline) return;
                await OpenChatGpt(_cts.Token);
                SayOn();
            }
            catch (OperationCanceledException) { }
            finally { _gate.Release(); }
        }

        /// <summary>Sends Telegram through WARP if the switch is on. Without it, or when WARP is blocked, the proxy still works. The caller holds the gate.</summary>
        async Task OpenTelegram(CancellationToken ct, bool quiet = false)
        {
            bool open = false, shown = Error != null && Error == _warpProblem;
            _warp = false;
            await Task.Run(() => Engine.StopServer());
            lock (Health) Health.Remove(Warp.Id);
            if (Config.TelegramWarp)
            {
                TelegramConnecting = true;
                Changed();
                try
                {
                    // Through another VPN Telegram may open by itself.
                    open = (Vpn.Adapters().Length > 0 && await Warp.Works(0, ct)) || await ConnectWarp(ct);
                }
                catch (EngineException ex) { if (ex.MissingFile) Fail(T.Missing(ex.Message)); else Log.Write("WARP: " + ex.Message); }
                finally
                {
                    TelegramConnecting = false;
                    if (!_warp) await Task.Run(() => Engine.StopServer());
                }
                _warpTried = DateTime.UtcNow;
                _warpMisses = 0;
                if (Config.TelegramWarp) lock (Health) Health[Warp.Id] = open ? ZapretSwitch.Health.Works : ZapretSwitch.Health.Fails;
                if (shown) Error = null; // solved, or the reason may be another one now
                if (Config.TelegramWarp && !open && (!quiet || shown) && Error == null) Fail(_warpProblem);
            }
            Changed();
        }

        async Task<bool> ConnectWarp(CancellationToken ct)
        {
            _warpProblem = T.WarpBlocked;
            for (bool fresh = Config.Warp == null; ; fresh = true)
            {
                if (fresh)
                {
                    WarpKey k = null;
                    for (int i = 0; i < 3 && k == null; i++) { await Task.Delay(i * 1500, ct); k = await Warp.Register(Engine.Xray, ct); }
                    Log.Write(k == null ? "WARP gave no key" : "New WARP key");
                    if (k == null) return false;
                    Config.Warp = k;
                    Save();
                    await Task.Delay(3000, ct); // Cloudflare needs a moment before it knows the key
                }
                if (await SearchWarp(ct)) return true;
                // Cloudflare may have dropped an old key.
                if (fresh || !Config.TelegramWarp || Config.Warp.Created > DateTime.UtcNow.AddDays(-1)) return false;
            }
        }

        async Task<bool> SearchWarp(CancellationToken ct)
        {
            Warp.Way last = Warp.Ways[Config.WarpWay];
            var silent = new List<string>(); // Cloudflare sites where Telegram did not answer
            bool refused = false;
            foreach (Warp.Way[] g in Warp.Groups.OrderBy(g => g[0].Masque == Config.Warp.Masque ? 0 : 1).ThenBy(g => g.Contains(last) ? 0 : 1).ToList())
            {
                if (!Config.TelegramWarp) return false;
                if (g[0].Masque != Config.Warp.Masque)
                {
                    if (refused) continue;
                    refused = !await Warp.Change(Config.Warp, g[0].Masque, Engine.Xray, ct);
                    Log.Write("WARP key: " + (refused ? "not changed" : "changed") + " to " + (g[0].Masque ? "MASQUE" : "WireGuard"));
                    if (refused) continue;
                    Save();
                    await Task.Delay(3000, ct);
                }
                Warp.Way[] ways = g.OrderBy(w => w == last ? 0 : 1).ToArray();
                string[] answers = await Task.Run(() => Engine.Connect(ways.Select((w, i) => Warp.ClientConfig(Config.Warp, w, Engine.Bin, 18100 + 10 * i)).ToList(), 18100, g[0].Masque ? 6 : 3, ct));
                Log.Write("WARP, " + (g[0].Masque ? "MASQUE" : "WireGuard, disguise " + (g[0].Decoy ?? "none")) + ": " + answers.Count(a => a == null) + " of " + ways.Length + " connect"
                    + string.Concat(answers.Where(a => a != null).GroupBy(a => a).Select(a => "; " + a.Count() + "x " + a.Key)));
                int dead = 0;
                for (int i = 0; i < ways.Length && dead < 2 && Config.TelegramWarp; i++)
                {
                    if (answers[i] != null) continue;
                    Warp.Way way = ways[i];
                    await Task.Run(() => Engine.StartServer(Warp.ClientConfig(Config.Warp, way, Engine.Bin, 18100), ct));
                    string exit = await Warp.Exit(18100, ct);
                    if (silent.Count(s => s == exit) >= 2) { if (way.Masque) break; continue; } // with MASQUE all ways come out at the same site
                    bool ok = await Warp.Works(18100, ct);
                    Log.Write("Telegram through WARP " + (way.Http == null ? "" : way.Http + " " + way.Site + " ") + way.Endpoint + ", exit " + (exit ?? "none") + ": " + (ok ? "works" : exit == null ? "nothing gets through" : "no answer"));
                    if (!ok) { if (exit == null) dead++; else silent.Add(exit); continue; }
#if !TESTBUILD
                    // Tried on local ports first, so that a way that does not work never touches Telegram's traffic.
                    ok = false;
                    for (int t = 0; t < 3 && !ok; t++)
                    {
                        await Task.Run(() => Engine.StartServer(Warp.ClientConfig(Config.Warp, way, Engine.Bin), ct));
                        await Task.Delay(500, ct);
                        ok = await Warp.Works(0, ct);
                    }
                    if (!ok) { Log.Write("The WARP adapter does not carry Telegram"); continue; }
#endif
                    _warp = true;
                    Config.WarpWay = Array.IndexOf(Warp.Ways, way);
                    Save();
                    return true;
                }
            }
            if (silent.Count > 0) _warpProblem = T.WarpSilent(string.Join(", ", silent.Distinct()));
            return false;
        }

        /// <summary>Connects again when WARP stops answering, and tries again every ten minutes after it was blocked.</summary>
        async Task RepairTelegram(bool ended)
        {
            if (Power != Power.On || Config.ForeignIp || !Config.TelegramWarp) return;
            if (ended) await _gate.WaitAsync();
            else if (!_gate.Wait(0)) return; // something is under way; the next check is soon
            try
            {
                if (Power != Power.On || Config.ForeignIp || !Config.TelegramWarp || _offline) return;
                CancellationToken ct = _cts.Token;
                if (_warp && Engine.ServerRunning)
                {
                    if (await Warp.Alive(WarpPort, ct)) { _warpMisses = 0; return; }
                    if (++_warpMisses < 2 || await Probe.SeenAs(ct) == null) return; // perhaps the whole internet is down
                    Log.Write("WARP stopped answering");
                }
                else if (!_warp && (!Bad(Warp.Id) || DateTime.UtcNow - _warpTried < TimeSpan.FromMinutes(10))) return;
                await OpenTelegram(ct, true);
            }
            catch (OperationCanceledException) { }
            finally { _gate.Release(); }
        }

        public async Task SetTelegramWarp(bool on)
        {
            Config.TelegramWarp = on;
            if (!on && Error == _warpProblem) Error = null;
            SitesChanged();
            await _gate.WaitAsync(); // a start or stop that is under way finishes first
            try { if (Power == Power.On && !Config.ForeignIp && !_offline) await OpenTelegram(_cts.Token); }
            catch (OperationCanceledException) { }
            finally { _gate.Release(); }
        }

        public string TelegramLink
        {
            get { return "tg://proxy?server=127.0.0.1&port=" + Config.TelegramPort + "&secret=dd" + Config.TelegramSecret; }
        }

        public bool AddSite(string text)
        {
            string d = Service.NormalizeDomain(text);
            if (d == null) return false;
            if (!Config.Sites.Contains(d)) Config.Sites.Add(d);
            SitesChanged();
            return true;
        }

        public void RemoveSite(string d) { Config.Sites.Remove(d); SitesChanged(); }
        public void ForgetLearned() { SiteLists.ForgetLearned(_lists); Changed(); }
        void SitesChanged() { Save(); SiteLists.Write(_lists, Config); Changed(); }
        public void SetWide(bool on) { Config.WideMode = on; SitesChanged(); }

        public async Task SetTelegramMediaFix(bool on)
        {
            Config.TelegramMediaFix = on;
            Save();
            if (!Engine.TelegramRunning) return;
            await Task.Run(() => Engine.StopTelegram());
            await StartTelegram();
            Changed();
        }

        public bool Autostart
        {
            get { return Tools.Run("schtasks.exe", "/Query /TN " + TaskName) == 0; }
            set { if (value == Autostart) return; if (!(value ? CreateTask() : Tools.Run("schtasks.exe", "/Delete /F /TN " + TaskName) == 0)) Fail(T.AutostartFailed); }
        }

        // Written as XML because plain schtasks switches stop the app on battery power and after three days.
        bool CreateTask()
        {
            string exe = SecurityElement.Escape(System.Reflection.Assembly.GetExecutingAssembly().Location);
            string user = SecurityElement.Escape(System.Security.Principal.WindowsIdentity.GetCurrent().Name);
            string xml = "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\n<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">" +
                "<Triggers><LogonTrigger><Enabled>true</Enabled><UserId>" + user + "</UserId></LogonTrigger></Triggers>" +
                "<Principals><Principal id=\"Author\"><UserId>" + user + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>" +
                "<Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><ExecutionTimeLimit>PT0S</ExecutionTimeLimit></Settings>" +
                "<Actions Context=\"Author\"><Exec><Command>" + exe + "</Command><Arguments>--tray</Arguments></Exec></Actions></Task>";
            string file = Path.Combine(_root, "autostart.xml");
            File.WriteAllText(file, xml, System.Text.Encoding.Unicode);
            try { return Tools.Run("schtasks.exe", "/Create /F /TN " + TaskName + " /XML \"" + file + "\"") == 0; }
            finally { File.Delete(file); }
        }

        /// <summary>Stops everything on exit, but remembers that the switch was on.</summary>
        public async Task Exit()
        {
            _cts.Cancel();
            await _gate.WaitAsync();
            Dispose();
        }

        /// <summary>Immediate version for Windows shutdown, when nothing can be awaited.</summary>
        public void Dispose()
        {
            NetworkChange.NetworkAddressChanged -= OnNetworkChanged;
            _warpWatch.Dispose();
            _cts.Cancel();
            Clean();
            Save();
            Engine.Dispose();
        }
    }
}
