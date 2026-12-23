# Changelog

## 1.2.0

- New switch "ChatGPT without VPN", off by default. OpenAI refuses Russian addresses, so the app opens ChatGPT through the free foreign servers of GeoHide, a service that this project does not run. The app picks the fastest server and uses none when ChatGPT opens by itself, for example through a VPN. Other sites are not affected.
- New switch "Telegram without a proxy", off by default. It sends only Telegram's addresses through Cloudflare WARP, a free tunnel, so Telegram needs no proxy setting. The app tries many WARP addresses and disguises, including one that looks like an ordinary HTTPS connection. It connects again when the tunnel breaks, and uses no tunnel when another VPN already opens Telegram. Some providers block WARP. The proxy keeps working in that case.
- Finding a working method takes much less time. The app tries ALT9 and ALT14 first and stops as soon as a method opens Discord and YouTube. "Find a better method" still compares all 24.
- Opens many more sites. Russian providers cut off downloads from whole cloud services such as Cloudflare, Akamai, Amazon, Fastly, Google Cloud, Hetzner, OVH and DigitalOcean, and with them countless unrelated sites. The app now checks 15 of these services and uses the bypass for the ones that are cut off at your provider and open with it. The new row "Other sites (cloud networks)" shows the result.
- New row "TikTok". When it does not open, the app tries it without the bypass and with it, and keeps what works. TikTok itself shows only old videos to Russian addresses; no bypass can change that.
- Fewer broken connections on lines that lose packets. The part that learns blocked sites reset every connection after three resent packets, also healthy ones. In a simulation with 5% loss it hit about one in three connections, and now about one in a hundred.
- Without the internet, for example while a VPN connects, the app no longer takes its method for broken and starts to test all the others. It waits, says that there is no internet, and checks the sites when it is back.
- When a method breaks the whole connection, the app changes to another one. When all of them do, it switches the bypass off and says so.
- The log shows how good the line is, and how fast a site opens without and with the bypass.
- The hidden progress bar no longer uses the processor.
- Faster loading, downloads and uploads in Telegram. The built-in Telegram proxy limited each connection to 256 KB per round trip, about 5 MB/s at a delay of 50 ms. Windows now chooses the size itself.

## 1.1.4

- Sites such as ChatGPT load again when another VPN is on at the same time. The bypass used to change traffic inside the VPN too, and many VPN programs cannot handle that. It now leaves VPN adapters alone.
- When a VPN connects or disconnects, the app adjusts by itself and checks the sites again.

## 1.1.3

First public release.

- One switch for Discord, YouTube, Instagram, Facebook, WhatsApp, X, Telegram and sites you add.
- Finds a working bypass method by itself and shows what opens and what does not.
- Checks the whole download, so connections that freeze after 16 KB count as blocked.
- Checks that Cloudflare's "Verify you are human" page loads.
- Optional "Foreign IP" mode through your own server, set up with one script.
- Russian and English.
