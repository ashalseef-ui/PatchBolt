static partial class RemoteJobs
{
    // Right after a boot the PC answers on the network before its services are ready, so try again
    public static async Task<T> WhenReady<T>(string host, Func<Task<T>> action, CancellationToken ct)
    {
        for (int attempt = 1; ; attempt++)
        {
            try { return await action(); }
            catch (Exception ex) when (attempt < 10 && StillStarting(ex))
            {
                App.Status(host, $"Windows is still starting. Retry {attempt} of 9 in 30 s...");
                await Task.Delay(TimeSpan.FromSeconds(30), ct);
            }
        }
    }

    // RPC or share not available yet. Wrong password or access denied are not retried.
    static bool StillStarting(Exception ex) =>
        ex is SocketException or TimeoutException or ScriptStoppedException
        || (ex is Win32Exception w ? w.NativeErrorCode : ex.HResult & 0xFFFF) is 53 or 64 or 67 or 1722 or 1723 or 1726 or 1727;

    // Waits until the PC goes offline (restart begins), then until it answers again.
    // When previousBoot is supplied, also verifies LastBootUpTime actually changed.
    public static async Task WaitForRestart(string host, CancellationToken ct, string previousBoot = null)
    {
        async Task Until(bool up, int minutes, string doing, string failure)
        {
            var end = DateTime.UtcNow.AddMinutes(minutes);
            App.Status(host, doing);
            // one dropped check is not a restart: going offline needs 3 in a row
            for (int seen = 0; seen < (up ? 1 : 3);)
            {
                seen = await WakeOnLan.Reachable(host, ct) == up ? seen + 1 : 0;
                if (seen >= (up ? 1 : 3)) break;
                if (DateTime.UtcNow > end) throw new TimeoutException(failure);
                await Task.Delay(3000, ct);
            }
        }
        await Until(false, 15, "Waiting for the PC to shut down...", "The PC never went offline, so the restart did not happen");
        await Until(true, 20, "Restarting. Waiting for the PC to come back...", "The PC did not come back within 20 minutes. Check it in person");
        App.Status(host, "Back online, letting Windows finish starting...");
        await Task.Delay(TimeSpan.FromSeconds(60), ct);
        if (!string.IsNullOrWhiteSpace(previousBoot))
        {
            var (_, newBoot) = await WhenReady(host, () => RestartInfo(host, ct), ct);
            if (!string.IsNullOrWhiteSpace(newBoot) && newBoot == previousBoot)
                throw new Exception("The PC came back online, but its last boot time did not change");
        }
    }
}
