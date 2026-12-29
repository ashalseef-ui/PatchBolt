// The order updates are installed in on one PC: servicing stack, Windows cumulative, .NET, others, definitions and tools last
static class InstallOrder
{
    static bool Has(string title, string text) => title.Contains(text, StringComparison.OrdinalIgnoreCase);

    public static int Rank(string title)
    {
        if (Has(title, "Servicing Stack")) return 0;
        if (Has(title, ".NET")) return 2;
        if (Has(title, "Defender") || Has(title, "Security Intelligence") || Has(title, "Malicious Software Removal")) return 4;
        // newer Windows titles have no "Cumulative" in them, only the OS build: (KB1234567) (26100.1234)
        if (Has(title, "Cumulative Update") || Has(title, "Monthly Quality Rollup") || Regex.IsMatch(title, @"\(KB\d+\)\s*\(\d{5}\.\d+\)")) return 1;
        return 3;
    }

    // If one of these fails, nothing further is installed on that PC
    public static bool Required(string title) => Rank(title) <= 1;

    public static long Number(string title) =>
        Regex.Match(title, @"KB(\d+)", RegexOptions.IgnoreCase) is { Success: true } m && long.TryParse(m.Groups[1].Value, out var n) ? n : long.MaxValue;

    public static IEnumerable<T> Sort<T>(IEnumerable<T> items, Func<T, string> title) =>
        items.OrderBy(i => Rank(title(i))).ThenBy(i => Number(title(i)));
}
