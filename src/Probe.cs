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

        static string Route { get { return Proxy == null ? "--noproxy \"*\"" : "-x " + Proxy; } }

        public struct Result { public bool Ok; public double Seconds; }

        public static async Task<Result> Get(string url, string address, bool forceTls12, int seconds, CancellationToken ct)
        {
            await Slots.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                return await Task.Run(() =>
                {
                    string args = "-q -s -o NUL " + Route + " --ssl-no-revoke --connect-timeout 3 -m " + seconds +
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
                    return new Result { Ok = ok, Seconds = t };
                }, ct).ConfigureAwait(false);
            }
            finally { Slots.Release(); }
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

        public struct Score { public int Passed, Total; public double Seconds; }

        public static async Task<Score> Rate(CancellationToken ct)
        {
            var urls = Service.All.Where(s => s.Tune).SelectMany(s => s.Probes).ToList();
            var tests = urls.Select(u => Get(u, null, false, 6, ct)).ToList();
            if (Tls13) tests.AddRange(urls.Select(u => Get(u, null, true, 6, ct)));
            Result[] r = await Task.WhenAll(tests).ConfigureAwait(false);
            return new Score { Passed = r.Count(x => x.Ok), Total = r.Length, Seconds = r.Sum(x => x.Seconds) };
        }
    }
}
