# Foreign IP: your own server

[Русский](server.md)

In this mode sites see your server's IP address. Russian sites open directly and see your usual one.

## What you need

Any VPS outside Russia with:

- a clean Ubuntu 24.04 (tested) or another recent Ubuntu or Debian;
- its own IPv4 address;
- port 443 free, so no web server and no LAMP or LEMP image;
- a hosting company that allows a private VPN. Check its terms.

Pay by the month. Russia can block a single server's address, and money paid for a year ahead would be lost.

## Setup

1. Connect to the server and run:
   ```bash
   curl -fsSLO https://raw.githubusercontent.com/towalet/ZapretSwitch/main/server/server-setup.sh
   sudo bash server-setup.sh
   ```
2. After a minute or two it prints two long lines, `vless://…` and `hysteria2://…`. They are the key. Copy both.
3. In the app choose "Foreign IP", paste both lines and click "Save".
4. Turn the switch on. It shows "Sites see:" with the server's country and address.

The first line is the main route (VLESS, XHTTP and REALITY on TCP port 443). The second is a spare (Hysteria2 on a random UDP port). The app moves to it by itself when the main one does not answer.

> [!WARNING]
> Anyone who has the key can use your server, and whatever they do comes from an address rented in your name. Do not publish the key, and share it only in private. The app stores it unencrypted in `config.json` in its own folder.

## Commands

| Command | What it does |
|---|---|
| `sudo cat /etc/zs-server/key.txt` | Show the key again |
| `sudo bash server-setup.sh` | Update and keep the same key |
| `sudo bash server-setup.sh --new-key` | Replace the key; the old one stops working |
| `sudo bash server-setup.sh --remove` | Delete everything the script installed |

## If it does not connect

- **"The server does not answer":** try from another country. If it works there but not in Russia, the server's address is probably blocked. You need a new address or another hosting company. "No server" mode keeps working.
- **The script complains about port 443:** another program uses it. Reinstall the server with a clean Ubuntu.
- **The hosting company has its own firewall:** open TCP port 443 and the UDP port from the second line of the key (the number after the address and colon).
