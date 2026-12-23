<div align="center">

<img src="docs/icon.png" width="88" alt="">

# ZapretSwitch

**Opens Discord, YouTube, Instagram, WhatsApp, X and Telegram where providers block them.<br>One switch instead of `.bat` files.**

[![Version](https://img.shields.io/github/v/release/towalet/ZapretSwitch?label=version&color=4CC27A)](https://github.com/towalet/ZapretSwitch/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/towalet/ZapretSwitch/total?label=downloads&color=4CC27A)](https://github.com/towalet/ZapretSwitch/releases)
[![Build](https://github.com/towalet/ZapretSwitch/actions/workflows/build.yml/badge.svg)](https://github.com/towalet/ZapretSwitch/actions/workflows/build.yml)
[![MIT license](https://img.shields.io/badge/license-MIT-4CC27A)](LICENSE)

### [Download for Windows 10 and 11](https://github.com/towalet/ZapretSwitch/releases/latest/download/ZapretSwitch-Setup.exe)

[Русский](README.md) · **English**

<img src="docs/demo.en.gif" width="404" alt="The ZapretSwitch window: the switch turns on and each service shows Works">

</div>

> [!IMPORTANT]
> **TikTok opens, but shows only old videos.** That is TikTok's own decision: it does not give new videos to Russian IP addresses. Getting around the blocking does not change it. For new videos you need a foreign IP: a VPN, or the ["Foreign IP"](#two-modes) mode with your own server. In the TikTok phone app even that may not be enough.

> [!NOTE]
> **This is an early version.** Automated tests pass, but it has had little testing in Russia so far. The bypass depends on the provider: a method that helps with one may not help with another. [Tell us what works with your provider](https://github.com/towalet/ZapretSwitch/issues/new?template=provider.yml). It takes a minute and helps everyone else.

Made for the blocking used by Russian internet providers.

**Jump to:** [What opens](#what-opens) · [Step-by-step guide](#step-by-step-guide) · [Something does not work](#if-something-does-not-open) · [Safety](#can-you-trust-the-file) · [Questions](#questions)

## What opens

In the free "No server" mode, without a VPN:

| Service | How to open it | Good to know |
|---|---|---|
| Discord, YouTube, Instagram, Facebook, WhatsApp, X | Press the big switch | |
| Telegram | "Connect" or "Telegram without a proxy" | [Step 5](#step-5-connect-telegram) |
| ChatGPT | The "ChatGPT without VPN" switch | Goes through [GeoHide](https://github.com/Internet-Helper/GeoHideDNS), servers of someone else. [Step 6](#step-6-turn-on-chatgpt-if-you-need-it) |
| TikTok | Press the big switch | **Only old videos.** New ones need a foreign IP |
| Other sites | The app checks the large clouds by itself, you add the rest | [Step 7](#step-7-add-your-own-sites) |
| Services that refuse visitors from Russia | Do not open | You need a foreign IP |

The app finds the method that suits your provider by itself. It tests the strategies of [zapret-discord-youtube](https://github.com/Flowseal/zapret-discord-youtube), 24 in all, and starts with ALT9 and ALT14.

## Step-by-step guide

You need a PC with 64-bit Windows 10 or 11 and administrator rights. It takes about five minutes.

### Step 1. Prepare the PC

- Turn off your VPN. You can turn it on again later, but during the first start the app could not tell which method suits your provider.
- Close other bypass programs: GoodbyeDPI and the `.bat` files of zapret.
- If zapret is installed as a service, do nothing: the app finds it and offers to remove it.

### Step 2. Download and install

1. Download [ZapretSwitch-Setup.exe](https://github.com/towalet/ZapretSwitch/releases/latest/download/ZapretSwitch-Setup.exe). Take the file only from this page.
2. Run it. When Windows asks "Do you want to allow this app to make changes?", answer "Yes".
3. Click "Install". The app opens by itself, and an icon appears on the desktop.

**Do you see a blue "Windows protected your PC" window?** Click "More info" → "Run anyway". Windows shows it because the app has no paid code signature. [How to check the file](#can-you-trust-the-file).

### Step 3. Press the switch

<img src="docs/window.en.png" width="400" alt="The ZapretSwitch window with numbers: 1 is the big switch, 2 the list of sites, 3 Telegram, 4 Telegram without a proxy, 5 ChatGPT without VPN">

Press the big switch (1). The first time, the app looks for a method that works. This is usually quick but can take 2–3 minutes. Wait until it says "On".

### Step 4. Check what opens

Look at the list (2):

| It says | It means |
|---|---|
| **Works** | Opens in full |
| **Partly works** | Not everything opens. Point at the row "Other sites" to see what fails |
| **Not opening** | See ["If something does not open"](#if-something-does-not-open) |

The rows "TikTok" and "Other sites" are checked last, so give them up to a minute more. Then **restart Discord and the browser**, or they keep using their old connections.

### Step 5. Connect Telegram

There are two ways. Choose one.

**Through a proxy (3), the easier way:**
1. Click "Connect" in the "Telegram" row.
2. Telegram opens. Click "Connect" or "Enable proxy" there. You only do this once.

This proxy does not work while ZapretSwitch is off.

**Without a proxy (4), through the free Cloudflare WARP tunnel:**
1. Turn on "Telegram without a proxy" and read what Cloudflare will see.
2. Wait up to 3 minutes until it says "Works".
3. Turn off the proxy in Telegram itself: Settings → Advanced → Connection type → Disable proxy.

If it says "Not opening", your provider probably blocks WARP. Use the proxy.

### Step 6. Turn on ChatGPT if you need it

Turn on "ChatGPT without VPN" (5), read the warning and restart the browser. [How safe it is](#questions).

### Step 7. Add your own sites

Scroll down to "Add a site", type an address such as `example.com`, and click "Add". Then reload the page in the browser.

### Every day

- **You can close the window.** The app stays near the clock and keeps working. To close it completely, right-click its icon → "Exit".
- **Start with Windows:** Settings → "Start with Windows".
- **Update:** download the new version and install it over the old one. Your settings stay.
- **Remove:** Windows Settings → Apps → ZapretSwitch → Uninstall.

## Two modes

| | No server | Foreign IP |
|---|---|---|
| Price | Free | Rent of your own server, usually €2–5 a month |
| IP that sites see | Your usual one | Your server's |
| New TikTok videos | No | Usually, in the browser |
| Services that refuse visitors from Russia | Do not open | Usually open |
| Russian banks and state services | As usual | As usual, not through the server |
| Online games | Same ping | Higher ping, better switched off |
| Setup | Press the switch | [One command on the server](docs/server.en.md) |

## If something does not open

- **One site:** type its address in "Add a site" and reload the page.
- **It worked before and stopped:** Settings → "Find a better method".
- **Many sites:** look at the row "Other sites (cloud networks)". The app checks Cloudflare, Akamai, Amazon, Hetzner and other clouds by itself and uses the bypass for the ones that your provider cuts off. If that is not enough: Settings → "Wide mode". It can break other sites; if it does, switch it off.
- **TikTok shows only old videos:** nothing is broken, it is [TikTok's own limit](#what-opens). Turn on a VPN and open www.tiktok.com in a private window without signing in.
- **TikTok does not open at all:** the app tries it without the bypass and with it. If it says "Not opening", you need a VPN or the "Foreign IP" mode.
- **Photos and videos do not load in Telegram through the proxy:** Settings → "Telegram photos and videos do not load".
- **"File … is missing":** your antivirus removed it. Exclude the folder `C:\Program Files\ZapretSwitch` and install the app again.
- **Everything is slow:** switch off ZapretSwitch and the VPN and open a few Russian sites. If they are slow too, the cause is your provider or Wi-Fi.
- **Nothing helped:** open Settings → "Open log" and [tell us your provider](https://github.com/towalet/ZapretSwitch/issues/new?template=provider.yml). The log has no passwords, keys or chats.

## Can you trust the file

The app needs administrator rights, so it is a fair question.

- **All the code is open.** GitHub builds the installer from this repository, not the author on their own PC. You can check that:
  ```powershell
  gh attestation verify ZapretSwitch-Setup.exe --repo towalet/ZapretSwitch
  ```
  The file's checksum is next to every [release](https://github.com/towalet/ZapretSwitch/releases).
- **No tracking.** The app collects no data and has no servers of its own. It opens the services in the list to check whether they work. With "ChatGPT without VPN" on, it also contacts GeoHide's servers. With "Telegram without a proxy" on, it contacts Cloudflare.
- **What it changes while it is on:** it loads the WinDivert driver, adds its own block to the hosts file if needed, and turns on TCP timestamps. Switching off puts all of that back.
- **Antivirus programs may complain about WinDivert.** This driver intercepts network packets, and the bypass cannot work without it. If the checksum matches, exclude only the folder `C:\Program Files\ZapretSwitch`. Do not turn the antivirus off.

Download the app only from the [Releases page](https://github.com/towalet/ZapretSwitch/releases). Copies elsewhere may carry malware.

## Questions

**Is it a VPN?** Not in "No server" mode: traffic goes directly, the IP stays the same and the speed does not drop. In "Foreign IP" mode traffic goes through your own server.

**Can I keep another VPN on?** Yes, since version 1.1.4. The app does not touch traffic that goes through the VPN.

**What does Cloudflare see with "Telegram without a proxy" on?** Your IP and that you use Telegram, but not your chats. The app gets a free WARP key for the PC, and you accept [Cloudflare's terms](https://www.cloudflare.com/application/terms/) by turning the switch on. WARP does not change your country for other sites.

**How safe is "ChatGPT without VPN"?** GeoHide is someone else's service, and this project does not run it. Its owner sees your IP and that you use ChatGPT, but not your chats or password: the connection is encrypted all the way to ChatGPT. OpenAI [warns](https://help.openai.com/en/articles/9131992) that it may block accounts used from a country it does not serve. A VPN carries the same risk.

**Can I play games?** Anti-cheat systems may object to WinDivert. Before such a game, switch off and exit the app from the icon near the clock.

**Is there a version for phones, macOS or Linux?** No, only 64-bit Windows 10 and 11.

**Why are there no new TikTok videos when it says "Works"?** "Works" means that the site opens. TikTok decides which videos to show, and Russian IP addresses get only old ones. We found no reliable free way around it: the WARP tunnel keeps your country, and GeoHide's servers do not open TikTok.

## Build it yourself

You need the [.NET SDK](https://dotnet.microsoft.com/download), Git and Python 3.12.

```powershell
git clone https://github.com/towalet/ZapretSwitch
cd ZapretSwitch
.\build.ps1
```

The script downloads the bundled parts in exact versions and creates `ZapretSwitch-Setup.exe`. Tests: `.\tests\run.ps1`.

## Thanks

ZapretSwitch only puts other people's hard work together:
[bol-van/zapret2](https://github.com/bol-van/zapret2),
[Flowseal/zapret-discord-youtube](https://github.com/Flowseal/zapret-discord-youtube),
[Flowseal/tg-ws-proxy](https://github.com/Flowseal/tg-ws-proxy),
[XTLS/Xray-core](https://github.com/XTLS/Xray-core),
[WinDivert](https://github.com/basil00/WinDivert).
Give them a star too.

ZapretSwitch's own code is under the [MIT license](LICENSE). Licenses of the other parts: [THIRD-PARTY.md](THIRD-PARTY.md).
