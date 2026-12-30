static partial class RemoteJobs
{
    static readonly string CheckScript = LoadScript("check");
    static readonly string DeployScript = LoadScript("deploy");

    public static async Task<JobResult> Deploy(string host, HashSet<string> titles, bool restart, Action restartScheduled, CancellationToken ct)
    {
        try { return await Install(host, titles, restart, restartScheduled, ct); }
        catch (OperationCanceledException) { OutcomeStore.SetUnfinished(host, "Stopped by user"); throw; }
        catch (Exception ex) { OutcomeStore.SetUnfinished(host, Errors.Explain(ex)); throw; }
    }

    static async Task<JobResult> Install(string host, HashSet<string> titles, bool restart, Action restartScheduled, CancellationToken ct)
    {
        var items = new List<object>(); var copies = new List<(string From, string To)>(); var notes = new List<string>();
        var rows = Database.Sql("SELECT title, urls FROM patches WHERE device=@p0", host).Rows.Cast<DataRow>().Where(r => titles.Contains(r[0].ToString()));
        foreach (var r in InstallOrder.Sort(rows, r => r[0].ToString()))
        {
            var title = r[0].ToString();
            var urls = r[1].ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
            var local = Repository.Installable(urls) ? urls.Select(Repository.RepoFile).ToList() : new List<string>();
            var why = local.Count == 0 ? "no package in repo"   // PCs never download updates themselves
                : local.Any(f => !File.Exists(f)) ? "not downloaded" : null;
            if (why != null) { OutcomeStore.SetOutcome(host, title, OutcomeStore.Skipped, why); notes.Add($"SKIPPED ({why})  {title}"); continue; }
            // one folder per update, so DISM only finds the packages that belong to it
            var folder = (items.Count + 1).ToString("00");
            var names = local.Select(f => folder + "\\" + Path.GetFileName(f)).ToArray();
            copies.AddRange(local.Zip(names));
            items.Add(new { title, files = names, required = InstallOrder.Required(title) });
        }
        if (items.Count == 0)
        {
            if (notes.Count > 0) Database.Sql("UPDATE devices SET status='Incomplete' WHERE name=@p0", host);
            return new(string.Join("\n", notes.DefaultIfEmpty("nothing selected applies to this PC")), notes.Count > 0 ? JobState.Incomplete : JobState.Done);
        }
        Logger.Log(host, $"Deploy: sending {items.Count} update(s), {copies.Count} file(s), auto restart {(restart ? "yes" : "no")}");
        var check = Check(await Remote(host, "check", CheckScript, _ => Task.CompletedTask, 5, true, ct));
        long need = copies.Sum(c => new FileInfo(c.From).Length) * 3 + (2L << 30), free = check.GetProperty("free").GetInt64();
        if (check.GetProperty("pending").GetBoolean())
        {
            Database.Sql("UPDATE devices SET status='Reboot pending' WHERE name=@p0", host);
            OutcomeStore.SetUnfinished(host, "a restart was already pending");
            return JobResult.Incomplete("SKIPPED (pre-check): a restart is already pending. Restart this PC, then deploy again") with { PreCheckSkipped = true };
        }
        if (check.GetProperty("battery").GetBoolean())
        {
            Database.Sql("UPDATE devices SET status='Incomplete' WHERE name=@p0", host);
            OutcomeStore.SetUnfinished(host, "the PC was on battery");
            return JobResult.Incomplete("SKIPPED (pre-check): the PC is on battery. Plug it in, then deploy again") with { PreCheckSkipped = true };
        }
        if (check.TryGetProperty("disabledServices", out var ds) && ds.GetArrayLength() > 0)
        {
            var badSvc = string.Join(", ", ds.EnumerateArray().Select(x => x.GetString()));
            throw new Exception($"Pre-check FAILED: required Windows Update service(s) are Disabled: {badSvc}");
        }
        if (check.TryGetProperty("busyProcesses", out var bp) && bp.GetArrayLength() > 0)
        {
            var active = string.Join(", ", bp.EnumerateArray().Select(x => x.GetString()));
            Database.Sql("UPDATE devices SET status='Incomplete', note=@p1 WHERE name=@p0", host, $"Busy servicing: {active}");
            OutcomeStore.SetUnfinished(host, $"endpoint busy ({active})");
            return JobResult.Incomplete($"SKIPPED (pre-check): endpoint is busy ({active} running). Wait until servicing finishes, then deploy again") with { PreCheckSkipped = true };
        }
        if (free < need) throw new Exception($"Pre-check FAILED: only {Format.Size(free)} free on the system drive, about {Format.Size(need)} needed");
        string text;
        try { text = await Remote(host, "deploy", DeployScript, async dir =>
        {
            var inst = Path.Combine(Path.GetDirectoryName(dir), "install");
            var keep = copies.Select(c => Path.Combine(inst, c.To)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (Directory.Exists(inst))
            {
                foreach (var old in Directory.EnumerateFiles(inst, "*", SearchOption.AllDirectories).Where(f => !keep.Contains(f)))
                    File.Delete(old);
            }
            foreach (var (from, to) in copies)
            {
                var target = Path.Combine(inst, to);
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                if (File.Exists(target) && new FileInfo(target).Length == new FileInfo(from).Length
                    && File.GetLastWriteTimeUtc(target) == File.GetLastWriteTimeUtc(from))
                {
                    App.Status(host, $"Already on PC: {Path.GetFileName(from)}");
                    continue;
                }
                await Copy(from, target, host, ct);
            }
            File.WriteAllText(Path.Combine(dir, "job.json"), JsonSerializer.Serialize(new { restart, items }));
        }, 180, false, ct); }
        catch (StillRunningException ex)
        {
            Database.Sql("UPDATE devices SET status='Incomplete', note=@p1 WHERE name=@p0", host, ex.Message);
            throw;
        }
        catch (OperationCanceledException)
        {
            Database.Sql("UPDATE devices SET status='Incomplete', note='Deploy stopped by user. Check restart + rescan' WHERE name=@p0", host);
            throw;
        }
        using var json = JsonDocument.Parse(text);
        var o = json.RootElement;
        if (o.GetProperty("scheduled").GetBoolean()) restartScheduled();
        var states = o.GetProperty("results").EnumerateArray().Select(x => x.GetProperty("state").GetString()).ToList();
        bool skipped = notes.Count > 0 || states.Contains(OutcomeStore.Skipped);   // notes so far are all skips
        foreach (var x in o.GetProperty("results").EnumerateArray())
            OutcomeStore.SetOutcome(host, x.GetProperty("title").GetString(), x.GetProperty("state").GetString(), x.GetProperty("detail").GetString());
        OutcomeStore.SetUnfinished(host, "the PC gave no result for this update");
        notes.AddRange(o.GetProperty("log").EnumerateArray().Select(x => x.GetString()));
        bool reboot = o.GetProperty("reboot").GetBoolean();
        // a failure must stay visible, even when another update on this PC needs a restart
        bool failed = o.GetProperty("failed").GetBoolean() || states.Contains(OutcomeStore.InstallFailed);
        Database.Sql("UPDATE devices SET status=@p1 WHERE name=@p0", host, failed ? (reboot ? DeviceStatus.FailedRebootPending : DeviceStatus.Failed)
            : reboot ? DeviceStatus.RebootPending : skipped ? DeviceStatus.Incomplete : DeviceStatus.DeployedRescan);
        return new(string.Join("\n", notes) + (reboot ? "\nReboot required" : ""), failed ? JobState.Failed : skipped ? JobState.Incomplete : JobState.Done) { RestartNeeded = reboot };
    }
}
