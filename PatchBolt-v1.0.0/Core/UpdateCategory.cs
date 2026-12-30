// Single classifier shared by reporting, Patch selection, and InstallOrder.
static class UpdateCategory
{
    public const string
        Driver = "Driver",
        ServicingStack = "Servicing Stack",
        DotNet = ".NET",
        DefenderMsrt = "Defender / MSRT",
        FeatureUpgrade = "Feature Upgrade",
        SecurityCumulative = "Security / Cumulative",
        Other = "Other";

    static bool Has(string s, string token) => !string.IsNullOrEmpty(s) && s.Contains(token, StringComparison.OrdinalIgnoreCase);

    public static string Of(string title, string type = "")
    {
        if (Has(type, "Driver")) return Driver;
        if (Has(title, "Servicing Stack")) return ServicingStack;
        if (Has(title, ".NET")) return DotNet;
        if (Has(title, "Defender") || Has(title, "Security Intelligence") || Has(title, "Malicious Software Removal")) return DefenderMsrt;
        // Cumulative / security updates often include "Windows 11, version 24H2" in the title, so check them before Feature Upgrade.
        if (Has(title, "Cumulative Update") || Has(title, "Monthly Quality Rollup") || Has(title, "Security Update") || Regex.IsMatch(title ?? "", @"\(KB\d+\)\s*\(\d{5}\.\d+\)"))
            return SecurityCumulative;
        if (Has(title, "Feature update") || Has(title, "Windows 11, version") || Has(title, "Windows 10, version"))
            return FeatureUpgrade;
        return Other;
    }
}
