using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace ZapretSwitch
{
    /// <summary>
    /// Reads the upstream "general*.bat" files and turns each one into a winws2 command line.
    /// The .bat files stay untouched, so newer upstream strategies can be dropped into the folder.
    /// </summary>
    public sealed class Strategy
    {
        // Upstream default "ws-disorder" YouTube profile (service.bat, :youtube_ws_status).
        const string YoutubeOptions =
            "--wf-tcp-empty=1 --ipcache-hostname=1 --lua-init=@\"..\\lua\\wssize-retry.lua\"";
        const string YoutubeProfile =
            "--name=GooglevideoWS --filter-tcp=443 --hostlist-domains=googlevideo.com --payload=all " +
            "--lua-desync=wssize_first_retry --lua-desync=wssize_fixer:wsize=1:scale=1 " +
            "--payload=tls_client_hello --lua-desync=multidisorder:pos=1,midsld-1:ip_id=zero --new";
        // Upstream uses port 12 as "game filter disabled".
        const string GameFilterOff = "12";

        const string AutoList = "\"..\\lists\\list-auto.txt\"";

        public string Name { get; private set; }
        public string Arguments { get; private set; }

        public static List<Strategy> LoadAll(string folder)
        {
            return Directory.GetFiles(folder, "general*.bat")
                .OrderBy(f => Regex.Replace(Path.GetFileNameWithoutExtension(f), @"\d+", m => m.Value.PadLeft(8, '0')),
                         StringComparer.OrdinalIgnoreCase)
                .Select(Load).ToList();
        }

        public static Strategy Load(string batPath)
        {
            string raw = ExtractCommand(File.ReadAllLines(batPath, Encoding.UTF8));
            if (raw == null) throw new InvalidDataException("No winws2 command in " + Path.GetFileName(batPath));
            string name = Path.GetFileNameWithoutExtension(batPath);
            Match m = Regex.Match(name, @"\((.+)\)");
            return new Strategy { Name = m.Success ? m.Groups[1].Value : "GENERAL", Arguments = Build(raw) };
        }

        static string ExtractCommand(IEnumerable<string> lines)
        {
            const string marker = "winws2.exe\"";
            StringBuilder sb = null;
            foreach (string source in lines)
            {
                string line = source.Trim();
                if (sb == null)
                {
                    int at = line.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
                    if (!line.StartsWith("start ", StringComparison.OrdinalIgnoreCase) || at < 0) continue;
                    sb = new StringBuilder();
                    line = line.Substring(at + marker.Length).Trim();
                }
                if (line.Length == 0) continue; // blank separators between continued lines
                bool more = line.EndsWith("^");
                sb.Append(more ? line.Substring(0, line.Length - 1).Trim() : line).Append(' ');
                if (!more) return sb.ToString();
            }
            return sb == null ? null : sb.ToString();
        }

        static string Build(string raw)
        {
            string s = raw
                .Replace("%BIN%", ".\\").Replace("%LISTS%", "..\\lists\\").Replace("%LUA%", "..\\lua\\")
                .Replace("%GameFilterTCP%", GameFilterOff).Replace("%GameFilterUDP%", GameFilterOff)
                .Replace("%YoutubeWSOptions%", YoutubeOptions).Replace("%YoutubeWSProfile%", YoutubeProfile);
            s = Regex.Replace(s, @"\s+", " ").Trim();
            if (s.Contains("%")) throw new InvalidDataException("Unknown variable in strategy: " + s);
            return AddAutoDetection(s);
        }

        /// <summary>
        /// Adds a last-resort TCP profile that watches every other site, and learns the ones that get cut off.
        /// QUIC only reuses that learned list: incoming UDP is not captured, so it cannot be judged reliably.
        /// The engine resets a connection that it takes for blocked. By default that is one with 3 resent packets in its first 32 KB, which on a
        /// line that loses packets hits healthy connections. A blocked site gets stuck at the start, so only the first 4 KB count here.
        /// </summary>
        static string AddAutoDetection(string s)
        {
            List<string> parts = Regex.Split(s, @"\s--new(?=\s|$)").Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
            int tls = parts.FindIndex(p => p.Contains("--name=\"Domain TLS\""));
            int quic = parts.FindIndex(p => p.Contains("--name=\"Domain Quic\""));
            int game = parts.FindIndex(p => p.Contains("--name=\"GameFilter TCP\""));
            if (tls < 0 || quic < 0 || game < 0) throw new InvalidDataException("Unexpected strategy layout");

            string auto = Regex.Replace(parts[tls], "\\s*--hostlist=\"[^\"]*\"", "")
                .Replace("--name=\"Domain TLS\"", "--name=\"Auto TLS\" --hostlist-auto=" + AutoList +
                         " --hostlist-auto-fail-threshold=2 --hostlist-auto-retrans-threshold=4 --hostlist-auto-retrans-maxseq=4096");
            parts.Insert(game, auto);
            parts[quic] = parts[quic].Replace("--import=h", "--hostlist=" + AutoList + " --import=h");
            return string.Join(" --new ", parts);
        }
    }
}
