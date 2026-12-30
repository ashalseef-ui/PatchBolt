// What a running job needs from the screen. The implementation switches to the UI thread when needed.
interface IJobUi
{
    void Track(string item, string task, string status, string detail = "");
    void Say(string target, string message, bool error = false);
}

// Runs one job per device and records how each one ended
static class JobRunner
{
    public static async Task<IReadOnlyDictionary<string, JobResult>> Each(IJobUi ui, List<string> names, string task, int parallel, CancellationToken ct,
        Func<string, CancellationToken, Task<JobResult>> job, Func<Task> prepare, bool setsStatus, bool abandon, FailureBrake brake)
    {
        var results = new System.Collections.Concurrent.ConcurrentDictionary<string, JobResult>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var n in names) { ui.Track(n, task, "Waiting"); Database.Sql("INSERT INTO jobs VALUES(@p0,@p1,'','')", task, n); }
            await prepare();
        void Braked() => ui.Say("", $"Installs failed on {brake.Limit} PCs, so no more PCs will be started. PCs already running will finish", true);
        await Parallel.ForEachAsync(names, new ParallelOptions { MaxDegreeOfParallelism = parallel, CancellationToken = ct }, async (n, token) =>
        {
            if (brake?.Tripped == true)
            {
                ui.Track(n, task, "Stopped", "Not started: installs failed on too many PCs");
                Database.Sql("DELETE FROM jobs WHERE task=@p0 AND device=@p1", task, n);
                return;
            }
            ui.Track(n, task, "Running");
            Logger.Log(n, task + " started");
            JobResult result = null;
            // Clear the old note before the job, not after, so a note written by this job (such as updates still missing) is kept
            var oldNote = Database.Sql("SELECT IFNULL(note,'') FROM devices WHERE name=@p0", n).Rows.Cast<DataRow>().Select(r => r[0].ToString()).FirstOrDefault() ?? "";
            Database.Sql("UPDATE devices SET note='' WHERE name=@p0", n);
            bool cancelled = false;
            try
            {
                try
                {
                    var run = Task.Run(() => job(n, token));
                    result = await (abandon ? run.WaitAsync(token) : run);   // Stop returns at once, even while connecting
                    result = EnsureResult(result);
                    // only installs that ran and failed count; a PC that is off or unreachable does not
                    if (result.State == JobState.Failed && brake?.Record() == true) Braked();
                }
                catch (OperationCanceledException)
                {
                    // WaitAsync can finish before the underlying remote operation does. Record a
                    // terminal UI/result state now, without claiming that an in-flight install stopped.
                    cancelled = true;
                    result = JobResult.Incomplete(abandon
                        ? "Stopped by user. The remote operation may still be finishing; check the PC before retrying."
                        : "Stopped by user.");
                    Logger.Log(n, task + " stopped by user");
                }
                catch (Exception ex)
                {
                    bool unreachable = !ex.Data.Contains("installStarted") && IsUnreachable(ex);
                    result = unreachable ? JobResult.Incomplete(Errors.Explain(ex)) : JobResult.Failed(Errors.Explain(ex));
                    Logger.LogError(n, task + (unreachable ? " unreachable" : " failed"), ex);
                    if (setsStatus && !RemoteJobs.IsStillRunning(ex))
                        Database.Sql("UPDATE devices SET status=@p2, note=@p1 WHERE name=@p0", n, result.Text, unreachable ? DeviceStatus.Unreachable : DeviceStatus.Failed);
                    // an install that started and then crashed or hung counts too
                    if (ex.Data.Contains("installStarted") && brake?.Record() == true) Braked();
                    if (unreachable)
                    {
                        results[n] = result;
                        ui.Track(n, task, DeviceStatus.Unreachable, result.Text);
                        ui.Say(n, result.Text, true);
                        Database.Sql("DELETE FROM jobs WHERE task=@p0 AND device=@p1", task, n);
                        return;
                    }
                }
            }
            finally
            {
                // A cancelled/failed job that wrote no note of its own keeps the previous device note.
                if (result == null || result.State != JobState.Done)
                    Database.Sql("UPDATE devices SET note=@p1 WHERE name=@p0 AND IFNULL(note,'')=''", n, oldNote);
            }

            // Never let a null result reach the dictionary or UI, even if a future path misses a catch.
            result = EnsureResult(result);
            results[n] = result;
            ui.Track(n, task, cancelled ? "Stopped" : Label(result), result.Text);
            ui.Say(n, result.Text, !cancelled && result.State != JobState.Done);
            Database.Sql("DELETE FROM jobs WHERE task=@p0 AND device=@p1", task, n);
        });
        }
        finally
        {
            // Remove queued rows too when prepare or cancellation prevents a device delegate from starting.
            Database.Sql("DELETE FROM jobs WHERE task=@p0", task);
        }
        return results;
    }

    internal static JobResult EnsureResult(JobResult result) => result ?? JobResult.Incomplete("Job ended without a result.");

    internal static bool IsUnreachable(Exception ex)
    {
        if (ex is AggregateException { InnerException: { } inner }) ex = inner;
        return ex is TimeoutException or SocketException
            || (ex is Win32Exception w && w.NativeErrorCode is 53 or 64 or 67);
    }

    // The words shown in the status column
    internal static string Label(JobResult r) => r.State switch
    {
        JobState.Failed => DeviceStatus.Failed,
        JobState.Incomplete => DeviceStatus.Incomplete,
        _ => r.RestartStarted ? "Waiting to verify" : r.RestartNeeded ? "Restart needed" : "Done"
    };
}
