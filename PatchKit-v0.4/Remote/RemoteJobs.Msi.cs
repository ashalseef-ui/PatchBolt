static partial class RemoteJobs
{
    static readonly string MsiScript = LoadScript("msi");

    // Does not touch the device's patch status. The token goes only into the job file, never into a log.
    public static async Task<JobResult> InstallMsi(string host, string file, string hash, string token, string extra, CancellationToken ct)
    {
        var check = Check(await Remote(host, "check", CheckScript, _ => { }, 5, true, ct));
        long need = new FileInfo(file).Length * 3 + (1L << 30), free = check.GetProperty("free").GetInt64();
        if (check.GetProperty("pending").GetBoolean()) return JobResult.Incomplete("SKIPPED (pre-check): a restart is already pending. Restart this PC first") with { PreCheckSkipped = true };
        if (check.GetProperty("battery").GetBoolean()) return JobResult.Incomplete("SKIPPED (pre-check): the PC is on battery. Plug it in first") with { PreCheckSkipped = true };
        if (free < need) throw new Exception($"Pre-check FAILED: only {Format.Size(free)} free on the system drive");
        var name = Path.GetFileName(file);
        var text = await Remote(host, "msi", MsiScript, dir =>
        {
            File.Delete(Path.Combine(dir, "progress.txt"));
            var inst = Path.Combine(dir, "install");
            Directory.CreateDirectory(inst);
            Copy(file, Path.Combine(inst, name), host, ct).GetAwaiter().GetResult();
            File.WriteAllText(Path.Combine(dir, "job.json"), JsonSerializer.Serialize(new { file = name, hash, token, extra }));
        }, 60, false, ct);
        using var json = JsonDocument.Parse(text);
        var message = json.RootElement.GetProperty("message").GetString();
        return json.RootElement.GetProperty("status").GetString() switch
        {
            "ok" => JobResult.Done(message),
            "restart" => JobResult.Done(message) with { RestartNeeded = true },
            _ => JobResult.Failed(message)
        };
    }
}
