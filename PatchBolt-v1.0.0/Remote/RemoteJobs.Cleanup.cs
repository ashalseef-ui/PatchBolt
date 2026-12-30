// A PC stays in the cleanup table from the moment files are sent until they are confirmed gone
static partial class RemoteJobs
{
    public static List<string> CleanupPending() => Database.Sql("SELECT device FROM cleanup ORDER BY device").Rows.Cast<DataRow>().Select(r => r[0].ToString()).ToList();

    public static async Task<JobResult> Cleanup(string host, CancellationToken ct)
    {
        if (!await WakeOnLan.Reachable(host, ct)) throw new TimeoutException("The PC is not reachable. Cleanup is still pending");
        var (share, ts) = ConnectRemote(host);
        FileStream held = null;
        try
        {
            var folder = Path.Combine(share, "PatchBolt");
            if (Directory.Exists(folder)) held = LockPc(folder);
            dynamic taskFolder = GetPatchBoltTaskFolder(ts, false);
            var ours = new List<string>();
            if (taskFolder != null)
                foreach (dynamic t in taskFolder.GetTasks(1))
                    if (IsOwnedPatchBoltTask(t))
                    {
                        if ((int)t.State == 4) return JobResult.Incomplete("SKIPPED cleanup: a PatchBolt job is still running on this PC. Try again later");
                        ours.Add((string)t.Name);
                    }
            if (taskFolder != null)
                foreach (var name in ours) taskFolder.DeleteTask(name, 0);
            if (HasOwnedTasks(ts))
                return JobResult.Incomplete("A PatchBolt-owned scheduled task is still registered. Remote files were retained; cleanup remains pending.");
            var mine = held; held = null;
            if (!await CollectAndClean(host, folder, null, mine)) throw new IOException("Some files could not be removed. Cleanup is still pending");
            return JobResult.Done("Cleaned up");
        }
        finally { held?.Dispose(); WNetCancelConnection2(share, 0, false); }
    }

    // Deliberate operator override: stops and deletes only verified PatchBolt-owned tasks in the dedicated scheduler folder.
    public static async Task<JobResult> ForceStop(string host, CancellationToken ct)
    {
        if (!await WakeOnLan.Reachable(host, ct)) throw new TimeoutException("The PC is not reachable.");
        var (share, ts) = ConnectRemote(host);
        FileStream held = null;
        try
        {
            // Take the lock before touching anything: if another console holds it, this throws and nothing is changed
            var folder = Path.Combine(share, "PatchBolt");
            if (Directory.Exists(folder)) held = LockPc(folder);
            dynamic taskFolder = GetPatchBoltTaskFolder(ts, false);
            int stopped = 0, removed = 0;
            var ours = new List<dynamic>();
            var problems = new List<string>();
            if (taskFolder != null)
                foreach (dynamic t in taskFolder.GetTasks(1))
                    if (IsOwnedPatchBoltTask(t)) ours.Add(t);
            foreach (var t in ours)
            {
                try
                {
                    if ((int)t.State == 4) { t.Stop(0); stopped++; }
                    taskFolder.DeleteTask((string)t.Name, 0); removed++;
                }
                catch (Exception ex) { Logger.LogError(host, "Could not stop or delete a PatchBolt-owned task", ex); problems.Add(ex.Message); }
            }
            if (problems.Count > 0)
            {
                Reports.Audit(host, "Force stop job", $"Failed: {problems.Count} task(s) not stopped or removed", failed: true);
                return JobResult.Failed($"FAILED to stop or delete {problems.Count} task(s), so no files were removed: {string.Join("; ", problems)}");
            }
            bool clean = !HasOwnedTasks(ts);
            if (!clean) return JobResult.Incomplete("A PatchBolt-owned scheduled task remains registered. Remote files were retained; cleanup remains pending.");
            if (held != null)
            {
                Database.Sql("INSERT OR IGNORE INTO cleanup VALUES(@p0)", host);
                var mine = held; held = null;
                clean = await CollectAndClean(host, folder, null, mine);
            }
            else Database.Sql("DELETE FROM cleanup WHERE device=@p0", host);
            var summary = $"Stopped {stopped} running task(s), removed {removed} task(s)";
            Reports.Audit(host, "Force stop job", clean ? summary : summary + ", files not removed", failed: !clean);
            if (!clean) return JobResult.Incomplete($"{summary}, but some files could not be removed. Cleanup is still pending.");
            return JobResult.Done($"{summary}. Check the PC and run Verify and rescan.");
        }
        finally { held?.Dispose(); WNetCancelConnection2(share, 0, false); }
    }
}
