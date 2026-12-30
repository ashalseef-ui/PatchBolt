static partial class RemoteJobs
{
    static readonly string Script = LoadScript("scan");
    public static bool OfflineScan;

    public static async Task Scan(string host, CancellationToken ct, bool verify = false)
    {
        if (OfflineScan && !File.Exists(Repository.WsusScanFile))
            throw new FileNotFoundException("Offline scan is enabled, but wsusscn2.cab is missing from the repository. Download it via More tools > Offline scan (wsusscn2.cab).");
        string staleCabNote = "";
        if (OfflineScan)
        {
            var age = DateTime.UtcNow - File.GetLastWriteTimeUtc(Repository.WsusScanFile);
            if (age.TotalDays > 35)
            {
                staleCabNote = $"Offline scan catalog wsusscn2.cab is {(int)age.TotalDays} days old — refresh it";
                Logger.Log(host, staleCabNote, "WARN");
            }
        }
        using var json = JsonDocument.Parse(await Remote(host, "scan", Script, async dir =>
        {
            if (!OfflineScan) return;
            var cab = Repository.WsusScanFile;
            var target = Path.Combine(Path.GetDirectoryName(dir), "wsusscn2.cab");
            if (!File.Exists(target) || new FileInfo(target).Length != new FileInfo(cab).Length
                || File.GetLastWriteTimeUtc(target) != File.GetLastWriteTimeUtc(cab))
                await Copy(cab, target, host, ct);
            File.WriteAllText(Path.Combine(dir, "offline.flag"), "1");
        }, 45, true, ct));
        var o = json.RootElement;
        string Str(string k) => o.TryGetProperty(k, out var v) ? v.GetString() ?? "" : "";
        DeviceStore.CheckIdentity(host, null, Str("uuid"));
        if (o.TryGetProperty("updatePolicy", out var policy) && policy.ValueKind == JsonValueKind.Object)
        {
            string PolicyText(string key) => policy.TryGetProperty(key, out var value) && value.ValueKind != JsonValueKind.Null
                ? value.ToString() : "unknown";
            var summary = $"Windows Update policy: {PolicyText("status")}; service={PolicyText("serviceState")}/{PolicyText("serviceStartMode")}; " +
                $"WSUS configured={PolicyText("useWsus")}; execution={PolicyText("executionIdentity")}; elevated token={PolicyText("executionTokenElevated")}; automatic updates disabled={PolicyText("automaticUpdatesDisabled")}.";
            Logger.Log(host, summary, "INFO");
            if (PolicyText("status") == "Restricted")
                Logger.Log(host, "Endpoint reports restrictive Windows Update policy indicators. PatchBolt did not change policy or service settings; deployment still requires an authorized administrator.", "WARN");
        }
        WakeOnLan.SaveNetwork(host, o);   // kept even if the update search failed
        if (!o.GetProperty("ok").GetBoolean()) throw new Exception(o.GetProperty("error").GetString());
        var ups = o.GetProperty("updates").EnumerateArray().ToList();
        SaveScan(host, Str("os"), Str("build"), Str("subnet"), Str("ip"), Str("loggeduser"), ups, o.GetProperty("pending").GetBoolean(), verify, staleCabNote);
        SaveReport(host, ups);
        Logger.Log(host, $"Scan stored: {ups.Count} missing update(s)");
    }

    // One folder per device keeps every scan result as a local record
    static void SaveReport(string host, List<JsonElement> ups)
    {
        try
        {
            var dir = Path.Combine(App.Data, "reports", host);
            Directory.CreateDirectory(dir);
            var lines = ups.Select(u => Reports.Csv(u.GetProperty("kb").GetString(), u.GetProperty("severity").GetString(),
                UpdateCategory.Of(u.GetProperty("title").GetString()), u.GetProperty("title").GetString()))
                .Prepend("KB,Severity,Category,Title");
            File.WriteAllLines(Path.Combine(dir, $"scan-{DateTime.Now:yyyyMMdd-HHmmss}.csv"), lines);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Logger.Log(host, "Report not written: " + ex.Message, "ERROR"); }
    }

    public static bool RecentlyScanned(string host, int hours) =>
        Database.Sql("SELECT 1 FROM devices WHERE name=@p0 AND status IN ('Compliant','Missing patches') AND lastscan>=@p1",
            host, DateTime.Now.AddHours(-hours).ToString("yyyy-MM-dd HH:mm")).Rows.Count > 0;

    // What failed is remembered in the outcome table, so the scan cannot hide it
    public static Task RescanAfterRestart(string host, CancellationToken ct) => Scan(host, ct, verify: true);

    // One transaction: a scan is stored completely or not at all
    static void SaveScan(string host, string os, string build, string subnet, string ip, string loggedUser, List<JsonElement> ups, bool pending, bool verify, string staleCabNote = "")
    {
        var requested = verify ? OutcomeStore.Outcomes(host).Rows.Cast<DataRow>().ToList() : new List<DataRow>();
        using var c = Database.Open();
        using var tx = c.BeginTransaction();
        void Exec(string sql, params object[] args)
        {
            using var cmd = c.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = sql;
            for (int i = 0; i < args.Length; i++) cmd.Parameters.AddWithValue("@p" + i, args[i] ?? "");
            cmd.ExecuteNonQuery();
        }
        Exec("DELETE FROM patches WHERE device=@p0", host);
        if (!verify) Exec("DELETE FROM outcome WHERE device=@p0", host);
        // Ignore KB5001716 (WU EOS notification helper that cannot be deployed standalone and loops)
        ups = ups.Where(u => !u.GetProperty("kb").GetString().Contains("KB5001716", StringComparison.OrdinalIgnoreCase)
            && !u.GetProperty("title").GetString().Contains("KB5001716", StringComparison.OrdinalIgnoreCase)).ToList();
        foreach (var u in ups)
        {
            var title = u.GetProperty("title").GetString();
            Exec("INSERT INTO patches(device,kb,title,severity,urls,category) VALUES(@p0,@p1,@p2,@p3,'',@p4)", host, u.GetProperty("kb").GetString(), title,
                u.GetProperty("severity").GetString(), UpdateCategory.Of(title));
        }
        // Compare with what was asked for. Until a pending restart is done, the result would not be reliable.
        var titles = ups.Select(u => u.GetProperty("title").GetString()).ToHashSet();
        // Defender definitions share one KB and change daily, so only their title counts
        var kbs = ups.Select(u => u.GetProperty("kb").GetString()).Where(k => k != "" && k != "KB2267602").ToHashSet();
        var left = new List<DataRow>();
        if (!pending)
            foreach (var r in requested)
            {
                bool missing = titles.Contains((string)r["title"]) || kbs.Contains(r["kb"].ToString());
                if (missing) left.Add(r);
                Exec("UPDATE outcome SET checked=@p2 WHERE device=@p0 AND title=@p1", host, r["title"], missing ? OutcomeStore.Missing : OutcomeStore.Verified);
            }
        bool Broke(DataRow r) => (string)r["install"] == OutcomeStore.InstallFailed;
        var status = pending ? (requested.Any(Broke) ? DeviceStatus.FailedRebootPending : DeviceStatus.RebootPending)
            : left.Any(Broke) ? DeviceStatus.Failed : left.Count > 0 ? DeviceStatus.Incomplete : ups.Count == 0 ? DeviceStatus.Compliant : DeviceStatus.MissingPatches;
        var note = left.Count > 0 ? $"{left.Count} requested update(s) still missing. See Messages" : staleCabNote;
        var eol = OsLifecycle.Check(os, build, DateTime.UtcNow) ?? "";
        if (eol != "") Logger.Log(host, eol, "WARN");
        Exec("UPDATE devices SET os=@p1,build=COALESCE(NULLIF(@p2,''),build),subnet=COALESCE(NULLIF(@p3,''),subnet),ip=@p4,loggeduser=@p5,status=@p6,lastscan=@p7,note=@p8,eol=@p9 WHERE name=@p0",
            host, os, build, subnet, ip, loggedUser, status, DateTime.Now.ToString("yyyy-MM-dd HH:mm"), note, eol);
        // Same title already checked for another PC: reuse its package
        Exec(@"UPDATE patches SET (size,urls,verified)=(SELECT o.size,o.urls,1 FROM patches o WHERE o.title=patches.title AND o.verified=1 LIMIT 1)
            WHERE device=@p0 AND EXISTS(SELECT 1 FROM patches o WHERE o.title=patches.title AND o.verified=1)", host);
        tx.Commit();
    }
}
