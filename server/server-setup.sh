#!/usr/bin/env bash
# Turns a fresh Ubuntu or Debian server into a private exit for ZapretSwitch and prints its key.
#
#   bash server-setup.sh                 install, or update while keeping the same key
#   bash server-setup.sh --new-key       replace the key (the old one stops working)
#   bash server-setup.sh --remove        delete everything this script installed
#   options: --ip ADDRESS                public address, if it is detected wrong
#            --site NAME                 site the server pretends to be (default: found automatically)
set -euo pipefail

VERSION=26.12.22
SHA_x86_64=70d9c5eaee8950b117c1a00ee118ae1e65d3bfd4217c7447a4b37b0cb9d7d34e
SHA_aarch64=8285bb6947cd549abdee391ec022860bdf1230a410b4fc57bd2ecbedbe9c4bd6
APP=/opt/zs-server; ETC=/etc/zs-server; UNIT=/etc/systemd/system/zs-server.service; SYSCTL=/etc/sysctl.d/90-zs-server.conf

say() { printf '%s\n' "$*" >&2; }
die() { say "ERROR: $*"; exit 1; }

NEW=0 REMOVE=0 IP='' SITE=''
while [ $# -gt 0 ]; do
  case "$1" in
    --new-key) NEW=1 ;;
    --remove) REMOVE=1 ;;
    --ip) IP=${2:?}; shift ;;
    --site) SITE=${2:?}; shift ;;
    *) die "unknown option $1" ;;
  esac
  shift
done

[ "$(id -u)" = 0 ] || die "run this as root (put sudo in front of bash)"
command -v systemctl >/dev/null && command -v apt-get >/dev/null || die "Ubuntu or Debian is required"

if [ $REMOVE = 1 ]; then
  systemctl disable --now zs-server 2>/dev/null || true
  rm -rf "$APP" "$ETC" "$UNIT" "$SYSCTL"
  systemctl daemon-reload
  userdel zs-server 2>/dev/null || true
  say "Removed."
  exit 0
fi

if ss -Hltnp 'sport = :443' 2>/dev/null | grep -v '"xray"' | grep -q .; then
  die "another program already uses port 443. Reinstall this server with a clean Ubuntu image, without a web server (not LAMP or LEMP)"
fi

case "$(uname -m)" in
  x86_64) ZIP=Xray-linux-64.zip; SHA=$SHA_x86_64 ;;
  aarch64) ZIP=Xray-linux-arm64-v8a.zip; SHA=$SHA_aarch64 ;;
  *) die "unsupported processor $(uname -m)" ;;
esac

say "1/5 System packages"
export DEBIAN_FRONTEND=noninteractive
apt-get -o DPkg::Lock::Timeout=300 -qq update >/dev/null
apt-get -o DPkg::Lock::Timeout=300 -qq install -y curl unzip openssl ca-certificates unattended-upgrades >/dev/null 2>&1

if [ "$("$APP/xray" version 2>/dev/null | awk 'NR==1{print $2}')" != "$VERSION" ]; then
  say "2/5 Downloading Xray $VERSION"
  tmp=$(mktemp -d); trap 'rm -rf "$tmp"' EXIT
  curl -fsSL --retry 3 -o "$tmp/x.zip" "https://github.com/XTLS/Xray-core/releases/download/v$VERSION/$ZIP"
  echo "$SHA  $tmp/x.zip" | sha256sum -c --quiet - || die "the download does not match its published checksum"
  unzip -qo "$tmp/x.zip" xray geoip.dat LICENSE -d "$tmp"
  install -d "$APP"; install -m 755 "$tmp/xray" "$APP/xray.new"; mv "$APP/xray.new" "$APP/xray"
  install -m 644 "$tmp/geoip.dat" "$tmp/LICENSE" "$APP/"
else
  say "2/5 Xray $VERSION is already installed"
fi

id zs-server >/dev/null 2>&1 || useradd --system --no-create-home --shell /usr/sbin/nologin zs-server
install -d -m 750 -g zs-server "$ETC"

# The borrowed site must speak TLS 1.3 and have a valid certificate for its name.
usable() {
  timeout 8 openssl s_client -connect "$1:443" -servername "$1" -verify_hostname "$1" -verify_return_error -tls1_3 </dev/null >/dev/null 2>&1
}

