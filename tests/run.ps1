# Builds a test version and runs the logic and installer checks. Installs nothing and needs no administrator rights.
param([switch]$Offline)                                   # skip the checks that open real sites
$ErrorActionPreference = 'Stop'
$w = "$env:TEMP\zs-build"
& "$PSScriptRoot\..\build.ps1" -Test -Out $w -Work $w
dotnet build "$PSScriptRoot\Tests.csproj" -c Release -o "$w\tests" --nologo -v q
if ($LASTEXITCODE) { throw 'Build failed: tests' }
$more = if ($Offline) { @('--offline') } else { @() }
& "$w\tests\Tests.exe" "$w\test\payload" @more; $logic = $LASTEXITCODE
& "$env:ProgramFiles\Git\bin\bash.exe" "$PSScriptRoot/setup.sh" "$w\ZapretSwitch-Setup.test.exe"; $setup = $LASTEXITCODE
if ($logic -or $setup) { throw 'Some checks failed' }
