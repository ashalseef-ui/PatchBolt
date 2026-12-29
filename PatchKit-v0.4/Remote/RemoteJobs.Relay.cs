static partial class RemoteJobs
{
    static readonly string RelayScript = LoadScript("relay");

    static readonly SemaphoreSlim RelayGate = new(1, 1);

    // Routers usually drop wake packets, so ask a PC that is on in the same subnet to send it. Returns its name, or null.
    public static async Task<string> RelayWake(string target, CancellationToken ct)
    {
        var (macs, broadcasts) = WakeOnLan.WakeInfo(target);
        if (macs.Length == 0 || broadcasts.Length == 0) return null;
        int tried = 0;
        foreach (DataRow r in Database.Sql("SELECT name FROM devices WHERE name<>@p0", target).Rows)
        {
            var helper = r[0].ToString();
            if (ServerGuard.IsServer(helper) || !WakeOnLan.WakeInfo(helper).Broadcasts.Intersect(broadcasts).Any() || !await WakeOnLan.Reachable(helper, ct)) continue;
            await RelayGate.WaitAsync(ct);
            try
            {
                Check(await Remote(helper, "relay", RelayScript, dir => { File.WriteAllLines(Path.Combine(dir, "relay.txt"),
                    new[] { string.Join(",", macs), string.Join(",", broadcasts) }); return Task.CompletedTask; }, 2, true, ct));
                return helper;
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { Logger.LogError(target, "Wake relay through " + helper + " failed", ex); }
            finally { RelayGate.Release(); }
            if (++tried == 3) break;
        }
        return null;
    }
}