# A site next door looks the most natural, so the first one within 5 ms wins, otherwise the nearest one.
# Public sites in Denmark, then hosting companies' own public servers and public sites in Germany.
find_site() {
  local s ms best='' best_ms=99999
  for s in www.kb.dk www.itu.dk lgde.alphavps.com lguk.alphavps.com lgbg.alphavps.com api.upcloud.com www.noris.de www.fau.de www.nuernberg.de; do
    usable "$s" || continue
    ms=$(curl -4 -so /dev/null -m 5 -w '%{time_namelookup} %{time_connect}' "https://$s/" | awk '{printf "%d", ($2-$1)*1000}') || continue
    if [ "$ms" -lt 5 ]; then echo "$s"; return; fi
    if [ "$ms" -lt $best_ms ]; then best=$s; best_ms=$ms; fi
  done
  echo "$best"
}

say "3/5 Keys"
[ $NEW = 1 ] && rm -f "$ETC/keys"
if [ -f "$ETC/keys" ]; then
  asked=$SITE; . "$ETC/keys"; SITE=${asked:-$SITE}
else
  SITE=${SITE:-$(find_site)}
  pair=$("$APP/xray" x25519)
  PRIVATE=$(awk '/^PrivateKey:/{print $2}' <<<"$pair"); PUBLIC=$(awk '/^Password/{print $NF}' <<<"$pair")
  enc=$("$APP/xray" vlessenc)
  DEC=$(grep -m1 '"decryption"' <<<"$enc" | cut -d'"' -f4); ENC=$(grep -m1 '"encryption"' <<<"$enc" | cut -d'"' -f4)
  ID=$("$APP/xray" uuid); SHORT=$(openssl rand -hex 8); URLPATH=$(openssl rand -hex 6)
  HPASS=$(openssl rand -hex 16); HMASK=$(openssl rand -hex 16); HPORT=$(shuf -i 20000-45000 -n 1)
fi
[ -n "$SITE" ] || die "no suitable site found, pass one with --site"
usable "$SITE" || die "$SITE cannot be used from this server (TLS 1.3 and a valid certificate are needed), pass another one with --site"
[ -n "$PRIVATE" ] && [ -n "$PUBLIC" ] && [ -n "$DEC" ] && [ -n "$ENC" ] && [ -n "$ID" ] || die "could not create keys"
( umask 077; for v in SITE PRIVATE PUBLIC DEC ENC ID SHORT URLPATH HPASS HMASK HPORT; do printf '%s=%q\n' "$v" "${!v}"; done > "$ETC/keys" )

if [ ! -f "$ETC/cert.pem" ] || [ $NEW = 1 ]; then
  openssl req -x509 -newkey ec -pkeyopt ec_paramgen_curve:prime256v1 -nodes -days 3650 -subj "/CN=$SITE" -addext "subjectAltName=DNS:$SITE" \
    -keyout "$ETC/key.pem" -out "$ETC/cert.pem" 2>/dev/null
fi
PIN=$(openssl x509 -in "$ETC/cert.pem" -noout -fingerprint -sha256 | cut -d= -f2 | tr -d : | tr A-F a-f)

cat > "$ETC/config.json" <<J
{
  "log": { "loglevel": "warning", "access": "none" },
  "inbounds": [
    {
      "tag": "main", "port": 443, "protocol": "vless",
      "settings": { "users": [{ "id": "$ID", "flow": "xtls-rprx-vision" }], "decryption": "$DEC" },
      "streamSettings": {
        "network": "xhttp", "xhttpSettings": { "path": "/$URLPATH", "mode": "auto" },
        "security": "reality",
        "realitySettings": { "target": "$SITE:443", "serverNames": ["$SITE"], "privateKey": "$PRIVATE", "shortIds": ["$SHORT"] }
      },
      "sniffing": { "enabled": true, "destOverride": ["http", "tls", "quic"], "routeOnly": true }
    },
    {
      "tag": "spare", "port": $HPORT, "protocol": "hysteria",
      "settings": { "version": 2, "users": [{ "auth": "$HPASS" }] },
      "streamSettings": {
        "network": "hysteria", "hysteriaSettings": { "version": 2 },
        "security": "tls",
        "tlsSettings": { "alpn": ["h3"], "certificates": [{ "certificateFile": "$ETC/cert.pem", "keyFile": "$ETC/key.pem" }] },
        "finalmask": { "udp": [{ "type": "salamander", "settings": { "password": "$HMASK" } }] }
      },
      "sniffing": { "enabled": true, "destOverride": ["http", "tls", "quic"], "routeOnly": true }
    }
  ],
  "outbounds": [
    { "tag": "out", "protocol": "freedom" },
    { "tag": "block", "protocol": "freedom", "settings": { "firewall": [{ "action": "block" }] } }
  ],
  "routing": {
    "rules": [
      { "ip": ["geoip:private"], "outboundTag": "block" },
      { "protocol": ["bittorrent"], "outboundTag": "block" },
      { "network": "tcp", "port": "25,465,587", "outboundTag": "block" }
    ]
  }
}
J
chown root:zs-server "$ETC"/{config.json,cert.pem,key.pem}; chmod 640 "$ETC"/{config.json,cert.pem,key.pem}

