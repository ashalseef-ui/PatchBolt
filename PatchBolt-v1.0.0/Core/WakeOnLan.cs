// Wake-on-LAN: network card addresses are learned by Scan (or typed in) and used to switch a PC on
using System.Net.NetworkInformation;

static partial class WakeOnLan
{
    // Accepts AA:BB:CC:DD:EE:FF, AA-BB-..., aabb.ccdd.eeff or aabbccddeeff, several separated by commas
    public static string[] ParseMacs(string text) => (text ?? "").Split(new[] { ',', ';', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries)
        .Select(m => Regex.Replace(m.Trim(), "[:. -]", "").ToUpperInvariant())
        .Where(m => Regex.IsMatch(m, "^[0-9A-F]{12}$") && m != "000000000000" && m != "FFFFFFFFFFFF")
        .Select(m => string.Join(":", Enumerable.Range(0, 6).Select(i => m.Substring(i * 2, 2))))
        .Distinct().ToArray();

    // Six times FF, then the card's address sixteen times
    public static byte[] MagicPacket(string mac)
    {
        var address = Convert.FromHexString(mac.Replace(":", ""));
        var packet = new byte[102];
        Array.Fill(packet, (byte)0xFF, 0, 6);
        for (int i = 1; i <= 16; i++) address.CopyTo(packet, i * 6);
        return packet;
    }

    public static (string[] Macs, string[] Broadcasts) WakeInfo(string host)
    {
        var rows = Database.Sql("SELECT mac, broadcast FROM devices WHERE name=@p0", host).Rows;
        if (rows.Count == 0) return (Array.Empty<string>(), Array.Empty<string>());
        return (ParseMacs(rows[0][0].ToString()), rows[0][1].ToString().Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
    }

    public static void SetWakeInfo(string host, string mac, string broadcast)
    {
        Database.Sql("UPDATE devices SET mac=@p1, broadcast=@p2 WHERE name=@p0", host, mac, broadcast);
        Logger.Log(host, $"MAC address set by hand: {mac} broadcast: {broadcast}");
    }

    internal static string PreserveBroadcast(string current, string reported) =>
        string.IsNullOrWhiteSpace(reported) ? current ?? "" : reported.Trim();

    // Stores what the scan script reported; an empty answer keeps what is already saved
    internal static void SaveNetwork(string host, JsonElement o)
    {
        string Text(string key) => o.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
        var macs = ParseMacs(Text("mac"));
        if (macs.Length == 0) { Logger.Log(host, "Scan reported no network card address"); return; }
        var existing = WakeInfo(host).Broadcasts;
        var broadcast = PreserveBroadcast(existing.Length == 0 ? "" : string.Join(",", existing), Text("broadcast"));
        Database.Sql("UPDATE devices SET mac=@p1, broadcast=@p2 WHERE name=@p0", host, string.Join(",", macs), broadcast);
        Logger.Log(host, "Network card address saved: " + string.Join(",", macs) +
            (broadcast.Length == 0 ? " (existing broadcast preserved)" : "; broadcast: " + broadcast));
    }

    // Reachable means the file-sharing port answers, which is what every remote job needs
    public static async Task<bool> Reachable(string host, CancellationToken ct)
    {
        try
        {
            using var tcp = new TcpClient();
            await tcp.ConnectAsync(host, 445, ct).AsTask().WaitAsync(TimeSpan.FromSeconds(5), ct);
            return true;
        }
        catch (Exception ex) when (ex is SocketException or TimeoutException) { return false; }
    }

    // Broadcasts from every network card of this PC, plus the target's own subnet (needs routers that pass it on)
    public static void SendWake(string host)
    {
        var (macs, broadcasts) = WakeInfo(host);
        if (macs.Length == 0) throw new Exception("No MAC address saved for this device");
        var targets = broadcasts.Append("255.255.255.255").Distinct()
            .Select(b => IPAddress.TryParse(b, out var ip) && ip.AddressFamily == AddressFamily.InterNetwork ? ip : null).Where(ip => ip != null).ToList();
        var locals = NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(n => n.GetIPProperties().UnicastAddresses).Select(a => a.Address)
            .Where(a => a.AddressFamily == AddressFamily.InterNetwork).DefaultIfEmpty(IPAddress.Any).ToList();
        int sent = 0;
        foreach (var local in locals)
            try
            {
                using var udp = new UdpClient(new IPEndPoint(local, 0)) { EnableBroadcast = true };
                foreach (var target in targets)
                    foreach (var mac in macs)
                        foreach (var port in new[] { 9, 7 })
                        {
                            try { udp.Send(MagicPacket(mac), 102, new IPEndPoint(target, port)); sent++; }
                            catch (SocketException ex) { Logger.LogError(host, $"Wake packet to {target}:{port} from {local}", ex); }
                        }
            }
            catch (SocketException ex) { Logger.LogError(host, "Wake packet from " + local, ex); }
        if (sent == 0) throw new Exception("The wake-up packet could not be sent from this PC");
        Logger.Log(host, $"Wake-on-LAN sent ({sent} packets) for {string.Join(",", macs)}");
    }

    // Sends again every 30 seconds until the PC answers or the time is up
    public static async Task<bool> WakeAndWait(string host, TimeSpan limit, CancellationToken ct)
    {
        var end = DateTime.UtcNow + limit;
        var again = DateTime.MinValue;
        while (DateTime.UtcNow < end)
        {
            if (DateTime.UtcNow >= again) { SendWake(host); again = DateTime.UtcNow.AddSeconds(30); }
            await Task.Delay(5000, ct);
            if (await Reachable(host, ct))
            {
                await Task.Delay(TimeSpan.FromSeconds(20), ct);   // let Windows finish starting its services
                return true;
            }
        }
        return false;
    }
}
