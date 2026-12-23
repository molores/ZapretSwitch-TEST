param([string]$Exe, [string]$Root, [string]$Out, [string]$KeyFile, [string]$WarpKey, [switch]$Blocked)  # with -KeyFile: tests the foreign IP mode against that server; with -WarpKey: tests Telegram through WARP with that key; with -Blocked too: as at a provider that blocks WireGuard
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing
Add-Type @'
using System; using System.Runtime.InteropServices;
public static class W { [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr dc, uint f);
 [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out R r); [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l); [DllImport("ntdll.dll")] public static extern int NtSuspendProcess(IntPtr h); public struct R { public int L, T, Rt, B; } }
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
function Warp { (Id 'WarpSwitch').GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern) }
function Skipped { @(Get-Content "$Root\engine\lists\ipset-exclude-user.txt") }
function Answer($button) {  # 1 = OK, 2 = Cancel in a Windows message box
  $by = New-Object Windows.Automation.PropertyCondition($A::ClassNameProperty, '#32770'); $script:box = $null
  [void](Until { $script:box = $win.FindFirst('Children', $by); $script:box } 5); if (-not $box) { return }
  [void][W]::PostMessage([IntPtr]$box.Current.NativeWindowHandle, 0x111, [IntPtr]$button, [IntPtr]::Zero)  # WM_COMMAND
  [void](Until { -not $win.FindFirst('Children', $by) } 5) }
