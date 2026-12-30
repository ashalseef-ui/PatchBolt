$ErrorActionPreference = 'Stop'
$d = $PSScriptRoot
$inst = Join-Path (Split-Path $d -Parent) 'install'
function Write-KitLog($m) {
  try {
    $f = "$d\patchbolt.log"
    if ((Test-Path $f) -and (Get-Item $f).Length -gt 1MB) { Move-Item $f "$f.1" -Force }
    Add-Content $f "$(Get-Date -Format s)`tdeploy`t$m"
  } catch { }
}
Write-KitLog 'started'
$log = @(); $results = @(); $reboot = $false; $scheduled = $false; $failed = $false
# Runs one installer and reports what is running on the PC until it ends. It is never killed half way.
function Invoke-Installer($exe, $arguments, $label) {
  if ($arguments) { $p = Start-Process $exe $arguments -PassThru } else { $p = Start-Process $exe -PassThru }
  $null = $p.Handle   # without this the exit code is lost
  $name = ($exe -split '[\\/]')[-1]
  $watch = [Diagnostics.Stopwatch]::StartNew(); $warned = $false
  # Installers often hand over to child processes, so wait for those too
  $ids = @($p.Id)
  while ($true) {
    $done = $p.WaitForExit(5000)
    $all = @(Get-WmiObject Win32_Process -Property ProcessId, ParentProcessId, Name -ErrorAction SilentlyContinue)
    foreach ($x in $all) { if ($ids -contains $x.ParentProcessId -and $ids -notcontains $x.ProcessId) { $ids += $x.ProcessId } }
    $kids = @($all | Where-Object { $_.ProcessId -ne $p.Id -and $ids -contains $_.ProcessId })
    if ($done -and -not $kids) { break }
    if ($done) { Start-Sleep 5 }
    $min = [int][math]::Floor($watch.Elapsed.TotalMinutes)
    $line = "$label | $name (PID $($p.Id)) running $min min"
    if ($kids) { $line += " | child processes: $(@($kids | ForEach-Object { $_.Name } | Sort-Object -Unique) -join ', ')" }
    $others = @(Get-Process TiWorker, TrustedInstaller -ErrorAction SilentlyContinue | ForEach-Object { $_.ProcessName } | Sort-Object -Unique)
    if ($others) { $line += " | Windows servicing: $($others -join ', ')" }
    if ($min -ge 360) {
      Write-KitLog "$name exceeded 360 minutes; stopping wait without killing servicing"
      throw "$name stopped waiting after $min minutes (still running on PC). Check this PC manually."
    }
    if ($min -ge 45) {
      $line += ' | TAKING UNUSUALLY LONG, check this PC'
      if (-not $warned) { Write-KitLog "$name has run for $min minutes"; $warned = $true }
    }
    Set-Content "$d\progress.txt" $line -ErrorAction SilentlyContinue
  }
  return $p.ExitCode
}
# Silent switches differ between installer types
function Get-InstallerCommand($p, $file) {
  switch ([IO.Path]::GetExtension($file).ToLower()) {
    '.msu' { return 'wusa.exe', "`"$p`" /quiet /norestart" }
    '.cab' { return 'dism.exe', "/online /add-package /packagepath:`"$p`" /quiet /norestart" }
    '.msp' { return 'msiexec.exe', "/p `"$p`" /qn /norestart" }
  }
  $leaf = ($file -split '[\\/]')[-1].ToLower()
  if ($leaf -like 'windows-kb890830*') { return $p, '/q' }         # Malicious Software Removal Tool
  if ($leaf -like 'ndp*') { return $p, '/q /norestart' }           # .NET Framework installers
  if ($leaf -like 'mpam*' -or $leaf -like 'mpas*') { return $p, '' }   # Defender definitions are silent as they are
  return $p, '/quiet /norestart'
}
function Add-Result($title, $state, $detail) { $script:results += @{ title = $title; state = $state; detail = $detail } }
try {
  $os = Get-WmiObject Win32_OperatingSystem
  if ($os.ProductType -ne 1 -and -not (Test-Path "$d\allow-server.flag")) { throw 'This PC is a server. Scan it, then confirm SERVERS to change it' }
  $job = Get-Content "$d\job.json" -Raw | ConvertFrom-Json
  $n = 0; $total = @($job.items).Count; $blocked = $null
  foreach ($item in $job.items) {
    $n++
    $skip = $null
    if (Test-Path "$d\stop.flag") { $skip = 'stopped by user' }
    elseif ($item.title -match 'KB5001716') { $skip = 'WU EOS notification helper (not a standalone patch)' }
    elseif ($blocked) { $skip = "an earlier required update failed: $blocked" }
    else {
      $battery = $false
      try { $battery = @(Get-WmiObject -Namespace root\wmi -Class BatteryStatus -ErrorAction SilentlyContinue | Where-Object { -not $_.PowerOnline }).Count -gt 0 } catch { }
      if ($battery) { $skip = 'on battery' }
    }
    if ($skip) { $log += "SKIPPED ($skip)  $($item.title)"; Add-Result $item.title 'skipped' $skip; continue }
    $label = "Installing $n of ${total}: $($item.title)"
    Set-Content "$d\progress.txt" "$label | checking signature" -ErrorAction SilentlyContinue
    $code = 0
    try {
      $files = @($item.files)
      if ($files.Count -eq 0) { throw 'no package in repo' }
      foreach ($f in $files) {
        $sig = Get-AuthenticodeSignature "$inst\$f"
        if ($sig.Status -ne 'Valid' -or $sig.SignerCertificate.Subject -notmatch 'O=Microsoft') { throw "$f is not validly signed by Microsoft" }
      }
      # Windows 11 24H2 / Server 2025 checkpoint updates: DISM finds the earlier packages next to the last one
      $checkpoint = $files.Count -gt 1 -and [int]$os.BuildNumber -ge 26100 -and -not ($files | Where-Object { $_ -notlike '*.msu' })
      if ($checkpoint) { $files = @($files[-1]) }
      $restartNeeded = $false
      $applied = 0; $notApplicable = 0
      foreach ($f in $files) {
        $p = "$inst\$f"
        if ($checkpoint) { $exe = 'dism.exe'; $a = "/online /add-package /packagepath:`"$p`" /quiet /norestart" }
        else { $exe, $a = Get-InstallerCommand $p $f }
        Write-KitLog "running $exe $a"
        $code = Invoke-Installer $exe $a $label
        # Auto-retry transient 1618 ("another installation is already running") up to 2 times
        for ($try = 1; $try -le 2 -and $code -eq 1618 -and -not (Test-Path "$d\stop.flag"); $try++) {
          Write-KitLog "exit code 1618 (installer busy); retry $try of 2 in 60 s"
          Set-Content "$d\progress.txt" "$label | installer busy (1618), retry $try of 2 in 60 s" -ErrorAction SilentlyContinue
          Start-Sleep 60
          $code = Invoke-Installer $exe $a $label
        }
        if ($code -eq 3010 -or $code -eq 1641) { $reboot = $true; $restartNeeded = $true; $applied++ }
        elseif ($code -eq 0 -or $code -eq 2359302) { $applied++ }
        elseif ($code -eq -2145124329 -or $code -eq -2146498530) {
          # Multi-file updates (e.g. .NET 4.8 + 4.8.1): try remaining files instead of aborting
          $notApplicable++
          Write-KitLog "$f does not apply (code $code); checking remaining files"
        }
        else {
          $why = @{
            '-2147023293' = 'fatal error (0x80070643) — check Recovery partition space or run DISM /RestoreHealth'
            '-2146498270' = 'update failed (0x800f0922) — check disk/System Reserved space, VPN, or pending reboot'
            '-2146498529' = 'missing source files (0x800f081f) — component store corrupted, run DISM /RestoreHealth'
            '-2146498168' = 'component store corrupted (0x800f0988) — run DISM /RestoreHealth and sfc /scannow'
            '-2147024894' = 'file not found (0x80070002) — reset SoftwareDistribution/catroot2'
            '-2147024891' = 'access denied (0x80070005)'
            '-2147024809' = 'invalid parameter (0x80070057)'
            '-2147024784' = 'not enough disk space on the PC (0x80070070)'
            '1618' = 'another installation is already running, try again later'
            '112' = 'not enough disk space on the PC'
            '1603' = 'the installer hit a fatal error'
          }["$code"]
          throw "$f failed: $(if ($why) { $why } else { 'installer error' }) (code $code)" }
      }
      if ($applied -eq 0 -and $notApplicable -gt 0) {
        $log += "SKIPPED (does not apply)  $($item.title)"
        Add-Result $item.title 'skipped' 'does not apply to this PC'
        Write-KitLog "SKIPPED (does not apply) $($item.title)"
      } else {
        $detail = if ($restartNeeded) { 'restart needed' } else { 'installed' }
        if ($notApplicable -gt 0) { $detail += " ($notApplicable variant skipped: not applicable)" }
        $log += "OK      $($item.title)"
        Add-Result $item.title 'ok' $detail
        Write-KitLog "OK $($item.title)"
      }
    } catch {
      $detail = "$_"
      if ($item.title -match '(KB\d+)') {
        $kbId = $Matches[1].ToUpper()
        $existing = Get-HotFix -Id $kbId -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($existing) { $detail += " (already present: $($existing.HotFixID) installed $($existing.InstalledOn))" }
        else {
          $old = Get-HotFix -ErrorAction SilentlyContinue | Sort-Object InstalledOn -Descending | Select-Object -First 1
          if ($old) { $detail += " (latest existing hotfix: $($old.HotFixID) on $($old.InstalledOn))" }
        }
      }
      $log += "FAILED  $($item.title): $detail"; Add-Result $item.title 'failed' $detail; Write-KitLog "FAILED $($item.title): $detail"
      # "does not apply" is not a broken PC, so the rest may continue
      if ($item.required -and $code -ne -2145124329 -and $code -ne -2146498530) { $blocked = $item.title }
    }
  }
  if ($reboot -and $job.restart -and -not (Test-Path "$d\stop.flag")) {
    if ((Get-WmiObject Win32_OperatingSystem).ProductType -eq 1) {
      shutdown.exe /r /t 300 /c "Restarting in 5 minutes to finish updates"
      if ($LASTEXITCODE -eq 0) { $scheduled = $true } else { $failed = $true; $log += "FAILED  Windows refused the restart (code $LASTEXITCODE)" }
    } else { $log += 'NOTE    This is a server, so it was not restarted. Restart it by hand' }
  }
} catch { $failed = $true; $log += "FAILED  $_"; Write-KitLog "FAILED $_" }
Write-KitLog "finished, restart needed=$reboot"
Remove-Item $inst -Recurse -Force -ErrorAction SilentlyContinue
ConvertTo-Json -Depth 4 -InputObject @{ reboot = $reboot; scheduled = $scheduled; failed = $failed; log = @($log); results = @($results) } | Set-Content "$d\deploy.tmp" -Encoding UTF8
Move-Item "$d\deploy.tmp" "$d\deploy.json" -Force
