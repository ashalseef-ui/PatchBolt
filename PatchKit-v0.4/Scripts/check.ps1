$d = $PSScriptRoot
try {
  $disk = Get-WmiObject Win32_LogicalDisk -Filter "DeviceID='$env:SystemDrive'"
  $pending = (Test-Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending') -or
             (Test-Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired') -or
             (Test-Path 'HKLM:\SYSTEM\CurrentControlSet\Services\Netlogon\JoinDomain') -or
             [bool]((Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager' -Name PendingFileRenameOperations -ErrorAction SilentlyContinue).PendingFileRenameOperations)
  # desktops have no battery class, so they count as plugged in
  $battery = $false
  try { $battery = @(Get-WmiObject -Namespace root\wmi -Class BatteryStatus -ErrorAction SilentlyContinue | Where-Object { -not $_.PowerOnline }).Count -gt 0 } catch { }
  $o = @{ ok = $true; free = [long]$disk.FreeSpace; pending = [bool]$pending; battery = [bool]$battery }
} catch { $o = @{ ok = $false; error = "$_" } }
ConvertTo-Json -InputObject $o | Set-Content "$d\check.tmp" -Encoding UTF8
Move-Item "$d\check.tmp" "$d\check.json" -Force
