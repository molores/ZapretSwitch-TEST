using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ZapretSwitch;

static class Tests
{
    static int _failed, _passed;
    static void Check(bool ok, string what) { if (ok) _passed++; else { _failed++; Console.WriteLine("FAIL  " + what); } }

    static int Main(string[] a)
    {
        string root = a[0], tmp = Path.Combine(Path.GetTempPath(), "zs-test-" + Process.GetCurrentProcess().Id);
        Directory.CreateDirectory(tmp);
        try
        {
            string key = a.FirstOrDefault(x => x.StartsWith("--warp=")); // a file with a WARP key: only tries every way for real
            if (key != null) { WarpItself(root, key.Substring(7), a.Contains("--masque")).Wait(); return _failed; } // WireGuard, or MASQUE with --masque
            Domains(); Hosts(tmp); Lists(root, tmp); ConfigFile(tmp); Timestamps(); ChatGptAnswers(); WarpParts(root, tmp); Clouds(root, tmp); TikTokLists(tmp); Keys(root); Strategies(root); Choice(root); OtherVpn(root, tmp);
            if (!a.Contains("--offline")) Task.WaitAll(Task.Run(() => Telegram(root)), Pins(), ChatGptServers(), TelegramItself(), CloudFiles(root), TikTokItself()); // these need sites that build servers cannot always reach
        }
        finally { Directory.Delete(tmp, true); }
        Console.WriteLine(_passed + " passed, " + _failed + " failed");
        return _failed == 0 ? 0 : 1;
    }

    static void Domains()
    {
        Check(Service.NormalizeDomain("https://www.Example.com/a?b#c") == "example.com", "url is reduced to a domain");
        Check(Service.NormalizeDomain("user@site.co.uk:8443") == "site.co.uk", "port and user are dropped");
        Check(Service.NormalizeDomain("пример.рф") == "xn--e1afmkfd.xn--p1ai", "cyrillic domain is converted");
        foreach (string bad in new[] { "", "   ", null, "localhost", "a b.com", "-x.com", "1.2.3.4", "site.com\nevil.com", "\"--x\".com", "../x" })
            Check(Service.NormalizeDomain(bad) == null, "rejected: " + bad);
    }

    static void Hosts(string tmp)
    {
        string p = Path.Combine(tmp, "hosts"), b = Path.Combine(tmp, "hosts.backup");
        byte[] original = Encoding.UTF8.GetBytes("# комментарий\r\n127.0.0.1 localhost\r\n10.0.0.5 nas"); // no final newline
        File.WriteAllBytes(p, original);
        var h = new HostsFile(p, b);
        var one = new Dictionary<string, string> { { "x.com", "1.1.1.1" } };
        Check(h.Apply(one) && h.Apply(one), "applied twice");
        string t = File.ReadAllText(p);
        Check(t.Split('\n').Count(l => l.StartsWith("1.1.1.1 x.com")) == 1, "one entry after two runs");
        Check(t.Contains("комментарий") && t.Contains("10.0.0.5 nas\r\n"), "other lines kept");
        h.Clear();
        Check(File.ReadAllText(p).TrimEnd() == Encoding.UTF8.GetString(original), "clear restores the file");
        Check(File.ReadAllBytes(b).SequenceEqual(original), "backup equals the original");
        File.SetAttributes(p, FileAttributes.ReadOnly);
        Check(h.Apply(one) && (File.GetAttributes(p) & FileAttributes.ReadOnly) != 0, "read-only file handled");
        File.SetAttributes(p, FileAttributes.Normal);
        using (File.Open(p, FileMode.Open, FileAccess.Read, FileShare.None)) { bool r; try { r = h.Apply(new Dictionary<string, string>()); } catch (IOException) { r = false; } Check(!r, "locked file reports failure without crashing"); }
    }

    static void Lists(string root, string tmp)
    {
        string d = Path.Combine(tmp, "lists");
        Directory.CreateDirectory(d);
        foreach (string f in Directory.GetFiles(Path.Combine(root, "engine", "lists"))) File.Copy(f, Path.Combine(d, Path.GetFileName(f)), true);
        var c = new Config(); c.Sites.Add("twitch.tv"); c.Sites.Add("new-site.org");
        SiteLists.Write(d, c);
        string[] user = File.ReadAllLines(Path.Combine(d, "list-general-user.txt")), ex = File.ReadAllLines(Path.Combine(d, "list-exclude.txt"));
        Check(user.Contains("challenges.cloudflare.com") && !ex.Contains("challenges.cloudflare.com") && !ex.Contains("cloudflare.com"), "the Cloudflare human check is on the list by default");
        Check(user.Contains("instagram.com") && user.Contains("whatsapp.net") && user.Contains("new-site.org"), "site list has presets and user sites");
        Check(!ex.Contains("twitch.tv") && ex.Contains("sberbank.ru") && ex.Contains("gosuslugi.ru"), "user site leaves the exclusion list, banks stay");
        Check(File.ReadAllLines(Path.Combine(d, "ipset-all.txt")).Length == 1, "wide mode off");
        Check(!user.Any(l => l.Contains("chatgpt") || l.Contains("openai")), "ChatGPT is left alone while its switch is off");
        c.ChatGpt = true; SiteLists.Write(d, c);
        user = File.ReadAllLines(Path.Combine(d, "list-general-user.txt")); ex = File.ReadAllLines(Path.Combine(d, "list-exclude.txt"));
        Check(ChatGpt.Hosts.All(h => user.Any(l => h == l || h.EndsWith("." + l)) && !ex.Any(l => h == l || h.EndsWith("." + l))), "with the switch on, the bypass covers every ChatGPT address");
        c.WideMode = true; SiteLists.Write(d, c);
        Check(File.ReadAllLines(Path.Combine(d, "ipset-all.txt")).Length > 30000, "wide mode on");
    }

