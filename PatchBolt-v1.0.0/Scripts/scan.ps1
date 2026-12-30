$ErrorActionPreference = 'Stop'
$d = $PSScriptRoot
function Write-KitLog($m) {
  try {
    $f = "$d\patchbolt.log"
    if ((Test-Path $f) -and (Get-Item $f).Length -gt 1MB) { Move-Item $f "$f.1" -Force }
    Add-Content $f "$(Get-Date -Format s)`tscan`t$m"
  } catch { }
}
Write-KitLog 'started'
# Network cards, so this PC can be woken later (Wake-on-LAN) and subnet/IP shown
$macs = @(); $broadcasts = @(); $ips = @(); $subnets = @()
try {
  foreach ($nic in Get-WmiObject Win32_NetworkAdapter -Filter "PhysicalAdapter=TRUE AND NetEnabled=TRUE") {
    if (-not $nic.MACAddress) { continue }
    $macs += $nic.MACAddress
    $cfg = Get-WmiObject Win32_NetworkAdapterConfiguration -Filter "Index=$($nic.Index)"
    for ($i = 0; $i -lt @($cfg.IPAddress).Count; $i++) {
      if ($cfg.IPAddress[$i] -notmatch '^\d+\.\d+\.\d+\.\d+$') { continue }
      $ips += $cfg.IPAddress[$i]
      $ip = ([Net.IPAddress]::Parse($cfg.IPAddress[$i])).GetAddressBytes()
      $mask = ([Net.IPAddress]::Parse($cfg.IPSubnet[$i])).GetAddressBytes()
      $broadcasts += (0..3 | ForEach-Object { $ip[$_] -bor (255 - $mask[$_]) }) -join '.'
      $net = (0..3 | ForEach-Object { $ip[$_] -band $mask[$_] }) -join '.'
      $cidr = ($mask | ForEach-Object { [Convert]::ToString($_, 2).Replace('0', '').Length } | Measure-Object -Sum).Sum
      $subnets += "$net/$cidr"
    }
  }
} catch { Write-KitLog "network cards not read: $_" }
function Find-Updates {
  $session = New-Object -ComObject Microsoft.Update.Session
  $q = $session.CreateUpdateSearcher()
  if (Test-Path "$d\offline.flag") {
    $cab = Join-Path (Split-Path $d -Parent) 'wsusscn2.cab'
    if (-not (Test-Path $cab)) { throw 'wsusscn2.cab not found on PC' }
    $mgr = New-Object -ComObject Microsoft.Update.ServiceManager
    $svc = $mgr.AddScanPackageService('Offline Sync Service', $cab, 1)
    try {
      $q.ServerSelection = 3   # ssOthers (offline scan cab)
      $q.ServiceID = $svc.ServiceID
      $r = $q.Search("IsInstalled=0 and Type='Software'")
    } finally {
      try { $mgr.RemoveService($svc.ServiceID) } catch { }
      Remove-Item $cab -Force -ErrorAction SilentlyContinue
    }
  } else {
    $q.ServerSelection = 2   # Windows Update online
    $r = $q.Search("IsInstalled=0 and IsHidden=0 and Type='Software'")
  }
  if ($r.ResultCode -ne 2) { throw "Search incomplete, result code $($r.ResultCode)" }
  return $r
}
try {
  Start-Service wuauserv -ErrorAction SilentlyContinue
  try { $r = Find-Updates } catch { Write-KitLog "retrying search: $_"; Start-Sleep 30; $r = Find-Updates }
  $list = @(foreach ($u in $r.Updates) {
    @{ kb = (@($u.KBArticleIDs) | ForEach-Object { "KB$_" }) -join ','; title = $u.Title
       severity = "$($u.MsrcSeverity)" }
  })
  $win = Get-WmiObject Win32_OperatingSystem
  $o = @{ ok = $true; os = $win.Caption; build = "$($win.BuildNumber)"; updates = $list }
} catch { $o = @{ ok = $false; error = "$_" }; Write-KitLog "failed: $_" }
$o.pending = [bool]((Test-Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending') -or
  (Test-Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired') -or
  (Test-Path 'HKLM:\SYSTEM\CurrentControlSet\Services\Netlogon\JoinDomain'))
$o.mac = @($macs) -join ','
$o.broadcast = @($broadcasts | Select-Object -Unique) -join ','
$o.ip = @($ips | Select-Object -Unique) -join ', '
$o.subnet = @($subnets | Select-Object -Unique) -join ', '
try { $o.uuid = "$((Get-WmiObject Win32_ComputerSystemProduct).UUID)" } catch { $o.uuid = '' }
if (-not $o.uuid -or $o.uuid -match '^F+$|^0+$|^03000200-0400-0500-0006-000700080009$') {
  try { $o.uuid = "$((Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Cryptography' -ErrorAction SilentlyContinue).MachineGuid)" } catch { }
}
try { $o.loggeduser = "$((Get-WmiObject Win32_ComputerSystem).UserName)" } catch { $o.loggeduser = '' }
$o.computerName = "$env:COMPUTERNAME"
try { $o.domain = "$((Get-WmiObject Win32_ComputerSystem).Domain)" } catch { $o.domain = '' }
Write-KitLog "host=$env:COMPUTERNAME uuid=$($o.uuid) finished, ok=$($o.ok)"
ConvertTo-Json -InputObject $o -Depth 5 | Set-Content "$d\scan.tmp" -Encoding UTF8
Move-Item "$d\scan.tmp" "$d\scan.json" -Force
