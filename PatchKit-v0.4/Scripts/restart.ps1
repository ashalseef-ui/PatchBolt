$d = "$env:SystemRoot\PatchKit"
function Write-KitLog($m) {
  try {
    $f = "$d\patchkit.log"
    if ((Test-Path $f) -and (Get-Item $f).Length -gt 1MB) { Move-Item $f "$f.1" -Force }
    Add-Content $f "$(Get-Date -Format s)`trestart`t$m"
  } catch { }
}
Write-KitLog 'started'
try {
  $mode, $secs = -split (Get-Content "$d\restart.txt" -Raw)
  $secs = if ($secs) { [int]$secs } else { 60 }
  if ($mode -eq 'abort') { shutdown.exe /a }   # cancelling is always allowed
  elseif ($mode -eq 'restart') {
    if ((Get-WmiObject Win32_OperatingSystem).ProductType -ne 1 -and -not (Test-Path "$d\allow-server.flag")) { throw 'This PC is a server. Scan it, then confirm SERVERS to change it' }
    shutdown.exe /r /t $secs /c "Your administrator is restarting this PC in $secs seconds. Save your work."
  }
  else { throw 'Unknown restart request' }
  if ($LASTEXITCODE -ne 0) { throw "Windows refused the request (code $LASTEXITCODE)" }
  $o = @{ ok = $true }
} catch { $o = @{ ok = $false; error = "$_" }; Write-KitLog "failed: $_" }
ConvertTo-Json -InputObject $o | Set-Content "$d\restart.tmp" -Encoding UTF8
Move-Item "$d\restart.tmp" "$d\restart.json" -Force
