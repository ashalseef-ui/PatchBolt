// Servers and domain controllers are left alone unless the person types a confirmation for that one job.
// A device whose type is not known yet is treated as a server.
static partial class ServerGuard
{
    // Devices approved for the job that is running now. Empty the rest of the time.
    public static readonly HashSet<string> ServerOk = new(StringComparer.OrdinalIgnoreCase);

    public static bool IsServerType(string os, string role) =>
        string.IsNullOrWhiteSpace(os) || os.Contains("Server", StringComparison.OrdinalIgnoreCase)
        || os.Contains("multi-session", StringComparison.OrdinalIgnoreCase) || os.Contains("Virtual Desktops", StringComparison.OrdinalIgnoreCase)
        || role is "Domain controller" or "Member server";

    public static bool IsServer(string host)
    {
        var rows = Database.Sql("SELECT os, role FROM devices WHERE name=@p0", host).Rows;
        return rows.Count == 0 || IsServerType(rows[0][0].ToString(), rows[0][1].ToString());
    }
}
