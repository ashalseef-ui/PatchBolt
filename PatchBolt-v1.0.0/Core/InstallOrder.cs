// The order updates are installed in on one PC: servicing stack, Windows cumulative, .NET, others, definitions and tools last
static class InstallOrder
{
    public static int Rank(string title) => UpdateCategory.Of(title) switch
    {
        UpdateCategory.ServicingStack => 0,
        UpdateCategory.SecurityCumulative => 1,
        UpdateCategory.DotNet => 2,
        UpdateCategory.DefenderMsrt => 4,
        _ => 3
    };

    // If one of these fails, nothing further is installed on that PC
    public static bool Required(string title) => Rank(title) <= 1;

    public static long Number(string title) =>
        Regex.Match(title, @"KB(\d+)", RegexOptions.IgnoreCase) is { Success: true } m && long.TryParse(m.Groups[1].Value, out var n) ? n : long.MaxValue;

    public static IEnumerable<T> Sort<T>(IEnumerable<T> items, Func<T, string> title) =>
        items.OrderBy(i => Rank(title(i))).ThenBy(i => Number(title(i)));
}
