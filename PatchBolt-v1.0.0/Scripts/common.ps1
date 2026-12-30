function Write-KitLog($m) {
  try {
    $f = Join-Path $PSScriptRoot 'patchbolt.log'
    if ((Test-Path $f) -and (Get-Item $f).Length -gt 1MB) { Move-Item $f "$f.1" -Force }
    Add-Content $f "$(Get-Date -Format s)`t$__pkJob`t$m"
  } catch { }
}
function Test-RebootPending {
  [bool]((Test-Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending') -or
    (Test-Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired') -or
    (Test-Path 'HKLM:\SYSTEM\CurrentControlSet\Services\Netlogon\JoinDomain'))
}
function Get-HardwareId {
  $id = ''
  try { $id = "$((Get-WmiObject Win32_ComputerSystemProduct).UUID)" } catch { }
  if (-not $id -or $id -match '^F+$|^0+$|^03000200-0400-0500-0006-000700080009$') {
    try { $id = "$((Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Cryptography' -ErrorAction SilentlyContinue).MachineGuid)" } catch { }
  }
  $id
}
