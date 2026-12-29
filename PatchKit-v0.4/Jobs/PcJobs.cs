// What is done on one PC, step by step. No screen code here.
static class PcJobs
{
    // One PC: install, and if it restarts, wait until it is back and rescan it
    public static async Task<JobResult> DeployAndVerify(IJobUi ui, string n, HashSet<string> titles, bool restart, CancellationToken t)
    {
        bool scheduled = false;
        try
        {
            var result = await RemoteJobs.Deploy(n, titles, restart, () => scheduled = true, t);
            if (!scheduled)
            {
                // a restart comes first when one is needed; the check then runs after it
                if (result.RestartNeeded || result.PreCheckSkipped) return result;
                try
                {
                    ui.Track(n, "Verify after restart", "Running", "Rescanning to verify the updates");
                    await RemoteJobs.Scan(n, t, verify: true);
                    return OutcomeStore.WithLeftOut(result, n);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    Logger.LogError(n, "Verification scan failed", ex);
                    return result.Add("\nSKIPPED verification, could not rescan: " + Errors.Explain(ex), JobState.Incomplete);
                }
            }
            try
            {
                ui.Track(n, "Restart", "Running", "Waiting for the restart");
                await RemoteJobs.WaitForRestart(n, t);
                scheduled = false;   // the restart has happened, there is nothing left to cancel
                ui.Track(n, "Verify after restart", "Running", "Checking and rescanning");
                if (await RemoteJobs.WhenReady(n, () => RemoteJobs.RestartPending(n, t), t)) throw new Exception("a restart is still pending");
                await RemoteJobs.WhenReady(n, async () => { await RemoteJobs.RescanAfterRestart(n, t); return true; }, t);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Database.Sql("UPDATE devices SET status='Failed', note=@p1 WHERE name=@p0", n, "Check this PC: " + Errors.Explain(ex));
                return (result with { Text = result.Text.Replace("\nReboot required", ""), RestartNeeded = false })
                    .Add("\nFAILED verification after restart: " + Errors.Explain(ex), JobState.Failed);
            }
            return OutcomeStore.WithLeftOut(result with { Text = result.Text.Replace("\nReboot required", "\nRestarted, back online and rescanned"), RestartNeeded = false }, n);
        }
        catch (OperationCanceledException ex) when (restart && (scheduled || ex.Data.Contains("installStarted")))
        {
            // Stop must also cancel a 5 minute countdown that is already running
            var cancelled = await RemoteJobs.CancelRestart(n, !scheduled && ex.Data.Contains("stopSent"));
            ui.Say(n, cancelled.Text, cancelled.State == JobState.Failed);
            throw;
        }
    }

    public static Task<JobResult> Restart(string n, int warning, CancellationToken t) =>
        Reports.Audited(n, "Restart PC", () => RemoteJobs.Restart(n, t, warning));

    public static async Task<JobResult> VerifyAfterRestart(string n, CancellationToken t)
    {
        await RemoteJobs.WaitForRestart(n, t);
        if (await RemoteJobs.WhenReady(n, () => RemoteJobs.RestartPending(n, t), t)) return JobResult.Failed("FAILED verification: a restart is still pending");
        await RemoteJobs.WhenReady(n, async () => { await RemoteJobs.RescanAfterRestart(n, t); return true; }, t);
        return OutcomeStore.WithLeftOut(JobResult.Done("Back online and rescanned"), n);
    }

    // Scans only a PC that no longer needs a restart
    public static async Task<JobResult> CheckRestart(string n, CancellationToken t)
    {
        if (await RemoteJobs.RestartPending(n, t))
        {
            Database.Sql("UPDATE devices SET status=CASE WHEN status IN ('Failed','Failed, reboot pending') THEN 'Failed, reboot pending' ELSE 'Reboot pending' END WHERE name=@p0", n);
            return JobResult.Done("Restart still pending. Restart the PC, then check again") with { RestartNeeded = true };
        }
        await RemoteJobs.RescanAfterRestart(n, t);
        return OutcomeStore.WithLeftOut(JobResult.Done("No restart pending, rescanned"), n);
    }
}
