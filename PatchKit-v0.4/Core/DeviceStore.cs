static partial class DeviceStore
{
    // Accepts names, IPs and ranges such as pcd-001:010 or 10.0.0.1:20
    public static int AddDevices(string text)
    {
        int n = 0;
        foreach (var item in text.Split(new[] { '\n', '\r', ',', ';', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var names = new List<string> { item };
            var m = Regex.Match(item, @"^(.*?)(\d+):(\d+)$");
            if (m.Success && int.TryParse(m.Groups[2].Value, out var a) && int.TryParse(m.Groups[3].Value, out var b) && b >= a && b - a < 2000)
                names = Enumerable.Range(a, b - a + 1).Select(i => m.Groups[1].Value + i.ToString().PadLeft(m.Groups[2].Length, '0')).ToList();
            // "." and ".." would point the per-device folders somewhere else
            foreach (var d in names.Where(x => Regex.IsMatch(x, @"^[A-Za-z0-9._-]+$") && x.Trim('.') != ""))
            {
                Database.Sql("INSERT OR IGNORE INTO devices(name,status) VALUES(@p0,'New')", d); n++;
                Logger.Log(d, "Device added");
            }
        }
        return n;
    }

    static IEnumerable<string> FilesOf(DataTable urls) => urls.Rows.Cast<DataRow>()
        .SelectMany(r => r[0].ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries)).Select(Repository.RepoFile);

    static void TryDelete(string file)
    {
        try { File.Delete(file); File.Delete(file + ".part"); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    // Removes the device, its patches, its log lines and downloads that no other device needs
    public static void RemoveDevice(string name)
    {
        var mine = FilesOf(Database.Sql("SELECT urls FROM patches WHERE device=@p0", name)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Reports.Audit(name, "Remove device", "Removed");
        Database.Sql("DELETE FROM patches WHERE device=@p0", name);
        Database.Sql("DELETE FROM outcome WHERE device=@p0", name);
        Database.Sql("DELETE FROM devices WHERE name=@p0", name);
        mine.ExceptWith(FilesOf(Database.Sql("SELECT urls FROM patches")));
        foreach (var f in mine) TryDelete(f);

        Logger.ForgetInLog(name);
    }

    // Factory reset. In the repository only files this app knows about, or with Microsoft's hashed names, are deleted.
    public static void ClearAll(bool downloads)
    {
        if (downloads && Directory.Exists(Repository.Repo))
        {
            var files = FilesOf(Database.Sql("SELECT urls FROM patches")).Where(File.Exists).Concat(Directory.GetFiles(Repository.Repo)
                .Where(f => Regex.IsMatch(f, @"_[0-9a-f]{40}\.(msu|cab|exe|msp|psf)(\.part)?$", RegexOptions.IgnoreCase))).ToList();
            foreach (var f in files) TryDelete(f);
        }
        Reports.Audit("all", "Master clear all", "Cleared");
        Database.Sql("DELETE FROM patches");
        Database.Sql("DELETE FROM outcome");
        Database.Sql("DELETE FROM devices");
        Database.Sql("VACUUM");
        foreach (var f in new[] { "patchkit.log", "patchkit.log.1", "repo.txt", "layout.txt", "filters.txt", "groupby.txt", "speed.txt", "bandwidth.txt", "offline-scan.txt", "progress.txt" }) File.Delete(Path.Combine(App.Data, f));
        Session.Logout();
        Repository.Repo = Repository.DefaultRepo;
        Directory.CreateDirectory(Repository.Repo);
        Logger.Log("", "Master clear all completed" + (downloads ? ", downloads deleted" : ""));
    }
}
