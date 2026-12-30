$ErrorActionPreference = 'Stop'
$d = $PSScriptRoot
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

# Read-only policy snapshot. Never changes GPO, registry, services, or update settings.
function Get-UpdatePolicy {
  $wuPath = 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate'
  $auPath = Join-Path $wuPath 'AU'
  $wu = Get-ItemProperty -LiteralPath $wuPath -ErrorAction SilentlyContinue
  $au = Get-ItemProperty -LiteralPath $auPath -ErrorAction SilentlyContinue
  $svc = Get-CimInstance Win32_Service -Filter "Name='wuauserv'" -ErrorAction Stop
  $start = $null
  try { $start = (Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Services\wuauserv' -ErrorAction Stop).Start } catch { }
  $identityName = 'unknown'
  $elevated = $false
  try {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    $identityName = $identity.Name
    $principal = New-Object Security.Principal.WindowsPrincipal($identity)
    $elevated = $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
  } catch { }
  $useWsus = ($null -ne $au.UseWUServer -and [int]$au.UseWUServer -eq 1)
  $accessDisabled = ($null -ne $wu.DisableWindowsUpdateAccess -and [int]$wu.DisableWindowsUpdateAccess -eq 1)
  $automaticUpdatesDisabled = ($null -ne $au.NoAutoUpdate -and [int]$au.NoAutoUpdate -eq 1)
  $blocked = ($accessDisabled -or $start -eq 4)
  $status = if ($blocked) { 'Restricted' } elseif ($useWsus) { 'Managed source configured' } elseif ($automaticUpdatesDisabled) { 'Automatic updates disabled' } else { 'No explicit restriction detected' }
  return @{
    status = $status
    policyKeyPresent = ($null -ne $wu -or $null -ne $au)
    useWsus = $useWsus
    wsusServer = if ($useWsus) { [string]$wu.WUServer } else { '' }
    disableWindowsUpdateAccess = if ($null -ne $wu.DisableWindowsUpdateAccess) { [int]$wu.DisableWindowsUpdateAccess } else { $null }
    noAutoUpdate = if ($null -ne $au.NoAutoUpdate) { [int]$au.NoAutoUpdate } else { $null }
    automaticUpdatesDisabled = $automaticUpdatesDisabled
    windowsUpdateAccessDisabled = $accessDisabled
    serviceState = [string]$svc.State
    serviceStartMode = [string]$svc.StartMode
    serviceStartValue = $start
    executionIdentity = $identityName
    executionTokenElevated = $elevated
    assessedAtUtc = [DateTime]::UtcNow.ToString('o')
    note = 'Read-only indicators only. Effective GPO, update-source reachability, and permission to install a specific update are not proven by this snapshot.'
  }
}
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
    # ssDefault (0) honors the endpoint's configured/default update service.
    # Do not force public Windows Update or override domain/WSUS policy.
    $q.ServerSelection = 0
    $r = $q.Search("IsInstalled=0 and IsHidden=0 and Type='Software'")
  }
  if ($r.ResultCode -ne 2) { throw "Search incomplete, result code $($r.ResultCode)" }
  return $r
}
try {
  $policy = Get-UpdatePolicy
  Write-KitLog ("update policy: " + (ConvertTo-Json -InputObject $policy -Compress -Depth 4))
  try { $r = Find-Updates } catch { Write-KitLog "retrying search: $_"; Start-Sleep 30; $r = Find-Updates }
  $list = @(foreach ($u in $r.Updates) {
    @{ kb = (@($u.KBArticleIDs) | ForEach-Object { "KB$_" }) -join ','; title = $u.Title
       severity = "$($u.MsrcSeverity)" }
  })
  $win = Get-WmiObject Win32_OperatingSystem
  $o = @{ ok = $true; os = $win.Caption; build = "$($win.BuildNumber)"; updates = $list; updatePolicy = $policy }
} catch {
  $o = @{ ok = $false; error = "$_"; updatePolicy = $policy }
  Write-KitLog "failed: $_"
}
$o.pending = Test-RebootPending
$o.mac = @($macs) -join ','
$o.broadcast = @($broadcasts | Select-Object -Unique) -join ','
$o.ip = @($ips | Select-Object -Unique) -join ', '
$o.subnet = @($subnets | Select-Object -Unique) -join ', '
$o.uuid = Get-HardwareId
try { $o.loggeduser = "$((Get-WmiObject Win32_ComputerSystem).UserName)" } catch { $o.loggeduser = '' }
$o.computerName = "$env:COMPUTERNAME"
try { $o.domain = "$((Get-WmiObject Win32_ComputerSystem).Domain)" } catch { $o.domain = '' }
Write-KitLog "host=$env:COMPUTERNAME uuid=$($o.uuid) finished, ok=$($o.ok)"
ConvertTo-Json -InputObject $o -Depth 5 | Set-Content "$d\scan.tmp" -Encoding UTF8
Move-Item "$d\scan.tmp" "$d\scan.json" -Force