    static void Clouds(string root, string tmp)
    {
        string d = Path.Combine(tmp, "lists"), f = Path.Combine(d, "clouds.txt"), all = Path.Combine(d, "ipset-all.txt");
        Check(Cloud.All.All(c => Cloud.Ranges(f, new[] { c.Name }).Count > 5), "every cloud service has address ranges");
        Check(File.ReadLines(f).Count(l => l.StartsWith("[")) == Cloud.All.Length, "and the list has no others");
        Check(Cloud.All.All(c => c.Probes.Length > 0 != (c.Follows != null)) && Cloud.All.Where(c => c.Follows != null).All(c => c.Follows.Split(',').All(n => Cloud.All.Any(x => x.Name == n.Trim()))), "every service has a check or follows another one");
        var c1 = new Config();
        SiteLists.Write(d, c1);
        Check(File.ReadAllLines(all).Length == 1, "nothing is cut off, no address is touched");
        bool vpn = Vpn.Adapters().Length > 0;
        c1.Clouds.Add("Fastly"); SiteLists.Write(d, c1);
        List<string> fastly = Cloud.Ranges(f, new[] { "Fastly" });
        Check(vpn || File.ReadAllLines(all).SequenceEqual(fastly), "only the service that is cut off is covered");
        Check(!fastly.Contains(Cloud.Ranges(f, new[] { "Other hosting" }).Last()) && Cloud.Ranges(f, new[] { "Hetzner" }).Contains(Cloud.Ranges(f, new[] { "Other hosting" }).Last()), "small hosting companies follow the large ones");
        string p = Path.Combine(tmp, "clouds.json"); c1.Clouds.Add("gone"); c1.Save(p);
        Check(Config.Load(p).Clouds.Single() == "Fastly", "services are remembered, unknown ones are dropped");
        c1.TelegramWarp = true; SiteLists.Write(d, c1);
        Check(File.ReadAllLines(Path.Combine(d, "ipset-exclude-user.txt")).Contains("162.159.192.0/21"), "the WARP tunnel itself is left alone");
        if (!vpn)
        {
            string text;
            c1.Clouds = Cloud.All.Select(c => c.Name).ToList();
            string bin = Path.Combine(root, "engine", "bin"), live = Path.Combine(root, "engine", "lists");
            Strategy s = Strategy.LoadAll(Path.Combine(root, "engine", "strategies")).First(x => x.Name == "ALT9");
            try { SiteLists.Write(live, c1); Check(Engine(bin, "--dry-run " + s.Arguments, out text) == 0 , "the engine reads the ranges of all services: " + text.Split('\n').Where(l => l.Contains("ipset")).LastOrDefault()); }
            finally { SiteLists.Write(live, new Config()); }
        }

        // A server that sends part of a file and then stands still, as in Russia.
        var l1 = new TcpListener(IPAddress.Loopback, 0); l1.Start();
        string url = "http://127.0.0.1:" + ((IPEndPoint)l1.LocalEndpoint).Port + "/";
        Task.Run(() =>
        {
            for (int i = 0; i < 2; i++)
            {
                TcpClient t = l1.AcceptTcpClient(); int n = i == 0 ? 16000 : 60000;
                Task.Run(() => { NetworkStream s = t.GetStream(); s.Read(new byte[4096], 0, 4096); byte[] h = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 60000\r\n\r\n"); s.Write(h, 0, h.Length); s.Write(new byte[n], 0, n); Thread.Sleep(9000); });
            }
        });
        var w = System.Diagnostics.Stopwatch.StartNew();
        Check(!Probe.Loads(url, 40000, CancellationToken.None).Result && w.Elapsed.TotalSeconds < 9, "a file that stops after 16 KB counts as cut off, after " + w.Elapsed.TotalSeconds.ToString("0.0") + " s");
        Check(Probe.Loads(url, 40000, CancellationToken.None).Result, "a whole file counts as open");
        l1.Stop();
    }

    static void TikTokLists(string tmp)
    {
        string d = Path.Combine(tmp, "lists");
        Func<string, string[]> read = f => File.ReadAllLines(Path.Combine(d, f));
        var c = new Config(); SiteLists.Write(d, c);
        Check(!read("list-general-user.txt").Contains("tiktok.com") && !read("list-exclude.txt").Contains("tiktok.com"), "TikTok is treated like any other site at first");
        c.TikTok = TikTok.Bypass; SiteLists.Write(d, c);
        Check(Service.TikTokDomains.All(read("list-general-user.txt").Contains) && !read("list-exclude.txt").Contains("tiktok.com"), "TikTok with the bypass");
        c.TikTok = TikTok.Direct; c.Sites.Add("tiktok.com"); SiteLists.Write(d, c);
        Check(Service.TikTokDomains.All(read("list-exclude.txt").Contains) && read("list-exclude.txt").Contains("sberbank.ru"), "TikTok without the bypass, also if the user added it");
        Check(Service.TikTokDomains.All(x => Service.NormalizeDomain(x) == x) && new[] { TikTok.Page, TikTok.Script }.All(u => Service.TikTokDomains.Any(x => new Uri(u).Host.EndsWith("." + x))), "the lists cover what the check loads");
        string p = Path.Combine(tmp, "tiktok.json"); c.Save(p); Check(Config.Load(p).TikTok == TikTok.Direct, "the way for TikTok is remembered");
        c.TikTok = "x"; c.Save(p); Check(Config.Load(p).TikTok == null, "an unknown way is dropped");

        // Where a connection breaks must be clear from the log.
        var l = new TcpListener(IPAddress.Loopback, 0); l.Start();
        string url = "://127.0.0.1:" + ((IPEndPoint)l.LocalEndpoint).Port + "/";
        Task.Run(() =>
        {
            for (int i = 0; i < 3; i++)
            {
                TcpClient t = l.AcceptTcpClient(); int n = i;
                Task.Run(() =>
                {
                    NetworkStream s = t.GetStream(); s.Read(new byte[4096], 0, 4096);
                    if (n == 0) { t.Client.LingerState = new LingerOption(true, 0); t.Close(); return; } // reset, as for a blocked name
                    byte[] h = Encoding.ASCII.GetBytes("HTTP/1.1 " + (n == 1 ? "200 OK\r\nContent-Length: 60000" : "403 Forbidden\r\nContent-Length: 5") + "\r\n\r\n"); s.Write(h, 0, h.Length);
                    s.Write(new byte[16000], 0, n == 1 ? 16000 : 5); Thread.Sleep(9000);
                });
            }
        });
        Func<string, Probe.Trace> follow = u => Probe.Follow(u, 40000, CancellationToken.None).Result;
        Probe.Trace a = follow("https" + url), b = follow("http" + url), e = follow("http" + url);
        Check(!a.Ok && a.Text.Contains("TLS handshake"), "a reset by name is told apart: " + a.Text);
        Check(!b.Ok && b.Text.Contains("stopped after 15 KB"), "and so is a frozen download: " + b.Text);
        Check(e.Ok, "a refusal is an answer: " + e.Text);
        l.Stop();
        a = follow("http" + url); Check(!a.Ok && a.Text.Contains("no connection"), "and no connection at all: " + a.Text);
        a = follow("https://no-such-name.invalid/"); Check(!a.Ok && a.Text.Contains("address not found"), "and an unknown name: " + a.Text);
    }

    static async Task TikTokItself()
    {
        TikTok.Answer a = await TikTok.Check(CancellationToken.None);
        bool large = await Probe.Loads(TikTok.Page, 40000, CancellationToken.None) && await Probe.Loads(TikTok.Script, 40000, CancellationToken.None);
        lock (typeof(Tests)) { Check(a.Health == Health.Works, "TikTok opens here: " + a.Details); Check(large, "its page and script are large enough to notice a freeze"); }
    }

    // Every file must exist, be large enough and really come from that service; otherwise the app would draw wrong conclusions.
    static async Task CloudFiles(string root)
    {
        string list = Path.Combine(root, "engine", "lists", "clouds.txt");
        await Task.WhenAll(Cloud.All.SelectMany(c => c.Probes.Select(async url =>
        {
            bool ok = await Probe.Loads(url, 40000, CancellationToken.None);
            uint a = Dns.GetHostAddresses(new Uri(url).Host).Where(x => x.AddressFamily == AddressFamily.InterNetwork).Select(Number).First();
            bool home = Cloud.Ranges(list, new[] { c.Name }).Any(r => { string[] p = r.Split('/'); int bits = 32 - int.Parse(p[1]); return a >> bits == Number(IPAddress.Parse(p[0])) >> bits; });
            lock (typeof(Tests)) Check(ok && home, c.Name + ": " + url + (ok ? "" : " does not load") + (home ? "" : " is not on that service"));
        })));
    }

    static uint Number(IPAddress a) { byte[] b = a.GetAddressBytes(); return (uint)(b[0] << 24 | b[1] << 16 | b[2] << 8 | b[3]); }

    static void ConfigFile(string tmp)
    {
        string p = Path.Combine(tmp, "config.json");
        Config a = Config.Load(p); a.Sites.Add("a.com"); a.Pins["x.com"] = "1.1.1.1"; a.Strategy = "ALT2"; a.Save(p);
        Config b = Config.Load(p);
        Check(b.TelegramSecret == a.TelegramSecret && b.Sites.Single() == "a.com" && b.Pins["x.com"] == "1.1.1.1" && b.Strategy == "ALT2", "config survives a restart");
        File.WriteAllText(p, "{broken");
        Check(Config.Load(p).TelegramSecret.Length == 32, "broken config falls back to defaults");
    }

    static void ChatGptAnswers()
    {
        const string page = "\nanswer 200 104.18.32.47 0.334468\n", trace = "fl=1\r\nloc=RU\r\ntls=TLSv1.3\r\n\r\nanswer 200 104.18.32.47 0.02\r\n";
        ChatGpt.Answer a = ChatGpt.Read(page + trace);
        Check(a != null && a.Country == "RU" && !a.Accepted && a.Address == "104.18.32.47", "a Russian address counts as refused");
        a = ChatGpt.Read((page + trace).Replace("loc=RU", "loc=DE").Replace("0.334468", "0,334468"));
        Check(a != null && a.Accepted && a.Seconds > 0.33 && a.Seconds < 0.34, "a German address counts as accepted");
        Check(ChatGpt.Read("\nanswer 000  9.001\n") == null && ChatGpt.Read("") == null && ChatGpt.Read(page) == null && ChatGpt.Read(trace) == null, "a page that does not load in full is no answer");
        Check(ChatGpt.Hosts.Distinct().Count() == ChatGpt.Hosts.Length && ChatGpt.Hosts.All(h => Service.NormalizeDomain(h) != null), "ChatGPT addresses are valid and listed once");
        Check(!new Config().ChatGpt, "the ChatGPT switch is off by default");
    }

    static async Task ChatGptServers()
    {
        ChatGpt.TestFile = typeof(Tests).Assembly.Location; // exists, so the direct way counts as refused
        ChatGpt.Way russia = await ChatGpt.Find(CancellationToken.None);
        lock (typeof(Tests)) Check(russia.Open && russia.Address != null, "from Russia ChatGPT opens through a GeoHide server");
        ChatGpt.TestFile = null;
        ChatGpt.Way abroad = await ChatGpt.Find(CancellationToken.None);
        lock (typeof(Tests)) Check(abroad.Open && abroad.Address == null, "where ChatGPT opens by itself, for example through a VPN, no server is used");
        ChatGpt.Answer fake = await ChatGpt.Ask("--resolve chatgpt.com:443:157.240.0.174", CancellationToken.None);
        lock (typeof(Tests)) Check(fake == null, "a server that is not ChatGPT is refused");
        if (russia.Address == null) return;
        await Task.WhenAll(ChatGpt.Hosts.Select(async h =>
        {
            Probe.Result r = await Probe.Get("https://" + h + "/", russia.Address, false, 8, CancellationToken.None);
            Probe.Result own = r.Ok ? r : await Probe.Get("https://" + h + "/", null, false, 8, CancellationToken.None);
            lock (typeof(Tests)) Check(r.Ok || !own.Ok, h + " opens through the server");
        }));
    }

    // Same shape as the output of server-setup.sh; the values are random and belong to no server.
    const string Main1 = "vless://1a7c2c3d-b18b-4dd0-bf1e-b1404087d043@192.0.2.1:443?type=xhttp&security=reality&encryption=mlkem768x25519plus.native.0rtt.IrtF4CqhMDqZ_x9PVkDdeSLGbJ4W9Sg5ifR44PELfE4&flow=xtls-rprx-vision&sni=example.com&fp=firefox&pbk=IZjfWTZGZuj9XCdwuiMfySoiXHtJ5j811PgFBnsd9QY&sid=0123456789abcdef&path=%2Fabc&mode=stream-one&extra=%7B%22xmux%22%3A%7B%22maxConnections%22%3A2%7D%7D#ZapretSwitch";
    const string Spare1 = "hysteria2://00112233445566778899aabbccddeeff@192.0.2.1:23456/?sni=example.com&obfs=salamander&obfs-password=ffeeddccbbaa99887766554433221100&pinSHA256=6101499199bf0aa6907bd9b0e6b88331554bccf89133d7398958409002529f5f&insecure=1#ZapretSwitch-spare";

    static void Keys(string root)
    {
        ServerKey k = ServerKey.Parse("Лови ключ:\r\n" + Main1 + "\r\n\r\n" + Spare1 + "\r\n");
        Check(k != null && k.Address == "192.0.2.1" && k.Routes.SequenceEqual(new[] { false, true }), "both lines are read from a message");
        ServerKey wrapped = ServerKey.Parse(Main1.Insert(200, "\r\n").Insert(90, "\n ") + "\n" + Spare1);
        Check(wrapped != null && wrapped.ClientConfig(false) == k.ClientConfig(false), "a key broken by line wraps still works");
        Check(ServerKey.Parse(Spare1).Routes.SequenceEqual(new[] { true }), "one line alone is enough");
        foreach (string bad in new[] { null, "", "hello", "https://example.com", "vless://", Main1.Replace("type=xhttp", "type=tcp"), Main1.Replace("pbk=", "x="), Main1.Replace("@192.0.2.1", "@bad\"host"), Spare1.Replace("pinSHA256=6", "pinSHA256=") })
            Check(ServerKey.Parse(bad) == null, "refused key: " + bad);
        foreach (bool spare in k.Routes)
        {
            string json = k.ClientConfig(spare), o;
            Check(json.Contains("\"0.0.0.0/0\"") && json.Contains("misconfigtun") && !json.Contains("insecure"), "whole-PC mode with leak protection, spare=" + spare);
            Check(Accepted(root, json, out o), "Xray accepts the whole-PC configuration, spare=" + spare + ": " + o);
        }
    }

    static bool Accepted(string root, string json, out string output)
    {
        string server = Path.Combine(root, "engine", "server");
        var si = new ProcessStartInfo(Path.Combine(server, "xray.exe"), "run -test -format yaml -c stdin:") { WorkingDirectory = server, UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true };
        using (Process p = Process.Start(si))
        {
            // Always with a UTF-8 mark in front, as on a PC whose system encoding is UTF-8.
            Stream to = p.StandardInput.BaseStream; byte[] text = Encoding.UTF8.GetBytes(json);
            if (Console.InputEncoding.GetPreamble().Length == 0) to.Write(new byte[] { 0xEF, 0xBB, 0xBF }, 0, 3);
            to.Write(text, 0, text.Length); p.StandardInput.Close();
            output = p.StandardOutput.ReadToEnd(); p.WaitForExit();
            return p.ExitCode == 0 && !output.Contains("deprecated");
        }
    }

    // Same shape as Cloudflare's answer; the values belong to no registration.
    const string Registered = "{\"id\":\"x\",\"account\":{\"account_type\":\"free\"},\"config\":{\"client_id\":\"AQL/\",\"peers\":[{\"public_key\":\"bmXOC+F1FxEMF9dyiK2H5/1SUtzH0JuVo51h2wPfgyo=\",\"endpoint\":{\"v4\":\"162.159.192.8:0\"}}],\"interface\":{\"addresses\":{\"v4\":\"172.16.0.2\",\"v6\":\"2606:4700::1\"}}},\"token\":\"secret\"}";

    static uint Number(string ip) { return BitConverter.ToUInt32(System.Net.IPAddress.Parse(ip).GetAddressBytes().Reverse().ToArray(), 0); }
    static bool Inside(string ip, string[] ranges) { return ranges.Any(r => { string[] p = r.Split('/'); return Number(ip) >> (32 - int.Parse(p[1])) == Number(p[0]) >> (32 - int.Parse(p[1])); }); }

    static void WarpParts(string root, string tmp)
    {
        string[] official = { "91.108.56.0/22", "91.108.4.0/22", "91.108.8.0/22", "91.108.16.0/22", "91.108.12.0/22", "149.154.160.0/20", "91.105.192.0/23", "91.108.20.0/22", "185.76.151.0/24" };
        Func<string[], long> size = l => l.Sum(r => 1L << (32 - int.Parse(r.Split('/')[1])));
        Check(size(Warp.Telegram) == size(official) - 1 && Warp.Telegram.All(r => Inside(r.Split('/')[0], official)), "all of Telegram's addresses but one go through WARP");
        Check(!Inside("149.154.167.220", Warp.Telegram) && Inside("149.154.167.219", Warp.Telegram) && Inside("149.154.167.221", Warp.Telegram), "the address that the proxy uses stays outside");
        Check(Service.All.Single(s => s.Id == "telegram").Pins.SelectMany(p => p.Addresses).All(i => !Inside(i, Warp.Telegram)), "and so does the address of Telegram's site");

        WarpKey k = Warp.Read(Registered, "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAEA=");
        Check(k != null && k.Address == "172.16.0.2" && k.ClientId == "AQL/", "Cloudflare's answer is understood");
        foreach (string bad in new[] { "", "null", "{}", "<html>", "{\"config\":{}}", "{\"error\":\"no\"}", Registered.Replace("AQL/", "AQ=="), Registered.Replace("\"v4\":\"172.16.0.2\",", ""), Registered.Replace("bmXOC+", "???") })
            Check(Warp.Read(bad, "x") == null, "not a registration: " + bad);

        // A stand-in for Cloudflare, so that a test run registers nothing.
        string bin = Path.Combine(root, "engine", "bin"), xray = Path.Combine(root, "engine", "server", "xray.exe"), o;
        var asked = Cloudflare(Registered);
        WarpKey n = Warp.Register(xray, CancellationToken.None).Result;
        var m = System.Text.RegularExpressions.Regex.Match(asked.Result, "\\{\"key\":\"([^\"]{44})\",\"tos\":\"20\\d\\d-\\d\\d-\\d\\dT[\\d:.]+Z\",\"type\":\"PC\",\"model\":\"PC\",\"locale\":\"en_US\"\\}$");
        Check(n != null && m.Success && asked.Result.StartsWith("POST /v0a3596/reg "), "a key is requested as Cloudflare expects it: " + asked.Result);
        Tools.Run(xray, "wg -i \"" + (n == null ? "" : n.PrivateKey) + "\"", 5000, out o);
        Check(m.Success && o.Contains(m.Groups[1].Value) && !asked.Result.Contains(n.PrivateKey), "only the public half leaves the PC, and it fits the private one");
        Check(Warp.Register(xray, CancellationToken.None).Result == null, "no answer, no key");

        // The same registration changes to MASQUE and back.
        asked = Cloudflare(Registered.Replace("{\"id\"", "{\"tunnel_type\":\"masque\",\"id\"").Replace("bmXOC+F1FxEMF9dyiK2H5/1SUtzH0JuVo51h2wPfgyo=", "-----BEGIN PUBLIC KEY-----\\nMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEIaU7MToJm9NKp8YfGxR6r+/h4mcG\\n7SxI8tsW8OR1A5tv/zCzVbCRRh2t87/kxnP6lAy0lkr7qYwu+ox+k3dr6w==\\n-----END PUBLIC KEY-----\\n"));
        Check(Warp.Change(k, true, xray, CancellationToken.None).Result && k.Masque && k.PrivateKey.Length == 44 && k.MasquePeer.StartsWith("MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEIaU7") && k.MasquePeer.EndsWith("dr6w=="), "a registration changes to MASQUE");
        Check(asked.Result.StartsWith("PATCH /v0a3596/reg/x ") && asked.Result.Contains("Authorization: Bearer secret") && asked.Result.Contains("\"key_type\":\"secp256r1\",\"tunnel_type\":\"masque\",\"warp_enabled\":true"), "as Cloudflare expects it: " + asked.Result);
        Check(asked.Result.Contains(Convert.ToBase64String(Convert.FromBase64String(k.MasqueKey).Skip(56).ToArray()).Substring(0, 80)) == false && !asked.Result.Contains(k.MasqueKey), "without the private half");
        asked = Cloudflare(Registered);
        Check(Warp.Change(k, false, xray, CancellationToken.None).Result && !k.Masque && k.ClientId == "AQL/", "and back to WireGuard");
        Tools.Run(xray, "wg -i \"" + k.PrivateKey + "\"", 5000, out o);
        Check(o.Contains(System.Text.RegularExpressions.Regex.Match(asked.Result, "\"key\":\"([^\"]{44})\"").Groups[1].Value + "") && asked.Result.Contains("\"key_type\":\"curve25519\",\"tunnel_type\":\"wireguard\""), "with the old key");
        asked = Cloudflare(Registered);
        Check(!Warp.Change(k, true, xray, CancellationToken.None).Result && !k.Masque, "an answer that does not confirm the change counts as a refusal");
        Check(!Warp.Change(k, true, xray, CancellationToken.None).Result && !k.Masque, "and so does no answer");

        Check(Warp.Groups.All(g => g.Length == 6 && g.All(w => w.Masque == g[0].Masque)) && Warp.Ways.Select(w => w.Http + w.Endpoint).Distinct().Count() == Warp.Ways.Length, "no way is tried twice");
        Parallel.ForEach(Warp.Ways, new ParallelOptions { MaxDegreeOfParallelism = 8 }, w =>
        {
            string whole = Warp.ClientConfig(k, w, bin), text = "";
            bool ok = whole.Contains(w.Masque ? "\"serverName\":\"" + w.Site + "\"" : "\"reserved\":[1,2,255]") && Accepted(root, whole, out text) && Accepted(root, Warp.ClientConfig(k, w, bin, 18300), out text);
            lock (typeof(Tests)) Check(ok, "Xray accepts the configuration for " + w.Http + " " + w.Endpoint + ": " + text);
        });
        Check(!Accepted(root, Warp.ClientConfig(k, Warp.Ways[0], bin).Replace("\"wireguard\"", "\"wireguardx\""), out o), "control: a broken configuration is refused");

        string d = Path.Combine(tmp, "warp-lists"), p2 = Path.Combine(tmp, "warp.json"), skip = Path.Combine(d, "ipset-exclude-user.txt");
        Directory.CreateDirectory(d); File.Copy(Path.Combine(root, "engine", "lists", "list-exclude.base.txt"), Path.Combine(d, "list-exclude.base.txt"));
        var c = Config.Load(p2); Check(!c.TelegramWarp, "the Telegram switch is off by default");
        SiteLists.Write(d, c); Check(File.ReadAllLines(skip).Length == 1, "the bypass covers Telegram while the switch is off");
        c.TelegramWarp = true; c.Warp = k; c.WarpWay = 3; SiteLists.Write(d, c);
        Check(File.ReadAllLines(skip).Take(Warp.Telegram.Length).SequenceEqual(Warp.Telegram), "and leaves the tunnel alone while it is on");
        c.Save(p2); Config r = Config.Load(p2);
        Check(r.TelegramWarp && r.WarpWay == 3 && r.Warp.PrivateKey == k.PrivateKey && r.Warp.ClientId == k.ClientId && Math.Abs((r.Warp.Created - k.Created).TotalSeconds) < 1, "the WARP key survives a restart");
        Check(r.Warp.Id == "x" && r.Warp.Token == "secret" && r.Warp.MasqueKey == k.MasqueKey, "with what is needed to change it");
        c.Warp.Id = null; c.Save(p2); Check(Config.Load(p2).Warp == null, "a key from an older test version is replaced"); c.Warp.Id = "x";
        c.WarpWay = 99; c.Save(p2); Check(Config.Load(p2).WarpWay == 0, "an unknown way falls back to the first");

        Check(!Greets(b => null) && !Greets(b => new byte[41]) && Greets(b => { var a = new byte[85]; Array.Copy(b, 26, a, 25, 16); return a; }), "only a server that returns the random number counts as Telegram");
    }

    // Answers one request at the address that the app asks for WARP keys. Returns that request.
    static Task<string> Cloudflare(string answer)
    {
        var l = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0); l.Start();
        Warp.Api = "http://127.0.0.1:" + ((System.Net.IPEndPoint)l.LocalEndpoint).Port + "/v0a3596/reg";
        return Task.Run(() =>
        {
            using (var s = l.AcceptTcpClient())
            {
                l.Stop(); var b = new byte[4096]; string asked = "";
                while (!asked.Contains("}")) asked += Encoding.ASCII.GetString(b, 0, s.GetStream().Read(b, 0, b.Length));
                byte[] a = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: " + answer.Length + "\r\nConnection: close\r\n\r\n" + answer); s.GetStream().Write(a, 0, a.Length);
                return asked;
            }
        });
    }

    static bool Greets(Func<byte[], byte[]> reply)
    {
        var l = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0); l.Start();
        Task.Run(() => { using (var s = l.AcceptTcpClient()) { var b = new byte[42]; int n = 0; while (n < 42) n += s.GetStream().Read(b, n, 42 - n); byte[] a = reply(b); if (a != null) s.GetStream().Write(a, 0, a.Length); } });
        using (var c = new System.Net.Sockets.TcpClient()) { bool ok = Warp.Greet(c, "127.0.0.1", ((System.Net.IPEndPoint)l.LocalEndpoint).Port).Result; l.Stop(); return ok; }
    }

