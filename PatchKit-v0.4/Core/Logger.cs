// Application log: data/patchbolt.log, tab separated (time, level, target, message). Passwords are never written.
static partial class Logger
{
    static readonly object logLock = new();
    const long LogLimit = 5 * 1048576;   // then it becomes patchbolt.log.1 and a new file starts
    public static string LogFile => Path.Combine(App.Data, "patchbolt.log");

    public static void Log(string target, string message, string level = "Info")
    {
        try
        {
            lock (logLock)
            {
                Directory.CreateDirectory(App.Data);
                if (File.Exists(LogFile) && new FileInfo(LogFile).Length > LogLimit) File.Move(LogFile, LogFile + ".1", true);
                File.AppendAllText(LogFile, $"{DateTime.Now:s}\t{level}\t{target}\t{(message ?? "").ReplaceLineEndings(" | ")}{Environment.NewLine}");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }   // logging never stops the work
    }

    public static void LogError(string target, string what, Exception ex) => Log(target, $"{what}: {ex.GetType().Name}: {ex.Message}", "ERROR");

    // Removes one device's lines from the current and the older log
    internal static void ForgetInLog(string name)
    {
        lock (logLock)
            foreach (var log in new[] { LogFile, LogFile + ".1" })
            {
                if (!File.Exists(log)) continue;
                bool drop = false;
                var kept = new List<string>();
                foreach (var line in File.ReadAllLines(log))
                {
                    var p = line.Split('\t');
                    if (p.Length >= 4) drop = p[2].Equals(name, StringComparison.OrdinalIgnoreCase);   // else: continuation line
                    if (!drop) kept.Add(line);
                }
                File.WriteAllLines(log, kept);
            }
    }
}
