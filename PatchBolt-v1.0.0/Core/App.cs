static partial class App
{
    public static readonly string Data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PatchBolt");
    public static string Warning = "";
    public static Action<string, int> Progress = (_, _) => { };
    public static Action<string, string> Status = (_, _) => { };

    public static readonly string Name = VersionedName();

    // The version is set once, in PatchBolt.csproj
    static string VersionedName()
    {
        var v = typeof(App).Assembly.GetName().Version;
        return $"PatchBolt-v{v.Major}.{v.Minor}.{v.Build}";
    }

    // Explicit per-user ACLs protect the local database and saved credential blob.
    static void SecureDataDirectory(string path)
    {
        var acl = new DirectorySecurity();
        acl.SetAccessRuleProtection(true, false);
        var rules = new[]
        {
            (new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), FileSystemRights.FullControl),
            (new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), FileSystemRights.FullControl),
            (System.Security.Principal.WindowsIdentity.GetCurrent().User, FileSystemRights.FullControl)
        };
        foreach (var entry in rules)
            if (entry.Item1 != null)
                acl.AddAccessRule(new FileSystemAccessRule(entry.Item1, entry.Item2,
                    InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        new DirectoryInfo(path).SetAccessControl(acl);
    }

    static void CopyLegacyData(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (var file in Directory.GetFiles(source))
        {
            var target = Path.Combine(destination, Path.GetFileName(file));
            if (!File.Exists(target)) File.Copy(file, target, false);
        }
        foreach (var dir in Directory.GetDirectories(source))
            CopyLegacyData(dir, Path.Combine(destination, Path.GetFileName(dir)));
    }

    public static void Init()
    {
        // Move the old install-folder state into per-user LocalAppData once. Keep the source as a
        // recovery copy; do not delete credentials or the existing database during migration.
        var legacy = Path.Combine(AppContext.BaseDirectory, "data");
        var migrationMarker = Path.Combine(Data, ".legacy-data-migrated");
        if (Directory.Exists(legacy) && !File.Exists(migrationMarker))
        {
            Directory.CreateDirectory(Data);
            CopyLegacyData(legacy, Data);   // safe to retry if an earlier migration was interrupted
            File.WriteAllText(migrationMarker, DateTime.UtcNow.ToString("O"));
        }
        Directory.CreateDirectory(Data);
        SecureDataDirectory(Data);
        var saved = Path.Combine(Data, "repo.txt");
        if (File.Exists(saved))
        {
            var path = File.ReadAllText(saved).Trim();
            if (Directory.Exists(path)) Repository.Repo = path;
            else Warning = $"Saved repository {path} is not reachable. Using {Repository.Repo} until you restart or change Repo location.";
        }
        try { Directory.CreateDirectory(Repository.Repo); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Warning = $"Cannot use repository {Repository.Repo}. Using the folder next to PatchBolt.";
            Repository.Repo = Path.Combine(AppContext.BaseDirectory, "repo");
            Directory.CreateDirectory(Repository.Repo);
        }
        if (Warning != "") Logger.Log("", Warning, "ERROR");
        Logger.Log("", "Repository: " + Repository.Repo);
        Database.Sql("CREATE TABLE IF NOT EXISTS devices(name TEXT PRIMARY KEY COLLATE NOCASE, os TEXT, status TEXT, lastscan TEXT, note TEXT)");
        foreach (var column in new[] { "mac", "broadcast", "grp", "ou", "subnet", "role", "build", "location", "adgroups", "memberof", "uuid", "adguid", "ip", "loggeduser", "eol" })   // Wake-on-LAN, groups, AD, network, identity and EOL details
            try { Database.Sql($"ALTER TABLE devices ADD COLUMN {column} TEXT"); } catch (SqliteException) { }  // already there
        Database.Sql("CREATE TABLE IF NOT EXISTS patches(device TEXT COLLATE NOCASE, kb TEXT, title TEXT, severity TEXT, urls TEXT)");
        try { Database.Sql("ALTER TABLE patches ADD COLUMN size INTEGER"); } catch (SqliteException) { }  // already there
        try { Database.Sql("ALTER TABLE patches ADD COLUMN category TEXT"); } catch (SqliteException) { }  // already there
        try
        {
            Database.Sql("ALTER TABLE patches ADD COLUMN verified INTEGER");
            Database.Sql("UPDATE patches SET size=NULL, urls=''");   // drop sizes and links stored by earlier versions
        }
        catch (SqliteException) { }  // already there
        Database.Sql("CREATE TABLE IF NOT EXISTS outcome(device TEXT COLLATE NOCASE, kb TEXT, title TEXT, install TEXT, detail TEXT, checked TEXT)");
        Database.Sql("CREATE TABLE IF NOT EXISTS jobs(task TEXT, device TEXT COLLATE NOCASE, titles TEXT, startat TEXT)");
        Database.Sql("CREATE TABLE IF NOT EXISTS cleanup(device TEXT PRIMARY KEY COLLATE NOCASE)");
        Database.Sql("CREATE INDEX IF NOT EXISTS ix_patches_device ON patches(device)");
        Database.Sql("CREATE INDEX IF NOT EXISTS ix_patches_title ON patches(title)");
    }
}
