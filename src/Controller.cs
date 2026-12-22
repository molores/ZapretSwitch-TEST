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
                await TurnOff();
                Fail(T.ServerStopped);
            };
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
                if (Config.ForeignIp && Key == null) { await Shutdown(); Fail(T.NeedKey); return; }
                Say(Power.Busy, T.Starting, "");
                if (!await RemoveConflicts()) { await Shutdown(); return; }
                ct.ThrowIfCancellationRequested();
                if (Config.ForeignIp) { await ConnectServer(ct); return; }
                await Task.Run(() => Engine.StopServer());
                Probe.Proxy = null;
                await Task.Run(() => { SiteLists.Write(_lists, Config); EnableTimestamps(); });
                ApplyPins();
                await StartTelegram();

                bool tuned = retune || Current() == null;
                if (tuned) await Tune(ct);
                else await Task.Run(() => Engine.StartBypass(Current(), ct));

                await CheckAndRepair(ct);
                if (!tuned && Bad("discord") && Bad("youtube"))
                {
                    await Tune(ct); // the saved method stopped working
                    await CheckAndRepair(ct);
                }
                if (Bad("discord") && Bad("youtube")) Fail(T.NothingWorks);
                Config.WasOn = true;
                Save();
                SayOn();
            }
            catch (OperationCanceledException) { await Shutdown(); }
            catch (EngineException ex) { await Shutdown(); Fail(ex.MissingFile ? T.Missing(ex.Message) : T.EngineFailed(ex.Message)); }
            catch (Exception ex) { Log.Write(ex.ToString()); await Shutdown(); Fail(T.EngineFailed(ex.Message)); }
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
                if (Config.ForeignIp) await CheckAll(Service.All, ct); else await CheckAndRepair(ct);
                SayOn();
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

        async Task Tune(CancellationToken ct)
        {
            Strategy best = null;
            var top = new Probe.Score();
            string saved = Config.Strategy;
            var order = Strategies.OrderBy(s => s.Name == saved ? 0 : 1).ToList();
            for (int i = 0; i < order.Count; i++)
            {
                Say(Power.Busy, T.Tuning(i + 1, order.Count), T.TuningHint);
                Strategy s = order[i];
                try { await Task.Run(() => Engine.StartBypass(s, ct)); }
                catch (EngineException ex) when (!ex.MissingFile && i + 1 < order.Count) { Log.Write(s.Name + " skipped: " + ex.Message); continue; }
                Probe.Score r = await Probe.Rate(ct);
                Log.Write("Tested " + s.Name + ": " + r.Passed + "/" + r.Total + ", " + r.Seconds.ToString("0.0") + " s");
                if (best == null || r.Passed > top.Passed || (r.Passed == top.Passed && r.Seconds < top.Seconds)) { best = s; top = r; }
                if (r.Passed == r.Total) break;
            }
            if (best == null) throw new EngineException(T.NothingWorks);
            Config.Strategy = best.Name;
            Save();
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
            ApplyPins();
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

        void ApplyPins()
        {
            var entries = new List<KeyValuePair<string, string>>();
            foreach (PinGroup g in Service.All.SelectMany(s => s.Pins))
            {
                string a;
                if (Config.Pins.TryGetValue(g.Probe, out a) && g.Addresses.Contains(a))
                    entries.AddRange(g.Hosts.Select(h => new KeyValuePair<string, string>(h, a)));
            }
            if (!_hosts.Apply(entries)) Fail(T.HostsLocked);
            Tools.Run("ipconfig.exe", "/flushdns");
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
            _cts.Cancel();
            Clean();
            Save();
            Engine.Dispose();
        }
    }
}
