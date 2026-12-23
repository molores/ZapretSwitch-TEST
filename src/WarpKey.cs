using System;
using System.Linq;

namespace ZapretSwitch
{
    /// <summary>A free Cloudflare WARP registration. The private key never leaves this PC.</summary>
    public sealed class WarpKey
    {
        public string PrivateKey { get; set; }
        public string PeerKey { get; set; }
        public string Address { get; set; }  // of this PC inside the tunnel
        public string ClientId { get; set; } // three bytes that WARP expects in every packet
        public DateTime Created { get; set; }
        public string Id { get; set; }        // name and password of the registration, needed to change it from WireGuard to MASQUE and back
        public string Token { get; set; }
        public bool Masque { get; set; }      // what it is set to now
        public string MasqueKey { get; set; } // private key for MASQUE, which needs another kind of key
        public string MasquePeer { get; set; }
    }

    // Kept apart from the rest of Warp because the installer reads the settings and the lists too.
    public static partial class Warp
    {
        public const string Id = "telegram-warp";
        public const string Adapter = "ZapretSwitch";

        // https://core.telegram.org/resources/cidr.txt without 149.154.167.220. The built-in proxy and Telegram's site
        // use that address without WARP, so they keep working when WARP is blocked.
        public static readonly string[] Telegram =
        {
            "91.105.192.0/23", "91.108.4.0/22", "91.108.8.0/22", "91.108.12.0/22", "91.108.16.0/22", "91.108.20.0/22", "91.108.56.0/22", "185.76.151.0/24",
            "149.154.160.0/22", "149.154.164.0/23", "149.154.166.0/24", "149.154.167.0/25", "149.154.167.128/26", "149.154.167.192/28", "149.154.167.208/29",
            "149.154.167.216/30", "149.154.167.221/32", "149.154.167.222/31", "149.154.167.224/27", "149.154.168.0/21"
        };

        public sealed class Way
        {
            public string Endpoint, Decoy; // Decoy: "dns" or a file with the first packet of an ordinary connection. It is sent first, and WARP ignores it.
            public string Http, Site;      // MASQUE only. Http: "h2" (looks like a visit to a website over TCP) or "h3" (the same over UDP). Site: the name that the provider sees. WARP accepts any.
            public bool Masque { get { return Http != null; } }
        }

        // Providers block some addresses, ports and packet patterns. The ways of a group are tried at the same time.
        // Addresses differ within a group because they lead to different Cloudflare sites. In the Moscow one Telegram is blocked.
        // At 162.159.192.* about one connection in four gets no answer at all, and a new one then usually works.
        public static readonly Way[][] Groups =
        {
            WireGuard("quic_initial_www_google_com.bin", "188.114.97.1:4500", "162.159.192.1:500", "8.34.146.5:2408", "162.159.195.4:854", "8.39.214.8:1701", "188.114.99.1:880"),
            WireGuard("dns", "188.114.96.1:2408", "8.6.112.3:4500", "8.47.69.2:500", "162.159.192.5:1701", "188.114.98.1:8854", "8.39.204.6:955"),
            WireGuard("quic_initial_4pda_to.bin", "188.114.97.7:2371", "8.35.211.4:4233", "8.39.125.7:500", "162.159.192.9:4500", "8.34.70.90:1180", "188.114.99.5:7281"),
            WireGuard("stun.bin", "188.114.98.9:4500", "8.6.112.9:3138", "8.47.69.7:2408", "162.159.195.9:1701", "188.114.96.5:500", "8.39.214.2:5956"),
            WireGuard(null, "188.114.96.9:2408", "162.159.192.8:854", "8.34.146.9:500", "8.39.204.2:4500", "188.114.97.3:1701", "8.35.211.9:8886"),
            new[]
            {
                new Way { Http = "h2", Endpoint = "162.159.198.2:443", Site = "www.google.com" },
                new Way { Http = "h2", Endpoint = "162.159.199.7:8443", Site = "max.ru" },
                new Way { Http = "h2", Endpoint = "162.159.198.10:443", Site = "consumer-masque.cloudflareclient.com" }, // the name that Cloudflare's own program sends; the bypass covers it
                new Way { Http = "h2", Endpoint = "162.159.199.2:500", Site = "www.apple.com" },
                new Way { Http = "h3", Endpoint = "162.159.198.2:443", Site = "www.google.com", Decoy = "quic_initial_www_google_com.bin" },
                new Way { Http = "h3", Endpoint = "162.159.198.1:500", Site = "consumer-masque.cloudflareclient.com" }
            },
            new[]
            {
                new Way { Http = "h2", Endpoint = "162.159.199.200:443", Site = "max.ru" },
                new Way { Http = "h2", Endpoint = "162.159.198.77:8095", Site = "vk.com" },
                new Way { Http = "h2", Endpoint = "162.159.198.2:4443", Site = "www.microsoft.com" },
                new Way { Http = "h3", Endpoint = "162.159.199.2:443", Site = "vk.com", Decoy = "quic_initial_4pda_to.bin" },
                new Way { Http = "h3", Endpoint = "162.159.198.2:4500", Site = "www.apple.com", Decoy = "stun.bin" },
                new Way { Http = "h3", Endpoint = "162.159.198.1:8443", Site = "max.ru", Decoy = "dns" }
            }
        };

        public static readonly Way[] Ways = Groups.SelectMany(g => g).ToArray();

        static Way[] WireGuard(string decoy, params string[] endpoints) { return endpoints.Select(e => new Way { Endpoint = e, Decoy = decoy }).ToArray(); }
    }
}
