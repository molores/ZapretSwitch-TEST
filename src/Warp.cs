using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace ZapretSwitch
{
    /// <summary>
    /// "Telegram without a proxy". Telegram is blocked by address, so changing packets, as for Discord, does not help.
    /// This sends only Telegram's addresses through Cloudflare WARP, a free tunnel. The provider sees Cloudflare
    /// instead of Telegram, and everything else stays direct. WARP speaks WireGuard, which is fast but easy to
    /// recognize, and MASQUE, which looks like an ordinary HTTPS connection.
    /// </summary>
    public static partial class Warp
    {
        // Telegram's five data centres.
        static readonly string[] Centres = { "149.154.167.51", "149.154.175.50", "149.154.175.100", "149.154.167.91", "149.154.171.5" };
        const string Site = "149.154.167.99"; // telegram.org
        const string Trace = "1.1.1.1"; // Cloudflare tells every visitor at which of its sites the request arrived

        static string _api = "https://api.cloudflareclient.com/v0a3596/reg";
#if TESTBUILD
        public static string Api { set { _api = value; } } // tests must not register anything
        public static string TestFile; // while it exists, Telegram does not answer
#endif

        /// <summary>Registers this PC with Cloudflare, which means accepting its terms, so the user is asked first. Returns null if Cloudflare does not answer.</summary>
        public static async Task<WarpKey> Register(string xray, CancellationToken ct)
        {
            return await Task.Run(() =>
            {
                string secret, open;
                if (!Pair(xray, "", out secret, out open)) return null;
                return Read(Send("", "{\"key\":\"" + open + "\",\"tos\":\"" + DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.000Z", System.Globalization.CultureInfo.InvariantCulture) + "\",\"type\":\"PC\",\"model\":\"PC\",\"locale\":\"en_US\"}", _api), secret);
            }, ct).ConfigureAwait(false);
        }

        /// <summary>A registration works with either WireGuard or MASQUE, not both. Changes it to the other one. False if Cloudflare does not answer.</summary>
        public static async Task<bool> Change(WarpKey key, bool masque, string xray, CancellationToken ct)
        {
            return await Task.Run(() =>
            {
                string secret, open;
                if (masque) NewMasqueKey(out secret, out open);
                else if (!Pair(xray, " -i \"" + key.PrivateKey + "\"", out secret, out open)) return false;
                WarpKey k = Read(Send("-X PATCH -H \"Authorization: Bearer " + key.Token + "\" ", "{\"key\":\"" + open + "\",\"key_type\":\"" + (masque ? "secp256r1" : "curve25519") + "\",\"tunnel_type\":\"" + (masque ? "masque" : "wireguard") + "\",\"warp_enabled\":true}", _api + "/" + key.Id), key.PrivateKey);
                if (k == null || k.Masque != masque) return false;
                key.Address = k.Address;
                key.Masque = masque;
                if (masque) { key.MasqueKey = secret; key.MasquePeer = k.MasquePeer; }
                else { key.PeerKey = k.PeerKey; key.ClientId = k.ClientId; }
                return true;
            }, ct).ConfigureAwait(false);
        }

        static string Send(string options, string json, string url)
        {
            string answer;
            Tools.Run("curl.exe", "-q -s -4 --noproxy \"*\" --ssl-no-revoke --tlsv1.2 --connect-timeout 5 -m 12 -A okhttp/4.12.0 -H \"CF-Client-Version: a-6.30-3596\" -H \"Content-Type: application/json\" " + options + "-d \"" + json.Replace("\"", "\\\"") + "\" " + url, 15000, out answer);
            return answer;
        }

        // A WireGuard key pair: a new one, or the one that belongs to a given private key.
        static bool Pair(string xray, string of, out string secret, out string open)
        {
            string text;
            Tools.Run(xray, "wg" + of, 10000, out text);
            secret = Regex.Match(text, @"^PrivateKey:\s*(\S+)", RegexOptions.Multiline).Groups[1].Value;
            open = Regex.Match(text, @"\(PublicKey\):\s*([A-Za-z0-9+/=]{44})\s*$", RegexOptions.Multiline).Groups[1].Value;
            return secret.Length > 0 && open.Length > 0;
        }

        // A P-256 key pair in the standard DER formats (RFC 5915 and RFC 5480). The parts around the numbers are always the same.
        static void NewMasqueKey(out string secret, out string open)
        {
            ECParameters p;
            using (ECDsa e = ECDsa.Create(ECCurve.NamedCurves.nistP256)) p = e.ExportParameters(true);
            byte[] point = new byte[] { 0x03, 0x42, 0x00, 0x04 }.Concat(p.Q.X).Concat(p.Q.Y).ToArray();
            byte[] curve = { 0x06, 0x08, 0x2a, 0x86, 0x48, 0xce, 0x3d, 0x03, 0x01, 0x07 };
            secret = Convert.ToBase64String(new byte[] { 0x30, 0x77, 0x02, 0x01, 0x01, 0x04, 0x20 }.Concat(p.D).Concat(new byte[] { 0xa0, 0x0a }).Concat(curve).Concat(new byte[] { 0xa1, 0x44 }).Concat(point).ToArray());
            open = Convert.ToBase64String(new byte[] { 0x30, 0x59, 0x30, 0x13, 0x06, 0x07, 0x2a, 0x86, 0x48, 0xce, 0x3d, 0x02, 0x01 }.Concat(curve).Concat(point).ToArray());
        }

        // The parts of Cloudflare's answer that a connection needs.
        sealed class Reply { public string id = null, token = null, tunnel_type = null; public Settings config = null; }
        sealed class Settings { public string client_id = null; public Peer[] peers = null; public Local @interface = null; }
        sealed class Peer { public string public_key = null; }
        sealed class Local { public Addresses addresses = null; }
        sealed class Addresses { public string v4 = null; }

        /// <summary>Reads Cloudflare's answer. Null if it is not a registration. For MASQUE only MasquePeer, Address and Masque are filled in.</summary>
        public static WarpKey Read(string json, string privateKey)
        {
            try
            {
                var r = new JavaScriptSerializer().Deserialize<Reply>(json);
                Settings c = r.config;
                string peer = c.peers[0].public_key;
                if (r.tunnel_type == "masque")
                {
                    var m = new WarpKey { MasquePeer = Regex.Replace(peer, @"-----[^-]*-----|\s", ""), Address = c.@interface.addresses.v4, Masque = true };
                    return Convert.FromBase64String(m.MasquePeer).Length == 91 && m.Address.Length > 0 ? m : null;
                }
                var k = new WarpKey { PrivateKey = privateKey, PeerKey = peer, Address = c.@interface.addresses.v4, ClientId = c.client_id, Created = DateTime.UtcNow, Id = r.id, Token = r.token };
                return Convert.FromBase64String(k.ClientId).Length == 3 && Convert.FromBase64String(k.PeerKey).Length == 32 && k.Address.Length > 0 ? k : null;
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException || ex is IndexOutOfRangeException || ex is FormatException || ex is NullReferenceException) { return null; }
        }

        /// <param name="testPort">0 = Telegram's addresses of the whole PC go through WARP; otherwise only local ports that lead to Telegram, starting with this one.</param>
        public static string ClientConfig(WarpKey key, Way way, string decoys, int testPort = 0)
        {
            object[] inbounds = testPort == 0
                ? new object[] { new
                {
                    tag = "in", protocol = "tun",
                    settings = new { name = Adapter, mtu = 1280, gateway = new[] { "10.112.0.1/30" }, autoSystemRoutingTable = Telegram, autoOutboundsInterface = "auto" }
                } }
                : Centres.Concat(new[] { Site, Trace }).Select((a, i) => (object)new
                {
                    tag = "in" + i, protocol = "dokodemo-door", listen = "127.0.0.1", port = testPort + i, settings = new { address = a, port = 443, network = "tcp" }
                }).ToArray();

            // Providers recognize a connection by its first packets. These go out before them, and WARP ignores them.
            var noise = new List<object>();
            if (way.Decoy != null) noise.Add(new { type = "hex", packet = way.Decoy == "dns" ? Dns() : Hex(File.ReadAllBytes(Path.Combine(decoys, way.Decoy))), delay = "5-10" });
            if (!way.Masque) for (int i = 0; i < 4; i++) noise.Add(new { rand = "40-70", delay = "5-10" });
            object finalmask = noise.Count == 0 ? null : new { udp = new[] { new { type = "noise", settings = new { reset = "30-60", noise } } } };
            string[] to = way.Endpoint.Split(':');

            return new JavaScriptSerializer().Serialize(new
            {
                log = new { loglevel = testPort == 0 ? "warning" : "debug", access = "none" }, // Engine.Connect reads the details
                inbounds,
                outbounds = new object[]
                {
                    new { tag = "drop", protocol = "freedom", settings = new { firewall = new[] { new { action = "block" } } } }, // what Windows itself sends to a new adapter
                    way.Masque ? (object)new
                    {
                        tag = "warp", protocol = "masque", settings = new { address = to[0], port = int.Parse(to[1]) },
                        streamSettings = new
                        {
                            method = "masque", security = "tls", finalmask,
                            masqueSettings = new { warp = new { privateKey = key.MasqueKey, publicKey = key.MasquePeer, address = new[] { key.Address + "/32" } } },
                            tlsSettings = new { serverName = way.Site, alpn = new[] { way.Http } } // the server is checked by publicKey, not by this name
                        }
                    }
                    : new
                    {
                        tag = "warp", protocol = "wireguard",
                        settings = new
                        {
                            secretKey = key.PrivateKey, address = new[] { key.Address + "/32" }, reserved = Convert.FromBase64String(key.ClientId).Select(b => (int)b).ToArray(), mtu = 1280,
                            peers = new[] { new { publicKey = key.PeerKey, endpoint = way.Endpoint, allowedIPs = new[] { "0.0.0.0/0" } } }
                        },
                        streamSettings = new { finalmask }
                    }
                },
                routing = new { domainStrategy = "AsIs", rules = new object[] { new { ip = Telegram, outboundTag = "warp" }, new { inboundTag = new[] { "in" + (Centres.Length + 1) }, outboundTag = "warp" } } }
            });
        }

        static string Hex(byte[] bytes) { return string.Concat(bytes.Select(b => b.ToString("x2"))); }

        // An answer from a name server: icloud.com is at 77.88.55.55. Other WARP programs use it in Russia too.
        static string Dns() { return Hex(Guid.NewGuid().ToByteArray().Take(2).ToArray()) + "858000010001000000000669636c6f756403636f6d0000010001c00c000100010000105a00044d583737"; }

        /// <summary>The Cloudflare site where the tunnel comes out, such as "DME" for Moscow. Null if nothing gets through the tunnel.</summary>
        public static async Task<string> Exit(int testPort, CancellationToken ct)
        {
            string o = null;
            await Task.Run(() => Tools.Run("curl.exe", "-q -s -4 --noproxy \"*\" --ssl-no-revoke -m 4 --connect-to " + Trace + ":443:127.0.0.1:" + (testPort + Centres.Length + 1) + " https://" + Trace + "/cdn-cgi/trace", 6000, out o), ct).ConfigureAwait(false);
            Match m = Regex.Match(o, @"^colo=(\w+)", RegexOptions.Multiline);
            return m.Success ? m.Groups[1].Value : null;
        }

        /// <summary>True if most data centres answer in Telegram's own protocol and a 120 KB file from telegram.org arrives in full.</summary>
        /// <param name="testPort">As in ClientConfig.</param>
        public static async Task<bool> Works(int testPort, CancellationToken ct)
        {
#if TESTBUILD
            if (TestFile != null && File.Exists(TestFile)) return false;
#endif
            bool[] answers = await Task.WhenAll(Centres.Select((a, i) => Ask(testPort, i, ct))).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            if (answers.Count(a => a) < 3) return false;
            string to = testPort == 0 ? Site + ":443" : "127.0.0.1:" + (testPort + Centres.Length), o;
            return await Task.Run(() => Tools.Run("curl.exe", "-q -s -4 --noproxy \"*\" --ssl-no-revoke --connect-timeout 4 -m 8 -o NUL --connect-to telegram.org:443:" + to + " https://telegram.org/css/telegram.css", 11000, out o) == 0, ct).ConfigureAwait(false);
        }

        /// <summary>A short check for a running connection: the main data centre answers.</summary>
        public static Task<bool> Alive(int testPort, CancellationToken ct) { return Ask(testPort, 0, ct); }

        static async Task<bool> Ask(int testPort, int centre, CancellationToken ct)
        {
            using (var c = new TcpClient(AddressFamily.InterNetwork))
            {
                Task<bool> answer = testPort == 0 ? Greet(c, Centres[centre], 443) : Greet(c, "127.0.0.1", testPort + centre);
                return await Task.WhenAny(answer, Task.Delay(5000, ct)).ConfigureAwait(false) == answer && answer.Result;
            }
        }

        /// <summary>Sends the first message of Telegram's protocol (req_pq_multi). It names no account. A real server sends the random number back.</summary>
        public static async Task<bool> Greet(TcpClient c, string host, int port)
        {
            try
            {
                byte[] m = new byte[42], number = Guid.NewGuid().ToByteArray(), r = new byte[41];
                m[0] = 0xef; m[1] = 10; // short packet format, 10 * 4 bytes
                BitConverter.GetBytes(DateTimeOffset.UtcNow.ToUnixTimeSeconds() << 32).CopyTo(m, 10);
                m[18] = 20;
                BitConverter.GetBytes(0xbe7e8ef1).CopyTo(m, 22);
                number.CopyTo(m, 26);
                await c.ConnectAsync(host, port).ConfigureAwait(false);
                NetworkStream s = c.GetStream();
                await s.WriteAsync(m, 0, m.Length).ConfigureAwait(false);
                for (int have = 0, n; have < r.Length; have += n)
                {
                    n = await s.ReadAsync(r, have, r.Length - have).ConfigureAwait(false);
                    if (n == 0) return false;
                }
                return r.Skip(25).SequenceEqual(number);
            }
            catch (Exception ex) when (ex is SocketException || ex is IOException || ex is ObjectDisposedException || ex is InvalidOperationException || ex is NullReferenceException) { return false; } // the last three: closed after the time limit
        }
    }
}
