using System.Collections.Generic;
using System.Linq;
using System.Net.NetworkInformation;

namespace ZapretSwitch
{
    /// <summary>
    /// Finds the adapters of other VPN programs, so the bypass can leave them alone. Many VPN programs answer the
    /// traffic on their adapter themselves instead of passing it on. They take the decoy packets of the bypass for
    /// real data, and sites that work with the VPN alone stop loading.
    /// </summary>
    public static class Vpn
    {
        const int Virtual = 53; // IF_TYPE_PROP_VIRTUAL: Wintun, WireGuard and TAP adapters. Hyper-V and PPPoE have other types.

#if TESTBUILD
        public static string TestFile; // stands in for the adapter list in window tests
#endif

        /// <summary>Interface numbers of the connected VPN adapters, in order. This app's own adapter does not count.</summary>
        public static int[] Adapters()
        {
#if TESTBUILD
            if (TestFile != null) return System.IO.File.Exists(TestFile) ? System.IO.File.ReadAllLines(TestFile).Select(int.Parse).ToArray() : new int[0];
#endif
            try
            {
                return NetworkInterface.GetAllNetworkInterfaces()
                    .Where(n => (int)n.NetworkInterfaceType == Virtual && n.OperationalStatus == OperationalStatus.Up && !n.Name.StartsWith(Warp.Adapter))
                    .Select(Number).Where(i => i > 0).Distinct().OrderBy(i => i).ToArray();
            }
            catch (NetworkInformationException ex) { Log.Write("Network adapters: " + ex.Message); return new int[0]; }
        }

        static int Number(NetworkInterface n)
        {
            IPInterfaceProperties p = n.GetIPProperties();
            try { return p.GetIPv4Properties().Index; } catch (NetworkInformationException) { } // no IPv4 on this adapter
            try { return p.GetIPv6Properties().Index; } catch (NetworkInformationException) { return 0; }
        }

        /// <summary>Engine option that skips these adapters, or an empty string.</summary>
        public static string Filter(IEnumerable<int> adapters)
        {
            string f = string.Join(" and ", adapters.Select(i => "ifIdx != " + i));
            return f.Length == 0 ? "" : "--wf-raw-filter=\"" + f + "\" ";
        }
    }
}
