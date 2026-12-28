$d = "$env:SystemRoot\PatchKit"
$done = @(); $warn = @()
# old values go to patchkit.log, which is kept in repo\<PC name>, so they can be put back by hand
function Write-KitLog($m) { try { Add-Content "$d\patchkit.log" "$(Get-Date -Format s)`twake`t$m" } catch { } }
try {
  if ((Get-WmiObject Win32_OperatingSystem).ProductType -ne 1 -and -not (Test-Path "$d\allow-server.flag")) { throw 'This PC is a server. Scan it, then confirm SERVERS to change it' }
  Write-KitLog "before: HiberbootEnabled=$((Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager\Power' -ErrorAction SilentlyContinue).HiberbootEnabled)"
  Write-KitLog "before: devices that could wake the PC: $((powercfg.exe /devicequery wake_armed) -join '; ')"
  try { Set-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager\Power' HiberbootEnabled 0 -Type DWord -ErrorAction Stop; $done += 'Fast Startup off' }
  catch { $warn += "Fast Startup not changed: $_" }
  $nics = @(Get-NetAdapter -Physical -ErrorAction Stop | Where-Object { $_.PhysicalMediaType -eq '802.3' })
  if (-not $nics) { throw 'No wired network adapter found. Wake-on-LAN needs a cable' }
  foreach ($n in $nics) {
    $ok = $false
    # -NoRestart keeps the connection up; settings apply after the next restart
    foreach ($p in @(Get-NetAdapterAdvancedProperty -Name $n.Name -AllProperties -ErrorAction SilentlyContinue | Where-Object { @('*WakeOnMagicPacket','S5WakeOnLan','EnablePME') -contains $_.RegistryKeyword })) {
      Write-KitLog "before: $($n.Name) $($p.RegistryKeyword)=$($p.RegistryValue -join ',')"
      try { Set-NetAdapterAdvancedProperty -Name $n.Name -AllProperties -RegistryKeyword $p.RegistryKeyword -RegistryValue 1 -NoRestart -ErrorAction Stop; $ok = $true }
      catch { $warn += "$($n.Name) $($p.RegistryKeyword): $_" }
    }
    powercfg.exe /deviceenablewake "$($n.InterfaceDescription)" 2>&1 | Out-Null
    if ($LASTEXITCODE -eq 0) { $ok = $true }
    if ($ok) { $done += "wake enabled on $($n.Name)" } else { $warn += "$($n.Name) does not offer a wake setting" }
  }
  if (-not ($done -match 'wake enabled')) { throw ($warn -join '; ') }
  $pc = Get-WmiObject Win32_ComputerSystem
  $o = @{ ok = $true; summary = "$($done -join ', '). $($warn -join '; ') Restart once, and check Wake on LAN in the BIOS ($($pc.Manufacturer) $($pc.Model))" }
} catch { $o = @{ ok = $false; error = "$_" } }
ConvertTo-Json -InputObject $o | Set-Content "$d\wol.tmp" -Encoding UTF8
Move-Item "$d\wol.tmp" "$d\wol.json" -Force
