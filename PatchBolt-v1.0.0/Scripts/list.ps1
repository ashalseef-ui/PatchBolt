$d = $PSScriptRoot
function Write-KitLog($m) {
  try {
    $f = "$d\patchbolt.log"
    if ((Test-Path $f) -and (Get-Item $f).Length -gt 1MB) { Move-Item $f "$f.1" -Force }
    Add-Content $f "$(Get-Date -Format s)`tlist`t$m"
  } catch { }
}
Write-KitLog 'started'
try {
  # Windows Update history holds the readable names and descriptions
  $names = @{}
  try {
    $q = (New-Object -ComObject Microsoft.Update.Session).CreateUpdateSearcher()
    $n = $q.GetTotalHistoryCount()
    if ($n -gt 0) {
      $take = [Math]::Min($n, 500)
      foreach ($h in $q.QueryHistory(0, $take)) {
        if ($h.Operation -eq 1 -and ($h.ResultCode -eq 2 -or $h.ResultCode -eq 3) -and $h.Title -match 'KB\d+') {
          $k = $Matches[0].ToUpper()
          if (-not $names.ContainsKey($k)) { $names[$k] = $h }
        }
      }
    }
  } catch { }
  $list = @(Get-HotFix | Sort-Object InstalledOn -Descending | ForEach-Object {
    $h = $names[$_.HotFixID]
    @{ kb = $_.HotFixID; type = "$($_.Description)"; date = $(if ($_.InstalledOn) { $_.InstalledOn.ToString('yyyy-MM-dd') } else { '' })
       name = $(if ($h) { "$($h.Title)" } else { "$($_.Description) ($($_.HotFixID))" })
       details = $(if ($h) { "$($h.Description)" } else { '' }); by = "$($_.InstalledBy)"
       link = $(if ($h -and $h.SupportUrl) { "$($h.SupportUrl)" } else { "https://support.microsoft.com/help/$($_.HotFixID -replace 'KB','')" }) } })
  $o = @{ ok = $true; items = $list }
} catch { $o = @{ ok = $false; error = "$_" }; Write-KitLog "failed: $_" }
Write-KitLog "finished, ok=$($o.ok)"
ConvertTo-Json -InputObject $o -Depth 4 | Set-Content "$d\list.tmp" -Encoding UTF8
Move-Item "$d\list.tmp" "$d\list.json" -Force
