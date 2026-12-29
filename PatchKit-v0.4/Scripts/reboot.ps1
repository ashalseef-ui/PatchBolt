$d = $PSScriptRoot
function Write-KitLog($m) {
  try {
    $f = "$d\patchbolt.log"
    if ((Test-Path $f) -and (Get-Item $f).Length -gt 1MB) { Move-Item $f "$f.1" -Force }
    Add-Content $f "$(Get-Date -Format s)`treboot`t$m"
  } catch { }
}
Write-KitLog 'started'
try {
  $pending = (Test-Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending') -or
             (Test-Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired') -or
             (Test-Path 'HKLM:\SYSTEM\CurrentControlSet\Services\Netlogon\JoinDomain') -or
             [bool]((Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager' -Name PendingFileRenameOperations -ErrorAction SilentlyContinue).PendingFileRenameOperations)
  $o = @{ ok = $true; pending = [bool]$pending }
} catch { $o = @{ ok = $false; error = "$_" }; Write-KitLog "failed: $_" }
Write-KitLog "finished, ok=$($o.ok), pending=$($o.pending)"
ConvertTo-Json -InputObject $o | Set-Content "$d\reboot.tmp" -Encoding UTF8
Move-Item "$d\reboot.tmp" "$d\reboot.json" -Force
