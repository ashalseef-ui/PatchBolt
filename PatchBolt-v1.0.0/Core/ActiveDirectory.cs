using System.DirectoryServices;

// Groups holds one "Parent / Child" path for every way the computer belongs to an AD group, directly or through sub-groups
record AdPc(string Name, string Os, string Ou, bool Server, string Path,
    bool Dc, string Build, string Location, List<string> Groups, List<string> MemberOf, string AdGuid = "");

static partial class ActiveDirectory
{
    // Reads Windows computers with the signed-in Windows account. Disabled accounts and cluster name objects are left out.
    public static (List<AdPc> Found, int Skipped) ReadAd(string searchBase, int staleDays, CancellationToken ct)
    {
        var groups = ReadAdGroups(searchBase, ct);
        using var root = searchBase == "" ? new DirectoryEntry() : new DirectoryEntry("LDAP://" + searchBase);
        using var search = new DirectorySearcher(root, "(&(objectCategory=computer)(!(userAccountControl:1.2.840.113556.1.4.803:=2)))") { PageSize = 500 };
        search.PropertiesToLoad.AddRange(new[] { "name", "operatingSystem", "distinguishedName", "lastLogonTimestamp", "servicePrincipalName",
            "operatingSystemVersion", "userAccountControl", "primaryGroupID", "location", "memberOf", "objectGUID" });
        var found = new List<AdPc>();
        int skipped = 0;
        using var results = search.FindAll();
        foreach (SearchResult r in results)
        {
            ct.ThrowIfCancellationRequested();
            string Value(string key) => r.Properties[key].Count > 0 ? r.Properties[key][0].ToString() : "";
            var os = Value("operatingSystem");
            bool cluster = r.Properties["servicePrincipalName"].Cast<object>().Any(s => s.ToString().StartsWith("MSClusterVirtualServer", StringComparison.OrdinalIgnoreCase));
            bool stale = staleDays > 0 && (!long.TryParse(Value("lastLogonTimestamp"), out var t) || DateTime.FromFileTimeUtc(t) < DateTime.UtcNow.AddDays(-staleDays));
            if (cluster || stale || !os.Contains("Windows", StringComparison.OrdinalIgnoreCase)) { skipped++; continue; }
            var ou = Regex.Match(Value("distinguishedName"), @"(?<!\\),(?:OU|CN)=((?:\\.|[^,])+)").Groups[1].Value.Replace("\\", "");
            var path = string.Join(" / ", Regex.Matches(Value("distinguishedName"), @"(?<!\\),OU=((?:\\.|[^,])+)").Select(m => m.Groups[1].Value.Replace("\\", "")).Reverse());
            // Writable domain controllers have the server trust flag; read-only ones have primary group 521
            bool dc = (int.TryParse(Value("userAccountControl"), out var uac) && (uac & 0x2000) != 0) || Value("primaryGroupID") is "516" or "521";
            var build = Regex.Match(Value("operatingSystemVersion"), @"\((\d+)\)").Groups[1].Value;
            var direct = r.Properties["memberOf"].Cast<object>().Select(g => g.ToString()).Where(groups.ContainsKey).ToList();
            var chains = direct.SelectMany(g => GroupPaths(g, groups, new HashSet<string>(StringComparer.OrdinalIgnoreCase)))
                .Distinct(StringComparer.OrdinalIgnoreCase).Take(200).ToList();
            var names = direct.Select(g => groups[g].Name).OrderBy(n => n).ToList();
            var adGuid = r.Properties["objectGUID"].Count > 0 && r.Properties["objectGUID"][0] is byte[] gb && gb.Length == 16 ? new Guid(gb).ToString() : "";
            found.Add(new AdPc(Value("name"), os, ou, os.Contains("Server", StringComparison.OrdinalIgnoreCase), path,
                dc, build, Value("location"), chains, names, adGuid));
        }
        return (found, skipped);
    }

    // All groups of the domain, also when the computer search is limited to one OU: groups often live elsewhere
    static Dictionary<string, (string Name, string[] Parents)> ReadAdGroups(string searchBase, CancellationToken ct)
    {
        var domain = Regex.Match(searchBase, @"^([^=/]+/)?.*?(DC=.*)$", RegexOptions.IgnoreCase);
        using var root = domain.Success ? new DirectoryEntry("LDAP://" + domain.Groups[1].Value + domain.Groups[2].Value) : new DirectoryEntry();
        using var search = new DirectorySearcher(root, "(objectCategory=group)") { PageSize = 500 };
        search.PropertiesToLoad.AddRange(new[] { "name", "distinguishedName", "memberOf" });
        var groups = new Dictionary<string, (string, string[])>(StringComparer.OrdinalIgnoreCase);
        using var results = search.FindAll();
        foreach (SearchResult r in results)
        {
            ct.ThrowIfCancellationRequested();
            if (r.Properties["distinguishedName"].Count == 0 || r.Properties["name"].Count == 0) continue;
            var name = r.Properties["name"][0].ToString().Replace('|', ' ').Replace(" / ", "/");   // both are separators here
            groups[r.Properties["distinguishedName"][0].ToString()] = (name, r.Properties["memberOf"].Cast<object>().Select(g => g.ToString()).ToArray());
        }
        return groups;
    }

    // Walks up through parent groups. "seen" stops groups that are members of each other.
    static IEnumerable<string> GroupPaths(string dn, Dictionary<string, (string Name, string[] Parents)> groups, HashSet<string> seen)
    {
        seen.Add(dn);
        var parents = groups[dn].Parents.Where(p => groups.ContainsKey(p) && !seen.Contains(p)).ToList();
        if (parents.Count == 0) yield return groups[dn].Name;
        else
            foreach (var p in parents)
                foreach (var path in GroupPaths(p, groups, seen))
                    yield return path + " / " + groups[dn].Name;
        seen.Remove(dn);
    }

    // Adds new devices. A group already set on a device is kept.
    public static int ImportAd(List<AdPc> pcs, bool byOu)
    {
        var known = Database.Sql("SELECT name FROM devices").Rows.Cast<DataRow>().Select(r => r[0].ToString()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        int added = 0;
        foreach (var pc in pcs.Where(p => Regex.IsMatch(p.Name, @"^[A-Za-z0-9._-]+$")))
        {
            if (!known.Contains(pc.Name)) added++;
            Database.Sql("INSERT OR IGNORE INTO devices(name,status) VALUES(@p0,'New')", pc.Name);
            try { DeviceStore.CheckIdentity(pc.Name, pc.AdGuid, null); }
            catch (InvalidOperationException ex) { Logger.Log(pc.Name, ex.Message, "ERROR"); continue; }
            Database.Sql("UPDATE devices SET os=COALESCE(NULLIF(os,''),@p1), grp=COALESCE(NULLIF(grp,''),@p2) WHERE name=@p0",
                pc.Name, pc.Os, byOu ? pc.Ou : pc.Server ? "Servers" : "Workstations");
            Database.Sql("UPDATE devices SET ou=@p1 WHERE name=@p0", pc.Name, pc.Path);   // AD is the source for OUs
            Database.Sql("UPDATE devices SET role=@p1, build=@p2, location=@p3, adgroups=@p4, memberof=@p5 WHERE name=@p0",
                pc.Name, pc.Dc ? "Domain controller" : pc.Server ? "Member server" : "Endpoint", pc.Build, pc.Location,
                pc.Groups.Count == 0 ? "" : "|" + string.Join("|", pc.Groups) + "|", string.Join(", ", pc.MemberOf));
        }
        Reports.Audit("all", "Import from AD", $"{added} added, {pcs.Count} read");
        return added;
    }
}
