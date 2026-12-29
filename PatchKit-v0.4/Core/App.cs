static partial class App
{
    public static readonly string Data = Path.Combine(AppContext.BaseDirectory, "data");
    public static string Warning = "";
    public static Action<string, int> Progress = (_, _) => { };
    public static Action<string, string> Status = (_, _) => { };

    public static readonly string Name = VersionedName();   // shown to people; data files and remote folder stay "PatchKit"

    // The version is set once, in PatchKit.csproj
    static string VersionedName()
    {
        var v = typeof(App).Assembly.GetName().Version;
        return $"PatchKit-v{v.Major}.{v.Minor}";
    }

    public static void Init()
    {
        Directory.CreateDirectory(Data);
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
            Warning = $"Cannot use repository {Repository.Repo}. Using the folder next to PatchKit.";
            Repository.Repo = Path.Combine(AppContext.BaseDirectory, "repo");
            Directory.CreateDirectory(Repository.Repo);
        }
        if (Warning != "") Logger.Log("", Warning, "ERROR");
        Logger.Log("", "Repository: " + Repository.Repo);
        Database.Sql("CREATE TABLE IF NOT EXISTS devices(name TEXT PRIMARY KEY COLLATE NOCASE, os TEXT, status TEXT, lastscan TEXT, note TEXT)");
        foreach (var column in new[] { "mac", "broadcast", "grp", "ou", "subnet", "role", "build", "location", "adgroups", "memberof", "uuid", "adguid", "ip", "loggeduser" })   // Wake-on-LAN, groups, AD, network and identity details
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
