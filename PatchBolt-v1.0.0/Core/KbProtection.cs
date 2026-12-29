// Which installed updates must not be removed. The list is kept through Master clear all.
static partial class KbProtection
{
    static string ProtectedFile => Path.Combine(App.Data, "protected.txt");

    public static HashSet<string> ProtectedKbs() =>
        new(File.Exists(ProtectedFile) ? File.ReadAllLines(ProtectedFile).Select(l => l.Trim()).Where(l => l != "") : Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);

    public static void SetProtected(string kb, bool on)
    {
        var list = ProtectedKbs();
        if (on) list.Add(kb); else list.Remove(kb);
        File.WriteAllLines(ProtectedFile + ".tmp", list.OrderBy(k => k));
        File.Move(ProtectedFile + ".tmp", ProtectedFile, true);   // never leaves a half-written list
    }

    public const string Blocked = "Blocked", Careful = "Security fix";

    // "Blocked: ..." cannot be removed, "Security fix: ..." needs the KB typed, "" is normal
    public static string Protection(string kb, string name, string type, HashSet<string> list)
    {
        if (list.Contains(kb)) return Blocked + ": protected by you";
        if (name.Contains("Servicing Stack", StringComparison.OrdinalIgnoreCase)) return Blocked + ": servicing stack";
        if (type.Contains("Security", StringComparison.OrdinalIgnoreCase) || name.Contains("Cumulative", StringComparison.OrdinalIgnoreCase))
            return Careful + ": type KB to remove";
        return "";
    }
}
