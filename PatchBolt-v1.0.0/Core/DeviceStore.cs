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

    // If a hostname is reused for a new PC (different AD GUID or hardware UUID), archive the old PC's repo/report data and reset its state
    public static void CheckIdentity(string host, string adGuid, string hwUuid)
    {
        var rows = Database.Sql("SELECT IFNULL(adguid,''), IFNULL(uuid,'') FROM devices WHERE name=@p0", host).Rows;
        if (rows.Count == 0) return;
        string oldAd = rows[0][0].ToString(), oldHw = rows[0][1].ToString();
        bool adChanged = !string.IsNullOrWhiteSpace(adGuid) && !string.IsNullOrWhiteSpace(oldAd) && !oldAd.Equals(adGuid, StringComparison.OrdinalIgnoreCase);
        bool hwChanged = !string.IsNullOrWhiteSpace(hwUuid) && !string.IsNullOrWhiteSpace(oldHw) && !oldHw.Equals(hwUuid, StringComparison.OrdinalIgnoreCase);
        if (adChanged || hwChanged)
        {
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            ArchiveDir(RemoteJobs.PcFolder(host), Path.Combine(Repository.Repo, "_archived", $"{host}_{stamp}"));
            ArchiveDir(Path.Combine(App.Data, "reports", host), Path.Combine(App.Data, "reports", "_archived", $"{host}_{stamp}"));
            Database.Sql("DELETE FROM patches WHERE device=@p0", host);
            Database.Sql("DELETE FROM outcome WHERE device=@p0", host);
            Database.Sql("UPDATE devices SET status='New', os='', build='', lastscan='', note='', eol='', mac='', broadcast='', subnet='', ip='', loggeduser='', adguid=@p1, uuid=@p2 WHERE name=@p0",
                host, adGuid ?? "", hwUuid ?? "");
            Logger.Log(host, "Device identity changed; previous repo/report data archived and state reset");
            Reports.Audit(host, "Device replaced", "Archived old data");
            return;
        }
        if (!string.IsNullOrWhiteSpace(adGuid) && string.IsNullOrWhiteSpace(oldAd)) { Database.Sql("UPDATE devices SET adguid=@p1 WHERE name=@p0", host, adGuid); Logger.Log(host, $"AD objectGUID recorded: {adGuid}"); }
        if (!string.IsNullOrWhiteSpace(hwUuid) && string.IsNullOrWhiteSpace(oldHw)) { Database.Sql("UPDATE devices SET uuid=@p1 WHERE name=@p0", host, hwUuid); Logger.Log(host, $"Hardware UUID recorded: {hwUuid}"); }
    }

    static void ArchiveDir(string src, string dst)
    {
        try
        {
            if (!Directory.Exists(src)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(dst));
            Directory.Move(src, dst);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Logger.LogError("", $"Could not archive {src}", ex); }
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
        Database.Sql("DELETE FROM jobs");
        Database.Sql("DELETE FROM cleanup");
        Database.Sql("VACUUM");
        var reportsDir = Path.Combine(App.Data, "reports");
        if (Directory.Exists(reportsDir))
            try { Directory.Delete(reportsDir, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        foreach (var f in new[] { "patchbolt.log", "patchbolt.log.1", "patchkit.log", "patchkit.log.1", "repo.txt", "layout.txt", "filters.txt", "groupby.txt", "speed.txt", "bandwidth.txt", "offline-scan.txt", "progress.txt" }) File.Delete(Path.Combine(App.Data, f));
        Session.Logout();
        Repository.Repo = Repository.DefaultRepo;
        Directory.CreateDirectory(Repository.Repo);
        Logger.Log("", "Master clear all completed" + (downloads ? ", downloads deleted" : ""));
    }
}
