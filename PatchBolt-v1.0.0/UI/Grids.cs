using System.Data;

// Column sorting and moving that survive refreshes (order is also saved between runs)
static class Grids
{
    static readonly Dictionary<string, string> sorts = new(), orders = new();
    static bool binding;
    static string LayoutFile => Path.Combine(App.Data, "layout.txt");

    static readonly HashSet<string> MonoColumns = new(StringComparer.OrdinalIgnoreCase)
    {
        "kb", "size", "missing", "devices", "lastscan", "time", "installed_on",
        "build", "mac", "broadcast", "subnet", "ip", "uuid", "adguid"
    };

    public static void Setup(DataGridView g, string name)
    {
        g.Name = name;
        g.AllowUserToOrderColumns = true;
        g.AllowUserToResizeColumns = true;
        if (orders.Count == 0 && File.Exists(LayoutFile))
            foreach (var p in File.ReadAllLines(LayoutFile).Select(l => l.Split('=', 2)).Where(p => p.Length == 2)) orders[p[0]] = p[1].Replace("size_gb", "size");
        g.CellFormatting += (_, e) =>
        {
            if (e.ColumnIndex < 0 || e.RowIndex < 0) return;
            var colName = g.Columns[e.ColumnIndex].Name;
            if (colName == "name" && name == "devices") e.CellStyle.Font = Theme.MonoBold;
            else if (MonoColumns.Contains(colName)) e.CellStyle.Font = Theme.MonoSmall;
            if (colName != "size") return;
            var cells = g.Rows[e.RowIndex].Cells;
            bool none = g.Columns.Contains("missing") && Convert.ToInt32(cells["missing"].Value) == 0;
            int unknown = g.Columns.Contains("size_unknown") ? Convert.ToInt32(cells["size_unknown"].Value) : 0;
            e.Value = none ? "" : Format.Size(e.Value, unknown);
            e.FormattingApplied = true;
        };
        g.ColumnWidthChanged += (_, e) =>
        {
            if (binding || g.Columns.Count == 0 || e.Column.AutoSizeMode == DataGridViewAutoSizeColumnMode.Fill) return;
            orders[name + ".w." + e.Column.Name] = e.Column.Width.ToString();
            Save();
        };
        g.DataBindingComplete += (_, _) => Apply(g);
        g.ColumnDisplayIndexChanged += (_, _) =>
        {
            if (binding) return;
            orders[name] = string.Join(",", g.Columns.Cast<DataGridViewColumn>().OrderBy(c => c.DisplayIndex).Select(c => c.Name));
            Save();
        };
    }

    static void Save()
    {
        try { File.WriteAllLines(LayoutFile, orders.Select(o => o.Key + "=" + o.Value)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    public static void Bind(DataGridView g, DataTable t)
    {
        if (g.DataSource is DataTable old) sorts[g.Name] = old.DefaultView.Sort;
        if (t != null && sorts.TryGetValue(g.Name, out var s)) t.DefaultView.Sort = s;
        binding = true;
        g.DataSource = t;
        binding = false;
        if (t != null) Apply(g);
    }

    static void Apply(DataGridView g)
    {
        bool was = binding;
        binding = true;
        if (orders.TryGetValue(g.Name, out var order))
        {
            int i = 0;
            foreach (var n in order.Split(','))
                if (g.Columns.Contains(n)) g.Columns[n].DisplayIndex = i++;
        }
        else if (g.Name == "missing")
        {
            int i = 0;
            foreach (var n in new[] { "select", "kb", "severity", "title", "size", "devices", "repo", "results", "lastscan", "size_source" })
                if (g.Columns.Contains(n)) g.Columns[n].DisplayIndex = i++;
        }
        foreach (DataGridViewColumn c in g.Columns)
        {
            c.SortMode = c.Name == "severity" ? DataGridViewColumnSortMode.Programmatic : DataGridViewColumnSortMode.Automatic;
            c.ReadOnly = c.Name != "select";
            if (c.Name is "urls" or "rank" or "size_unknown" or "adgroups") c.Visible = false;
            if (g.Name == "devices" && c.Name is not ("select" or "name" or "status" or "missing" or "lastscan" or "note")) c.Visible = false;
            if (c.Name is "size" or "missing" or "devices") c.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            c.HeaderText = Header(g.Name, c.Name).ToUpperInvariant();
            c.MinimumWidth = Theme.Px(30);
            c.Resizable = DataGridViewTriState.True;
            int width = c.Name switch
            {
                "select" => 40,
                "status" when g.Name == "devices" => 152,
                "missing" when g.Name == "devices" => 72,
                "name" when g.Name == "devices" => 136,
                "note" when g.Name == "devices" => 210,
                "severity" => 112,
                "size" => 96,
                "repo" => 132,
                "devices" when g.Name == "missing" => 66,
                "title" => 420,
                "message" => 640,
                "detail" => 460,
                "details" => 320,
                "name" => g.Name == "installed" ? 300 : 140,
                "status" => 148,
                "lastscan" or "os" or "installed_on" or "item" => 146,
                "missing" or "devices" or "level" or "time" => 88,
                _ => 120
            };
            c.Width = orders.TryGetValue(g.Name + ".w." + c.Name, out var w) && int.TryParse(w, out var px) ? px : Theme.Px(width);
            if ((g.Name, c.Name) is ("devices", "note") or ("missing", "title") && !orders.ContainsKey(g.Name + ".w." + c.Name))
            {
                c.MinimumWidth = Theme.Px(c.Name == "title" ? 260 : 140);
                c.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            }
            if (c.Name == "severity" && g.DataSource is DataTable t)
                c.HeaderCell.SortGlyphDirection = !t.DefaultView.Sort.Contains("rank") ? SortOrder.None : t.DefaultView.Sort.Contains("DESC") ? SortOrder.Descending : SortOrder.Ascending;
        }
        binding = was;
    }

    static string Header(string grid, string column) => column switch
    {
        "select" => "",
        "name" => grid == "devices" ? "Device" : "Name",
        "os" => "OS",
        "mac" => "MAC",
        "grp" => "Group",
        "ou" => "OU",
        "subnet" => "Subnet",
        "memberof" => "AD groups",
        "build" => "OS build",
        "KB" or "kb" => "KB",
        "devices" when grid == "missing" => "PCs",
        "lastscan" => "Last scan",
        "note" => "Last outcome",
        _ => char.ToUpper(column[0]) + column[1..].Replace('_', ' ')
    };

    // Query results have untyped columns; give them real types so numbers sort as numbers
    public static DataTable Typed(DataTable s)
    {
        var t = new DataTable();
        foreach (DataColumn c in s.Columns)
            t.Columns.Add(c.ColumnName, s.Rows.Cast<DataRow>().Select(r => r[c]).FirstOrDefault(v => v != DBNull.Value)?.GetType() ?? typeof(string));
        foreach (DataRow r in s.Rows) t.Rows.Add(r.ItemArray);
        return t;
    }
}
