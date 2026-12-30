// One-page compliance report: the headline figure, then the PCs that need work, worst first
static partial class Reports
{
    public const int StaleDays = 14;
    public record PcRow(string Name, string Status, DateTime? LastScan, int Critical, int Important, int Other, string Note = "", string Eol = "");

    // The order is the order on the page
    public enum PcState { Failed, Eol, LifecycleReview, NotSeen, Missing, Restart, Compliant }

    public static PcState StateOf(PcRow p, DateTime now) =>
        p.Status.StartsWith(DeviceStatus.Failed) ? PcState.Failed
        : (p.Eol ?? "").Contains("ESU status not verified", StringComparison.OrdinalIgnoreCase) ? PcState.LifecycleReview
        : !string.IsNullOrWhiteSpace(p.Eol) || (p.Note ?? "").Contains("End of Service", StringComparison.OrdinalIgnoreCase) ? PcState.Eol
        : p.LastScan is not { } seen || (now - seen).TotalDays > StaleDays ? PcState.NotSeen
        : p.Status.Contains("eboot pending") ? PcState.Restart
        : p.Status == DeviceStatus.Compliant ? PcState.Compliant
        : PcState.Missing;

    static readonly Dictionary<PcState, (string Label, string Color)> Look = new()
    {
        [PcState.Failed] = ("Failed", "#b42318"), [PcState.Eol] = ("EOL / Unsupported", "#9333ea"), [PcState.LifecycleReview] = ("ESU / Lifecycle review", "#b54708"), [PcState.NotSeen] = ("Not seen", "#6b7280"),
        [PcState.Missing] = ("Updates needed", "#b54708"), [PcState.Restart] = ("Restart needed", "#175cd3"), [PcState.Compliant] = ("Compliant", "#067647")
    };

    public static string ComplianceHtml(List<PcRow> pcs, DateTime now)
    {
        var rows = pcs.Select(p => (Pc: p, State: StateOf(p, now))).OrderBy(r => r.State).ThenByDescending(r => r.Pc.Critical)
            .ThenByDescending(r => r.Pc.Important).ThenBy(r => r.Pc.Name, StringComparer.OrdinalIgnoreCase).ToList();
        int good = rows.Count(r => r.State == PcState.Compliant);
        int percent = pcs.Count == 0 ? 0 : good * 100 / pcs.Count;   // rounded down, so 100% means every PC
        var h = new StringBuilder($$"""
            <!doctype html><html lang="en"><head><meta charset="utf-8"><title>Patch compliance {{now:yyyy-MM-dd}}</title><style>
            body{font:14px Segoe UI,Arial,sans-serif;color:#111827;max-width:900px;margin:32px auto;padding:0 16px}
            h1{margin:0;font-size:22px}.muted{color:#6b7280}.big{font-size:56px;font-weight:700;margin:16px 0 0}
            .cards{display:flex;gap:8px;flex-wrap:wrap;margin:16px 0}.card{border:1px solid #e5e7eb;border-top:4px solid;border-radius:6px;padding:8px 16px;min-width:110px}
            .card b{display:block;font-size:24px}table{width:100%;border-collapse:collapse}th,td{text-align:left;padding:6px 8px;border-bottom:1px solid #e5e7eb}
            tr{break-inside:avoid}*{-webkit-print-color-adjust:exact;print-color-adjust:exact}
            </style></head><body><h1>Patch compliance</h1>
            <div class="muted">{{now:yyyy-MM-dd HH:mm}} · {{pcs.Count}} PC(s)</div>
            <div class="big">{{percent}}%</div>
            <div class="muted">{{good}} of {{pcs.Count}} PCs compliant: nothing reported missing, scanned in the last {{StaleDays}} days.</div>
            <div class="cards">
            """);
        foreach (var (state, look) in Look)
            h.Append($"<div class=\"card\" style=\"border-top-color:{look.Color}\"><b>{rows.Count(r => r.State == state)}</b>{look.Label}</div>");
        h.Append("</div><table><thead><tr><th>PC</th><th>State</th><th>Critical</th><th>Important</th><th>Other</th><th>Last scan</th><th>Note</th></tr></thead><tbody>");
        foreach (var (p, state) in rows)
            h.Append($"<tr><td>{WebUtility.HtmlEncode(p.Name)}</td><td style=\"color:{Look[state].Color};font-weight:600\">{Look[state].Label}</td>"
                + $"<td>{p.Critical}</td><td>{p.Important}</td><td>{p.Other}</td><td>{(p.LastScan is { } d ? d.ToString("yyyy-MM-dd HH:mm") : "Never")}</td>"
                + $"<td class=\"muted\">{WebUtility.HtmlEncode(string.IsNullOrWhiteSpace(p.Note) ? p.Eol ?? "" : p.Note)}</td></tr>");
        return h.Append("</tbody></table><p class=\"muted\">Update counts are from each PC's last successful scan.</p></body></html>").ToString();
    }

    public static void SaveCompliance(string file)
    {
        var rows = Database.Sql(@"SELECT d.name, IFNULL(d.status,''), IFNULL(d.lastscan,''),
            (SELECT COUNT(*) FROM patches p WHERE p.device=d.name AND p.severity='Critical'),
            (SELECT COUNT(*) FROM patches p WHERE p.device=d.name AND p.severity='Important'),
            (SELECT COUNT(*) FROM patches p WHERE p.device=d.name AND IFNULL(p.severity,'') NOT IN ('Critical','Important')),
            IFNULL(d.note,''), IFNULL(d.eol,'')
            FROM devices d").Rows.Cast<DataRow>().Select(r => new PcRow(r[0].ToString(), r[1].ToString(),
                DateTime.TryParse(r[2].ToString(), out var seen) ? seen : null, Convert.ToInt32(r[3]), Convert.ToInt32(r[4]), Convert.ToInt32(r[5]), r[6].ToString(), r[7].ToString())).ToList();
        File.WriteAllText(file, ComplianceHtml(rows, DateTime.Now), Encoding.UTF8);
    }
}
