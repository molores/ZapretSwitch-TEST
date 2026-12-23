using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace ZapretSwitch
{
    /// <summary>Writes the list files the engine reads. The engine reloads them by itself when they change.</summary>
    public static class SiteLists
    {
        const string NoAddress = "203.0.113.113/32"; // documentation address: matches nothing

        public static void Write(string dir, Config cfg)
        {
            var user = new List<string>();
            foreach (Service s in Service.All) user.AddRange(s.Domains);
            user.AddRange(Service.ExtraDomains);
            if (cfg.ChatGpt) user.AddRange(Service.ChatGptDomains);
            if (cfg.TikTok == "bypass") user.AddRange(Service.TikTokDomains);
            user.AddRange(cfg.Sites);
            Put(dir, "list-general-user.txt", user.Distinct());

            // The exclusion list always wins inside the engine, so a site the user added must leave it.
            var added = new HashSet<string>(cfg.Sites);
            Put(dir, "list-exclude.txt", File.ReadAllLines(Path.Combine(dir, "list-exclude.base.txt"))
                .Select(l => l.Trim()).Where(l => l.Length > 0 && !added.Contains(l) && !added.Any(a => a.EndsWith("." + l)))
                .Concat(cfg.TikTok == "direct" ? Service.TikTokDomains : new string[0])); // also if the user added it: this way was tested
            Put(dir, "list-exclude-user.txt", new[] { "domain.example.abc" });
            // The bypass must not change traffic inside the WARP tunnel, or the tunnel itself.
            Put(dir, "ipset-exclude-user.txt", cfg.TelegramWarp ? Warp.Telegram.Concat(new[] { "162.159.192.0/21" }) : new[] { NoAddress });

            if (cfg.WideMode) Put(dir, "ipset-all.txt", File.ReadAllLines(Path.Combine(dir, "ipset-wide.txt")));
            else
            {
                // With another VPN on, the direct traffic to these services is that VPN's own.
                List<string> clouds = cfg.Clouds.Count == 0 || Vpn.Adapters().Length > 0 ? new List<string>() : Cloud.Ranges(Path.Combine(dir, "clouds.txt"), cfg.Clouds);
                Put(dir, "ipset-all.txt", clouds.Count > 0 ? clouds : new List<string> { NoAddress });
            }

            string auto = Path.Combine(dir, "list-auto.txt");
            if (!File.Exists(auto)) File.WriteAllText(auto, "");
        }

        static void Put(string dir, string name, IEnumerable<string> lines)
        {
            string path = Path.Combine(dir, name);
            string text = string.Join("\n", lines) + "\n";
            if (File.Exists(path) && File.ReadAllText(path) == text) return;
            File.WriteAllText(path, text, new UTF8Encoding(false));
        }

        public static int LearnedCount(string dir)
        {
            try { return File.ReadAllLines(Path.Combine(dir, "list-auto.txt")).Count(l => l.Trim().Length > 0); }
            catch (IOException) { return 0; }
        }

        public static void ForgetLearned(string dir) { File.WriteAllText(Path.Combine(dir, "list-auto.txt"), ""); }
    }

    /// <summary>Adds and removes this app's own block in the Windows hosts file. Other lines are never touched.</summary>
    public sealed class HostsFile
    {
        const string Begin = "# ZapretSwitch begin (removed when switched off)";
        const string End = "# ZapretSwitch end";
        // Latin-1 maps every byte to one char and back, so foreign content survives unchanged.
        static readonly Encoding Bytes = Encoding.GetEncoding(28591);

        readonly string _path, _backup;

        public HostsFile(string path, string backup) { _path = path; _backup = backup; }

        public static string SystemPath
        {
            get { return Path.Combine(Environment.SystemDirectory, @"drivers\etc\hosts"); }
        }

        public bool Apply(IEnumerable<KeyValuePair<string, string>> hostToAddress)
        {
            var lines = hostToAddress.Select(p => p.Value + " " + p.Key).ToList();
            string original = File.Exists(_path) ? File.ReadAllText(_path, Bytes) : "";
            string text = Strip(original);
            if (lines.Count > 0)
            {
                if (text.Length > 0 && !text.EndsWith("\n")) text += "\r\n";
                text += Begin + "\r\n" + string.Join("\r\n", lines) + "\r\n" + End + "\r\n";
            }
            if (text == original) return true;
            try
            {
                if (_backup != null && !File.Exists(_backup)) File.WriteAllText(_backup, Strip(original), Bytes);
                FileAttributes attr = File.Exists(_path) ? File.GetAttributes(_path) : FileAttributes.Normal;
                bool locked = (attr & FileAttributes.ReadOnly) != 0;
                if (locked) File.SetAttributes(_path, attr & ~FileAttributes.ReadOnly);
                File.WriteAllText(_path, text, Bytes);
                if (locked) File.SetAttributes(_path, attr);
                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Log.Write("hosts file not updated: " + ex.Message);
                return false;
            }
        }

        public bool Clear() { return Apply(new KeyValuePair<string, string>[0]); }

        static string Strip(string text)
        {
            int from;
            while ((from = text.IndexOf(Begin, StringComparison.Ordinal)) >= 0)
            {
                int to = text.IndexOf(End, from, StringComparison.Ordinal);
                if (to < 0) { text = text.Substring(0, from + 0) + text.Substring(from).Replace(Begin, "# ZapretSwitch (damaged block)"); break; }
                to += End.Length;
                if (to < text.Length && text[to] == '\r') to++;
                if (to < text.Length && text[to] == '\n') to++;
                text = text.Remove(from, to - from);
            }
            return text;
        }
    }
}
