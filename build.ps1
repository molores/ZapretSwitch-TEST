# Builds ZapretSwitch-Setup.exe. Needs the .NET SDK, Git and Python 3.12. Downloads the bundled parts with deps.ps1.
param(
    [string]$Deps = "$PSScriptRoot\deps",                  # made by deps.ps1
    [string]$Out = $PSScriptRoot,
    [string]$Work = "$env:TEMP\zs-build",                 # short path: the engine cannot open very long ones
    [switch]$Test                                         # no administrator rights, for tests\setup.sh
)
$ErrorActionPreference = 'Stop'
& "$PSScriptRoot\deps.ps1" -Dir $Deps
$Zapret = "$Deps\zapret-discord-youtube"; $Telegram = "$Deps\tgproxy"; $Xray = "$Deps\xray"
$version = (Get-Content "$PSScriptRoot\VERSION").Trim()
$kind = if ($Test) { 'test' } else { 'release' }
$w = "$Work\$kind"
if (Test-Path $w) { Remove-Item $w -Recurse -Force }
$pay = "$w\payload"; $e = "$pay\engine"
foreach ($d in 'bin', 'lua', 'lists', 'strategies', 'telegram', 'server') { New-Item -ItemType Directory -Force "$e\$d" | Out-Null }
Copy-Item "$PSScriptRoot\src", "$PSScriptRoot\setup" $w -Recurse
Get-ChildItem "$w\src", "$w\setup" -Directory | Where-Object Name -in 'bin', 'obj' | Remove-Item -Recurse -Force

Copy-Item "$Zapret\bin\*" "$e\bin"
Copy-Item "$Zapret\lua\*" "$e\lua"
Copy-Item "$Zapret\general*.bat" "$e\strategies"
foreach ($f in 'list-general.txt', 'list-google.txt', 'ipset-exclude.txt') { Copy-Item "$Zapret\lists\$f" "$e\lists" }
Copy-Item "$Zapret\lists\list-exclude.txt" "$e\lists\list-exclude.base.txt"
Copy-Item "$Zapret\lists\ipset-all.txt.backup" "$e\lists\ipset-wide.txt"
Copy-Item "$PSScriptRoot\clouds.txt" "$e\lists"
Copy-Item "$Telegram\*" "$e\telegram" -Recurse
foreach ($f in 'xray.exe', 'wintun.dll', 'geoip.dat', 'geosite.dat') { Copy-Item "$Xray\$f" "$e\server" }
Copy-Item "$PSScriptRoot\licenses" $pay -Recurse
Copy-Item "$PSScriptRoot\LICENSE", "$PSScriptRoot\THIRD-PARTY.md" $pay
Copy-Item "$Deps\python-licenses.txt" "$pay\licenses\python.txt"
Copy-Item "$Xray\LICENSE" "$pay\licenses\xray.txt"
Copy-Item "$Xray\LICENSE-Wintun" "$pay\licenses\wintun.txt"

function Build($project, $folder, $more) {
    & dotnet build $project -c Release -o $folder "-p:TestBuild=$($Test.ToString().ToLower())" "-p:Version=$version" @more --nologo -v q
    if ($LASTEXITCODE) { throw "Build failed: $project" }
}
Build "$w\src\ZapretSwitch.csproj" "$w\app" @()
Copy-Item "$w\app\ZapretSwitch.exe", "$w\app\ZapretSwitch.exe.config" $pay
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory($pay, "$w\payload.zip", 'Optimal', $false)
Build "$w\setup\Setup.csproj" "$w\out" @("-p:Payload=$w\payload.zip")
$name = if ($Test) { 'ZapretSwitch-Setup.test.exe' } else { 'ZapretSwitch-Setup.exe' }
Copy-Item "$w\out\ZapretSwitch-Setup.exe" "$Out\$name"
Get-FileHash "$Out\$name" | Format-List Hash, Path
