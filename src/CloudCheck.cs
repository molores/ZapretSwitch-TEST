using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace ZapretSwitch
{
    // The part that the installer does not need.
    public sealed partial class Cloud
    {
        const int Enough = 40000; // bytes; well past the point where connections freeze

        /// <summary>Names of the services from which no file arrives.</summary>
        public static async Task<List<string>> CutOff(IEnumerable<Cloud> clouds, CancellationToken ct)
        {
            var all = clouds.Where(c => c.Probes.Length > 0).ToList();
            bool[] open = await Task.WhenAll(all.Select(c => Open(c, ct))).ConfigureAwait(false);
            return all.Where((c, i) => !open[i]).Select(c => c.Name).ToList();
        }

        static async Task<bool> Open(Cloud c, CancellationToken ct)
        {
#if TESTBUILD
            if (TestFile != null && File.Exists(TestFile))
            {
                string[] cut = File.ReadAllLines(TestFile);
                string range = Ranges(Path.Combine(Path.GetDirectoryName(TestList), "clouds.txt"), new[] { c.Name })[0];
                if (cut.Contains("!" + c.Name) || cut.Contains(c.Name) && !File.ReadLines(TestList).Contains(range)) return false;
            }
#endif
            // The second file is only a spare: it starts when the first one fails or takes long.
            Task<bool> first = Probe.Loads(c.Probes[0], Enough, ct);
            if (c.Probes.Length == 1) return await first.ConfigureAwait(false);
            if (await Task.WhenAny(first, Task.Delay(2500, ct)).ConfigureAwait(false) == first && await first.ConfigureAwait(false)) return true;
            Task<bool> second = Probe.Loads(c.Probes[1], Enough, ct), done = await Task.WhenAny(first, second).ConfigureAwait(false);
            return await done.ConfigureAwait(false) || await (done == first ? second : first).ConfigureAwait(false);
        }
    }
}
