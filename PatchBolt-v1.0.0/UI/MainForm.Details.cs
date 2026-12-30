// Machine spec sheet: the Device details tab, opened by double-click or the right-click menu
partial class MainForm
{
    readonly DataGridView details = Grid();

    static readonly HashSet<string> DetailMonoLabels = new(StringComparer.OrdinalIgnoreCase)
    {
        "LAST GOOD SCAN", "OS BUILD", "IP ADDRESS", "SUBNET", "MAC ADDRESS", "BROADCAST ADDRESS",
        "HARDWARE UUID", "AD OBJECT GUID", "MISSING UPDATES"
    };

    TabPage BuildDetails()
    {
        Theme.Style(details);
        details.ColumnHeadersVisible = false;
        details.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.DisplayedCells;
        details.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        details.CellFormatting += (_, e) =>
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
            if (e.ColumnIndex == 0)
            {
                e.CellStyle.Font = Theme.Caption;
                e.CellStyle.ForeColor = Theme.Muted;
                e.CellStyle.BackColor = Theme.PanelHead;
                e.CellStyle.SelectionBackColor = Theme.AccentSoft;
            }
            else if (e.ColumnIndex == 1)
            {
                var label = details.Rows[e.RowIndex].Cells[0].Value?.ToString() ?? "";
                if (DetailMonoLabels.Contains(label)) e.CellStyle.Font = Theme.MonoSmall;
                if (label == "LAST ERROR" && e.Value?.ToString() is { Length: > 0 } s && s != "-") e.CellStyle.ForeColor = Theme.Bad;
                else if (e.Value?.ToString() == "-") e.CellStyle.ForeColor = Theme.Faint;
            }
        };
        details.DataBindingComplete += (_, _) =>
        {
            if (details.Columns.Count < 2) return;
            details.Columns[0].Width = Theme.Px(176);
            details.Columns[1].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
        };
        Theme.EmptyText(details, () => "Select one device to inspect its hardware, network, and AD datasheet.");
        return Page("Device details", details);
    }

    void ShowDetails()
    {
        var names = Selected();
        if (names.Count != 1) { details.DataSource = null; return; }
        var found = Database.Sql("SELECT *, (SELECT COUNT(*) FROM patches p WHERE p.device=d.name) AS missing FROM devices d WHERE name=@p0", names[0]);
        if (found.Rows.Count == 0) { details.DataSource = null; return; }
        var d = found.Rows[0];
        var t = Table("detail", "value");
        foreach (var (label, column) in new[] { ("Device", "name"), ("Status", "status"), ("Missing updates", "missing"), ("Last good scan", "lastscan"), ("Last error", "note"),
            ("Logged-in user", "loggeduser"), ("OS", "os"), ("OS build", "build"), ("AD role", "role"), ("OU", "ou"), ("AD groups", "memberof"), ("AD group paths", "adgroups"), ("Location", "location"),
            ("Group", "grp"), ("IP address", "ip"), ("Subnet", "subnet"), ("MAC address", "mac"), ("Broadcast address", "broadcast"),
            ("Hardware UUID", "uuid"), ("AD object GUID", "adguid") })
        {
            var value = d[column]?.ToString() ?? "";
            if (column == "adgroups") value = string.Join("\n", value.Split('|', StringSplitOptions.RemoveEmptyEntries));
            t.Rows.Add(label.ToUpperInvariant(), value == "" ? "-" : value);
        }
        details.DataSource = t;
    }

    void BuildDeviceMenu()
    {
        var menu = new ContextMenuStrip { Renderer = new FlatRenderer(), ShowImageMargin = false };
        var mirrors = new List<(ToolStripItem Item, ToolStripItem Source)>();
        void Mirror(string text, ToolStripItem source) => mirrors.Add((menu.Items.Add(text, null, (_, _) => source.PerformClick()), source));
        menu.Items.Add("Details", null, (_, _) => tabs.SelectedIndex = 2);
        menu.Items.Add("Select all devices", null, (_, _) => devices.SelectAll());
        menu.Items.Add("Clear device selection", null, (_, _) => devices.ClearSelection());
        menu.Items.Add(new ToolStripSeparator());
        Mirror("Scan", scan); Mirror("Verify and rescan", restart); Mirror("Restart", reboot); Mirror("Wake on LAN", wake); Mirror("Show installed", show);
        menu.Items.Add(new ToolStripSeparator());
        var group = menu.Items.Add("Set group...", null, (_, _) => SetGroup());
        var mac = menu.Items.Add("Set MAC address...", null, (_, _) => SetMac());
        var forceStop = menu.Items.Add("Force stop job...", null, async (_, _) => await ForceStopSelected());
        Mirror("Remove selected", remove);
        menu.Opening += (_, _) =>
        {
            foreach (var (item, source) in mirrors) item.Enabled = source.Enabled;
            group.Enabled = cts == null;
            mac.Enabled = forceStop.Enabled = cts == null && devices.SelectedRows.Count == 1;
        };
        devices.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) tabs.SelectedIndex = 2; };
        devices.CellMouseDown += (_, e) =>
        {
            if (e.Button != MouseButtons.Right || e.RowIndex < 0) return;
            var row = devices.Rows[e.RowIndex];
            if (!row.Selected) { devices.ClearSelection(); row.Selected = true; }
            menu.Show(Cursor.Position);
        };
    }

    async Task ForceStopSelected()
    {
        var names = Selected();
        if (names.Count != 1) return;
        var host = names[0];
        if (!Dialogs.Ask(this, "Force stop job",
            $"Stop and delete any running PatchBolt task on {host}?\n\nWarning: Forcing a hung install task to stop can leave Windows servicing interrupted. Only use this when an install is truly stuck.",
            "Force stop", "Cancel", danger: true, defaultNo: true)) return;
        await Step("Force stopping", ct => Each(new List<string> { host }, "Force stop", 1, ct, RemoteJobs.ForceStop, wake: "none"));
    }
}
