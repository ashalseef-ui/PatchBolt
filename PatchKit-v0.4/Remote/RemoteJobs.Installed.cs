static partial class RemoteJobs
{
    static readonly string ListScript = LoadScript("list");

    static readonly string RemoveScript = LoadScript("remove");

    public static async Task<List<string[]>> Installed(string host, CancellationToken ct) =>
        Check(await Remote(host, "list", ListScript, _ => Task.CompletedTask, 15, true, ct)).GetProperty("items").EnumerateArray()
            .Select(i => new[] { "kb", "name", "type", "details", "date", "by", "link" }.Select(k => i.GetProperty(k).GetString()).ToArray()).ToList();

    // Returns true when a restart is needed
    public static async Task<bool> Uninstall(string host, string kb, CancellationToken ct)
    {
        if (KbProtection.ProtectedKbs().Contains(kb)) throw new Exception(kb + " is protected");
        bool reboot = Check(await Remote(host, "remove", RemoveScript, dir => { File.WriteAllText(Path.Combine(dir, "remove.txt"), kb); return Task.CompletedTask; }, 60, false, ct))
            .GetProperty("reboot").GetBoolean();
        Database.Sql("DELETE FROM outcome WHERE device=@p0 AND kb=@p1", host, kb);   // removed on purpose, so not "left out"
        return reboot;
    }
}
