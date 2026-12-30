static partial class Reports
{
    public static string AuditFile => Path.Combine(App.Data, "audit.csv");
    static readonly object auditLock = new();

    // Quoted, and protected against spreadsheet formulas
    internal static string Csv(params object[] cells) => string.Join(",", cells.Select(c =>
    {
        var s = Convert.ToString(c) ?? "";
        // Spreadsheet apps may ignore leading whitespace/control characters before a formula.
        var first = s.TrimStart();
        if (first.Length > 0 && "=+-@".Contains(first[0])) s = "'" + s;
        return "\"" + s.Replace("\"", "\"\"") + "\"";
    }));

    // Kept through Remove device and Master clear all
    public static void Audit(string device, string action, string result, bool failed = false)
    {
        lock (auditLock)
        {
            if (!File.Exists(AuditFile)) File.WriteAllText(AuditFile, Csv("time", "authorised_by", "windows_user", "device", "action", "result") + Environment.NewLine, Encoding.UTF8);
            File.AppendAllText(AuditFile, Csv(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"), Session.User == "" ? Environment.UserName : Session.User, Environment.UserName,
                device, action, result.ReplaceLineEndings(" | ")) + Environment.NewLine);
        }
        Logger.Log(device, $"Audit: {action}: {result}", failed ? "ERROR" : "Info");
    }

    // If the start cannot be recorded, the work does not run
    public static async Task<JobResult> Audited(string device, string action, Func<Task<JobResult>> work)
    {
        Audit(device, action, "Started");
        JobResult result;
        try { result = await work(); }
        catch (Exception ex) { TryAudit(device, action, "FAILED " + ex.Message, true); throw; }
        return TryAudit(device, action, result.Text, result.State == JobState.Failed) ? result : result.Add(" (audit log could not be written)");
    }

    // After the work has run, a locked log file must not change its outcome
    static bool TryAudit(string device, string action, string result, bool failed)
    {
        try { Audit(device, action, result, failed); return true; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    public static void ExportMissing(string file, List<string> devices)
    {
        var rows = Database.Sql($@"SELECT p.device, COALESCE(NULLIF(p.severity,''),'Unspecified'), p.kb, p.title, ROUND(p.size/1073741824.0,3), d.lastscan, d.status, p.size
            FROM patches p JOIN devices d ON d.name=p.device WHERE p.device IN ({string.Join(",", devices.Select((_, i) => "@p" + i))})
            GROUP BY p.device, p.kb, p.title ORDER BY {Database.SeverityRank}, p.device", devices.ToArray<object>()).Rows;
        File.WriteAllLines(file, rows.Cast<DataRow>().Select(r => Csv(r.ItemArray[..^1].Append(Format.Size(r[r.ItemArray.Length - 1])).ToArray()))
            .Prepend(Csv("device", "severity", "kb", "title", "size_gb", "last_good_scan", "status", "size")), Encoding.UTF8);
    }
}
