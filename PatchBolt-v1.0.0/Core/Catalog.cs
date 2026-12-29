// Looks up the real standalone package of an update in the Microsoft Update Catalog.
// Windows Update's MaxDownloadSize is a worst-case total of every variant, so it is never used.
static partial class Catalog
{
    const string CatalogUrl = "https://www.catalog.update.microsoft.com/";

    // Returns null when the catalog has no entry with exactly this title
    static async Task<(long Size, string[] Urls)?> FindPackage(string kb, string title, CancellationToken ct)
    {
        // A KB search shows one page of results, so try the full title if the KB misses
        var (id, page) = await Search(kb, title, ct);
        if (id == null) (id, page) = await Search(title, title, ct);
        if (id == null) return null;
        var size = Regex.Match(page, $@"id=['""]{id}_originalSize['""][^>]*>\s*(\d+)");

        var ids = JsonSerializer.Serialize(new[] { new { size = 0, languages = "", uidInfo = id, updateID = id } });
        using var res = await Repository.Http.PostAsync(CatalogUrl + "DownloadDialog.aspx", new FormUrlEncodedContent(new Dictionary<string, string> { ["updateIDs"] = ids }), ct);
        res.EnsureSuccessStatusCode();
        var urls = PackageUrls(await res.Content.ReadAsStringAsync(ct), kb);
        if (!size.Success || urls.Length == 0) return null;
        long bytes = long.Parse(size.Groups[1].Value);
        if (urls.Length > 1)
            try { bytes = await TotalLength(urls, ct) ?? bytes; }
            catch (HttpRequestException) { }   // keep the catalog figure
        return (bytes, urls);
    }

    static async Task<(string Id, string Page)> Search(string query, string title, CancellationToken ct)
    {
        var page = await Repository.Http.GetStringAsync(CatalogUrl + "Search.aspx?q=" + Uri.EscapeDataString(query), ct);
        var id = MatchId(page, title);
        return (id, page);
    }

    // Exact title match first; if the catalog wording differs slightly, fall back to matching KB + architecture (x64/arm64)
    internal static string MatchId(string page, string title)
    {
        var entries = Regex.Matches(page, @"<a\s+id=['""]([0-9a-fA-F-]{36})_link['""][^>]*>(.*?)</a>", RegexOptions.Singleline)
            .Select(m => (Id: m.Groups[1].Value, Title: WebUtility.HtmlDecode(m.Groups[2].Value).Trim()))
            .ToList();
        var exact = entries.FirstOrDefault(e => e.Title.Equals(title.Trim(), StringComparison.OrdinalIgnoreCase));
        if (exact.Id != null) return exact.Id;

        var kbMatch = Regex.Match(title, @"KB\d+", RegexOptions.IgnoreCase);
        if (!kbMatch.Success) return null;
        string kb = kbMatch.Value;
        string arch = title.Contains("arm64", StringComparison.OrdinalIgnoreCase) ? "arm64"
            : title.Contains("x64", StringComparison.OrdinalIgnoreCase) ? "x64"
            : title.Contains("x86", StringComparison.OrdinalIgnoreCase) ? "x86" : "";
        return entries.FirstOrDefault(e =>
            e.Title.Contains(kb, StringComparison.OrdinalIgnoreCase)
            && (arch == "" || e.Title.Contains(arch, StringComparison.OrdinalIgnoreCase))).Id;
    }

    // Download links from the catalog's dialog page; prerequisite packages install first
    internal static string[] PackageUrls(string dialog, string kb) => Regex.Matches(dialog, @"\.url\s*=\s*'(https?://[^']+)'").Select(m => m.Groups[1].Value).Distinct()
        .OrderBy(u => u.Contains(kb, StringComparison.OrdinalIgnoreCase)).ToArray();

    // Size of all files together, or null if any server does not say
    static async Task<long?> TotalLength(string[] urls, CancellationToken ct)
    {
        long sum = 0;
        foreach (var url in urls)
        {
            using var req = new HttpRequestMessage(HttpMethod.Head, url);
            using var res = await Repository.Http.SendAsync(req, ct);
            if (!res.IsSuccessStatusCode || res.Content.Headers.ContentLength is not long n) return null;
            sum += n;
        }
        return sum;
    }

    // Fills size and download links for updates not yet checked
    public static async Task VerifyPackages(Action<string, string, bool> report, CancellationToken ct)
    {
        foreach (DataRow r in Database.Sql("SELECT DISTINCT kb, title FROM patches WHERE IFNULL(verified,0)=0").Rows)
        {
            ct.ThrowIfCancellationRequested();
            string kb = r[0].ToString().Split(',')[0], title = r[1].ToString();
            if (kb == "") continue;
            Logger.Log(kb, "Looking up package in the Update Catalog: " + title);
            try
            {
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
                limit.CancelAfter(TimeSpan.FromMinutes(2));
                if (await FindPackage(kb, title, limit.Token) is { } p)
                {
                    Database.Sql("UPDATE patches SET size=@p1, urls=@p2, verified=1 WHERE title=@p0", title, p.Size, string.Join("\n", p.Urls));
                    report(kb, $"Catalog package: {Format.Size(p.Size)}", false);
                }
                else
                {
                    Database.Sql("UPDATE patches SET verified=-1 WHERE title=@p0", title);
                    report(kb, "No exact catalog match. Size unknown; no repo package, so deploy will skip it", false);
                }
            }
            catch (Exception ex) when (ex is HttpRequestException || (ex is OperationCanceledException && !ct.IsCancellationRequested))
            {
                report(kb, "Catalog check failed: " + ex.Message, true);
            }
        }
    }
}
