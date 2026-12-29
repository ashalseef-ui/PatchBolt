// Device filters. They combine with each other and with the search box. Hidden devices are never left selected.
partial class MainForm
{
    record Choice(string Text, string Where) { public override string ToString() => Text; }
    readonly ComboBox[] combos = Enumerable.Range(0, 9).Select(_ => new ComboBox
        { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, DropDownWidth = 300, Width = Theme.Px(140), BackColor = Theme.Well, ForeColor = Theme.Ink, Font = Theme.Small }).ToArray();
    bool filling;

    Control BuildFilters()
    {
        var row = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(Theme.Px(6), Theme.Px(5), Theme.Px(6), Theme.Px(5)), BackColor = Theme.Surface, Visible = false };
        row.Paint += (_, e) => { using var pen = new Pen(Theme.Line); e.Graphics.DrawLine(pen, 0, row.Height - 1, row.Width, row.Height - 1); e.Graphics.DrawLine(pen, 0, 0, 0, row.Height - 1); e.Graphics.DrawLine(pen, row.Width - 1, 0, row.Width - 1, row.Height - 1); };
        foreach (var c in combos) { c.Margin = new Padding(0, Theme.Px(3), Theme.Px(8), Theme.Px(3)); c.SelectedIndexChanged += (_, _) => { if (!filling) Search(); }; row.Controls.Add(c); }
        var choose = Theme.Button("Add / remove"); choose.Width = Theme.Px(110); choose.Height = Theme.Px(26);
        var menu = new ContextMenuStrip { Renderer = new FlatRenderer(), ShowImageMargin = false, ShowCheckMargin = true };
        var items = FilterNames.Select((name, i) =>
        {
            var item = new ToolStripMenuItem(name) { Checked = true };
            item.Click += (_, _) => ShowFilter(i, !item.Checked);
            menu.Items.Add(item);
            return item;
        }).ToArray();
        filterItems = items;
        menu.Closing += (_, e) => e.Cancel = e.CloseReason == ToolStripDropDownCloseReason.ItemClicked;   // stays open for several changes
        choose.Click += (_, _) => menu.Show(choose, new Point(0, choose.Height));
        for (int i = 0; i < combos.Length; i++)
        {
            int at = i;
            var own = new ContextMenuStrip { Renderer = new FlatRenderer() };
            own.Items.Add($"Remove the {FilterNames[i]} filter", null, (_, _) => ShowFilter(at, false));
            combos[i].ContextMenuStrip = own;
        }
        var reset = Theme.Button("Reset filters"); reset.Width = Theme.Px(110); reset.Height = Theme.Px(26);
        reset.Click += (_, _) => { for (int i = 0; i < combos.Length; i++) ShowFilter(i, true, save: false); SaveFilters(); ClearFilters(); Search(); };
        row.Controls.Add(choose); row.Controls.Add(reset);
        row.Controls.Add(new Label { Text = "GROUP BY", AutoSize = true, Font = Theme.Caption, ForeColor = Theme.Muted, BackColor = Color.Transparent, Margin = new Padding(Theme.Px(16), Theme.Px(8), Theme.Px(4), 0) });
        row.Controls.Add(groupBy);
        if (File.Exists(FilterFile))
            foreach (var name in File.ReadAllLines(FilterFile))
                if (Array.IndexOf(FilterNames, name) is var i and >= 0) ShowFilter(i, false, save: false);
        return row;
    }

    static readonly string[] FilterNames = { "Type", "OU", "Subnet", "OS", "Status", "Group", "AD group", "OS build", "Location" };
    static string FilterFile => Path.Combine(App.Data, "filters.txt");
    ToolStripMenuItem[] filterItems;

    // A removed filter is set back to "All", so it cannot hide devices unseen
    void ShowFilter(int i, bool on, bool save = true)
    {
        if (!on && combos[i].Items.Count > 0) combos[i].SelectedIndex = 0;
        combos[i].Visible = filterItems[i].Checked = on;
        if (save) SaveFilters();
    }

    void SaveFilters()
    {
        try { File.WriteAllLines(FilterFile, FilterNames.Where((_, i) => !filterItems[i].Checked)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }   // not worth an error
    }

    void ClearFilters()
    {
        filling = true;
        foreach (var c in combos) if (c.Items.Count > 0) c.SelectedIndex = 0;
        find.Clear();
        groupKey = "";
        chip = 0;
        filling = false;
    }

    // Rebuilds the lists from the devices we have, keeping what was chosen
    void FillFilters(DataTable t)
    {
        static string Q(string s) => s.Replace("'", "''");
        List<string> Values(string column) => t.Rows.Cast<DataRow>().Select(r => r[column].ToString()).Where(v => v != "").Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(v => v).ToList();
        void Set(int i, string all, IEnumerable<Choice> choices)
        {
            var was = (combos[i].SelectedItem as Choice)?.Text;
            combos[i].Items.Clear();
            combos[i].Items.Add(new Choice(all, ""));
            foreach (var c in choices) combos[i].Items.Add(c);
            combos[i].SelectedIndex = Math.Max(0, combos[i].Items.Cast<Choice>().ToList().FindIndex(c => c.Text == was));
        }
        filling = true;
        Set(0, "All types", new[] { new Choice("Servers", "os LIKE '%Server%'"), new Choice("Endpoints", "os <> '' AND os NOT LIKE '%Server%'"), new Choice("Domain controllers", "role = 'Domain controller'"), new Choice("Member servers", "role = 'Member server'"), new Choice("Type not known", "os IS NULL OR os = ''") });
        // every OU level is listed; choosing one includes the OUs under it
        var ous = Values("ou").SelectMany(p => { var parts = p.Split(" / "); return Enumerable.Range(1, parts.Length).Select(n => string.Join(" / ", parts.Take(n))); })
            .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(p => p);
        Set(1, "All OUs", ous.Select(p => new Choice(p, $"ou = '{Q(p)}' OR ou LIKE '{Q(Regex.Replace(p, @"[\[\]*%]", "[$0]"))} / %'")));
        Set(2, "All subnets", Values("subnet").Select(v => new Choice(v, $"subnet = '{Q(v)}'")));
        Set(3, "All OS", Values("os").Select(v => new Choice(v, $"os = '{Q(v)}'")));
        Set(4, "All statuses", Values("status").Select(v => new Choice(v, $"status = '{Q(v)}'")));
        Set(5, "All groups", Values("grp").Select(v => new Choice(v, $"grp = '{Q(v)}'")));
        // AD groups: choosing a parent includes the computers in its sub-groups
        static string L(string s) => Q(Regex.Replace(s, @"[\[\]*%]", "[$0]"));
        var adGroups = Values("adgroups").SelectMany(v => v.Split('|', StringSplitOptions.RemoveEmptyEntries))
            .SelectMany(p => { var parts = p.Split(" / "); return Enumerable.Range(1, parts.Length).Select(n => string.Join(" / ", parts.Take(n))); })
            .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(p => p);
        Set(6, "All AD groups", adGroups.Select(p => new Choice(p, $"adgroups LIKE '%|{L(p)}|%' OR adgroups LIKE '%|{L(p)} / %'")));
        Set(7, "All OS builds", Values("build").Select(v => new Choice(v, $"build = '{Q(v)}'")));
        Set(8, "All locations", Values("location").Select(v => new Choice(v, $"location = '{Q(v)}'")));
        filling = false;
    }

    string FilterText() => string.Join(" AND ", combos.Select(c => (c.SelectedItem as Choice)?.Where).Where(w => !string.IsNullOrEmpty(w)).Select(w => $"({w})"));

    // Subnets come from DNS. Shown as /24, which is an assumption about the network.
    async Task FindSubnets(CancellationToken ct)
    {
        var names = Database.Sql("SELECT name FROM devices").Rows.Cast<DataRow>().Select(r => r[0].ToString()).ToList();
        state.Text = $"Looking up subnets for {names.Count} devices...";
        Track("Subnets", "Find subnets", "Running", $"Looking up {names.Count} devices");
        using var gate = new SemaphoreSlim(32);
        var found = await Task.WhenAll(names.Select(async name =>
        {
            await gate.WaitAsync(ct);
            try
            {
                var ip = (await Dns.GetHostAddressesAsync(name, ct).WaitAsync(TimeSpan.FromSeconds(5), ct)).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork);
                var b = ip?.GetAddressBytes();
                return (name, subnet: b == null ? null : $"{b[0]}.{b[1]}.{b[2]}.0/24");
            }
            catch (Exception ex) when (ex is SocketException or TimeoutException or ArgumentException) { return (name, subnet: (string)null); }
            finally { gate.Release(); }
        }));
        foreach (var (name, subnet) in found.Where(f => f.subnet != null)) Database.Sql("UPDATE devices SET subnet=@p1 WHERE name=@p0", name, subnet);
        Say("", $"Subnets found for {found.Count(f => f.subnet != null)} of {names.Count} devices");
        Track("Subnets", "Find subnets", "Done", $"Found {found.Count(f => f.subnet != null)} of {names.Count}");
        Reload();
    }
}
