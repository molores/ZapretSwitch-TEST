using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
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
            Domains(); Hosts(tmp); Lists(root, tmp); ConfigFile(tmp); Timestamps(); Keys(root); Strategies(root); OtherVpn(root, tmp);
            if (!a.Contains("--offline")) Task.WaitAll(Task.Run(() => Telegram(root)), Pins()); // these need sites that build servers cannot always reach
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
        c.WideMode = true; SiteLists.Write(d, c);
        Check(File.ReadAllLines(Path.Combine(d, "ipset-all.txt")).Length > 30000, "wide mode on");
    }

    static void ConfigFile(string tmp)
    {
        string p = Path.Combine(tmp, "config.json");
        Config a = Config.Load(p); a.Sites.Add("a.com"); a.Pins["x.com"] = "1.1.1.1"; a.Strategy = "ALT2"; a.Save(p);
        Config b = Config.Load(p);
        Check(b.TelegramSecret == a.TelegramSecret && b.Sites.Single() == "a.com" && b.Pins["x.com"] == "1.1.1.1" && b.Strategy == "ALT2", "config survives a restart");
        File.WriteAllText(p, "{broken");
        Check(Config.Load(p).TelegramSecret.Length == 32, "broken config falls back to defaults");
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
        string server = Path.Combine(root, "engine", "server");
        foreach (bool spare in k.Routes)
        {
            string json = k.ClientConfig(spare);
            Check(json.Contains("\"0.0.0.0/0\"") && json.Contains("misconfigtun") && !json.Contains("insecure"), "whole-PC mode with leak protection, spare=" + spare);
            var si = new ProcessStartInfo(Path.Combine(server, "xray.exe"), "run -test -format yaml -c stdin:") { WorkingDirectory = server, UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true };
            using (Process p = Process.Start(si))
            {
                // Always with a UTF-8 mark in front, as on a PC whose system encoding is UTF-8.
                Stream to = p.StandardInput.BaseStream; byte[] text = Encoding.UTF8.GetBytes(json);
                if (Console.InputEncoding.GetPreamble().Length == 0) to.Write(new byte[] { 0xEF, 0xBB, 0xBF }, 0, 3);
                to.Write(text, 0, text.Length); p.StandardInput.Close();
                string o = p.StandardOutput.ReadToEnd(); p.WaitForExit();
                Check(p.ExitCode == 0 && !o.Contains("deprecated"), "Xray accepts the whole-PC configuration, spare=" + spare + ": " + o);
            }
        }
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
            }
        }
        string bad; Check(Engine(bin, "--dry-run --filter-tcp=443 --hostlist=..\\lists\\missing.txt", out bad) != 0, "the dry run does catch a missing file");
    }

    static int Engine(string bin, string args, out string text)
    {
        var si = new ProcessStartInfo(Path.Combine(bin, "winws2.exe"), args) { WorkingDirectory = bin, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        si.EnvironmentVariables["__COMPAT_LAYER"] = "RunAsInvoker";
        using (Process p = Process.Start(si)) { var e = p.StandardError.ReadToEndAsync(); text = p.StandardOutput.ReadToEnd() + e.Result; p.WaitForExit(); return p.ExitCode; }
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
