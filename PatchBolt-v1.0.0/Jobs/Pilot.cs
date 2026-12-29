// Optional pilot ring: a few PCs go first, and the rest follow only if every one of them passes
static class Pilot
{
    // Passed only when nothing failed and a rescan confirms every requested update
    public static bool Passed(JobResult result, IReadOnlyCollection<string> checks) =>
        result != null && result.State != JobState.Failed && checks.Count > 0 && checks.All(c => c == OutcomeStore.Verified);

    public static List<string> NotPassed(IEnumerable<string> pilots, IReadOnlyDictionary<string, JobResult> results) =>
        pilots.Where(n => !Passed(results.GetValueOrDefault(n),
            OutcomeStore.Outcomes(n).Rows.Cast<DataRow>()
            // an update with no package is left out on every PC, so it says nothing about the pilot
            .Where(r => (string)r["detail"] != "no package in repo").Select(r => (string)r["checked"]).ToList())).ToList();
}
