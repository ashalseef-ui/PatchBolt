static partial class RemoteJobs
{
    static readonly string WolScript = LoadScript("wol");

    // Windows and network card settings only; BIOS settings depend on the PC maker
    public static async Task<string> EnableWake(string host, CancellationToken ct) =>
        Check(await Remote(host, "wol", WolScript, _ => Task.CompletedTask, 5, true, ct)).GetProperty("summary").GetString();
}
