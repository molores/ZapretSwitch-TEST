using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace ZapretSwitch
{
    public enum Health { Unknown, Works, Partly, Fails }

    /// <summary>
    /// Checks sites with the curl.exe that ships with Windows. The whole page must arrive, so the
    /// "connection freezes after 16 KB" kind of blocking counts as a failure. Certificates are verified.
    /// </summary>
    public static class Probe
    {
        static readonly SemaphoreSlim Slots = new SemaphoreSlim(14);
        static readonly bool Tls13 = Environment.OSVersion.Version.Build >= 22000;

        public static string Proxy; // only for tests
#if TESTBUILD
        public static string TestFile; // while it exists, nothing opens, as without the internet
        public static System.Func<bool> TestBroken; // true while the running method breaks every connection
#endif

        /// <summary>What sites see: two-letter country and address, or null if nothing answers.</summary>
        public static async Task<string[]> SeenAs(CancellationToken ct)
        {
            string o = null;
            int rc = await Task.Run(() => Tools.Run("curl.exe", "-q -s -4 " + Route + " --ssl-no-revoke --connect-timeout 4 -m 5 https://www.cloudflare.com/cdn-cgi/trace", 9000, out o), ct).ConfigureAwait(false);
            if (rc != 0) return null;
            var f = o.Split('\n').Select(l => l.Trim().Split(new[] { '=' }, 2)).Where(p => p.Length == 2).ToDictionary(p => p[0], p => p[1]);
            string loc, ip;
            return f.TryGetValue("loc", out loc) && f.TryGetValue("ip", out ip) ? new[] { loc, ip } : null;
        }

        internal static string Route { get { return Proxy == null ? "--noproxy \"*\"" : "-x " + Proxy; } }

        public struct Result { public bool Ok; public double Seconds; public int Code; }

        public static async Task<Result> Get(string url, string address, bool forceTls12, int seconds, CancellationToken ct)
        {
#if TESTBUILD
            if (TestFile != null && System.IO.File.Exists(TestFile) || TestBroken != null && TestBroken()) return new Result { Seconds = seconds, Code = 28 };
#endif
            await Slots.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                return await Task.Run(() =>
                {
                    string args = "-q -s -o NUL " + Route + " --ssl-no-revoke --connect-timeout " + (seconds > 8 ? 8 : 3) + " -m " + seconds +
                                  (url == Service.HumanCheck ? " -L --max-redirs 3" : "") +
                                  (forceTls12 ? " --tls-max 1.2" : "") +
                                  (address != null ? " --resolve " + new Uri(url).Host + ":443:" + address : "") +
                                  " -w \"%{http_code} %{time_total}\" " + url;
                    string o;
                    int rc = Tools.Run("curl.exe", args, (seconds + 3) * 1000, out o);
                    string[] f = o.Trim().Split(' ');
                    double t;
                    bool ok = rc == 0 && f.Length == 2 && f[0] != "000";
                    if (!ok || !double.TryParse(f[1].Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out t)) t = seconds;
                    return new Result { Ok = ok, Seconds = t, Code = rc };
                }, ct).ConfigureAwait(false);
            }
            finally { Slots.Release(); }
        }

        /// <summary>True if this many bytes of the file arrive within seven seconds, which is enough even on a slow line.</summary>
        public static async Task<bool> Loads(string url, int bytes, CancellationToken ct)
        {
#if TESTBUILD
            if (TestFile != null && System.IO.File.Exists(TestFile) || TestBroken != null && TestBroken()) return false;
#endif
            await Slots.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                return await Task.Run(() =>
                {
                    string o;
                    Tools.Run("curl.exe", "-q -s -4 -o NUL " + Route + " --ssl-no-revoke -r 0-" + (bytes * 3 / 2) + " --connect-timeout 4 -m 7 -w \"%{http_code} %{size_download}\" " + url, 10000, out o);
                    string[] f = o.Trim().Split(' ');
                    long size;
                    return f.Length == 2 && f[0] != "000" && long.TryParse(f[1], out size) && size >= bytes; // a slow line may run into the time limit later
                }, ct).ConfigureAwait(false);
            }
            finally { Slots.Release(); }
        }

        public struct Trace { public bool Ok; public string Text; }

        /// <summary>Loads a page and tells for the log how far it got. Any complete answer is fine, and so are this many bytes of a long one.</summary>
        public static async Task<Trace> Follow(string url, int enough, CancellationToken ct)
        {
#if TESTBUILD
            if (TestFile != null && System.IO.File.Exists(TestFile) || TestBroken != null && TestBroken()) return new Trace { Text = "FAILED (test)" };
#endif
            await Slots.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                return await Task.Run(() =>
                {
                    string o;
                    int rc = Tools.Run("curl.exe", "-q -s -4 -o NUL " + Route + " --ssl-no-revoke --connect-timeout 4 -m 7 -w \"%{http_code} %{size_download} %{time_connect} %{time_appconnect} %{remote_ip}\" " + url, 10000, out o);
                    string[] f = o.Trim().Split(' ');
                    long size;
                    if (f.Length < 4 || !long.TryParse(f[1], out size)) return new Trace { Text = "FAILED: no result, curl " + rc };
                    if (f[0] != "000" && (rc == 0 || size >= enough)) return new Trace { Ok = true, Text = "ok (" + f[0] + ", " + size / 1024 + " KB)" };
                    Func<string, bool> never = s => s.All(c => c == '0' || c == '.' || c == ',');
                    string where = rc == 6 ? "address not found" : never(f[2]) ? "no connection" : url.StartsWith("https") && never(f[3]) ? "cut off in the TLS handshake" : f[0] == "000" ? "no answer" : "stopped after " + size / 1024 + " KB";
                    return new Trace { Text = "FAILED: " + where + ", curl " + rc + (f.Length > 4 ? ", " + f[4] : "") };
                }, ct).ConfigureAwait(false);
            }
            finally { Slots.Release(); }
        }

        /// <summary>True if the internet works at all. These sites are not blocked in Russia, so they open without the bypass too.</summary>
        public static async Task<Result> Online(CancellationToken ct)
        {
            // Slow lines get more time here than in the other checks: a wrong "no" stops everything.
            var tests = new[] { "https://ya.ru/", "https://www.microsoft.com/robots.txt", "https://www.cloudflare.com/cdn-cgi/trace" }.Select(u => Get(u, null, false, 10, ct)).ToList();
            var last = new Result();
            while (tests.Count > 0)
            {
                Task<Result> t = await Task.WhenAny(tests).ConfigureAwait(false);
                last = await t.ConfigureAwait(false);
                if (last.Ok) return last;
                tests.Remove(t);
            }
            return last;
        }

        /// <summary>For the log: how good the line itself is. The bypass does not touch these packets, so a bad value here is not its fault.</summary>
        public static async Task<string> Line(CancellationToken ct)
        {
            var times = new List<long>();
            const int count = 20;
            for (int i = 0; i < count; i++)
            {
                using (var p = new System.Net.NetworkInformation.Ping())
                {
                    try { var r = await p.SendPingAsync("77.88.8.8", 1000).ConfigureAwait(false); if (r.Status == System.Net.NetworkInformation.IPStatus.Success) times.Add(r.RoundtripTime); }
                    catch (System.Net.NetworkInformation.PingException) { }
                }
                await Task.Delay(150, ct).ConfigureAwait(false);
            }
            return times.Count == 0 ? "no answer to ping" : (count - times.Count) + " of " + count + " packets lost, " + times.OrderBy(x => x).ElementAt(times.Count / 2) + " ms, worst " + times.Max() + " ms";
        }

        public static async Task<Health> Check(Service s, CancellationToken ct)
        {
            Result[] r = await Task.WhenAll(s.Probes.Select(u => Get(u, null, false, 8, ct))).ConfigureAwait(false);
            int ok = r.Count(x => x.Ok);
            return ok == r.Length ? Health.Works : ok == 0 ? Health.Fails : Health.Partly;
        }

        /// <summary>Returns the fastest address that serves the site with a valid certificate, or null.</summary>
        public static async Task<string> FindAddress(PinGroup g, CancellationToken ct)
        {
            var tests = g.Addresses.Select(async a => new { a, r = await Get("https://" + g.Probe + "/", a, false, 6, ct).ConfigureAwait(false) });
            return (await Task.WhenAll(tests).ConfigureAwait(false)).Where(x => x.r.Ok).OrderBy(x => x.r.Seconds).Select(x => x.a).FirstOrDefault();
        }

        /// <summary>Main: Discord and YouTube open, with at most one failed address each.</summary>
        public struct Score { public int Passed, Total; public double Seconds; public bool Main; }

        public static async Task<Score> Rate(CancellationToken ct)
        {
            var scored = Service.All.Where(s => s.Tune).ToList();
            var urls = scored.SelectMany(s => s.Probes).ToList();
            var tests = urls.Select(u => Get(u, null, false, 6, ct)).ToList();
            if (Tls13) tests.AddRange(urls.Select(u => Get(u, null, true, 6, ct)));
            Result[] r = await Task.WhenAll(tests).ConfigureAwait(false);
            return new Score { Passed = r.Count(x => x.Ok), Total = r.Length, Seconds = r.Sum(x => x.Seconds), Main = scored.All(s => (s.Id != "discord" && s.Id != "youtube") || s.Probes.Count(p => !r[urls.IndexOf(p)].Ok) <= 1) };
        }
    }
}
