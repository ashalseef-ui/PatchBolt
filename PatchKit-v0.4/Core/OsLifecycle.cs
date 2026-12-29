// Detects End of Service (EOL) Windows client builds so 0-update scans are not mistaken for healthy PCs.
static class OsLifecycle
{
    static bool Has(string s, string token) => s.Contains(token, StringComparison.OrdinalIgnoreCase);

    // Returns a plain-English warning when the OS build is past End of Service, or null when still supported (or unknown).
    public static string Check(string os, string build, DateTime utcNow)
    {
        if (string.IsNullOrWhiteSpace(os) || !int.TryParse(build, out int b)) return null;
        if (Has(os, "Server") || Has(os, "LTSC") || Has(os, "LTSB")) return null;
        bool ent = Has(os, "Enterprise") || Has(os, "Education") || Has(os, "IoT");

        if (Has(os, "Windows 11"))
        {
            if (b <= 22000) return $"Windows 11 21H2 (build {b}) is End of Service — upgrade to 24H2/25H2";
            if (b == 22621 && utcNow >= (ent ? new DateTime(2025, 10, 14) : new DateTime(2024, 10, 8)))
                return $"Windows 11 22H2 (build {b}) is End of Service — upgrade to 24H2/25H2";
            if (b == 22631 && utcNow >= (ent ? new DateTime(2026, 11, 10) : new DateTime(2025, 11, 11)))
                return $"Windows 11 23H2 (build {b}) is End of Service — upgrade to 24H2/25H2";
            return null;
        }
        if (Has(os, "Windows 10"))
        {
            if (b < 19045) return $"Windows 10 build {b} is End of Service — upgrade to Windows 11";
            if (utcNow >= new DateTime(2025, 10, 14))
                return $"Windows 10 22H2 (build {b}) reached End of Service on 2025-10-14 (unless ESU enrolled)";
            return null;
        }
        return null;
    }
}
