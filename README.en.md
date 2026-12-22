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

> [!NOTE]
> **This is an early version.** Automated tests pass, but it has hardly been tried with Russian providers yet. The bypass depends on the provider: a method that helps with one may not help with another. Tried it? [Tell us what works with your provider](https://github.com/towalet/ZapretSwitch/issues/new?template=provider.yml). It takes a minute and helps everyone else.

Made for the blocking used by Russian internet providers.

## What it does

- **Finds a working method by itself.** Tries the 24 strategies of [zapret-discord-youtube](https://github.com/Flowseal/zapret-discord-youtube) and keeps the best one for your provider.
- **Shows what really opens.** Each service has its own status. The file is downloaded in full, so connections that freeze after 16 KB count as blocked.
- **More than Discord and YouTube.** Instagram, Facebook, WhatsApp, X, Telegram and Cloudflare's "Verify you are human" check. Add any other site in one field.
- **Can change your IP.** If you have your own server, the app sends traffic through it. Russian sites still open directly.
- **Cleans up.** Switching off restores the hosts file and the Windows settings.

## Two modes

| | No server | Foreign IP |
|---|---|---|
| Price | Free | Rent of your own server, usually €2–5 a month |
| IP that sites see | Your usual one | Your server's |
| Services that refuse visitors from Russia | Do not open | Usually open |
| Russian banks and state services | As usual | As usual, not through the server |
| Online games | Same ping | Higher ping, better switched off |
| Setup | Press the switch | [One command on the server](docs/server.en.md) |

## Install

1. Remove an older zapret build if you installed it as a service: `service.bat` → Remove Services. Turn off GoodbyeDPI. Turn off any other VPN for the first start too, or the app cannot tell which method suits your provider.
2. Download and run [ZapretSwitch-Setup.exe](https://github.com/towalet/ZapretSwitch/releases/latest/download/ZapretSwitch-Setup.exe).
3. If a blue "Windows protected your PC" window appears, click "More info" → "Run anyway". It appears because the app has no paid code signature. [How to check the file](#can-you-trust-the-file).
4. Press the switch. Finding a method can take a few minutes the first time.
5. Restart Discord and the browser.

**Telegram:** click "Connect" in the Telegram row and confirm the proxy. You only do this once.

## If something does not open

- **One site:** type its address in "Add a site" and reload the page.
- **It worked before and stopped:** Settings → "Find a better method".
- **Many sites:** Settings → "Wide mode". It can break other sites; if it does, switch it off.
- **Nothing helped:** turn on secure DNS in Windows and [tell us your provider](https://github.com/towalet/ZapretSwitch/issues/new?template=provider.yml).

## Can you trust the file

The app needs administrator rights, so it is a fair question.

- **All the code is open.** GitHub builds the installer from this repository, not the author on their own PC. You can check that:
  ```powershell
  gh attestation verify ZapretSwitch-Setup.exe --repo towalet/ZapretSwitch
  ```
  The file's checksum is next to every [release](https://github.com/towalet/ZapretSwitch/releases).
- **No tracking.** The app collects no data and has no servers of its own. It opens the services in the list to check whether they work.
- **What it changes while it is on:** it loads the WinDivert driver, adds its own block to the hosts file if needed, and turns on TCP timestamps. Switching off puts all of that back.
- **Antivirus programs may complain about WinDivert.** This driver intercepts network packets, and the bypass cannot work without it. If the checksum matches, exclude only the folder `C:\Program Files\ZapretSwitch`. Do not turn the antivirus off.

Download the app only from the [Releases page](https://github.com/towalet/ZapretSwitch/releases). Copies elsewhere may carry malware.

## Questions

**Is it a VPN?** Not in "No server" mode: traffic goes directly, the IP stays the same and the speed does not drop. In "Foreign IP" mode traffic goes through your own server.

**Can I keep another VPN on?** Yes, since version 1.1.4. The app does not touch traffic that goes through the VPN.

**Can I play games?** Anti-cheat systems may object to WinDivert. Before such a game, switch off and exit the app from the icon near the clock.

**Is there a version for phones, macOS or Linux?** No, only 64-bit Windows 10 and 11.

**How do I remove it?** Settings → Apps → ZapretSwitch → Uninstall.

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
