static partial class RemoteJobs
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    class NetResource { public int Scope, Type = 1, DisplayType, Usage; public string Local, Remote, Comment, Provider; }
    [DllImport("mpr.dll", CharSet = CharSet.Unicode)] static extern int WNetAddConnection2(NetResource r, string pass, string user, int flags);
    [DllImport("mpr.dll", CharSet = CharSet.Unicode)] static extern int WNetCancelConnection2(string name, int flags, bool force);

    static string LoadRawScript(string name)
    {
        using var r = new StreamReader(typeof(App).Assembly.GetManifestResourceStream(name + ".ps1"));
        return r.ReadToEnd();
    }

    static readonly string CommonScript = LoadRawScript("common");

    static string LoadScript(string name) => $"$__pkJob = '{name}'\n" + CommonScript + "\n" + LoadRawScript(name);

    // Opens ADMIN$ SMB connection and connects Task Scheduler COM on the target PC
    static (string Share, dynamic Root) ConnectRemote(string host)
    {
        var share = $@"\\{host}\ADMIN$";
        int rc = WNetAddConnection2(new NetResource { Remote = share }, Session.User == "" ? null : Session.Pass, Session.User == "" ? null : Session.User, 0);
        if (rc == 1219) throw new Exception($"Windows already has a connection to {host} with different credentials. Close it (net use /delete) and try again.");
        if (rc != 0) throw new Win32Exception(rc);
        try
        {
            dynamic ts = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
            if (Session.User == "") ts.Connect(host);
            else { var p = Session.User.Split('\\'); ts.Connect(host, p[^1], p.Length > 1 ? p[0] : "", Session.Pass); }
            return (share, ts);
        }
        catch
        {
            WNetCancelConnection2(share, 0, false);
            throw;
        }
    }

    const string PatchBoltTaskFolderName = "PatchBolt";
    const string PatchBoltTaskOwnershipMarker = "PatchBolt managed remote job v1";

    // Only tasks in this folder with our exact registration marker and generated name are PatchBolt-owned.
    // Legacy root-level PatchBolt/PatchKit-looking tasks are deliberately never modified.
    static dynamic GetPatchBoltTaskFolder(dynamic service, bool create)
    {
        dynamic root = service.GetFolder("\\");
        foreach (dynamic folder in root.GetFolders(0))
            if (string.Equals((string)folder.Name, PatchBoltTaskFolderName, StringComparison.Ordinal))
                return folder;
        return create ? root.CreateFolder(PatchBoltTaskFolderName) : null;
    }

    internal static bool IsOwnedTaskIdentity(string name, string marker) =>
        marker == PatchBoltTaskOwnershipMarker &&
        Regex.IsMatch(name ?? "", @"^PatchBolt_[A-Za-z0-9_-]+_[0-9a-f]{12}$", RegexOptions.CultureInvariant);

    static bool IsOwnedPatchBoltTask(dynamic task)
    {
        try { return IsOwnedTaskIdentity((string)task.Name, (string)task.Definition.RegistrationInfo.Description); }
        catch { return false; } // unreadable or malformed definitions are never ours to modify
    }

    static bool HasOwnedTasks(dynamic service)
    {
        dynamic folder = GetPatchBoltTaskFolder(service, false);
        if (folder == null) return false;
        foreach (dynamic task in folder.GetTasks(1))
            if (IsOwnedPatchBoltTask(task)) return true;
        return false;
    }

    static bool RemoveCompletedOwnedTasks(dynamic service)
    {
        dynamic folder = GetPatchBoltTaskFolder(service, false);
        if (folder == null) return true;
        var names = new List<string>();
        foreach (dynamic task in folder.GetTasks(1))
        {
            if (!IsOwnedPatchBoltTask(task)) continue;
            if ((int)task.State == 4) return false;
            names.Add((string)task.Name);
        }
        foreach (var name in names) folder.DeleteTask(name, 0);
        return !HasOwnedTasks(service);
    }

    // Only administrators and Windows itself may read the folder (a job file can hold a site token)
    static void MakePrivate(string dir)
    {
        var acl = new DirectorySecurity();
        acl.SetAccessRuleProtection(true, false);
        foreach (var who in new[] { WellKnownSidType.BuiltinAdministratorsSid, WellKnownSidType.LocalSystemSid })
            acl.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(who, null), FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        new DirectoryInfo(dir).SetAccessControl(acl);
    }

    // Held while working on a PC, so a second PatchBolt cannot delete or replace files. Windows removes it when closed.
    static FileStream LockPc(string dir)
    {
        try { return new FileStream(Path.Combine(dir, "console.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose); }
        catch (IOException) { throw new Exception("Another " + App.Name + " is working on this PC. Try again later"); }
    }

    // Copies a script to an isolated per-job folder on the PC, runs it as SYSTEM and returns its JSON result
    static async Task<string> Remote(string host, string job, string script, Func<string, Task> prepare, int minutes, bool stoppable, CancellationToken ct)
    {
        var savedUuid = SavedUuid(host);
        // An IP address can move to another PC, so only read-only jobs may run before its hardware UUID is known
        if (savedUuid == "" && IPAddress.TryParse(host, out _) && job is not ("scan" or "list" or "reboot"))
            throw new InvalidOperationException($"{host} is an IP address with no saved hardware UUID. Scan it first, then try again.");
        App.Status(host, "Connecting...");
        Logger.Log(host, $"Remote {job}: connecting on port 445");
        ct.ThrowIfCancellationRequested();
        try { using var tcp = new TcpClient(); await tcp.ConnectAsync(host, 445, ct).AsTask().WaitAsync(TimeSpan.FromSeconds(5), ct); }
        catch (TimeoutException) { throw new TimeoutException("No answer. The PC is off, asleep, not on this network, or a firewall blocks port 445."); }
        var (share, ts) = ConnectRemote(host);
        bool clean = false;   // true when nothing of ours is running, so the PC can be tidied
        bool installStarted = false;
        FileStream held = null;
        string id = Guid.NewGuid().ToString("N")[..12];
        string baseDir = Path.Combine(share, "PatchBolt");
        string dir = Path.Combine(baseDir, "pk-" + id);
        string taskName = $"PatchBolt_{job}_{id}";
        try
        {
            Database.Sql("INSERT OR IGNORE INTO cleanup VALUES(@p0)", host);
            Directory.CreateDirectory(baseDir);
            MakePrivate(baseDir);
            held = LockPc(baseDir);
            dynamic taskFolder = GetPatchBoltTaskFolder(ts, true);
            foreach (dynamic t in taskFolder.GetTasks(1))
                if (IsOwnedPatchBoltTask(t) && (int)t.State == 4) throw new Exception("A " + App.Name + " job is still running on this PC");

            foreach (dynamic t in taskFolder.GetTasks(1))
                if (IsOwnedPatchBoltTask(t))
                    try { taskFolder.DeleteTask((string)t.Name, 0); } catch { }   // verified PatchBolt leftovers only
            Directory.CreateDirectory(dir);
            clean = true;
            var result = Path.Combine(dir, job + ".json");
            var allow = Path.Combine(dir, "allow-server.flag");
            if (ServerGuard.ServerOk.Contains(host)) File.WriteAllText(allow, "confirmed");
            await prepare(dir);
            File.WriteAllText(Path.Combine(dir, job + ".ps1"), IdentityGuard(host, job, taskName, savedUuid) + script + SelfClean(job, taskName));

            ct.ThrowIfCancellationRequested();   // Stop pressed while connecting or copying: start nothing
            dynamic def = ts.NewTask(0);
            // Never cut an install off half way: no time limit for jobs that change Windows, and unplugging does not stop a task
            bool installs = job is "deploy" or "msi" or "remove";
            def.Settings.ExecutionTimeLimit = installs ? "PT8H" : "PT4H";
            def.Settings.DisallowStartIfOnBatteries = false;   // deploy and MSI refuse battery power themselves, with a clear message
            def.Settings.StopIfGoingOnBatteries = false;
            dynamic act = def.Actions.Create(0);
            act.Path = "powershell.exe";
            act.Arguments = $"-NoProfile -ExecutionPolicy Bypass -File \"%SystemRoot%\\PatchBolt\\pk-{id}\\{job}.ps1\"";
            def.RegistrationInfo.Description = PatchBoltTaskOwnershipMarker;
            dynamic task = taskFolder.RegisterTaskDefinition(taskName, def, 6, "SYSTEM", null, 5);
            bool finished = false;
            try
            {
                clean = false;
                task.Run(null);
                installStarted = job is "deploy" or "msi";
                App.Status(host, $"Running {job} on the PC...");
                Logger.Log(host, $"Remote {job}: task started, waiting up to {minutes} minutes");
                Func<int> state = () => (int)task.State;
                try { await WaitForResult(result, state, minutes, ct, () => ReportProgress(host, dir)); }
                catch (TimeoutException) when (!stoppable) { throw new StillRunningException(minutes); }
                catch (OperationCanceledException stop) when (!stoppable)
                {
                    try { File.WriteAllText(Path.Combine(dir, "stop.flag"), "stop"); stop.Data["stopSent"] = true; }   // no further updates get started
                    catch (IOException ex) { Logger.LogError(host, "Could not send stop to the PC", ex); }
                    throw;
                }
                finished = true;
                Logger.Log(host, $"Remote {job}: result received");
            }
            catch (ScriptStoppedException) { finished = true; throw; }   // nothing is running, so tidy up
            finally
            {
                // never kill a running install
                clean = finished || stoppable;
                if (finished || stoppable) try { task.Stop(0); taskFolder.DeleteTask(taskName, 0); } catch { }
            }
            var output = File.ReadAllText(result);
            try
            {
                using var doc = JsonDocument.Parse(output);
                if (doc.RootElement.TryGetProperty("identityMismatch", out var mm) && mm.GetBoolean())
                {
                    installStarted = false;   // the guard stopped the script before it changed anything
                    var why = doc.RootElement.GetProperty("error").GetString();
                    Reports.Audit(host, "Identity mismatch", why, failed: true);
                    throw new Exception(why);
                }
            }
            catch (JsonException) { }
            return output;
        }
        catch (Exception ex)
        {
            if (installStarted) ex.Data["installStarted"] = true;
            Logger.LogError(host, $"Remote {job} failed", ex); throw;
        }
        finally
        {
            if (clean && held != null)
            {
                bool tasksGone = false;
                try { tasksGone = RemoveCompletedOwnedTasks(ts); }
                catch (Exception ex) { Logger.LogError(host, "Could not verify removal of PatchBolt-owned scheduled tasks; remote files retained", ex); }
                if (tasksGone) await CollectAndClean(host, baseDir, dir, held);
                else { Logger.Log(host, "PatchBolt-owned scheduled task remains or could not be verified; remote files retained for cleanup", "WARN"); held.Dispose(); }
            }
            else held?.Dispose();
            WNetCancelConnection2(share, 0, false);
        }
    }

    public static bool IsStillRunning(Exception ex) => ex is StillRunningException;

    class StillRunningException : Exception
    {
        public StillRunningException(int minutes) : base($"Still running on the PC after {minutes} minutes. It was not stopped. Check this PC later with Verify and rescan") { }
    }

    class ScriptStoppedException : Exception { public ScriptStoppedException() : base("The script on the PC stopped without returning a result") { } }

    // Waits for the result file. Fails early if the task has ended without writing one.
    internal static async Task WaitForResult(string result, Func<int> state, int minutes, CancellationToken ct, Action tick = null)
    {
        var end = DateTime.UtcNow.AddMinutes(minutes);
        int idle = 0;
        while (!File.Exists(result))
        {
            if (DateTime.UtcNow > end) throw new TimeoutException($"No result after {minutes} minutes");
            await Task.Delay(2000, ct);
            tick?.Invoke();
            int s;
            try { s = state(); }
            catch (Exception) { s = 0; }   // PC not answering: unknown, keep waiting
            idle = s is 1 or 3 ? idle + 1 : 0;   // 1 = disabled, 3 = ready (not running)
            if (idle >= 5 && !File.Exists(result)) throw new ScriptStoppedException();
        }
    }

    static string SavedUuid(string host)
    {
        var rows = Database.Sql("SELECT IFNULL(uuid,'') FROM devices WHERE name=@p0", host).Rows;
        return rows.Count == 0 ? "" : rows[0][0].ToString().Trim();
    }

    // Verifies the PC that actually answered before the job script runs: hostname (and domain for FQDN),
    // and the hardware UUID recorded by an earlier scan. An IP address can only be checked by the UUID.
    static string IdentityGuard(string host, string job, string taskName, string savedUuid)
    {
        bool isIp = IPAddress.TryParse(host, out _);
        if (isIp && savedUuid == "") return "";
        var dot = host.IndexOf('.');
        var shortName = isIp ? "" : (dot > 0 ? host[..dot] : host).Replace("'", "''");
        var expectedDomain = (isIp || dot <= 0 ? "" : host[(dot + 1)..]).Replace("'", "''");
        return CommonScript + "\n" + $$"""
            $__pkExpected = '{{shortName}}'
            $__pkDomain = '{{expectedDomain}}'
            $__pkUuid = '{{savedUuid.Replace("'", "''")}}'
            $__pkActual = "$env:COMPUTERNAME"
            $__pkActualDomain = ''
            try { $__pkActualDomain = "$((Get-WmiObject Win32_ComputerSystem).Domain)" } catch { }
            $__pkMismatch = $__pkExpected -ne '' -and (($__pkActual -ne $__pkExpected) -or ($__pkDomain -ne '' -and $__pkActualDomain -ne '' -and $__pkActualDomain -ne $__pkDomain))
            if ($__pkUuid -ne '' -and (Get-HardwareId) -ne $__pkUuid) { $__pkMismatch = $true }
            if ($__pkMismatch) {
              $__pkMsg = "Identity mismatch: '$__pkActual$(if ($__pkActualDomain) { ".$__pkActualDomain" })' answered for '{{host.Replace("'", "''")}}', and its name or hardware UUID does not match (stale DNS, changed IP or replaced PC). Job refused. If the PC was replaced on purpose, remove and re-add the device."
              Remove-Item (Join-Path (Split-Path $PSScriptRoot -Parent) 'install'), (Join-Path (Split-Path $PSScriptRoot -Parent) 'wsusscn2.cab') -Recurse -Force -ErrorAction SilentlyContinue
              ConvertTo-Json -InputObject @{ ok = $false; identityMismatch = $true; error = $__pkMsg; computerName = $__pkActual; domain = $__pkActualDomain } | Set-Content "$PSScriptRoot\{{job}}.tmp" -Encoding UTF8
              Move-Item "$PSScriptRoot\{{job}}.tmp" "$PSScriptRoot\{{job}}.json" -Force
              schtasks.exe /delete /tn '\PatchBolt\{{taskName}}' /f 2>&1 | Out-Null
              exit 1
            }

            """;
    }

    // Runs on the PC when the script ends, so it cleans up even if PatchBolt has gone.
    // Only the log and the result stay, for PatchBolt to collect.
    static string SelfClean(string job, string taskName) => $$"""

        Get-ChildItem $PSScriptRoot -ErrorAction SilentlyContinue |
          Where-Object { $_.Name -notlike 'patchbolt.log*' -and $_.Name -ne '{{job}}.json' } |
          Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
        schtasks.exe /delete /tn '\PatchBolt\{{taskName}}' /f 2>&1 | Out-Null
        """;

    public static string PcFolder(string host) => Path.Combine(Repository.Repo, string.Concat(host.Split(Path.GetInvalidFileNameChars())));

    // Moves the PC's log into repo\<PC name>, then removes the per-job folder (and PatchBolt\ if empty)
    static async Task<bool> CollectAndClean(string host, string baseDir, string jobDir, FileStream held)
    {
        using var first = held;
        for (int attempt = 1; attempt <= 3; attempt++)
        {
            try
            {
                if (!Directory.Exists(baseDir)) { Database.Sql("DELETE FROM cleanup WHERE device=@p0", host); return true; }
                held ??= new FileStream(Path.Combine(baseDir, "console.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
                if (jobDir != null && Directory.Exists(jobDir))
                {
                    var logs = new[] { "patchbolt.log.1", "patchbolt.log" }.Select(f => Path.Combine(jobDir, f)).Where(File.Exists).ToList();
                    if (logs.Count > 0)
                    {
                        Directory.CreateDirectory(PcFolder(host));
                        foreach (var log in logs) { File.AppendAllText(Path.Combine(PcFolder(host), "patchbolt.log"), File.ReadAllText(log)); File.Delete(log); }
                    }
                    Directory.Delete(jobDir, true);
                }
                else
                {
                    foreach (var sub in Directory.GetDirectories(baseDir)) Directory.Delete(sub, true);
                    foreach (var file in Directory.GetFiles(baseDir).Where(f => Path.GetFileName(f) != "console.lock")) File.Delete(file);
                }
                bool anyLeft = Directory.GetDirectories(baseDir).Length > 0 || Directory.GetFiles(baseDir).Any(f => Path.GetFileName(f) != "console.lock");
                held.Dispose(); held = null;
                if (!anyLeft)
                {
                    Directory.Delete(baseDir);   // not recursive: if another console has just started here, its files stay
                    Database.Sql("DELETE FROM cleanup WHERE device=@p0", host);
                }
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                held?.Dispose(); held = null;
                if (attempt == 3) Logger.LogError(host, "Could not tidy up the PC, will retry at the next job", ex);
                else await Task.Delay(1000);   // PowerShell may still be closing the file
            }
        }
        return false;
    }

    static void ReportProgress(string host, string dir)
    {
        try { var f = Path.Combine(dir, "progress.txt"); if (File.Exists(f)) App.Status(host, File.ReadAllText(f).Trim()); }
        catch (IOException) { }   // being written right now
    }

    static readonly SemaphoreSlim CopyGate = new(1, 1);
    static long copyBudgetEndTicks;
    static int bandwidthLimitMBps;

    public static int BandwidthLimitMBps
    {
        get => Volatile.Read(ref bandwidthLimitMBps);
        set => Volatile.Write(ref bandwidthLimitMBps, Math.Max(0, value));
    }

    // Shared token-bucket pacing across all concurrent SMB copies
    static async Task ThrottleCopyAsync(int bytes, CancellationToken ct)
    {
        int limit = Volatile.Read(ref bandwidthLimitMBps);
        if (limit <= 0 || bytes <= 0) return;
        long freq = System.Diagnostics.Stopwatch.Frequency;
        long ticksNeeded = (long)bytes * freq / (limit * 1024L * 1024L);
        long delayTicks;
        await CopyGate.WaitAsync(ct);
        try
        {
            long now = System.Diagnostics.Stopwatch.GetTimestamp();
            long start = Math.Max(now, copyBudgetEndTicks);
            copyBudgetEndTicks = start + ticksNeeded;
            delayTicks = start - now;
        }
        finally { CopyGate.Release(); }
        if (delayTicks > 0) await Task.Delay(TimeSpan.FromSeconds((double)delayTicks / freq), ct);
    }

    // Chunked copy, so Stop works in the middle of a large file and progress is visible
    static async Task Copy(string from, string to, string host, CancellationToken ct)
    {
        {
            await using var src = File.OpenRead(from);
            await using var dst = File.Create(to);
            var buf = new byte[1 << 20]; long got = 0; int n, last = -1;
            while ((n = await src.ReadAsync(buf, ct)) > 0)
            {
                await ThrottleCopyAsync(n, ct);
                await dst.WriteAsync(buf.AsMemory(0, n), ct);
                got += n;
                int pct = (int)(got * 100 / src.Length);
                if (pct != last) { last = pct; App.Status(host, $"Copying {Path.GetFileName(from)} to the PC: {pct}%"); }
            }
        }
        File.SetLastWriteTimeUtc(to, File.GetLastWriteTimeUtc(from));
    }

    static JsonElement Check(string text)
    {
        var o = JsonDocument.Parse(text).RootElement;
        if (!o.GetProperty("ok").GetBoolean()) throw new Exception(o.GetProperty("error").GetString());
        return o;
    }
}
