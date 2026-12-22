# Downloads the exact versions of everything the app bundles into deps\ and builds the Telegram helper.
# Needs Git and Python 3.12. build.ps1 runs this by itself when deps\ is missing.
param([string]$Dir = "$PSScriptRoot\deps", [string]$Python = 'python')
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

$xrayVersion = '26.12.22'
$xrayHash = '911102B2E68F91E38C44A54081657C25C586A1F4119A809B68E24C2E382A369D'

function Check($what) { if ($LASTEXITCODE) { throw "$what failed with code $LASTEXITCODE" } }

# A commit id identifies the content, so a changed or replaced upstream repository cannot slip in.
function Get-Commit($name, $commit) {
    $d = "$Dir\$name"
    if (Test-Path "$d\.git\zs-$commit") { return }
    if (Test-Path $d) { Remove-Item $d -Recurse -Force }
    git init -q $d; Check 'git init'
    git -C $d config core.autocrlf false
    git -C $d fetch -q --depth 1 "https://github.com/Flowseal/$name.git" $commit; Check "Download of $name"
    git -C $d -c advice.detachedHead=false checkout -q FETCH_HEAD; Check 'git checkout'
    New-Item -ItemType File "$d\.git\zs-$commit" | Out-Null
}

New-Item -ItemType Directory -Force $Dir | Out-Null
Get-Commit 'zapret-discord-youtube' '25e5ea9d7ac0938bbfbce8e13537cb15f14d227e'
Get-Commit 'tg-ws-proxy' '22e3bb111c68856f873bd1514be59afadc07e605'

if (-not (Test-Path "$Dir\xray\xray.exe")) {
    $zip = "$Dir\xray-$xrayVersion.zip"
    Invoke-WebRequest -UseBasicParsing "https://github.com/XTLS/Xray-core/releases/download/v$xrayVersion/Xray-windows-64.zip" -OutFile $zip
    if ((Get-FileHash $zip).Hash -ne $xrayHash) { Remove-Item $zip; throw 'The Xray download does not match its known checksum' }
    Expand-Archive $zip "$Dir\xray" -Force
}

if (-not (Test-Path "$Dir\tgproxy\tgproxy.exe")) {
    $v = & $Python -c "import sys; print('%d.%d' % sys.version_info[:2])"; Check 'Python'
    if ($v -ne '3.12') { throw "Python 3.12 is needed, found $v. Pass another one with -Python" }
    & $Python -m venv "$Dir\venv"; Check 'venv'
    $py = "$Dir\venv\Scripts\python.exe"
    & $py -m pip install -q --disable-pip-version-check -r "$PSScriptRoot\telegram\requirements.txt"; Check 'pip'
    $b = "$Dir\tgbuild"
    if (Test-Path $b) { Remove-Item $b -Recurse -Force }
    New-Item -ItemType Directory $b | Out-Null
    Copy-Item "$Dir\tg-ws-proxy\proxy" $b -Recurse
    Copy-Item "$PSScriptRoot\telegram\tgproxy_entry.py", "$PSScriptRoot\telegram\tgproxy.spec" $b
    & $py -m PyInstaller --noconfirm --log-level ERROR --distpath $Dir --workpath "$b\work" "$b\tgproxy.spec"; Check 'PyInstaller'
    & $py "$PSScriptRoot\telegram\licenses.py" "$Dir\python-licenses.txt"; Check 'License list'
}