say "4/5 Starting"
cat > "$SYSCTL" <<'J'
net.core.default_qdisc = fq
net.ipv4.tcp_congestion_control = bbr
net.core.rmem_max = 16777216
net.core.wmem_max = 16777216
J
sysctl -q -p "$SYSCTL" 2>/dev/null || say "note: could not apply network tuning, continuing"
cat > "$UNIT" <<J
[Unit]
Description=Private exit for ZapretSwitch
After=network-online.target
Wants=network-online.target

[Service]
User=zs-server
ExecStart=$APP/xray run -c $ETC/config.json
Environment=XRAY_LOCATION_ASSET=$APP
Restart=always
RestartSec=3
LimitNOFILE=65536
AmbientCapabilities=CAP_NET_BIND_SERVICE
CapabilityBoundingSet=CAP_NET_BIND_SERVICE
NoNewPrivileges=yes
ProtectSystem=strict
ProtectHome=yes
PrivateTmp=yes
PrivateDevices=yes

[Install]
WantedBy=multi-user.target
J
XRAY_LOCATION_ASSET=$APP "$APP/xray" run -test -c "$ETC/config.json" >/dev/null || die "the configuration was rejected"
systemctl daemon-reload
systemctl enable -q zs-server
systemctl restart zs-server
for _ in 1 2 3 4 5 6 7 8 9 10; do
  sleep 0.5
  ss -Hltn 'sport = :443' | grep -q . && ss -Hlun "sport = :$HPORT" | grep -q . && UP=1 && break
done
if [ "${UP:-0}" != 1 ]; then journalctl -u zs-server -n 15 --no-pager >&2; die "the server program did not start (is another program using port 443?)"; fi
# Only when the server already runs a firewall. None is switched on here, so SSH access cannot be cut off.
if command -v ufw >/dev/null && ufw status | grep -q '^Status: active'; then ufw allow 443/tcp >/dev/null; ufw allow "$HPORT/udp" >/dev/null; fi

say "5/5 Public address"
[ -n "$IP" ] || IP=$(curl -4fsS -m 10 https://www.cloudflare.com/cdn-cgi/trace | awk -F= '/^ip=/{print $2}') || true
[[ "$IP" =~ ^[0-9]+(\.[0-9]+){3}$ ]] || die "could not find the public address, pass it with --ip"

XMUX='%7B%22xmux%22%3A%7B%22maxConcurrency%22%3A0%2C%22maxConnections%22%3A2%2C%22cMaxReuseTimes%22%3A0%2C%22hMaxRequestTimes%22%3A%22600-900%22%2C%22hMaxReusableSecs%22%3A%221800-3000%22%2C%22hKeepAlivePeriod%22%3A0%7D%7D'
( umask 077; cat > "$ETC/key.txt" <<J
vless://$ID@$IP:443?type=xhttp&security=reality&encryption=$ENC&flow=xtls-rprx-vision&sni=$SITE&fp=firefox&pbk=$PUBLIC&sid=$SHORT&path=%2F$URLPATH&mode=stream-one&extra=$XMUX#ZapretSwitch
hysteria2://$HPASS@$IP:$HPORT/?sni=$SITE&obfs=salamander&obfs-password=$HMASK&pinSHA256=$PIN&insecure=1#ZapretSwitch-spare
J
)
say ""
say "Done. The key is the next two lines. Copy both. Anyone who has them can use this server, so send them privately."
say "To see it again: sudo cat $ETC/key.txt"
say ""
cat "$ETC/key.txt"
