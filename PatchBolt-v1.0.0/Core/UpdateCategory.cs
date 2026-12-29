// Classifies Windows updates the way enterprise patch tools (Action1 / SanerNow) group them.
static class UpdateCategory
{
    static bool Has(string s, string token) => s.Contains(token, StringComparison.OrdinalIgnoreCase);

    public static string Of(string title, string type = "")
    {
        if (Has(type, "Driver")) return "Driver";
        if (Has(title, "Feature update") || Has(title, "Windows 11, version") || Has(title, "Windows 10, version")) return "Feature Upgrade";
        if (Has(title, "Servicing Stack")) return "Servicing Stack";
        if (Has(title, "Cumulative Update") || Has(title, "Monthly Quality Rollup") || Has(title, "Security Update") || Regex.IsMatch(title, @"\(KB\d+\)\s*\(\d{5}\.\d+\)"))
            return "Security / Cumulative";
        if (Has(title, ".NET")) return ".NET";
        if (Has(title, "Defender") || Has(title, "Security Intelligence") || Has(title, "Malicious Software Removal")) return "Defender / MSRT";
        return "Other";
    }
}