function Key($text) { (Id 'KeyBox').GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue($text); Click 'KeySave'; Start-Sleep -Milliseconds 300 }
Remove-Item "$Root\config.json", "$Root\hosts.backup", "$Root\test-vpn", "$Root\test-russia", "$bin\stub.log" -ErrorAction SilentlyContinue
$warp = if ($WarpKey) { '"Warp":' + (Get-Content $WarpKey -Raw).Trim() + ',' }
if ($Blocked) {
  $warp = $warp -replace '("PrivateKey": *")[^"]*', '${1}AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAEA='  # WARP does not answer a key it does not know
  $relay = Start-Job {  # passes changes of the registration on to Cloudflare, but no new registrations
    $l = New-Object Net.Sockets.TcpListener([Net.IPAddress]::Loopback, 18199); $l.Start()
    while ($true) {
      while (-not $l.Pending()) { Start-Sleep -Milliseconds 50 }  # a job that waits inside AcceptTcpClient cannot be stopped
      $c = $l.AcceptTcpClient(); $s = $c.GetStream(); $b = New-Object byte[] 4096; $q = ''
      do { $n = $s.Read($b, 0, 4096); $q += [Text.Encoding]::ASCII.GetString($b, 0, $n) } while ($n -and $q -notmatch '\}')
      $a = if ($q -match '(?s)^PATCH /reg/(\S+) .*?(Authorization: Bearer \S+).*?(\{.*\})') { $matches[3] | & curl.exe -s -m 12 -X PATCH -A okhttp/4.12.0 -H 'CF-Client-Version: a-6.30-3596' -H 'Content-Type: application/json' -H $matches[2] --data-binary '@-' "https://api.cloudflareclient.com/v0a3596/reg/$($matches[1])" } else { '{}' }
      $r = [Text.Encoding]::ASCII.GetBytes("HTTP/1.1 200 OK`r`nContent-Length: $($a.Length)`r`nConnection: close`r`n`r`n$a"); $s.Write($r, 0, $r.Length); $c.Close()
    } }
}
Set-Content "$Root\config.json" ('{' + $warp + '"Language":"en","Pins":{"www.instagram.com":"157.240.0.174","x.com":"6.6.6.6"}}')
Set-Content "$Root\test-hosts" '127.0.0.1 my-own-line'
$before = @(Get-Content "$Root\log.txt" -ErrorAction SilentlyContinue).Count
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
  if ($Blocked) {
    function Lines { Get-Content "$Root\log.txt" -Encoding UTF8 | Select-Object -Skip $script:seen }
    $script:seen = 0; $script:seen = @(Lines).Count; $works = { (Text 'WarpState') -eq 'Works' }
    Flip; Ok (Until { (Text 'StatusText') -eq 'On' } 45) 'reaches On'
    $w = [Diagnostics.Stopwatch]::StartNew(); (Warp).Toggle(); Answer 1
    Ok ((Until $works 90) -and (Xray)) ('without WireGuard, Telegram answers through MASQUE after {0:0} s' -f $w.Elapsed.TotalSeconds)
    Ok (@((Lines) -match 'WireGuard, disguise .*: 0 of 6 connect').Count -eq 5 -and (Lines) -match 'changed to MASQUE' -and (Lines) -match 'through WARP h[23] .*: works') 'and the log tells it'
    $old = (Xray).Id; Stop-Process -Id $old -Force; $w.Restart()
    Ok (Until { (Xray) -and (Xray).Id -ne $old -and (& $works) } 40) ('a tunnel that ends is opened again after {0:0} s' -f $w.Elapsed.TotalSeconds)
    (Warp).Toggle(); [void](Until { -not (Text 'WarpState') } 15); Set-Content "$Root\test-silent" ''; $w.Restart(); (Warp).Toggle(); Answer 1
    Ok ((Until { (Text 'WarpState') -eq 'Not opening' } 200) -and (Text 'ErrorText') -match 'WARP connected.*: [A-Z]{3}\)') ("Telegram that is blocked behind WARP is told apart after {0:0} s: {1}" -f $w.Elapsed.TotalSeconds, (Text 'ErrorText')); Shot '13-warp-silent'
    Remove-Item "$Root\test-silent"; (Warp).Toggle(); Ok ((Until { -not (Text 'WarpState') -and -not (Text 'ErrorText') } 10) -and -not (Xray)) 'switching it off clears the message'
    Lines | ? { $_ -match 'WARP' }
    return
  }
  if ($WarpKey) {
    $works = { (Text 'WarpState') -eq 'Works' }
    Flip; Ok (Until { (Text 'StatusText') -eq 'On' } 45) 'reaches On'
    Ok ((Warp).Current.ToggleState -eq 'Off' -and -not (Xray) -and (Skipped).Count -eq 1) 'Telegram without a proxy is off by default'
    (Warp).Toggle(); Answer 1
    Ok (Until { (Text 'WarpState') -eq 'Connecting…' } 5) 'the row shows that it is connecting'; Shot '10-warp-connecting'
    Ok ((Until $works 60) -and (Xray)) 'Telegram answers through WARP'; Shot '11-warp'
    Ok ((Text 'StatusText') -eq 'On' -and (Text 'IpNote') -match 'WARP' -and (Skipped).Count -gt 15) 'the main switch stays on, and the bypass leaves the tunnel alone'
    $old = (Xray).Id; Stop-Process -Id $old -Force
    Ok ((Until { (Xray) -and (Xray).Id -ne $old -and (& $works) } 60)) 'a tunnel that ends is opened again'
    $old = (Xray).Id; [void][W]::NtSuspendProcess((Xray).Handle)  # as when the provider starts to block it
    Ok ((Until { (Xray) -and (Xray).Id -ne $old -and (& $works) } 75)) 'a tunnel that stops answering is replaced'
    $net = New-Object Threading.EventWaitHandle $false, 'AutoReset', 'Local\ZapretSwitchTest.Network'
    Set-Content "$Root\test-vpn" '21'; [void]$net.Set()
    Ok ((Until { -not (Xray) } 15) -and (Until { (Text 'StatusText') -eq 'On' -and (& $works) } 60) -and -not (Xray)) 'with a VPN that opens Telegram, WARP is not used'
    Remove-Item "$Root\test-vpn"; [void]$net.Set()
    Ok ((Until { (Xray) } 60) -and (Until $works 60)) 'and is used again when the VPN is off'
    (Warp).Toggle(); Ok ((Until { -not (Xray) -and -not (Text 'WarpState') } 15) -and (Skipped).Count -eq 1 -and (Get-Process tgproxy -ErrorAction SilentlyContinue)) 'switching it off closes the tunnel and keeps the proxy'
    (Warp).Toggle(); Answer 1; [void](Until { (Text 'WarpState') -eq 'Connecting…' } 5); Flip
    Ok ((Until { (Text 'StatusText') -eq 'Off' } 15) -and -not (Xray)) 'the main switch turns off while WARP is still connecting'
    Flip; Ok ((Until $works 90) -and (Xray)) 'next time it connects by itself'
    Flip; Ok ((Until { (Text 'StatusText') -eq 'Off' } 20) -and -not (Xray) -and -not (Get-Process tgproxy, winws2 -ErrorAction SilentlyContinue)) 'nothing is left running'
    return
  }
  New-Item "$bin\stub-noload" -ItemType File -Force | Out-Null
  Flip; Ok (Until { -not (Test-Path "$bin\stub-noload") -and (Get-Process winws2 -ErrorAction SilentlyContinue | ? Path -like "$bin*") } 10) 'switch starts the engine, also when Windows fails to load it once'; Shot '2-busy'
  Ok (Until { (Text 'StatusText') -in 'On', 'Включено' } 45) 'reaches On'; Shot '3-on'
  $list = "$Root\engine\lists\ipset-all.txt"; $cfg = { (Get-Content "$Root\config.json" -Raw | ConvertFrom-Json).Clouds }
  function Row($name) { $e = @($win.FindAll('Descendants', [Windows.Automation.Condition]::TrueCondition) | % { $_.Current.Name }); $i = [array]::IndexOf($e, $name); if ($i -ge 0) { $e[$i + 1] } }
  Ok ((Until { (Row 'Other sites (cloud networks)') -eq 'Works' } 45) -and @(Get-Content $list).Count -eq 1) 'cloud services that open are left alone'
  Set-Content "$Root\test-clouds" 'Hetzner', 'Akamai', '!OVH'; Click 'RecheckButton'
  Ok ((Until { (Row 'Other sites (cloud networks)') -eq 'Partly works' } 60) -and (((& $cfg) | Sort-Object) -join ',') -eq 'Akamai,Hetzner') "those that open with the bypass get it: $((& $cfg) -join ', ')"
  Ok (@(Get-Content $list).Count -gt 1000 -and (Get-Content $list) -contains '78.46.0.0/15') 'and only their addresses are on the list'; Shot '16-clouds'
  Ok ((Until { (Row 'TikTok') -eq 'Works' } 45) -and -not ((Get-Content "$Root\engine\lists\list-exclude.txt") -contains 'tiktok.com')) 'TikTok opens and is left alone'
  Set-Content "$Root\test-tiktok" 'direct'; Click 'RecheckButton'
  Ok ((Until { (Get-Content "$Root\config.json" -Raw | ConvertFrom-Json).TikTok -eq 'direct' } 60) -and (Until { (Row 'TikTok') -eq 'Works' } 20) -and (Get-Content "$Root\engine\lists\list-exclude.txt") -contains 'tiktok.com') 'when the bypass breaks TikTok, it goes around the bypass'
  Set-Content "$Root\test-tiktok" 'bypass'; Click 'RecheckButton'
  Ok ((Until { (Get-Content "$Root\config.json" -Raw | ConvertFrom-Json).TikTok -eq 'bypass' } 60) -and (Until { (Row 'TikTok') -eq 'Works' } 20) -and (Get-Content "$Root\engine\lists\list-general-user.txt") -contains 'tiktok.com') 'when it needs the bypass, it gets it'
  Set-Content "$Root\test-tiktok" 'none'; Click 'RecheckButton'
  Ok ((Until { (Row 'TikTok') -eq 'Not opening' } 60)) 'and the window says so when nothing opens it'; Shot '17-tiktok'
  Remove-Item "$Root\test-tiktok"; Remove-Item "$Root\test-clouds"; [void](Until { (Text 'StatusText') -in 'On', 'Включено' } 45)
  $net = New-Object Threading.EventWaitHandle $false, 'AutoReset', 'Local\ZapretSwitchTest.Network'
  function Starts { @(Get-Content "$bin\stub.log") }
  $n = (Starts).Count; [void]$net.Set(); Start-Sleep 2
  Ok ((Starts).Count -eq $n -and (Starts)[-1] -notmatch 'ifIdx') 'other network changes do not restart the engine'
  $tests = @(Get-Content "$Root\log.txt" -Encoding UTF8 | Select-Object -Skip $before | ? { $_ -match 'Tested ' })
  Ok ($tests.Count -eq 1 -and $tests[0] -match 'Tested ALT9: ') "a new PC starts with ALT9: $tests"
  $before = @(Get-Content "$Root\log.txt").Count; Flip; [void](Until { (Text 'StatusText') -eq 'Off' } 20); Set-Content "$Root\test-offline" ''; Flip
  Ok (Until { (Text 'StatusText') -eq 'Waiting for the internet…' } 10) 'without the internet it waits'; Shot '14-offline'
  Ok ((Until { (Text 'StatusText') -eq 'On' } 20) -and (Text 'ErrorText') -match 'no internet') "and says so: $(Text 'ErrorText')"
  Remove-Item "$Root\test-offline"
  Ok (Until { -not (Text 'ErrorText') -and (Text 'StatusText') -eq 'On' -and @($win.FindAll('Descendants', [Windows.Automation.Condition]::TrueCondition) | ? { $_.Current.Name -eq 'Works' }).Count -ge 6 } 40) 'when it is back, the sites are checked again'
  Ok (-not (Get-Content "$Root\log.txt" -Encoding UTF8 | Select-Object -Skip $before | ? { $_ -match 'Tested ' })) 'and the method was not changed'
  Ok (@(Get-Content "$Root\log.txt" -Encoding UTF8 | Select-Object -Skip $before | ? { $_ -match 'Line: |Internet without the bypass: \d|Internet with ALT9: \d' }).Count -ge 3) 'the log tells how good the line is, without and with the bypass'
  Flip; [void](Until { (Text 'StatusText') -eq 'Off' } 20); Set-Content "$Root\test-breaks" 'ALT9'; $before = @(Get-Content "$Root\log.txt").Count; Flip
  Ok (Until { (Text 'StatusText') -eq 'On' } 45) 'a method that breaks the connection is not taken for a missing one'
  $new = @(Get-Content "$Root\log.txt" -Encoding UTF8 | Select-Object -Skip $before)
  Ok (($new -match 'Internet with ALT9: stops') -and ($new -match 'Tested ALT14: ') -and -not (Text 'ErrorText') -and (Get-Content "$Root\config.json" -Raw) -match 'ALT14') 'and the app changes to the next method'
  Flip; [void](Until { (Text 'StatusText') -eq 'Off' } 20); Set-Content "$Root\test-breaks" 'all'; Flip
  Ok ((Until { (Text 'ErrorText') -match 'With the bypass, the internet stops' } 60) -and (Text 'StatusText') -eq 'Off' -and -not (Get-Process winws2 -ErrorAction SilentlyContinue)) "when all methods break it, the bypass goes off: $(Text 'ErrorText')"; Shot '15-breaks'
  Remove-Item "$Root\test-breaks"; Flip; [void](Until { (Text 'StatusText') -eq 'On' } 45)
  $n = (Starts).Count
  Set-Content "$Root\test-vpn" '21'; 1..4 | % { [void]$net.Set(); Start-Sleep -Milliseconds 150 }
  Ok (Until { (Starts)[-1] -match '^--wf-raw-filter=ifIdx != 21 --' } 10) 'a VPN that connects later is left alone'
  Ok ((Until { (Text 'StatusText') -in 'On', 'Включено' } 45) -and (Starts).Count -eq $n + 1) 'and the switch stays on after one restart'
  Remove-Item "$Root\test-vpn"; [void]$net.Set()
  Ok ((Until { (Starts)[-1] -notmatch 'ifIdx' } 10) -and (Until { (Text 'StatusText') -in 'On', 'Включено' } 45)) 'when the VPN disconnects, everything is covered again'
  function Gpt { (Id 'ChatGptSwitch').GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern) }
  function Pinned { @(Get-Content "$Root\test-hosts") -match ' chatgpt\.com$' }
  function Listed { (Get-Content "$Root\engine\lists\list-general-user.txt") -contains 'chatgpt.com' }
  function Settled { Until { (Text 'StatusText') -in 'On', 'Включено' } 30 }
  Set-Content "$Root\test-russia" ''; $n = (Starts).Count
  Ok ((Gpt).Current.ToggleState -eq 'Off' -and -not (Listed) -and -not (Pinned)) 'ChatGPT without VPN is off by default'
  (Gpt).Toggle(); Answer 2; Start-Sleep -Milliseconds 500
  Ok ((Gpt).Current.ToggleState -eq 'Off' -and -not (Listed)) 'Cancel in the question leaves it off'
  (Gpt).Toggle(); Answer 1
  Ok ((Until { Pinned } 30) -and (Settled) -and (Listed)) "ChatGPT goes through a server: $(Pinned)"; Shot '9-chatgpt'
  Ok ((Text 'ChatGptState') -in 'Works', 'Работает') "and the row shows: $(Text 'ChatGptState')"
  Set-Content "$Root\test-vpn" '21'; Remove-Item "$Root\test-russia"; [void]$net.Set()
  Ok ((Until { (Starts).Count -gt $n } 10) -and (Settled) -and -not (Pinned) -and (Text 'ChatGptState') -in 'Works', 'Работает') 'with a VPN on, ChatGPT no longer goes through that server'
  Remove-Item "$Root\test-vpn"; Set-Content "$Root\test-russia" ''; [void]$net.Set()
  Ok ((Until { Pinned } 45) -and (Settled)) 'and does again when the VPN is off'
  (Gpt).Toggle()
  Ok ((Until { -not (Pinned) } 15) -and (Settled) -and -not (Listed) -and -not (Text 'ChatGptState')) 'switching it off removes everything'
  (Warp).Toggle(); Answer 2; Start-Sleep -Milliseconds 500
  Ok ((Warp).Current.ToggleState -eq 'Off' -and (Skipped).Count -eq 1) 'Cancel leaves Telegram without a proxy off'
  (Warp).Toggle(); Answer 1  # in a test build nothing gives out WARP keys, as when the provider blocks it
  Ok ((Until { (Text 'WarpState') -eq 'Not opening' } 40) -and (Text 'ErrorText') -match 'WARP' -and (Text 'StatusText') -eq 'On') "blocked WARP is reported: $(Text 'ErrorText')"; Shot '12-warp-blocked'
  (Warp).Toggle(); Ok ((Until { -not (Text 'WarpState') -and -not (Text 'ErrorText') } 10) -and (Skipped).Count -eq 1) 'switching it off clears the message'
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
} finally { if (-not $p.HasExited) { Stop-Process -Id $p.Id -Force }; if ($relay) { Remove-Job $relay -Force }; Remove-Item "$Root\test-silent", "$Root\test-offline", "$Root\test-breaks", "$Root\test-clouds", "$Root\test-tiktok" -ErrorAction SilentlyContinue }
