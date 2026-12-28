$d = "$env:SystemRoot\PatchKit"
try {
  $lines = @(Get-Content "$d\relay.txt")
  $targets = @($lines[1].Split(',')) + '255.255.255.255'
  $udp = New-Object Net.Sockets.UdpClient
  $udp.EnableBroadcast = $true
  foreach ($mac in $lines[0].Split(',')) {
    $bytes = [byte[]]($mac.Split(':') | ForEach-Object { [Convert]::ToByte($_, 16) })
    $packet = [byte[]]((,255 * 6) + ($bytes * 16))
    foreach ($t in $targets) { foreach ($port in 7, 9) { [void]$udp.Send($packet, $packet.Length, $t, $port) } }
  }
  $udp.Close()
  $o = @{ ok = $true }
} catch { $o = @{ ok = $false; error = "$_" } }
ConvertTo-Json -InputObject $o | Set-Content "$d\relay.tmp" -Encoding UTF8
Move-Item "$d\relay.tmp" "$d\relay.json" -Force
