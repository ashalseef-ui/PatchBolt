$ErrorActionPreference = 'Stop'
$d = $PSScriptRoot
function Write-KitLog($m) {
  try {
    $f = "$d\patchbolt.log"
    if ((Test-Path $f) -and (Get-Item $f).Length -gt 1MB) { Move-Item $f "$f.1" -Force }
    Add-Content $f "$(Get-Date -Format s)`tremove`t$m"
  } catch { }
}
Write-KitLog 'started'
try {
  if ((Get-WmiObject Win32_OperatingSystem).ProductType -ne 1 -and -not (Test-Path "$d\allow-server.flag")) { throw 'This PC is a server. Scan it, then confirm SERVERS to change it' }
  $kb = (Get-Content "$d\remove.txt" -Raw).Trim()
  if ($kb -notmatch '^KB\d+$') { throw 'Invalid KB number' }
  $code = (Start-Process wusa.exe "/uninstall /kb:$($kb.Substring(2)) /quiet /norestart" -Wait -PassThru).ExitCode
  if ($code -ne 0 -and $code -ne 3010) {
    $allPkgs = @(Get-WindowsPackage -Online)
    $pk = @($allPkgs | Where-Object { $_.PackageName -match "$kb(?!\d)" })
    if (-not $pk) {
      # Cumulative updates often use Package_for_RollupFix without the KB in PackageName; inspect package metadata
      $pk = @($allPkgs | Where-Object { "$($_.PackageName)" -like '*RollupFix*' } | ForEach-Object {
        $info = Get-WindowsPackage -Online -PackageName $_.PackageName -ErrorAction SilentlyContinue
        if ($info -and ("$($info.Description) $($info.DisplayName) $($info.SupportInformation)" -match "$kb(?!\d)")) { $_ }
      })
    }
    if (-not $pk) { throw "Cannot be removed (wusa exit code $code)" }
    $pk | ForEach-Object { Remove-WindowsPackage -Online -PackageName $_.PackageName -NoRestart | Out-Null }
    $left = @($pk | ForEach-Object { Get-WindowsPackage -Online -PackageName $_.PackageName -ErrorAction SilentlyContinue } | Where-Object { $_ -and "$($_.PackageState)" -eq 'Installed' })
    if ($left) { throw 'Windows did not remove the update' }
    $code = 3010
  }
  if ($code -eq 0 -and (Get-HotFix -Id $kb -ErrorAction SilentlyContinue)) { throw 'Windows did not remove the update' }
  $o = @{ ok = $true; reboot = ($code -eq 3010) }
} catch { $o = @{ ok = $false; error = "$_" }; Write-KitLog "failed: $_" }
Write-KitLog "finished $kb, ok=$($o.ok)"
ConvertTo-Json -InputObject $o | Set-Content "$d\remove.tmp" -Encoding UTF8
Move-Item "$d\remove.tmp" "$d\remove.json" -Force
