// Detects End of Service (EOL) Windows client and server builds so unsupported PCs are not treated as healthy/compliant.
static class OsLifecycle
{
    static bool Has(string s, string token) => s.Contains(token, StringComparison.OrdinalIgnoreCase);

    // Returns a plain-English warning when the OS build is past End of Service, or null when still supported (or unknown).
    public static string Check(string os, string build, DateTime utcNow)
    {
        if (string.IsNullOrWhiteSpace(os)) return null;

        // Legacy & EOL Windows Server editions (Extended Support / final ESU dates)
        if (Has(os, "Server"))
        {
            if (Has(os, "2003") || Has(os, "2008"))
                return $"{os.Trim()} is End of Support — no security updates offered";
            if (Has(os, "2012") && utcNow >= new DateTime(2023, 10, 10))
                return $"{os.Trim()} reached End of Support on 2023-10-10 (final ESU ended 2026-10-13)";
            if (Has(os, "2016") && utcNow >= new DateTime(2027, 1, 12))
                return $"{os.Trim()} reached Extended Support end on 2027-01-12; ESU status not verified — verify enrollment before treating this device as supported";
            return null;
        }

        if (!int.TryParse(build, out int b)) return null;
        if (Has(os, "LTSC") || Has(os, "LTSB")) return null;
        bool ent = Has(os, "Enterprise") || Has(os, "Education") || Has(os, "IoT");

        if (Has(os, "Windows 11"))
        {
            if (b <= 22000) return $"Windows 11 21H2 (build {b}) is End of Service — upgrade to 25H2";
            if (b == 22621 && utcNow >= (ent ? new DateTime(2025, 10, 14) : new DateTime(2024, 10, 8)))
                return $"Windows 11 22H2 (build {b}) is End of Service — upgrade to 25H2";
            if (b == 22631 && utcNow >= (ent ? new DateTime(2026, 11, 10) : new DateTime(2025, 11, 11)))
                return $"Windows 11 23H2 (build {b}) is End of Service — upgrade to 25H2";
            if (b == 26100 && utcNow >= (ent ? new DateTime(2027, 10, 12) : new DateTime(2026, 10, 13)))
                return $"Windows 11 24H2 (build {b}) is End of Service — upgrade to 25H2";
            return null;
        }
        if (Has(os, "Windows 10"))
        {
            if (b < 19045) return $"Windows 10 build {b} is End of Service — upgrade to Windows 11";
            if (utcNow >= new DateTime(2025, 10, 14))
                return $"Windows 10 22H2 (build {b}) reached End of Service on 2025-10-14; ESU status not verified — verify enrollment before treating this device as supported";
            return null;
        }
        return null;
    }
}
