// Sidebar beside the device list: pick what to group by, then a group. Combines with search and filters.
partial class MainForm
{
    static readonly (string Name, string Column)[] GroupFields = { ("No grouping", ""), ("Location", "location"), ("OU", "ou"), ("Subnet", "subnet"),
        ("OS", "os"), ("Status", "status"), ("Group", "grp"), ("AD group", "adgroups"), ("OS build", "build") };
    static string GroupByFile => Path.Combine(App.Data, "groupby.txt");
    readonly ComboBox groupBy = new() { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat };
    readonly ListBox groupList = new() { Dock = DockStyle.Fill, BorderStyle = BorderStyle.FixedSingle, IntegralHeight = false, HorizontalScrollbar = true };
    string groupKey = "";
    bool grouping;

    Control BuildGroupSide()
    {
        var side = new Panel { Dock = DockStyle.Left, Width = Theme.Px(176), Padding = new Padding(Theme.Px(6)), BackColor = Theme.PanelHead };
        side.Paint += (_, e) => { using var pen = new Pen(Theme.Line); e.Graphics.DrawLine(pen, side.Width - 1, 0, side.Width - 1, side.Height); };
        groupBy.BackColor = groupList.BackColor = Theme.Well;
        groupBy.ForeColor = groupList.ForeColor = Theme.Ink;
        groupList.Font = Theme.MonoSmall;
        groupBy.AccessibleName = "Group devices by";
        groupList.AccessibleName = "Device groups";
        Theme.DarkScroll(groupList);
        foreach (var f in GroupFields) groupBy.Items.Add(f.Name);
        var saved = File.Exists(GroupByFile) ? File.ReadAllText(GroupByFile).Trim() : "";
        groupBy.SelectedIndex = Math.Max(0, Array.FindIndex(GroupFields, f => f.Name == saved));
        groupBy.SelectedIndexChanged += (_, _) =>
        {
            groupKey = "";
            try { File.WriteAllText(GroupByFile, (string)groupBy.SelectedItem); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            Search();
        };
        groupList.SelectedIndexChanged += (_, _) =>
        {
            if (grouping || groupList.SelectedItem is not Choice c) return;
            groupKey = c.Where;
            BeginInvoke(Search);
        };
        var caption = new Label { Dock = DockStyle.Top, Height = Theme.Px(22), Font = Theme.Caption, ForeColor = Theme.Accent, BackColor = Color.Transparent, TextAlign = ContentAlignment.MiddleLeft };
        void Sync() { caption.Text = ("BY " + (string)groupBy.SelectedItem).ToUpperInvariant(); side.Visible = groupBy.SelectedIndex > 0; }
        groupBy.SelectedIndexChanged += (_, _) => Sync();
        groupBy.Width = Theme.Px(140);
        side.Controls.Add(groupList); side.Controls.Add(caption);
        Sync();
        return side;
    }

    // Rebuilds the group list from the devices that pass search and filters; returns the chosen group's condition
    string FillGroups(DataTable t, string filter)
    {
        var column = GroupFields[Math.Max(0, groupBy.SelectedIndex)].Column;
        var rows = t.Select(filter);
        var items = new List<Choice> { new($"All devices ({rows.Length})", "") };
        static string Q(string s) => s.Replace("'", "''");
        static string L(string s) => Q(Regex.Replace(s, @"[\[\]*%]", "[$0]"));
        if (column != "")
        {
            bool ad = column == "adgroups";
            string[] Values(DataRow r) => ad ? r[column].ToString().Split('|', StringSplitOptions.RemoveEmptyEntries) : new[] { r[column].ToString() };
            var groups = rows.SelectMany(r => Values(r).DefaultIfEmpty("").Distinct(StringComparer.OrdinalIgnoreCase))
                .GroupBy(v => v, StringComparer.OrdinalIgnoreCase).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase);
            foreach (var g in groups)
            {
                var where = g.Key == "" ? $"{column} IS NULL OR {column} = ''" : ad ? $"{column} LIKE '%|{L(g.Key)}|%'" : $"{column} = '{Q(g.Key)}'";
                items.Add(new($"{(g.Key == "" ? "Not set" : g.Key)} ({g.Count()})", where));
            }
        }
        int at = items.FindIndex(c => c.Where == groupKey);
        if (at < 0) { at = 0; groupKey = ""; }
        grouping = true;
        groupList.BeginUpdate();
        int top = groupList.TopIndex;
        groupList.Items.Clear();
        groupList.Items.AddRange(items.ToArray<object>());
        groupList.SelectedIndex = at;
        groupList.TopIndex = top;
        groupList.EndUpdate();
        grouping = false;
        return groupKey;
    }
}
