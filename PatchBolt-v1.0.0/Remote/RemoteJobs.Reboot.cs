static partial class RemoteJobs
{
    static readonly string RebootScript = LoadScript("reboot");

    public static async Task<(bool Pending, string LastBoot)> RestartInfo(string host, CancellationToken ct)
    {
        var o = Check(await Remote(host, "reboot", RebootScript, _ => Task.CompletedTask, 10, true, ct));
        string boot = o.TryGetProperty("lastBoot", out var b) ? b.GetString() ?? "" : "";
        return (o.GetProperty("pending").GetBoolean(), boot);
    }

    public static async Task<bool> RestartPending(string host, CancellationToken ct) =>
        (await RestartInfo(host, ct)).Pending;
}
static partial class RemoteJobs
{
    static readonly string RestartScript = LoadScript("restart");

    // Cancels a countdown started by a deploy. The deploy script may still be closing, so try a few times.
    public static async Task<JobResult> CancelRestart(string host, bool stopSent)
    {
        Exception last = null;
        for (int attempt = 1; attempt <= 6; attempt++)
        {
            try
            {
                Check(await Remote(host, "restart", RestartScript, dir => { File.WriteAllText(Path.Combine(dir, "restart.txt"), "abort"); return Task.CompletedTask; }, 3, false, CancellationToken.None));
                return JobResult.Done("Restart cancelled");
            }
            catch (Exception ex) when (ex.Message.Contains("code 1116")) { return JobResult.Done("No restart was waiting"); }
            catch (Exception ex) { last = ex; await Task.Delay(5000); }
        }
        if (stopSent && last.Message.Contains("job is still running"))
            return JobResult.Done("The install is still finishing. Stop was sent to the PC, so it will not restart");
        Logger.LogError(host, "Restart could not be cancelled", last);
        return JobResult.Failed("FAILED to confirm that no restart is waiting. An install may still be running. Check this PC, and run shutdown /a on it if needed: " + Errors.Explain(last));
    }

    // 60 second countdown; Stop during the countdown cancels the restart on the PC
    public static async Task<JobResult> Restart(string host, CancellationToken ct, int warning = 60)
    {
        async Task Send(string mode, CancellationToken token) =>
            Check(await Remote(host, "restart", RestartScript, dir => { File.WriteAllText(Path.Combine(dir, "restart.txt"), mode); return Task.CompletedTask; }, 3, false, token));
        ct.ThrowIfCancellationRequested();
        await Send("restart " + warning, CancellationToken.None);   // must finish, so a later Stop can abort it
        try
        {
            for (int s = warning; s > 0; s--) { App.Status(host, $"Restarting in {s} s (Stop task cancels)"); await Task.Delay(1000, ct); }
        }
        catch (OperationCanceledException)
        {
            try { await Send("abort", CancellationToken.None); App.Status(host, "Restart cancelled"); return JobResult.Done("Restart cancelled"); }
            catch (Exception ex) { Logger.LogError(host, "Restart could not be cancelled", ex); return JobResult.Failed("FAILED to cancel the restart: " + Errors.Explain(ex)); }
        }
        return JobResult.Done("Restart started. Use Check restart + rescan once the PC is back") with { RestartStarted = true };
    }
}