    static async Task TelegramItself()
    {
        bool open = await Warp.Works(0, CancellationToken.None), closed = await Warp.Works(18390, CancellationToken.None);
        lock (typeof(Tests)) { Check(open, "Telegram's data centres answer directly (needs a country that does not block Telegram)"); Check(!closed, "control: no tunnel, no answer"); }
    }

    static async Task WarpItself(string root, string file, bool masque)
    {
        WarpKey k = new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<WarpKey>(File.ReadAllText(file));
        CancellationToken no = CancellationToken.None;
        string bin = Path.Combine(root, "engine", "bin"), xray = Path.Combine(root, "engine", "server", "xray.exe");
        using (var e = new Engine(Path.Combine(root, "engine")))
        {
            WarpKey wrong = Warp.Read(Registered, "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAEA=");
            string[] none = await e.Connect(Warp.Groups[1].Take(2).Select((w, i) => Warp.ClientConfig(wrong, w, bin, 18310 + 10 * i)).ToList(), 18310, 3, no);
            Check(none.All(a => a == "no answer"), "control: WARP does not answer an unknown key");
            foreach (Warp.Way[] g in Warp.Groups.Where(x => x[0].Masque == masque))
            {
                if (g[0].Masque != k.Masque) { Check(await Warp.Change(k, masque, xray, no), "Cloudflare changes the key to " + (g[0].Masque ? "MASQUE" : "WireGuard")); await Task.Delay(3000); }
                var t = Stopwatch.StartNew();
                string[] up = await e.Connect(g.Select((w, i) => Warp.ClientConfig(k, w, bin, 18310 + 10 * i)).ToList(), 18310, g[0].Masque ? 6 : 3, no);
                Console.WriteLine("      " + (g[0].Masque ? "MASQUE" : "WireGuard " + g[0].Decoy) + ": " + up.Count(u => u == null) + " of " + g.Length + " connect in " + t.Elapsed.TotalSeconds.ToString("0.0") + " s; " + string.Join(", ", g.Select((w, i) => up[i] == null ? null : w.Http + " " + w.Endpoint + ": " + up[i]).Where(x => x != null)));
                Check(up.Count(u => u == null) >= 4, "most ways of a group connect at the same time");
                foreach (Warp.Way w in g)
                {
                    t.Restart(); bool ok = false; int i = 0; string exit = null;
                    for (; i < 3 && !ok; i++) { e.StartServer(Warp.ClientConfig(k, w, bin, 18310), no); exit = await Warp.Exit(18310, no); ok = exit != null && await Warp.Works(18310, no); }
                    string what = w.Http + " " + w.Endpoint + ", exit " + exit + ", tries: " + i + ", " + t.Elapsed.TotalSeconds.ToString("0.0") + " s";
                    if (ok) Console.WriteLine("        " + what);
                    Check(ok, "Telegram answers through WARP " + what);
                }
            }
            if (masque) Check(await Warp.Change(k, false, xray, no), "Cloudflare changes the key back");
        }
    }

