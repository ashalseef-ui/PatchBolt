$ErrorActionPreference = 'Stop'
$d = $PSScriptRoot
$inst = Join-Path (Split-Path $d -Parent) 'install'
function Write-KitLog($m) { try { Add-Content "$d\patchbolt.log" "$(Get-Date -Format s)`tmsi`t$m" } catch { } }
$raw = "$d\msi-install.log"; $token = ''; $status = 'failed'
try {
  if ((Get-WmiObject Win32_OperatingSystem).ProductType -ne 1 -and -not (Test-Path "$d\allow-server.flag")) { throw 'This PC is a server. Scan it, then confirm SERVERS to change it' }
  $job = Get-Content "$d\job.json" -Raw | ConvertFrom-Json
  Remove-Item "$d\job.json" -Force   # holds the token
  $token = $job.token
  $p = "$inst\$($job.file)"
  if ((Get-FileHash $p -Algorithm SHA256).Hash -ne $job.hash) { throw 'the copied file does not match the one you chose' }
  if ((Get-AuthenticodeSignature $p).Status -ne 'Valid') { throw 'the MSI is not validly signed' }
  $a = "/i `"$p`" /qn /norestart /l*v `"$raw`""
  if ($token) { $a += " SITE_TOKEN=`"$token`"" }
  if ($job.extra) { $a += " $($job.extra)" }
  $a += ' REBOOT=ReallySuppress'   # last, so nothing above can allow a restart
  Set-Content "$d\progress.txt" "Installing $($job.file)" -ErrorAction SilentlyContinue
  Write-KitLog "installing $($job.file)"
  $proc = Start-Process msiexec.exe $a -PassThru
  $null = $proc.Handle
  $watch = [Diagnostics.Stopwatch]::StartNew()
  $ids = @($proc.Id)
  while ($true) {
    $done = $proc.WaitForExit(5000)
    $all = @(Get-WmiObject Win32_Process -Property ProcessId, ParentProcessId, Name -ErrorAction SilentlyContinue)
    foreach ($x in $all) { if ($ids -contains $x.ParentProcessId -and $ids -notcontains $x.ProcessId) { $ids += $x.ProcessId } }
    $kids = @($all | Where-Object { $_.ProcessId -ne $proc.Id -and $ids -contains $_.ProcessId })
    if ($done -and -not $kids) { break }
    if ($done) { Start-Sleep 5 }
    $min = [int][math]::Floor($watch.Elapsed.TotalMinutes)
    $line = "Installing $($job.file) | msiexec.exe (PID $($proc.Id)) running $min min"
    if ($kids) { $line += " | child processes: $(@($kids | ForEach-Object { $_.Name } | Sort-Object -Unique) -join ', ')" }
    if ($min -ge 360) {
      Write-KitLog "$($job.file) exceeded 360 minutes; stopping wait without killing installer"
      throw "$($job.file) stopped waiting after $min minutes (still running on PC). Check this PC manually."
    }
    if ($min -ge 30) { $line += ' | TAKING UNUSUALLY LONG, check this PC' }
    Set-Content "$d\progress.txt" $line -ErrorAction SilentlyContinue
  }
  $code = $proc.ExitCode
  if ($code -eq 0) { $msg = 'Installed'; $status = 'ok' }
  elseif ($code -eq 3010 -or $code -eq 1641) { $msg = 'Installed. Reboot required'; $status = 'restart' }
  else {
    $why = @{ '1603' = 'fatal installer error'; '1618' = 'another installation is running'; '1619' = 'the package could not be opened'; '1638' = 'another version is already installed' }["$code"]
    $msg = "FAILED: $(if ($why) { $why } else { 'installer error' }) (code $code)"
  }
} catch { $msg = "FAILED: $_" }
# keep the installer log, with the token removed
try { if (Test-Path $raw) { Get-Content $raw | ForEach-Object { if ($token) { $_.Replace($token, '<token>') } else { $_ } } | Add-Content "$d\patchbolt.log" } } catch { }
Remove-Item $raw, $inst -Recurse -Force -ErrorAction SilentlyContinue
if ($token) { $msg = $msg.Replace($token, '<token>') }
Write-KitLog $msg
ConvertTo-Json -InputObject @{ message = $msg; status = $status } | Set-Content "$d\msi.tmp" -Encoding UTF8
Move-Item "$d\msi.tmp" "$d\msi.json" -Force
