using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Web;
using System.Web.Script.Serialization;

namespace ZapretSwitch
{
    /// <summary>
    /// The key printed by server-setup.sh: a vless:// line (main route) and a hysteria2:// line (spare route).
    /// Turns it into a configuration for Xray.
    /// </summary>
    public sealed class ServerKey
    {
        sealed class Link
        {
            public Uri Uri;
            public Dictionary<string, string> Q;
            public string this[string name] { get { string v; return Q.TryGetValue(name, out v) ? v : ""; } }
        }

        Link _main, _spare;

        public string Address { get { return (_main ?? _spare).Uri.Host; } }
        /// <summary>false = main route, true = spare route.</summary>
        public IEnumerable<bool> Routes { get { if (_main != null) yield return false; if (_spare != null) yield return true; } }

        /// <summary>Returns null if the text has no usable key.</summary>
        public static ServerKey Parse(string text)
        {
            var key = new ServerKey();
            // Messengers may wrap a long line, but every link still starts with its scheme.
            foreach (Match m in Regex.Matches(Regex.Replace(text ?? "", @"\s+(?!vless://|hysteria2://)", ""), @"(vless|hysteria2)://[^\s""<>\\]+"))
            {
                Uri u;
                if (m.Length > 4096 || !Uri.TryCreate(m.Value, UriKind.Absolute, out u) || u.Port < 1 || u.UserInfo.Length == 0) continue;
                IPAddress ip;
                if (!IPAddress.TryParse(u.Host, out ip) && Uri.CheckHostName(u.Host) != UriHostNameType.Dns) continue;
                var q = HttpUtility.ParseQueryString(u.Query.Replace("+", "%2B"));
                var link = new Link { Uri = u, Q = q.AllKeys.Where(k => k != null).ToDictionary(k => k, k => q[k]) };
                if (u.Scheme == "vless" && link["type"] == "xhttp" && link["security"] == "reality" && link["pbk"] != "" && link["sni"] != "" && link["encryption"] != "") key._main = link;
                if (u.Scheme == "hysteria2" && link["obfs"] == "salamander" && link["obfs-password"] != "" && Regex.IsMatch(link["pinSHA256"], "^[0-9a-fA-F]{64}$")) key._spare = link;
            }
            return key._main == null && key._spare == null ? null : key;
        }

        /// <param name="testPort">0 = the whole PC goes through the server; otherwise only a local proxy on this port.</param>
        public string ClientConfig(bool spare, int testPort = 0)
        {
            var sniffing = new { enabled = true, destOverride = new[] { "http", "tls", "quic" }, routeOnly = true };
            object inbound = testPort == 0
                ? (object)new
                {
                    tag = "in", protocol = "tun", sniffing,
                    settings = new
                    {
                        name = "ZapretSwitch", mtu = 1500, gateway = new[] { "10.111.0.1/30" }, dns = new[] { "1.1.1.1" },
                        autoSystemRoutingTable = new[] { "0.0.0.0/0" }, autoOutboundsInterface = "auto",
                        // Names must not be looked up past the server, and IPv6 must not leak around it.
                        autoSystemWfpBlockLeak = new[] { "dns", "misconfigtun" }
                    }
                }
                : new { tag = "in", protocol = "socks", listen = "127.0.0.1", port = testPort, sniffing, settings = new { udp = true } };

            // Russian sites go direct: banks and state services often refuse foreign addresses, and they never see the server.
            string[] russian = { "geosite:category-ru", "domain:ru", "domain:su", "domain:xn--p1ai" };
            return new JavaScriptSerializer().Serialize(new
            {
                log = new { loglevel = "warning", access = "none" },
                dns = new
                {
                    servers = new object[]
                    {
                        new { address = "https+local://77.88.8.8/dns-query", domains = russian, skipFallback = true },
                        "https://1.1.1.1/dns-query"
                    },
                    queryStrategy = "UseIPv4", tag = "dns-in"
                },
                inbounds = new[] { inbound },
                outbounds = new object[] { spare ? SpareRoute() : MainRoute(), new { tag = "direct", protocol = "freedom" }, new { tag = "dns", protocol = "dns" } },
                routing = new
                {
                    domainStrategy = "IPIfNonMatch",
                    rules = new object[]
                    {
                        new { inboundTag = new[] { "in" }, port = "53", outboundTag = "dns" },
                        new { domain = russian, outboundTag = "direct" },
                        new { ip = new[] { "geoip:private", "geoip:ru" }, outboundTag = "direct" }
                    }
                }
            });
        }

        object MainRoute()
        {
            Link k = _main;
            object extra = null;
            try { extra = new JavaScriptSerializer().DeserializeObject(k["extra"]); } catch (ArgumentException) { }
            return new
            {
                tag = "server", protocol = "vless",
                settings = new { address = k.Uri.Host, port = k.Uri.Port, id = k.Uri.UserInfo, flow = k["flow"], encryption = k["encryption"] },
                streamSettings = new
                {
                    network = "xhttp", security = "reality",
                    xhttpSettings = new { path = k["path"], mode = k["mode"], extra = extra ?? new { } },
                    realitySettings = new { serverName = k["sni"], fingerprint = k["fp"] == "" ? "firefox" : k["fp"], password = k["pbk"], shortId = k["sid"] }
                }
            };
        }

        object SpareRoute()
        {
            Link k = _spare;
            return new
            {
                tag = "server", protocol = "hysteria",
                settings = new { version = 2, address = k.Uri.Host, port = k.Uri.Port },
                streamSettings = new
                {
                    network = "hysteria", security = "tls",
                    hysteriaSettings = new { version = 2, auth = k.Uri.UserInfo },
                    tlsSettings = new { serverName = k["sni"], alpn = new[] { "h3" }, pinnedPeerCertSha256 = k["pinSHA256"] },
                    finalmask = new { udp = new[] { new { type = "salamander", settings = new { password = k["obfs-password"] } } } }
                }
            };
        }
    }
}
