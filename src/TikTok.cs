using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace ZapretSwitch
{
    /// <summary>
    /// TikTok is not on the lists of blocked sites, but it often does not open in Russia: its servers are in cloud networks that providers
    /// cut off, and some bypass methods break it. So the app tries what works. TikTok itself shows only old videos to Russian addresses.
    /// </summary>
    public static class TikTok
    {
        public const string Id = "tiktok", Direct = "direct", Bypass = "bypass"; // values of Config.TikTok; null leaves it to the other lists

        const int Enough = 40000; // bytes; well past the point where connections freeze
        public const string Page = "https://www.tiktok.com/explore";
        public const string Script = "https://sf16-website-login.neutral.ttwstatic.com/obj/tiktok_web_login_static/webmssdk/1.0.0.1/webmssdk.js";
        const string Pictures = "https://p16-common-sign.tiktokcdn.com/", Videos = "https://v16-webapp-prime.tiktok.com/"; // both refuse this address, which is an answer too

#if TESTBUILD
        public static string TestFile;  // the only way in which TikTok opens: "direct", "bypass" or "none"
        public static string TestLists; // folder with the lists of the bypass
#endif

        public struct Answer { public Health Health; public string Details; }

        /// <summary>The page does not open without its script. Without pictures or videos it opens, but is of little use.</summary>
        public static async Task<Answer> Check(CancellationToken ct)
        {
#if TESTBUILD
            if (TestFile != null && File.Exists(TestFile))
            {
                string way = File.ReadAllLines(Path.Combine(TestLists, "list-exclude.txt")).Contains("tiktok.com") ? Direct : File.ReadAllLines(Path.Combine(TestLists, "list-general-user.txt")).Contains("tiktok.com") ? Bypass : "";
                return new Answer { Health = File.ReadAllText(TestFile).Trim() == way ? Health.Works : Health.Fails, Details = "test" };
            }
#endif
            string[] names = { "page", "script", "pictures", "videos" };
            Probe.Trace[] t = await Task.WhenAll(new[] { Page, Script, Pictures, Videos }.Select(u => Probe.Follow(u, Enough, ct))).ConfigureAwait(false);
            return new Answer
            {
                Health = !t[0].Ok || !t[1].Ok ? Health.Fails : t.All(x => x.Ok) ? Health.Works : Health.Partly,
                Details = string.Join("; ", names.Select((n, i) => n + " " + t[i].Text))
            };
        }
    }
}
