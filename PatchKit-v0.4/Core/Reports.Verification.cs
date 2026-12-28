// The final report: every requested update on every PC, and what was left out
static partial class Reports
{
    public record ReportLine(string Device, string Kb, string Title, string Result, bool Problem);

    public static (List<ReportLine> Lines, string Summary) Verification(List<string> devices)
    {
        var lines = new List<ReportLine>();
        int good = 0, leftOut = 0, unconfirmed = 0, none = 0;
        foreach (var device in devices)
        {
            var rows = OutcomeStore.Outcomes(device).Rows.Cast<DataRow>().ToList();
            var asked = rows.Select(r => (string)r["title"]).ToHashSet();
            foreach (var r in InstallOrder.Sort(rows, r => (string)r["title"]))
            {
                var check = (string)r["checked"];
                lines.Add(new(device, r["kb"].ToString(), (string)r["title"], OutcomeStore.Describe((string)r["install"], check, r["detail"].ToString()), check != OutcomeStore.Verified));
            }
            foreach (DataRow r in Database.Sql("SELECT kb, title FROM patches WHERE device=@p0", device).Rows)
                if (!asked.Contains((string)r["title"]))
                    lines.Add(new(device, r["kb"].ToString(), (string)r["title"], "Not selected, still listed as missing", false));
            if (rows.Count == 0) none++;
            else if (rows.Any(r => (string)r["checked"] == OutcomeStore.Missing)) leftOut++;
            else if (rows.Any(r => (string)r["checked"] != OutcomeStore.Verified)) unconfirmed++;
            else good++;
        }
        return (lines, $"Verification: {good} PC(s) fully verified, {leftOut} with updates left out, {unconfirmed} not yet verified"
            + (none > 0 ? $", {none} with nothing requested" : ""));
    }

    public static string SaveVerification(List<ReportLine> lines)
    {
        var dir = Path.Combine(App.Data, "reports");
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, $"verify-{DateTime.Now:yyyyMMdd-HHmmss}.csv");
        File.WriteAllLines(file, lines.Select(l => Csv(l.Device, l.Kb, l.Title, l.Result)).Prepend(Csv("device", "kb", "title", "result")), Encoding.UTF8);
        return file;
    }
}
