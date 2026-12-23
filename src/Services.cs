using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace ZapretSwitch
{
    /// <summary>Hosts that can be pinned to one of several public addresses of the same company.</summary>
    public sealed class PinGroup
    {
        public string Probe;        // host checked over HTTPS
        public string[] Hosts;      // hosts written to the hosts file
        public string[] Addresses;  // candidates, each verified against the site's TLS certificate
    }

    public sealed class Service
    {
        public string Id, Name;
        public string[] Domains = new string[0];
        public string[] Probes = new string[0];
        public PinGroup[] Pins = new PinGroup[0];
        public bool Tune; // used to score strategies

        // Script of the "Verify you are human" check that many sites load. About 90 KB, reached through a redirect.
        public const string HumanCheck = "https://challenges.cloudflare.com/turnstile/v0/api.js";

        public static readonly Service[] All =
        {
            new Service {
                Id = "discord", Name = "Discord", Tune = true,
                Probes = new[] { "https://discord.com/", "https://gateway.discord.gg/", "https://updates.discord.com/", "https://cdn.discordapp.com/" },
                Pins = new[] { new PinGroup { Probe = "discord.com",
                    Hosts = new[] { "discord.com", "updates.discord.com", "cdn.discordapp.com", "media.discordapp.net", "images-ext-1.discordapp.net", "images-ext-2.discordapp.net" },
                    Addresses = new[] { "162.159.138.232", "162.159.137.232", "162.159.128.233", "162.159.135.232" } } } },
            new Service {
                Id = "youtube", Name = "YouTube", Tune = true,
                Probes = new[] { "https://www.youtube.com/", "https://i.ytimg.com/", "https://redirector.googlevideo.com/" } },
            new Service {
                Id = "instagram", Name = "Instagram", Tune = true,
                Domains = new[] { "instagram.com", "cdninstagram.com", "instagram.net", "ig.me", "threads.net", "threads.com" },
                Probes = new[] { "https://www.instagram.com/", "https://static.cdninstagram.com/" },
                Pins = new[] {
                    new PinGroup { Probe = "www.instagram.com",
                        Hosts = new[] { "instagram.com", "www.instagram.com", "i.instagram.com", "b.i.instagram.com", "graph.instagram.com", "api.instagram.com", "gateway.instagram.com", "edge-chat.instagram.com", "help.instagram.com" },
                        Addresses = new[] { "157.240.225.174", "157.240.0.174", "57.144.244.34", "157.240.205.174", "57.144.222.34", "57.144.248.34", "157.240.17.174", "157.240.196.174", "157.240.30.174", "57.144.110.34", "31.13.72.174", "31.13.84.174" } },
                    new PinGroup { Probe = "static.cdninstagram.com",
                        Hosts = new[] { "static.cdninstagram.com" },
                        Addresses = new[] { "57.144.244.192", "157.240.0.63", "57.144.222.192", "157.240.17.63", "157.240.196.63", "31.13.72.53" } } } },
            new Service {
                Id = "facebook", Name = "Facebook",
                Domains = new[] { "facebook.com", "facebook.net", "fbcdn.net", "fbsbx.com", "fb.com", "fb.me", "messenger.com", "m.me" },
                Probes = new[] { "https://www.facebook.com/" },
                Pins = new[] { new PinGroup { Probe = "www.facebook.com",
                    Hosts = new[] { "facebook.com", "www.facebook.com", "m.facebook.com", "web.facebook.com", "graph.facebook.com", "upload.facebook.com", "edge-chat.facebook.com", "gateway.facebook.com", "lookaside.facebook.com", "static.xx.fbcdn.net", "messenger.com", "www.messenger.com", "m.me", "fb.com" },
                    Addresses = new[] { "57.144.248.1", "157.240.0.35", "57.144.222.1", "57.144.244.1", "157.240.205.35", "157.240.17.35", "157.240.196.35", "157.240.30.35", "31.13.72.36", "31.13.84.36" } } } },
            new Service {
                Id = "whatsapp", Name = "WhatsApp", Tune = true,
                Domains = new[] { "whatsapp.com", "whatsapp.net", "wa.me" },
                Probes = new[] { "https://web.whatsapp.com/", "https://mmg.whatsapp.net/" },
                Pins = new[] { new PinGroup { Probe = "web.whatsapp.com",
                    Hosts = new[] { "whatsapp.com", "www.whatsapp.com", "web.whatsapp.com", "static.whatsapp.net", "web.whatsapp.net", "mmg.whatsapp.net", "media.whatsapp.net", "pps.whatsapp.net", "api.whatsapp.com", "chat.whatsapp.com", "faq.whatsapp.com", "graph.whatsapp.com", "g.whatsapp.net", "v.whatsapp.net", "wa.me" },
                    Addresses = new[] { "57.144.223.32", "157.240.0.60", "57.144.245.32", "157.240.205.60", "157.240.17.60", "157.240.196.60", "57.144.111.32", "31.13.72.52", "31.13.84.51" } } } },
            new Service {
                Id = "x", Name = "X (Twitter)", Tune = true,
                Domains = new[] { "x.com", "twitter.com", "t.co", "twimg.com" },
                Probes = new[] { "https://x.com/", "https://abs.twimg.com/" },
                Pins = new[] { new PinGroup { Probe = "x.com",
                    Hosts = new[] { "x.com", "www.x.com", "api.x.com", "twitter.com", "www.twitter.com", "api.twitter.com", "mobile.twitter.com", "t.co" },
                    Addresses = new[] { "172.66.0.227", "162.159.140.229" } } } },
            new Service {
                Id = "cloudflare", Name = "Cloudflare", Tune = true,
                Domains = new[] { "challenges.cloudflare.com" },
                Probes = new[] { HumanCheck } },
            new Service {
                Id = "telegram", Name = "Telegram",
                // Fallback relays used by tg-ws-proxy; its docs advise passing co.uk through the bypass.
                Domains = new[] { "co.uk" },
                Probes = new[] { "https://web.telegram.org/" },
                Pins = new[] { new PinGroup { Probe = "web.telegram.org",
                    Hosts = new[] { "web.telegram.org", "telegram.org", "t.me", "telegram.me", "core.telegram.org", "api.telegram.org", "desktop.telegram.org", "my.telegram.org", "oauth.telegram.org", "td.telegram.org", "venus.web.telegram.org", "vesta.web.telegram.org", "zws2.web.telegram.org", "zws4.web.telegram.org", "kws2.web.telegram.org", "kws4.web.telegram.org" },
                    Addresses = new[] { "149.154.167.220" } } } },
        };

        // Common blocked sites that need no address pinning.
        public static readonly string[] ExtraDomains =
        {
            "signal.org", "soundcloud.com", "sndcdn.com", "linkedin.com", "licdn.com", "medium.com", "patreon.com",
            "viber.com", "snapchat.com", "sc-cdn.net", "bbc.com", "bbci.co.uk", "dw.com", "meduza.io", "proton.me",
            "protonmail.com", "quora.com", "rutracker.org", "roblox.com", "rbxcdn.com", "archiveofourown.org"
        };

        // On the bypass list or on the exclusion list, whichever opens TikTok. See TikTok.cs.
        public static readonly string[] TikTokDomains =
        {
            "tiktok.com", "tiktokv.com", "tiktokv.eu", "tiktokcdn.com", "tiktokcdn-eu.com", "tiktokcdn-us.com", "tiktokw.eu", "ttwstatic.com",
            "ibyteimg.com", "ibytedtos.com", "byteoversea.com", "muscdn.com", "musical.ly"
        };

        // Added while "ChatGPT without VPN" is on.
        public static readonly string[] ChatGptDomains = { "chatgpt.com", "openai.com", "oaistatic.com", "oaiusercontent.com" };

        /// <summary>Turns "https://www.site.com/page" into "site.com". Returns null if it is not a domain.</summary>
        public static string NormalizeDomain(string input)
        {
            string s = (input ?? "").Trim().ToLowerInvariant();
            s = Regex.Replace(s, @"^[a-z][a-z0-9+.\-]*://", "");
            s = s.Split('/', '?', '#')[0];
            int at = s.LastIndexOf('@'); if (at >= 0) s = s.Substring(at + 1);
            s = Regex.Replace(s, @":\d+$", "").Trim('.');
            if (s.StartsWith("www.")) s = s.Substring(4);
            try { s = new System.Globalization.IdnMapping().GetAscii(s); } catch (ArgumentException) { return null; }
            if (s.Length > 253 || !Regex.IsMatch(s, @"^([a-z0-9]([a-z0-9\-]{0,61}[a-z0-9])?\.)+[a-z][a-z0-9\-]*[a-z0-9]$")) return null;
            return s;
        }
    }
}