    static void Choice(string root)
    {
        List<Strategy> all = Strategy.LoadAll(Path.Combine(root, "engine", "strategies"));
        Func<string, string> order = saved => string.Join(",", Controller.Order(all, saved).Take(4).Select(s => s.Name));
        Check(order(null) == "ALT9,ALT14,GENERAL,ALT" && order("ALT5") == "ALT5,ALT9,ALT14,GENERAL" && order("ALT14") == "ALT14,ALT9,GENERAL,ALT" && order("gone") == "ALT9,ALT14,GENERAL,ALT", "the saved method, ALT9 and ALT14 are tried first: " + order("ALT5"));
        Check(Controller.Order(all, "ALT5").Distinct().Count() == all.Count, "and no method is lost");

        // passed of 28; negative: Discord or YouTube fails; 0: does not start
        Func<bool, string, Dictionary<string, int>, string> pick = (thorough, saved, scores) =>
        {
            int tried = 0;
            Strategy best = Controller.Pick(Controller.Order(all, saved), thorough, (s, i) =>
            {
                tried++; int n; if (!scores.TryGetValue(s.Name, out n)) n = -4;
                return Task.FromResult(n == 0 ? (Probe.Score?)null : new Probe.Score { Passed = Math.Abs(n), Total = 28, Seconds = 9, Main = n > 0 });
            }).Result;
            return (best == null ? "none" : best.Name) + " after " + tried;
        };
        Check(pick(false, "ALT5", new Dictionary<string, int> { { "ALT9", 25 }, { "ALT14", 28 } }) == "ALT9 after 2", "a good method ends the search");
        Check(pick(false, null, new Dictionary<string, int> { { "ALT9", -26 }, { "ALT14", 16 }, { "ALT3", 28 } }) == "ALT14 after 2", "a preferred method that opens Discord and YouTube is enough");
        Check(pick(false, "ALT5", new Dictionary<string, int> { { "ALT5", 23 } }) == "ALT5 after 1", "a saved method that works again is kept");
        Check(pick(false, "ALT5", new Dictionary<string, int> { { "ALT9", -20 }, { "ALT14", 0 }, { "ALT3", 24 } }) == "ALT3 after 7", "the others are tried when the preferred ones fail");
        Check(pick(false, null, new Dictionary<string, int> { { "ALT2", -20 }, { "ALT8", 12 } }) == "ALT8 after " + all.Count, "Discord and YouTube count more than the number of sites");
        Check(pick(true, null, new Dictionary<string, int> { { "ALT9", 25 }, { "ALT7", 27 } }) == "ALT7 after " + all.Count, "\"Find a better method\" compares all of them");
        Check(pick(true, null, new Dictionary<string, int> { { "ALT14", 28 } }) == "ALT14 after 2", "until one is perfect");
        Check(pick(false, null, all.ToDictionary(s => s.Name, s => 0)) == "none after " + all.Count, "nothing starts, nothing is chosen");
    }

