using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ZapretSwitch
{
    /// <summary>
    /// A large cloud service. Russian providers cut off connections to whole address ranges of such services after about 16 KB,
    /// which breaks countless unrelated sites. No list of sites can cover them, so the bypass goes by address here. It is used only
    /// for services that are cut off at this provider, because it can disturb sites that work without it.
    /// </summary>
    public sealed partial class Cloud
    {
        public const string Id = "clouds";

        public string Name;                      // section in clouds.txt
        public string[] Probes = new string[0];  // files of more than Enough bytes on that service; one that loads is enough
        public string Follows;                   // has no files to check; used together with any of these

        public static readonly Cloud[] All =
        {
            new Cloud { Name = "Cloudflare", Probes = new[] { "https://speed.cloudflare.com/__down?bytes=70000", "https://registry.npmjs.org/react" } },
            new Cloud { Name = "Akamai", Probes = new[] { "https://cdn.apple-mapkit.com/mk/5.x.x/mapkit.js", "https://www.apple.com/" } },
            new Cloud { Name = "Amazon", Probes = new[] { "https://awscli.amazonaws.com/AWSCLIV2.msi", "https://s3.amazonaws.com/ec2-downloads-windows/EC2Config/EC2Install.zip" } },
            new Cloud { Name = "Fastly", Probes = new[] { "https://code.jquery.com/jquery-3.7.1.js", "https://www.python.org/ftp/python/3.12.0/python-3.12.0-embed-amd64.zip" } },
            new Cloud { Name = "Google Cloud", Probes = new[] { "https://app.usercentrics.eu/latest/bundle.js", "https://edge.fullstory.com/s/fs.js" } },
            new Cloud { Name = "Microsoft Azure", Probes = new[] { "https://dotnetcli.blob.core.windows.net/dotnet/release-metadata/8.0/releases.json", "https://azureopendatastorage.blob.core.windows.net/mnist/train-images-idx3-ubyte.gz" } },
            new Cloud { Name = "CDN77, Bunny", Probes = new[] { "https://www.cdn77.com/", "https://bunny.net/" } },
            new Cloud { Name = "Gcore", Probes = new[] { "https://gcore.com/" } },
            new Cloud { Name = "Hetzner", Probes = new[] { "https://fsn1-speed.hetzner.com/100MB.bin", "https://hel1-speed.hetzner.com/100MB.bin" } },
            new Cloud { Name = "OVH", Probes = new[] { "https://proof.ovh.net/files/1Mb.dat", "https://www.ovhcloud.com/en/" } },
            new Cloud { Name = "DigitalOcean", Probes = new[] { "https://ui-arts.com/" } },
            new Cloud { Name = "Vultr", Probes = new[] { "https://fra-de-ping.vultr.com/vultr.com.100MB.bin", "https://ams-nl-ping.vultr.com/vultr.com.100MB.bin" } },
            new Cloud { Name = "Scaleway", Probes = new[] { "https://scaleway.testdebit.info/1M.iso" } },
            new Cloud { Name = "Leaseweb", Probes = new[] { "https://mirror.nl.leaseweb.net/debian/ls-lR.gz", "https://mirror.de.leaseweb.net/debian/ls-lR.gz" } },
            new Cloud { Name = "BuyVM", Probes = new[] { "https://speedtest.lv.buyvm.net/100MB.test" } },
            new Cloud { Name = "Other hosting", Follows = "Hetzner, OVH, DigitalOcean, Vultr" },
        };

#if TESTBUILD
        public static string TestFile; // one name per line: cut off unless the bypass covers it, or always with "!" in front
        public static string TestList; // the address list of the bypass
#endif

        /// <summary>The address ranges of these services and of those that follow them.</summary>
        public static List<string> Ranges(string file, ICollection<string> names)
        {
            var used = new HashSet<string>(names);
            foreach (Cloud c in All.Where(c => c.Follows != null && c.Follows.Split(',').Any(f => names.Contains(f.Trim())))) used.Add(c.Name);
            var ranges = new List<string>();
            bool take = false;
            foreach (string line in File.ReadLines(file))
            {
                if (line.StartsWith("[")) take = used.Contains(line.Trim('[', ']'));
                else if (take && line.Length > 0 && line[0] != '#') ranges.Add(line);
            }
            return ranges;
        }
    }
}
