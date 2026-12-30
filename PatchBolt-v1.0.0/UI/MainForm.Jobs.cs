partial class MainForm : IJobUi
{
    void Say(string target, string message, bool error = false)
    {
        var level = error ? "ERROR" : "Info";
        var row = messageData.NewRow();
        row.ItemArray = new object[] { DateTime.Now.ToString("HH:mm:ss"), level, target, message };
        messageData.Rows.InsertAt(row, 0);   // newest first
        if (error) errors++;
        Logger.Log(target, message, level);
    }

    void Track(string item, string task, string status, string detail = "")
    {
        if (task != "Update Catalog" || stage <= 0) latestTask = task;
        var row = workData.Rows.Cast<DataRow>().FirstOrDefault(r => (string)r["item"] == item);
        if (row == null) workData.Rows.Add(item, task, status, detail);
        else { row["task"] = task; row["status"] = status; row["detail"] = detail; }
        WorkStarted();
    }

    (string Name, Func<CancellationToken, Task> Job, List<string> Devices, List<string> Titles) last;

    void StopTask() { Logger.Log("", "Stop pressed"); state.Text = "Stopping..."; cts?.Cancel(); }

    async Task RetryFailed()
    {
        var (name, job, names, titles) = last;
        loading = true; Reselect(names); loading = false;
        RefreshSelection();
        picked.Clear(); picked.UnionWith(titles); ShowMissing();
        await Run(name, job);   // the job asks for its confirmations again
    }

    // Explains what is missing, and asks for the login when a step needs it
    async Task Step(string name, Func<CancellationToken, Task> job, bool needLogin = true)
    {
        if (Selected().Count == 0) { Tell("Select one or more devices first."); return; }
        if (needLogin && !Session.LoggedIn) LoginOut();
        if (needLogin && !Session.LoggedIn) return;
        await Run(name, job);
    }

    void Tell(string message) { Say("", message); Dialogs.Alert(this, App.Name, message); }

    async void CleanNow()
    {
        if (cts != null) { Tell("Wait for the current task to finish, or stop it first."); return; }
        var names = RemoteJobs.CleanupPending();
        if (names.Count == 0) { Tell("Nothing is left to clean up."); return; }
        if (!Session.LoggedIn) LoginOut();
        if (Session.LoggedIn) await Run("Cleaning up", ct => Each(names, "Cleanup", 8, ct, RemoteJobs.Cleanup, wake: "none"));
    }

    void ClearMessages()
    {
        workData.Clear(); messageData.Clear(); last = default; errors = 0;
        Database.Sql("UPDATE devices SET note=''");   // full history stays in the log file
        state.Text = "Ready"; Reload();
    }

    async Task Run(string name, Func<CancellationToken, Task> job)
    {
        if (cts != null) { Say("", "Another task is still running"); return; }
        var ticked = picked.ToList(); last = default; cts = new(); runName = name; errors = 0; current = ""; workData.Clear(); messageData.Clear(); bottom.SelectedIndex = 0; state.Text = name + "..."; UpdateButtons();
        Say("", name + " started");
        try { await job(cts.Token); }
        catch (OperationCanceledException)
        {
            Say("", "Stopped. An update already installing or uninstalling on a PC is allowed to finish; no further ones start");
            foreach (DataRow r in workData.Rows) if ((string)r["status"] is "Waiting" or "Running" or "Waking" or "Waiting to verify") { r["status"] = "Stopped"; r["detail"] = "Stopped by user"; }
        }
        catch (Exception ex) { Logger.LogError("", name + " stopped", ex); Say("", Errors.Explain(ex), true); }
        finally
        {
            Database.Sql("DELETE FROM jobs");   // not reached if PatchBolt is killed, which is what start-up looks for
            if (RemoteJobs.CleanupPending() is { Count: > 0 } left) Say("", "Cleanup is left on: " + string.Join(", ", left) + ". Use More tools > Clean up leftovers");
            Logger.Log("", $"{name} finished with {errors} error(s)");
            if (name is "Patching" or "Scanning" or "Deploying" or "Restarting")
            {
                var all = devices.Rows.Cast<DataGridViewRow>().Select(r => Cell(r, "name")).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var failed = workData.Rows.Cast<DataRow>().Where(r => (string)r["status"] is "Failed" or "Stopped" or "Incomplete").Select(r => (string)r["item"]).Where(all.Contains).ToList();
                if (failed.Count > 0) last = (name, job, failed, ticked);
            }
            cts = null; current = ""; Reload();
            state.Text = errors == 0 ? "Ready" : $"Finished with {errors} error(s). Click here to read them.";
            if (errors > 0) bottom.SelectedIndex = 1;
        }
    }

    const int BrakeLimit = 3, InstallsAtOnce = 4;

    // Runs one job per device. Only scan and deploy may change a device's patch status.
    Task<IReadOnlyDictionary<string, JobResult>> Each(List<string> names, string task, int parallel, CancellationToken ct, Func<string, CancellationToken, Task<JobResult>> job,
        bool setsStatus = false, bool abandon = true, string wake = "ask", FailureBrake brake = null) =>
        JobRunner.Each(this, names, task, brake == null ? Speed.Slots(parallel, speed) : Math.Min(8, Speed.Slots(parallel, speed)), ct, job,
            () => OfferWake(names, task, ct, wake), setsStatus, abandon, brake);

    void SafeUi(Action a)
    {
        if (IsDisposed || !IsHandleCreated) return;
        try
        {
            if (InvokeRequired) Invoke(() => { if (!IsDisposed) a(); });
            else a();
        }
        catch (ObjectDisposedException) { }
        catch (InvalidOperationException) { }
    }

    void SafeBeginUi(Action a)
    {
        if (IsDisposed || !IsHandleCreated) return;
        try { BeginInvoke(() => { if (!IsDisposed) a(); }); }
        catch (ObjectDisposedException) { }
        catch (InvalidOperationException) { }
    }

    // Jobs report from worker threads
    void IJobUi.Track(string item, string task, string status, string detail) =>
        SafeUi(() => Track(item, task, status, detail));

    void IJobUi.Say(string target, string message, bool error) =>
        SafeUi(() => Say(target, message, error));
}
