// What happened to every update that was asked for, and whether a later scan agrees
static partial class OutcomeStore
{
    public const string Planned = "planned", InstalledOk = "ok", InstallFailed = "failed", Skipped = "skipped";
    internal const string Verified = "verified", Missing = "missing";

    // Called before a deploy starts, so a PC that is never reached is still reported
    public static void PlanOutcomes(IEnumerable<string> devices, ICollection<string> titles)
    {
        foreach (var device in devices)
        {
            Database.Sql("DELETE FROM outcome WHERE device=@p0", device);
            foreach (DataRow r in Database.Sql("SELECT kb, title FROM patches WHERE device=@p0", device).Rows)
                if (titles.Contains(r[1].ToString()))
                    Database.Sql("INSERT INTO outcome VALUES(@p0,@p1,@p2,@p3,'Not started','')", device, r[0], r[1], Planned);
        }
    }

    public static void SetOutcome(string device, string title, string install, string detail) =>
        Database.Sql("UPDATE outcome SET install=@p2, detail=@p3, checked='' WHERE device=@p0 AND title=@p1", device, title, install, detail);

    // Updates that never got an answer from the PC keep the reason why
    public static void SetUnfinished(string device, string detail) =>
        Database.Sql("UPDATE outcome SET detail=@p1 WHERE device=@p0 AND install=@p2", device, detail, Planned);

    public static DataTable Outcomes(string device) => Database.Sql("SELECT kb, title, install, detail, checked FROM outcome WHERE device=@p0", device);

    internal static string Describe(string install, string check, string detail) => (check, install) switch
    {
        (Verified, InstalledOk) => "Installed and verified",
        (Verified, _) => "No longer reported missing (this run: " + detail + ")",
        (Missing, InstalledOk) => "STILL MISSING although the installer reported success",
        (Missing, InstallFailed) => "FAILED, still missing: " + detail,
        (Missing, _) => "NOT INSTALLED, still missing: " + detail,
        (_, InstalledOk) => "Installed, not yet verified",
        (_, InstallFailed) => "FAILED, not yet verified: " + detail,
        _ => "NOT CONFIRMED: " + detail
    };

    // Updates left out make a PC incomplete. That is not a failed install, so the failure brake does not count it.
    public static JobResult WithLeftOut(JobResult result, string device)
    {
        var left = Outcomes(device).Rows.Cast<DataRow>().Where(r => (string)r["checked"] == Missing).Select(r => (string)r["title"]).ToList();
        return left.Count == 0 ? result : result.Add($"\nSKIPPED or not applied, verification still finds {left.Count} requested update(s) missing: {string.Join("; ", left)}", JobState.Incomplete);
    }
}
