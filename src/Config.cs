using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace ZapretSwitch
{
    public sealed class Config
    {
        public string Strategy { get; set; }
        public string Language { get; set; }
        public bool WasOn { get; set; }
        public bool WideMode { get; set; }
        public bool TelegramMediaFix { get; set; }
        public bool TelegramLinked { get; set; }
        public int TelegramPort { get; set; }
        public string TelegramSecret { get; set; }
        public string OldTimestamps { get; set; }
        public bool ForeignIp { get; set; }
        public bool ChatGpt { get; set; } // open ChatGPT through the free GeoHide servers
        public bool TelegramWarp { get; set; } // send Telegram through Cloudflare WARP
        public WarpKey Warp { get; set; }
        public int WarpWay { get; set; } // the way that worked last time
        public List<string> Clouds { get; set; } // cloud services that are cut off here and open with the bypass
        public string TikTok { get; set; } // "direct": opens only without the bypass; "bypass": only with it
        public string ServerKey { get; set; }
        public bool SpareRoute { get; set; } // the route that worked last time
        public List<string> Sites { get; set; }
        public Dictionary<string, string> Pins { get; set; } // probe host -> verified address

        public Config()
        {
            Sites = new List<string>();
            Clouds = new List<string>();
            Pins = new Dictionary<string, string>();
            TelegramPort = 1443;
        }

        public static Config Load(string path)
        {
            Config c = null;
            try { if (File.Exists(path)) c = new JavaScriptSerializer().Deserialize<Config>(File.ReadAllText(path, Encoding.UTF8)); }
            catch (Exception ex) { Log.Write("Config unreadable, using defaults: " + ex.Message); }
            if (c == null) c = new Config();
            if (c.Sites == null) c.Sites = new List<string>();
            c.Clouds = (c.Clouds ?? new List<string>()).Where(n => Cloud.All.Any(x => x.Name == n)).Distinct().ToList();
            if (c.TikTok != "direct" && c.TikTok != "bypass") c.TikTok = null;
            if (c.Pins == null) c.Pins = new Dictionary<string, string>();
            c.Sites = c.Sites.Select(Service.NormalizeDomain).Where(d => d != null).Distinct().ToList();
            if (c.OldTimestamps != null && c.OldTimestamps != "disabled" && c.OldTimestamps != "allowed") c.OldTimestamps = "default";
            if (c.Warp != null && (c.Warp.Id == null || c.Warp.Token == null)) c.Warp = null; // from a test version; it cannot be changed to MASQUE
            if (c.WarpWay < 0 || c.WarpWay >= ZapretSwitch.Warp.Ways.Length) c.WarpWay = 0;
            if (c.TelegramPort < 1024 || c.TelegramPort > 65535) c.TelegramPort = 1443;
            if (c.TelegramSecret == null || !System.Text.RegularExpressions.Regex.IsMatch(c.TelegramSecret, "^[0-9a-f]{32}$"))
            {
                byte[] b = new byte[16];
                using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(b);
                c.TelegramSecret = string.Concat(b.Select(x => x.ToString("x2")));
                c.TelegramLinked = false;
            }
            return c;
        }

        public void Save(string path)
        {
            try { File.WriteAllText(path, new JavaScriptSerializer().Serialize(this), new UTF8Encoding(false)); }
            catch (Exception ex) { Log.Write("Config not saved: " + ex.Message); }
        }
    }

    public static class Log
    {
        static readonly object Gate = new object();
        public static string Path;

        public static void Write(string line)
        {
            lock (Gate)
            {
                if (Path == null) return;
                try
                {
                    var f = new FileInfo(Path);
                    if (f.Exists && f.Length > 1024 * 1024) f.Delete();
                    File.AppendAllText(Path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ") + line + Environment.NewLine, Encoding.UTF8);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }
}
