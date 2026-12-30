static partial class Repository
{
    public static string Repo = DefaultRepo;
    public const string WsusScanUrl = "https://catalog.s.download.windowsupdate.com/microsoftupdate/v6/wsusscan/wsusscn2.cab";
    public static string WsusScanFile => Path.Combine(Repo, "wsusscn2.cab");
    internal static readonly HttpClient Http = new() { Timeout = TimeSpan.FromHours(2) };
    internal static string DefaultRepo => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "patch-repository");

    public static void SetRepo(string path)
    {
        Directory.CreateDirectory(path);
        Repo = path;
        File.WriteAllText(Path.Combine(App.Data, "repo.txt"), path);
        Logger.Log("", "Repository set to " + path);
    }

    // Files we can install ourselves; anything else (such as .psf) is skipped by deploy
    public static bool Installable(string[] urls) =>
        urls.Length > 0 && urls.All(u => new[] { ".msu", ".cab", ".exe", ".msp" }.Contains(Path.GetExtension(new Uri(u).LocalPath).ToLower()));
    // Fast top-level path check for the UI thread (no recursive scan or SHA-1 hashing)
    public static string RepoFileFast(string url) => Path.Combine(Repo, Path.GetFileName(new Uri(url).LocalPath));

    // A good copy anywhere under the repository is reused; otherwise the file goes in the top folder
    public static string RepoFile(string url)
    {
        var name = Path.GetFileName(new Uri(url).LocalPath);
        var top = Path.Combine(Repo, name);
        if (File.Exists(top) || !Directory.Exists(Repo)) return top;
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
        return Directory.EnumerateFiles(Repo, name, options).FirstOrDefault(Exists) ?? top;
    }

    public static bool Exists(string file)
    {
        if (!File.Exists(file) || new FileInfo(file).Length == 0) return false;
        var h = Regex.Match(Path.GetFileNameWithoutExtension(file), "_([0-9a-fA-F]{40})$");
        if (!h.Success) return true;
        using var fs = File.OpenRead(file);
        return Convert.ToHexString(SHA1.HashData(fs)).Equals(h.Groups[1].Value, StringComparison.OrdinalIgnoreCase);
    }

    static readonly TimeSpan Quiet = TimeSpan.FromMinutes(3);

    // Downloads to a temp file, checks the SHA-1 that Microsoft puts in most file names, then keeps it
    public static async Task Download(string url, string file, CancellationToken ct, Action<string> report = null)
    {
        if (Exists(file)) { Logger.Log("", "Already downloaded: " + Path.GetFileName(file)); return; }
        Logger.Log("", $"Downloading {url} to {file}");
        File.Delete(file);
        var part = file + ".part";
        using var stall = CancellationTokenSource.CreateLinkedTokenSource(ct);
        stall.CancelAfter(Quiet);
        try
        {
            using (var res = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, stall.Token))
            {
                res.EnsureSuccessStatusCode();
                using var fs = File.Create(part);
                using var src = await res.Content.ReadAsStreamAsync(stall.Token);
                var buf = new byte[1 << 20];
                long total = res.Content.Headers.ContentLength ?? 0, got = 0;
                int n, last = -1;
                while ((n = await src.ReadAsync(buf, stall.Token)) > 0)
                {
                    stall.CancelAfter(Quiet);   // restart the clock while data arrives
                    await fs.WriteAsync(buf.AsMemory(0, n), ct);
                    got += n;
                    int step = total > 0 ? (int)(got * 100 / total) : (int)(got >> 24);
                    if (step != last) { last = step; var text = total > 0 ? $"Downloading {step}%: {Format.Size(got)} of {Format.Size(total)}" : $"Downloading {Format.Size(got)}"; if (report != null) report(text); else App.Progress(text, total > 0 ? step : -1); }
                }
                if (total > 0 && got != total) throw new IOException("Download was cut short");
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { File.Delete(part); throw; }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TimeoutException("Download stopped receiving data");
        }
        var m = Regex.Match(Path.GetFileNameWithoutExtension(file), "_([0-9a-fA-F]{40})$");
        if (m.Success)
        {
            string hash;
            using (var fs = File.OpenRead(part)) hash = Convert.ToHexString(SHA1.HashData(fs));
            if (!hash.Equals(m.Groups[1].Value, StringComparison.OrdinalIgnoreCase)) { File.Delete(part); throw new Exception("Hash mismatch"); }
        }
        File.Move(part, file);
        Logger.Log("", "Download verified and saved: " + Path.GetFileName(file));
    }
}
