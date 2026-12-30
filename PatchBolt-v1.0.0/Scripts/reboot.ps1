$d = $PSScriptRoot
Write-KitLog 'started'
try {
  $pending = Test-RebootPending
  $lastBoot = ''
  try { $lastBoot = (Get-WmiObject Win32_OperatingSystem).LastBootUpTime } catch { }
  $o = @{ ok = $true; pending = [bool]$pending; lastBoot = "$lastBoot" }
} catch { $o = @{ ok = $false; error = "$_" }; Write-KitLog "failed: $_" }
Write-KitLog "finished, ok=$($o.ok), pending=$($o.pending)"
ConvertTo-Json -InputObject $o | Set-Content "$d\reboot.tmp" -Encoding UTF8
Move-Item "$d\reboot.tmp" "$d\reboot.json" -Force
