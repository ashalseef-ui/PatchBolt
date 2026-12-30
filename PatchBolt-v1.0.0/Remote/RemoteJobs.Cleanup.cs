// A PC stays in the cleanup table from the moment files are sent until they are confirmed gone
static partial class RemoteJobs
{
    public static List<string> CleanupPending() => Database.Sql("SELECT device FROM cleanup ORDER BY device").Rows.Cast<DataRow>().Select(r => r[0].ToString()).ToList();

    public static async Task<JobResult> Cleanup(string host, CancellationToken ct)
    {
        if (!await WakeOnLan.Reachable(host, ct)) throw new TimeoutException("The PC is not reachable. Cleanup is still pending");
        var share = $@"\\{host}\ADMIN$";
        int rc = WNetAddConnection2(new NetResource { Remote = share }, Session.User == "" ? null : Session.Pass, Session.User == "" ? null : Session.User, 0);
        if (rc == 1219) throw new Exception($"Windows already has a connection to {host} with different credentials. Close it (net use /delete) and try again.");
        if (rc != 0) throw new Win32Exception(rc);
        FileStream held = null;
        try
        {
            var folder = Path.Combine(share, "PatchBolt");
            if (Directory.Exists(folder)) held = LockPc(folder);
            dynamic ts = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
            if (Session.User == "") ts.Connect(host);
            else { var p = Session.User.Split('\\'); ts.Connect(host, p[^1], p.Length > 1 ? p[0] : "", Session.Pass); }
            dynamic root = ts.GetFolder("\\");
            var ours = new List<string>();
            foreach (dynamic t in root.GetTasks(1))
                if (((string)t.Name).StartsWith("PatchBolt") || ((string)t.Name).StartsWith("PatchKit"))
                {
                    if ((int)t.State == 4) return JobResult.Incomplete("SKIPPED cleanup: a job is still running on this PC. Try again later");
                    ours.Add((string)t.Name);
                }
            foreach (var name in ours) root.DeleteTask(name, 0);
            var mine = held; held = null;
            if (!await CollectAndClean(host, folder, null, mine)) throw new IOException("Some files could not be removed. Cleanup is still pending");
            return JobResult.Done("Cleaned up");
        }
        finally { held?.Dispose(); WNetCancelConnection2(share, 0, false); }
    }

    // Deliberate operator override: stops and deletes any running PatchBolt/PatchKit scheduled tasks and tidies up the folder.
    public static async Task<JobResult> ForceStop(string host, CancellationToken ct)
    {
        if (!await WakeOnLan.Reachable(host, ct)) throw new TimeoutException("The PC is not reachable.");
        var share = $@"\\{host}\ADMIN$";
        int rc = WNetAddConnection2(new NetResource { Remote = share }, Session.User == "" ? null : Session.Pass, Session.User == "" ? null : Session.User, 0);
        if (rc == 1219) throw new Exception($"Windows already has a connection to {host} with different credentials. Close it (net use /delete) and try again.");
        if (rc != 0) throw new Win32Exception(rc);
        FileStream held = null;
        try
        {
            dynamic ts = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
            if (Session.User == "") ts.Connect(host);
            else { var p = Session.User.Split('\\'); ts.Connect(host, p[^1], p.Length > 1 ? p[0] : "", Session.Pass); }
            dynamic root = ts.GetFolder("\\");
            int stopped = 0;
            var ours = new List<dynamic>();
            foreach (dynamic t in root.GetTasks(1))
                if (((string)t.Name).StartsWith("PatchBolt") || ((string)t.Name).StartsWith("PatchKit"))
                    ours.Add(t);
            foreach (var t in ours)
            {
                try { if ((int)t.State == 4) { t.Stop(0); stopped++; } } catch { }
                try { root.DeleteTask((string)t.Name, 0); } catch { }
            }
            var folder = Path.Combine(share, "PatchBolt");
            if (Directory.Exists(folder))
            {
                try { held = LockPc(folder); } catch { }
                var mine = held; held = null;
                await CollectAndClean(host, folder, null, mine);
            }
            else Database.Sql("DELETE FROM cleanup WHERE device=@p0", host);
            Reports.Audit(host, "Force stop job", $"Stopped {stopped} running task(s), removed {ours.Count}");
            return JobResult.Done($"Force stopped {stopped} running task(s) and removed {ours.Count} task(s). Check the PC and run Verify and rescan.");
        }
        finally { held?.Dispose(); WNetCancelConnection2(share, 0, false); }
    }
}
