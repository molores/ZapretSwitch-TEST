param([string]$Exe, [string]$Root, [string]$Out, [string]$KeyFile)  # with -KeyFile: tests the foreign IP mode against that server
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing
Add-Type @'
using System; using System.Runtime.InteropServices;
public static class W { [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr dc, uint f);
 [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out R r); public struct R { public int L, T, Rt, B; } }
'@
$A = [Windows.Automation.AutomationElement]; $env:ZS_ROOT = $Root
function Id($id) { $win.FindFirst('Descendants', (New-Object Windows.Automation.PropertyCondition($A::AutomationIdProperty, $id))) }
function Text($id) { $e = Id $id; if ($e) { $e.Current.Name } }
function Shot($name) { Start-Sleep -Milliseconds 400; $r = New-Object W+R; [void][W]::GetWindowRect($h, [ref]$r); $b = New-Object Drawing.Bitmap(($r.Rt - $r.L), ($r.B - $r.T)); $g = [Drawing.Graphics]::FromImage($b); $dc = $g.GetHdc(); [void][W]::PrintWindow($h, $dc, 2); $g.ReleaseHdc($dc); $b.Save("$Out\$name.png"); $g.Dispose(); $b.Dispose() }
function Until([scriptblock]$t, $sec) { $w = [Diagnostics.Stopwatch]::StartNew(); while ($w.Elapsed.TotalSeconds -lt $sec) { if (& $t) { return $true }; Start-Sleep -Milliseconds 300 }; $false }
function Ok($c, $what) { "{0}  {1}" -f $(if ($c) { 'ok  ' } else { 'FAIL' }), $what }
function Click($id) { (Id $id).GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke() }
function Flip { (Id 'Switch').GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Toggle() }
$bin = "$Root\engine\bin"
function Xray { Get-Process xray -ErrorAction SilentlyContinue | ? Path -like "$Root*" }
function Mode($id) { (Id $id).GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select(); Start-Sleep -Milliseconds 300 }
function Key($text) { (Id 'KeyBox').GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue($text); Click 'KeySave'; Start-Sleep -Milliseconds 300 }
Remove-Item "$Root\config.json", "$Root\hosts.backup", "$Root\test-vpn", "$bin\stub.log" -ErrorAction SilentlyContinue
Set-Content "$Root\config.json" '{"Language":"en","Pins":{"www.instagram.com":"157.240.0.174","x.com":"6.6.6.6"}}'
Set-Content "$Root\test-hosts" '127.0.0.1 my-own-line'
$p = Start-Process $Exe -PassThru
try {
  [void](Until { $p.Refresh(); $p.MainWindowHandle -ne 0 } 15); $h = $p.MainWindowHandle; $win = $A::FromHandle($h)
  Ok ((Text 'StatusText') -in 'Off', 'Выключено') "starts switched off"; Shot '1-off'
  Ok ((Text 'StatusText') -eq 'Off' -and (Text 'DetailText') -notmatch '[а-я]') 'the first status is in the chosen language'
  $names = $win.FindAll('Descendants', [Windows.Automation.Condition]::TrueCondition) | % { $_.Current.Name }
  Ok ($names -contains 'Cloudflare human check') 'the Cloudflare row is shown'
  if ($KeyFile) {
    $key = Get-Content $KeyFile -Raw
    Mode 'ModeServer'; Ok ((Id 'KeyBox') -ne $null) 'foreign IP asks for the key'; Shot '6-key'
    Flip; Start-Sleep 1; Ok ((Text 'ErrorText') -and (Text 'StatusText') -in 'Off', 'Выключено') "without a key it stays off: $(Text 'ErrorText')"
    Key 'nonsense'; Ok ((Text 'KeyHint') -ne $null) 'a wrong key shows a hint'
    Key $key; Ok ((Id 'KeyBox') -eq $null -and (Text 'KeyServer')) "the key is accepted: $(Text 'KeyServer')"
    Flip; Ok (Until { (Text 'StatusText') -in 'On', 'Включено' } 40) 'connects'; Shot '7-server-on'
    Ok ((Text 'DetailText') -match '[A-Z]{2}, \d') 'shows which country sites see'
    Ok ((Xray) -and -not (Get-Process winws2 -ErrorAction SilentlyContinue)) 'only the server connection runs, not the bypass'
    Mode 'ModeFree'; Ok (Until { (Text 'StatusText') -in 'On', 'Включено' -and -not (Xray) } 40) 'switches to the bypass while on'
    $names = $win.FindAll('Descendants', [Windows.Automation.Condition]::TrueCondition) | % { $_.Current.Name }
    Ok (($names -match '^(Works|Работает)$').Count -ge 6) 'sites are checked again without the server'
    Mode 'ModeServer'; Ok (Until { (Text 'StatusText') -in 'On', 'Включено' -and (Xray) } 40) 'and back'
    Xray | Stop-Process -Force; Ok (Until { (Text 'StatusText') -in 'Off', 'Выключено' -and (Text 'ErrorText') } 15) "a lost connection is shown: $(Text 'ErrorText')"; Shot '8-lost'
    Click 'KeyChange'; Key ($key -replace '@[\d.]+:', '@127.0.0.1:')
    $w = [Diagnostics.Stopwatch]::StartNew(); Flip; Start-Sleep 1
    Ok (Until { (Text 'StatusText') -in 'Off', 'Выключено' -and (Text 'ErrorText') } 60) ("a dead server is reported after {0:0} s: {1}" -f $w.Elapsed.TotalSeconds, (Text 'ErrorText'))
    Ok (-not (Xray)) 'nothing is left running'
    return
  }
  New-Item "$bin\stub-noload" -ItemType File -Force | Out-Null
  Flip; Ok (Until { -not (Test-Path "$bin\stub-noload") -and (Get-Process winws2 -ErrorAction SilentlyContinue | ? Path -like "$bin*") } 10) 'switch starts the engine, also when Windows fails to load it once'; Shot '2-busy'
  Ok (Until { (Text 'StatusText') -in 'On', 'Включено' } 45) 'reaches On'; Shot '3-on'
  $net = New-Object Threading.EventWaitHandle $false, 'AutoReset', 'Local\ZapretSwitchTest.Network'
  function Starts { @(Get-Content "$bin\stub.log") }
  $n = (Starts).Count; [void]$net.Set(); Start-Sleep 2
  Ok ((Starts).Count -eq $n -and (Starts)[-1] -notmatch 'ifIdx') 'other network changes do not restart the engine'
  Set-Content "$Root\test-vpn" '21'; 1..4 | % { [void]$net.Set(); Start-Sleep -Milliseconds 150 }
  Ok (Until { (Starts)[-1] -match '^--wf-raw-filter=ifIdx != 21 --' } 10) 'a VPN that connects later is left alone'
  Ok ((Until { (Text 'StatusText') -in 'On', 'Включено' } 45) -and (Starts).Count -eq $n + 1) 'and the switch stays on after one restart'
  Remove-Item "$Root\test-vpn"; [void]$net.Set()
  Ok ((Until { (Starts)[-1] -notmatch 'ifIdx' } 10) -and (Until { (Text 'StatusText') -in 'On', 'Включено' } 45)) 'when the VPN disconnects, everything is covered again'
  $t = Get-Content "$Root\test-hosts"
  Ok ($t -contains '157.240.0.174 www.instagram.com') 'saved address is written to hosts'
  Ok (-not ($t -match '6.6.6.6')) 'an address outside the built-in list is ignored'
  Ok ((Get-Process tgproxy -ErrorAction SilentlyContinue) -ne $null) 'Telegram helper runs'
  (Id 'SiteBox').GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue('not a site'); Click 'AddButton'; Start-Sleep -Milliseconds 300
  Ok ((Id 'SiteHint') -ne $null) 'bad site shows a hint'
  (Id 'SiteBox').GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue('https://www.pinterest.com/x'); Click 'AddButton'; Start-Sleep -Milliseconds 300
  Ok ((Get-Content "$Root\engine\lists\list-general-user.txt") -contains 'pinterest.com') 'added site reaches the engine list'
  (Id 'SettingsBox').GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand(); Click 'LanguageButton'; Start-Sleep -Milliseconds 300; Shot '4-other-language'
  Flip; Ok (Until { (Text 'StatusText') -in 'Off', 'Выключено' } 20) 'switches off'
  Ok (-not (Get-Process winws2, tgproxy -ErrorAction SilentlyContinue)) 'no helper processes left'
  Ok ((Get-Content "$Root\test-hosts" -Raw).Trim() -eq '127.0.0.1 my-own-line') 'hosts file is back to the original'
  New-Item "$bin\stub-fail" -ItemType File -Force | Out-Null
  Flip; Ok (Until { (Text 'ErrorText') } 20) "engine failure is shown: $(Text 'ErrorText')"; Shot '5-error'
  Remove-Item "$bin\stub-fail"
  Flip; [void](Until { (Text 'StatusText') -in 'On', 'Включено' } 45)
  Stop-Process -Id $p.Id -Force; Start-Sleep 1
  Ok (-not (Get-Process winws2, tgproxy -ErrorAction SilentlyContinue)) 'a crash of the app also ends its helpers'
} finally { if (-not $p.HasExited) { Stop-Process -Id $p.Id -Force } }
