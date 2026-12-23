using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace ZapretSwitch
{
    /// <summary>
    /// "ChatGPT without VPN". OpenAI refuses Russian addresses, which no bypass can change. GeoHide is a free public
    /// service whose servers in other countries pass the connection on to OpenAI, so OpenAI sees their address. The
    /// connection stays encrypted from the browser to OpenAI. The certificate is checked, so a server cannot pose as ChatGPT.
    /// </summary>
    public static class ChatGpt
    {
        public const string Id = "chatgpt";
        const string Direct = "104.18.32.47"; // chatgpt.com itself, so that our own line in the hosts file does not matter
        const string Dns = "https://dns.geohide.ru/dns-query";

        // The hosts file knows no wildcards, so every name is listed.
        public static readonly string[] Hosts =
        {
            "chatgpt.com", "www.chatgpt.com", "ab.chatgpt.com", "ws.chatgpt.com", "webrtc.chatgpt.com", "operator.chatgpt.com", "connector.chatgpt.com",
            "openai.com", "www.openai.com", "auth.openai.com", "auth0.openai.com", "sentinel.openai.com", "api.openai.com", "bps.openai.com",
            "cdn.openai.com", "images.openai.com", "videos.openai.com", "platform.openai.com", "cdn.platform.openai.com",
            "chat.openai.com", "android.chat.openai.com", "ios.chat.openai.com", "tcr9i.chat.openai.com",
            "cdn.oaistatic.com", "persistent.oaistatic.com", "files.oaiusercontent.com",
            "sdmntprukwest.oaiusercontent.com", "sdmntpritalynorth.oaiusercontent.com", "sdmntprpolandcentral.oaiusercontent.com", "sdmntprnortheu.oaiusercontent.com"
        };

        // Used next to the address that GeoHide's own DNS gives, which may be blocked.
        public static readonly string[] Servers = { "5.83.158.212", "37.221.93.128", "37.221.93.141", "45.131.64.204", "77.90.47.167", "31.25.239.132", "143.20.64.192" };

        static readonly string[] Refused = { "RU", "BY", "CN", "HK", "IR", "KP", "CU", "SY" };

#if TESTBUILD
        public static string TestFile; // while this file exists, the direct way counts as refused, as in Russia
#endif

        public sealed class Answer
        {
            public string Country, Address;
            public double Seconds;
            public bool Accepted { get { return !Refused.Contains(Country); } }
        }

        public struct Way
        {
            public bool Open;       // ChatGPT loads
            public string Address;  // server to use, or null when it loads without one
        }

        /// <summary>Finds out whether ChatGPT loads directly, for example through a VPN, and otherwise picks the fastest GeoHide server.</summary>
        public static async Task<Way> Find(CancellationToken ct)
        {
            Task<Answer> direct = Ask("--resolve chatgpt.com:443:" + Direct, ct);
            Answer[] all = await Task.WhenAll(new[] { "--doh-url " + Dns }.Concat(Servers.Select(a => "--resolve chatgpt.com:443:" + a)).Select(how => Ask(how, ct))).ConfigureAwait(false);
            Answer d = await direct.ConfigureAwait(false);
#if TESTBUILD
            if (d != null && TestFile != null && System.IO.File.Exists(TestFile)) d.Country = "RU";
#endif
            Answer best = all.Where(a => a != null && a.Accepted).OrderBy(a => a.Seconds).FirstOrDefault();
            Log.Write("ChatGPT directly: " + (d == null ? "no answer" : d.Country) + "; through GeoHide: " + all.Count(a => a != null) + "/" + all.Length + (best == null ? "" : ", fastest " + best.Address + " (" + best.Country + ")"));
            if (d != null && d.Accepted) return new Way { Open = true };
            return best == null ? new Way() : new Way { Open = true, Address = best.Address };
        }

        /// <summary>Loads the whole page, then asks over the same connection which country OpenAI's network sees.</summary>
        public static async Task<Answer> Ask(string how, CancellationToken ct)
        {
            return await Task.Run(() =>
            {
                string o;
                Tools.Run("curl.exe", "-q -s -4 " + Probe.Route + " --ssl-no-revoke --fail-early --connect-timeout 4 -m 9 " + how +
                    " -o NUL https://chatgpt.com/ -o - https://chatgpt.com/cdn-cgi/trace -w \"\\nanswer %{http_code} %{remote_ip} %{time_total}\\n\"", 21000, out o);
                return Read(o);
            }, ct).ConfigureAwait(false);
        }

        /// <summary>Null unless both the page and the country arrived.</summary>
        public static Answer Read(string output)
        {
            Match country = Regex.Match(output, @"^loc=([A-Z0-9]{2})\s*$", RegexOptions.Multiline);
            MatchCollection answers = Regex.Matches(output, @"^answer ([1-9]\d\d) ([\d.]+) ([\d.,]+)\s*$", RegexOptions.Multiline);
            if (!country.Success || answers.Count != 2) return null;
            return new Answer
            {
                Country = country.Groups[1].Value,
                Address = answers[0].Groups[2].Value,
                Seconds = double.Parse(answers[0].Groups[3].Value.Replace(',', '.'), CultureInfo.InvariantCulture)
            };
        }
    }
}
