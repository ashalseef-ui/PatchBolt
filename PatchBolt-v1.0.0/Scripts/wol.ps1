# Deliberately read-only: PatchBolt must not change endpoint power or NIC settings.
$d = $PSScriptRoot
$o = @{ ok = $false; error = 'Persistent Wake-on-LAN configuration is disabled. Configure BIOS, Fast Startup and NIC wake settings through your approved endpoint-management process.' }
ConvertTo-Json -InputObject $o | Set-Content "$d\wol.tmp" -Encoding UTF8
Move-Item "$d\wol.tmp" "$d\wol.json" -Force
