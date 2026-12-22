#!/bin/bash
# usage: setup.sh <test-setup.exe>  Installs, upgrades and uninstalls inside a temporary folder.
[ -f "$1" ] || { echo "FAIL  installer not found: $1"; exit 1; }
export ZS_BOX="$(cygpath -w "$(mktemp -d)")"; B="$(cygpath -u "$ZS_BOX")"; I="$B/ZapretSwitch"
F=0; ok(){ if eval "$1"; then echo "ok    $2"; else echo "FAIL  $2"; F=1; fi; }
printf '127.0.0.1 mine\r\n# ZapretSwitch begin (removed when switched off)\r\n1.1.1.1 x.com\r\n# ZapretSwitch end\r\n' > "$B/hosts"
"$1"; ok '[ $? -eq 0 ]' "installs"
ok '[ -f "$I/ZapretSwitch.exe" ] && [ -f "$I/engine/bin/winws2.exe" ] && [ -f "$I/engine/telegram/tgproxy.exe" ] && [ -f "$I/engine/server/xray.exe" ]' "files are in place"
ok '[ "$(ls "$I"/engine/strategies/*.bat | wc -l)" = 24 ]' "24 strategies installed"
ok '[ -f "$B/desktop/ZapretSwitch.lnk" ] && [ -f "$B/start/ZapretSwitch.lnk" ]' "shortcuts created"
echo '{"Sites":["keep.me"]}' > "$I/config.json"; echo learned.com > "$I/engine/lists/list-auto.txt"; touch "$I/engine/strategies/general (OLD).bat"
"$1"
ok 'grep -q keep.me "$I/config.json" && grep -q learned.com "$I/engine/lists/list-auto.txt"' "upgrade keeps settings and learned sites"
ok '[ ! -f "$I/engine/strategies/general (OLD).bat" ]' "upgrade drops old strategies"
"$I/uninstall.exe" --uninstall; sleep 4
ok '[ ! -d "$I" ] && [ ! -f "$B/desktop/ZapretSwitch.lnk" ]' "uninstall removes files and shortcuts"
ok '[ "$(cat "$B/hosts")" = "$(printf "127.0.0.1 mine\r\n")" ]' "uninstall cleans the hosts file"
rm -rf "$B"; exit $F