    static void Timestamps()
    {
        Check(Controller.ReadTimestamps("RSS : enabled\r\nRFC 1323 Timestamps                 : allowed \r\nX : y") == "allowed", "english netsh");
        Check(Controller.ReadTimestamps("Метки времени RFC 1323              : disabled\r\n") == "disabled", "russian netsh");
        string o; Tools.Run("netsh.exe", "interface tcp show global", 15000, out o);
        Check(Controller.ReadTimestamps(o) != null, "netsh on this PC is understood");
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr LoadLibrary(string path);
    [DllImport("WinDivert.dll", CharSet = CharSet.Ansi)] static extern bool WinDivertHelperEvalFilter(string filter, byte[] packet, uint length, byte[] address);

    // Asks the driver's own library which packets the engine would receive. Nothing is captured and the driver is not loaded.
    static void OtherVpn(string root, string tmp)
    {
        Check(Vpn.Filter(new int[0]) == "", "no VPN, no extra filter");
        Check(Vpn.Adapters().All(i => i > 0), "adapters of this PC are readable");

        string bin = Path.Combine(root, "engine", "bin"), text;
        LoadLibrary(Path.Combine(bin, "WinDivert.dll"));
        Strategy s = Strategy.LoadAll(Path.Combine(root, "engine", "strategies"))[0];
        Func<int[], string> filter = vpn =>
        {
            string f = Path.Combine(tmp, "filter" + vpn.Length);
            Engine(bin, "--wf-save=\"" + f + "\" " + Vpn.Filter(vpn) + s.Arguments, out text);
            return File.Exists(f) ? File.ReadAllText(f) : "";
        };
        string before = filter(new int[0]), now = filter(new[] { 21, 33 });
        Check(before.Length > 0 && now.Length > before.Length, "the engine builds both filters");
        Check(Caught(before, 21, 443) && Caught(before, 12, 443), "without the option the engine changes traffic inside a VPN");
        Check(!Caught(now, 21, 443) && !Caught(now, 33, 443), "with it, both VPN adapters are left alone");
        Check(Caught(now, 12, 443), "the network card is still covered");
        Check(!Caught(now, 12, 9999), "control: an unrelated port is never covered");
    }

    static bool Caught(string filter, int adapter, int port)
    {
        var p = new byte[60]; // IPv4 + TCP + 20 bytes of data, 172.19.0.1 to 172.64.155.209
        p[0] = 0x45; p[3] = 60; p[8] = 64; p[9] = 6;
        new byte[] { 172, 19, 0, 1, 172, 64, 155, 209 }.CopyTo(p, 12);
        p[20] = 0xC0; p[22] = (byte)(port >> 8); p[23] = (byte)port; p[32] = 0x50; p[33] = 0x18;
        var a = new byte[80]; // WINDIVERT_ADDRESS: outbound packet on this adapter
        a[10] = 2; BitConverter.GetBytes(adapter).CopyTo(a, 16);
        return WinDivertHelperEvalFilter(filter, p, (uint)p.Length, a);
    }

    // Asks the real engine to validate every strategy. --dry-run does not load the driver.
    static void Strategies(string root)
    {
        string bin = Path.Combine(root, "engine", "bin");
        SiteLists.Write(Path.Combine(root, "engine", "lists"), new Config());
        List<Strategy> all = Strategy.LoadAll(Path.Combine(root, "engine", "strategies"));
        Check(all.Count == 24 && all.Select(s => s.Name).Distinct().Count() == 24, "24 strategies with unique names, got " + all.Count);
        foreach (Strategy s in all) // one at a time: the engine refuses to run twice
        {
            string text;
            int code = Engine(bin, "--dry-run " + Vpn.Filter(new[] { 12, 15 }) + s.Arguments, out text);
            if (code == ZapretSwitch.Engine.NotLoaded) code = Engine(bin, "--dry-run " + Vpn.Filter(new[] { 12, 15 }) + s.Arguments, out text); // as the app does
            {
                Check(code == 0, s.Name + " accepted by the engine: code " + code + " " + text);
                Check(s.Arguments.Length < 32000, s.Name + " fits the Windows command line limit");
                Check(System.Text.RegularExpressions.Regex.Matches(s.Arguments, "--hostlist-auto=").Count == 1, s.Name + " has one auto-detection profile");
                Check(s.Arguments.Contains("--hostlist-auto-retrans-maxseq=4096"), s.Name + " resets only connections that are stuck at the start");
            }
        }
        string bad; Check(Engine(bin, "--dry-run --filter-tcp=443 --hostlist=..\\lists\\missing.txt", out bad) != 0, "the dry run does catch a missing file");
    }

    static int Engine(string bin, string args, out string text)
    {
        var si = new ProcessStartInfo(Path.Combine(bin, "winws2.exe"), args) { WorkingDirectory = bin, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        si.EnvironmentVariables["__COMPAT_LAYER"] = "RunAsInvoker";
        for (bool retry = true; ; retry = false) // Windows sometimes fails to load it, for example during an antivirus scan; the app tries twice too
            using (Process p = Process.Start(si))
            {
                var e = p.StandardError.ReadToEndAsync(); text = p.StandardOutput.ReadToEnd() + e.Result; p.WaitForExit();
                if (p.ExitCode != ZapretSwitch.Engine.NotLoaded || !retry) return p.ExitCode;
            }
    }

    static void Telegram(string root)
    {
        var c = Config.Load("none"); c.TelegramPort = 18443;
        using (var e = new Engine(Path.Combine(root, "engine")))
        {
            e.StartTelegram(c);
            bool open = false;
            for (int i = 0; i < 40 && !open; i++) { Thread.Sleep(250); open = ZapretSwitch.Engine.PortOpen(c.TelegramPort); }
            lock (typeof(Tests)) Check(open && e.TelegramRunning, "Telegram proxy listens");
            e.StopTelegram();
            lock (typeof(Tests)) Check(!ZapretSwitch.Engine.PortOpen(c.TelegramPort), "Telegram proxy stops");
        }
    }

    static async Task Pins()
    {
        Check(await Probe.Check(Service.All.Single(s => s.Id == "cloudflare"), CancellationToken.None) == Health.Works, "the Cloudflare human check downloads in full");
        await Task.WhenAll(Service.All.SelectMany(s => s.Pins).Select(async g =>
        {
            string ip = await Probe.FindAddress(g, CancellationToken.None);
            lock (typeof(Tests)) Check(ip != null, "a verified address exists for " + g.Probe);
        }));
        var wrong = new PinGroup { Probe = "www.instagram.com", Addresses = new[] { "162.159.140.229", "149.154.167.220" } };
        string w = await Probe.FindAddress(wrong, CancellationToken.None);
        lock (typeof(Tests)) Check(w == null, "an address of another company is refused");
    }
}
