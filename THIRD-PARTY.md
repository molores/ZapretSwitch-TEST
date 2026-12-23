# Third-party components

The code in this repository is under the [MIT license](LICENSE). The installer also contains these components, unmodified, each under its own license. The texts are in the `licenses` folder of the installed app.

| Component | Version | License | Used for |
|---|---|---|---|
| [zapret-discord-youtube](https://github.com/Flowseal/zapret-discord-youtube) | commit `25e5ea9d` | MIT | Strategies and site lists |
| [zapret2](https://github.com/bol-van/zapret2) (`winws2.exe`, Lua scripts) | as shipped by zapret-discord-youtube | MIT | Bypass engine |
| [WinDivert](https://github.com/basil00/WinDivert) | as shipped by zapret-discord-youtube | LGPL-3.0 or GPL-2.0 | Network driver |
| [Cygwin](https://cygwin.com) (`cygwin1.dll`) | as shipped by zapret-discord-youtube | LGPL-3.0 or later, with a linking exception | Runtime of `winws2.exe` |
| [tg-ws-proxy](https://github.com/Flowseal/tg-ws-proxy) | commit `22e3bb11` | MIT | Local Telegram proxy |
| Python and the packages in [`telegram/requirements.txt`](telegram/requirements.txt) | see that file | see `licenses/python.txt` | Runtime of tg-ws-proxy |
| [Xray-core](https://github.com/XTLS/Xray-core) | 26.12.22 | MPL-2.0 | Connection to your own server, Telegram through Cloudflare WARP |
| [Xray-rules-dat](https://github.com/XTLS/Xray-rules-dat) (`geoip.dat`, `geosite.dat`) | as shipped by Xray-core 26.12.22 | GPL-3.0 | Lists of Russian sites and addresses |
| [Wintun](https://www.wintun.net) (`wintun.dll`) | as shipped by Xray-core 26.12.22 | Prebuilt Binaries License | Virtual network adapter |

The address ranges in `clouds.txt` come from the public routing data of [RIPEstat](https://stat.ripe.net), collected with `clouds.py`.

`licenses/windivert.txt` contains the full texts of LGPL-3.0, GPL-3.0 and GPL-2.0.
