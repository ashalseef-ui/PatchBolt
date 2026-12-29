partial class MainForm : Form
{
    readonly DataGridView devices = Grid(), missing = Grid(), installed = Grid(), work = Grid(), messages = Grid();
    readonly TabControl tabs = new FlatTabs { Dock = DockStyle.Fill }, bottom = new FlatTabs { Dock = DockStyle.Fill };
    readonly ToolStrip bar = new() { GripStyle = ToolStripGripStyle.Hidden, Padding = new Padding(6) };
    readonly Label chosenLabel = new() { AutoSize = true, ForeColor = Theme.Muted, BackColor = Color.Transparent };
    readonly ToolStripStatusLabel state = new() { Text = "Ready", Spring = true, TextAlign = ContentAlignment.MiddleRight };
    readonly HashSet<string> picked = new();
    readonly DataTable workData = Table("item", "task", "status", "detail"), messageData = Table("time", "level", "target", "message");
    CancellationTokenSource cts;
    readonly ToolStripItem repo, clear, setMac, wakeSetup, export, audit, msi;   // entries of the More menu
    readonly ToolStripButton login, add, wake, scan, all, critImp, none, download, deploy, show, uninstall, cancel, restart, reboot, retry, patch, wipe, protect, remove;
    readonly ToolStripLabel pickedLabel = new() { ForeColor = Theme.Accent, Font = Theme.MonoSmall, Margin = new Padding(Theme.Px(10), 0, 0, 0) };
    readonly ToolStrip filters = new() { GripStyle = ToolStripGripStyle.Hidden, Dock = DockStyle.Top };
    static readonly string[] Levels = { "All", "Critical", "Important", "Moderate", "Low", "Unspecified" };
    string level = "All", lastSelection = "";
    readonly Dictionary<string, (DataTable Table, string Time)> installedCache = new(StringComparer.OrdinalIgnoreCase);
    List<string> beforeSort = new();
    bool loading;
    int errors;
    string installedDevice = "", current = "";

    static DataGridView Grid() => new()
    {
        Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, RowHeadersVisible = false, ShowCellToolTips = false, BackgroundColor = Theme.Surface, StandardTab = true,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None
    };
    static DataTable Table(params string[] cols) { var t = new DataTable(); foreach (var c in cols) t.Columns.Add(c); return t; }
    static TabPage Page(string title, Control c) { var p = new TabPage(title); p.Controls.Add(c); return p; }

    public MainForm()
    {
        SuspendLayout();
        Text = App.Name; Font = Theme.Body; BackColor = Theme.Canvas; ForeColor = Theme.Text; StartPosition = FormStartPosition.CenterScreen;
        if (Theme.AppIcon != null) Icon = Theme.AppIcon;
        Theme.DarkTitle(this);
        WindowState = FormWindowState.Maximized;
        var area = Screen.PrimaryScreen.WorkingArea;
        Size = new Size(Math.Min(Theme.Px(1360), area.Width), Math.Min(Theme.Px(840), area.Height));
        MinimumSize = new Size(Math.Min(Theme.Px(1100), area.Width), Math.Min(Theme.Px(620), area.Height));

        // Every action is defined here once. The action bar and menus show the ones that apply.
        Theme.Style(bar, Theme.Surface);
        patch = Btn("Patch selected PCs", async () => await Step("Patching", Patch));
        add = Btn("Add devices by name or IP...", AddDevices);
        scan = Btn("Scan", async () => await Step("Scanning", Scan));
        download = Btn("Download selected updates", async () => await Step("Downloading", Download, needLogin: false));
        deploy = Btn("Deploy selected updates", async () => await Step("Deploying", Deploy));
        restart = Btn("Verify and rescan", async () => await Step("Checking restart", CheckRestart));
        reboot = Btn("Restart", async () => await Step("Restarting", RestartPcs));
        retry = Btn("Retry failed", async () => await RetryFailed());
        wake = Btn("Wake on LAN", async () => await Step("Waking", WakeSelected, needLogin: false));
        remove = Btn("Remove selected", Remove);
        cancel = Btn("Stop task", StopTask);
        wipe = Btn("Clear messages", ClearMessages);

        var more = new ToolStripDropDownButton("More tools") { DisplayStyle = ToolStripItemDisplayStyle.Text };
        ToolStripMenuItem Item(string text, Action a) { var i = new ToolStripMenuItem(text, null, (_, _) => a()); more.DropDownItems.Add(i); return i; }
        void Line() => more.DropDownItems.Add(new ToolStripSeparator());
        adImport = Btn("Add from AD", async () => await Run("Importing from Active Directory", ImportFromAd));
        BuildGroupMenu(more);
        Line();
        setMac = Item("Set MAC address...", SetMac);
        wakeSetup = Item("Enable wake on selected PCs...", async () => await Step("Enabling wake", EnableWake));
        msi = Item("Install MSI...", async () => await Step("Installing MSI", InstallMsi));
        Item("Clean up leftovers", CleanNow);
        Item("Find subnets", async () => await Run("Finding subnets", FindSubnets)).Visible = false;
        Line();
        export = Item("Export CSV", ExportCsv); Item("Compliance report", SaveCompliance); audit = Item("Audit log", OpenAudit);
        Item("Open log", OpenLog);
        Item("Clear messages", () => wipe.PerformClick());
        repo = Item("Repository location...", RepoSettings);
        Line();
        clear = Item("Master clear all...", ClearAll);
        clear.ForeColor = Theme.Bad;
        var danger = new ToolStripMenuItem("Danger zone");   // keeps the wipe away from everyday tools
        more.DropDownItems.Remove(clear);
        danger.DropDownItems.Add(clear);
        danger.DropDown.Renderer = new FlatRenderer();
        more.DropDownItems.Add(danger);
        more.DropDown.Renderer = new FlatRenderer();
        login = new ToolStripButton("Login", null, (_, _) => LoginOut());
        var header = BuildHeader(more);
        FormClosing += (_, e) => e.Cancel = cts != null && MessageBox.Show(this, "A task is still running. Installs already started continue on the PCs, but results will not be recorded. Close anyway?",
            App.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes;

        // Severity filter and selecting
        Theme.Style(filters, Theme.PanelHead);
        filters.LayoutStyle = ToolStripLayoutStyle.Flow;
        ((FlowLayoutSettings)filters.LayoutSettings).WrapContents = true;
        filters.Padding = new Padding(Theme.Px(8), Theme.Px(5), Theme.Px(8), Theme.Px(5));
        foreach (var l in Levels)
        {
            var b = new ToolStripButton(l) { Tag = l, Font = Theme.Caption, Margin = new Padding(Theme.Px(2), Theme.Px(1), Theme.Px(2), Theme.Px(1)), Padding = new Padding(Theme.Px(7), Theme.Px(4), Theme.Px(7), Theme.Px(4)) };
            b.Click += (_, _) => { missing.EndEdit(); level = (string)b.Tag; Filter(); };
            filters.Items.Add(b);
        }
        all = new ToolStripButton("Select all", null, (_, _) => SelectAll(true)) { Name = "outline" };
        critImp = new ToolStripButton("Critical + Important", null, (_, _) => SelectCriticalImportant()) { Name = "outline" };
        none = new ToolStripButton("Clear", null, (_, _) => ClearPicked()) { Name = "outline" };
        foreach (var b in new[] { all, critImp, none }) Theme.Roomy(b);
        filters.Items.AddRange(new ToolStripItem[] { new ToolStripSeparator(), all, critImp, none, pickedLabel });

        foreach (var g in new[] { devices, missing, installed, work, messages }) { Theme.Style(g); Theme.Badges(g); Tips.Grid(g); }
        Grids.Setup(devices, "devices"); Grids.Setup(missing, "missing"); Grids.Setup(installed, "installed");
        Grids.Setup(work, "work"); Grids.Setup(messages, "messages");
        Theme.EmptyText(devices, () => "No devices to show.\nUse Add to enter names, IPs or ranges, or clear the filters.");
        Theme.EmptyText(missing, () => Selected().Count == 0 ? "Select one or more devices to see their missing updates."
            : missing.DataSource is DataTable { Rows.Count: > 0 } ? "No updates at this severity."
            : Session.LoggedIn ? "No missing updates recorded. Scan to check." : "No missing updates recorded. Log in to scan.");
        Theme.EmptyText(installed, () => Selected().Count != 1 ? "Select one device to see what is installed."
            : Session.LoggedIn ? "Choose Show installed to read this device." : "Log in, then choose Show installed.");
        Theme.EmptyText(work, () => "Progress for scans, downloads and installs appears here.");
        Theme.EmptyText(messages, () => "No messages.");

        // Installed updates have their own actions
        var installedBar = new ToolStrip { ShowItemToolTips = false, Dock = DockStyle.Top };
        Theme.Style(installedBar, Theme.PanelHead);
        installedBar.Padding = new Padding(Theme.Px(8), Theme.Px(5), Theme.Px(8), Theme.Px(5));
        show = new ToolStripButton("Show installed", null, async (_, _) => await Run("Reading installed updates", ShowInstalled)) { Name = "outline" };
        uninstall = new ToolStripButton("Uninstall", null, async (_, _) => await Run("Uninstalling", Uninstall)) { Name = "danger" };
        protect = new ToolStripButton("Protect / unprotect", null, (_, _) => ToggleProtection()) { Name = "outline" };
        foreach (var b in new[] { show, protect, uninstall }) { Theme.Roomy(b); installedBar.Items.Add(b); }
        filters.ShowItemToolTips = false;

        var missingPage = Page("Missing updates", missing); missingPage.Controls.Add(filters); tabs.TabPages.Add(missingPage);
        var installedPage = Page("Installed", installed); installedPage.Controls.Add(installedBar); tabs.TabPages.Add(installedPage);
        tabs.TabPages.Add(BuildDetails());
        bottom.TabPages.Add(Page("Processing", work)); bottom.TabPages.Add(Page("Messages and errors", messages));

        var top = new SplitContainer { Dock = DockStyle.Fill, SplitterWidth = Theme.Px(6), BackColor = Theme.Canvas };
        top.Panel1.Controls.Add(devices); top.Panel1.Controls.Add(BuildGroupSide());
        top.Panel2.Controls.Add(tabs);
        top.Panel1.BackColor = top.Panel2.BackColor = Theme.Surface;
        top.Panel1.Padding = new Padding(1);
        top.Panel1.Paint += (_, e) => { using var pen = new Pen(Theme.Line); e.Graphics.DrawRectangle(pen, 0, 0, top.Panel1.Width - 1, top.Panel1.Height - 1); };
        var main = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterWidth = Theme.Px(6), BackColor = Theme.Canvas };
        main.Panel1.Controls.Add(top); main.Panel2.Controls.Add(bottom);
        main.Panel2.BackColor = Theme.Surface;
        main.Panel2Collapsed = true;
        activity = main;

        var filterPanel = BuildFilters();
        var toolbar = BuildToolbar(filterPanel);
        var page = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent };
        page.Controls.Add(main); page.Controls.Add(filterPanel); page.Controls.Add(toolbar);
        var actionBar = BuildActionBar();
        var body = new AuroraPanel { Dock = DockStyle.Fill, Padding = new Padding(Theme.Px(6)) };
        body.Controls.Add(page); body.Controls.Add(actionBar);
        var status = new StatusStrip { BackColor = Theme.Well, ForeColor = Theme.Muted, SizingGrip = false, AutoSize = false, Height = Theme.Px(26) };
        state.Font = Theme.MonoSmall;
        status.Items.AddRange(new ToolStripItem[] { state });
        state.TextAlign = ContentAlignment.MiddleLeft;
        state.TextChanged += (_, _) => state.ForeColor = state.Text.StartsWith("Finished with") ? Theme.Bad : cts != null ? Theme.Info : Theme.Muted;
        status.Renderer = new FlatRenderer();
        var ribbon = BuildRibbon(more);
        Controls.AddRange(new Control[] { body, ribbon, header, status });
        BuildLock(body, ribbon, header, status);
        // an error must not go unseen while the log is closed
        messageData.RowChanged += (_, e) => { if (e.Row["level"] as string == "ERROR") { ShowActivity(true); bottom.SelectedIndex = 1; } };

        // glass shows whatever is behind it, so repaint when panes move
        main.SplitterMoved += (_, _) => Invalidate(true);
        top.SplitterMoved += (_, _) => Invalidate(true);
        SizeChanged += (_, _) => Invalidate(true);
        Grids.Bind(work, workData); Grids.Bind(messages, messageData);

        // Keyboard order follows the screen: header, search and status, devices, update tabs, action bar
        foreach (var s in new[] { header, chips, filters, installedBar }) Theme.Keyboard(s);
        header.TabIndex = 0; body.TabIndex = 1;
        page.TabIndex = 0; actionBar.TabIndex = 1;
        toolbar.TabIndex = 0; filterPanel.TabIndex = 1; main.TabIndex = 2;
        filters.TabIndex = 0; missing.TabIndex = 1;
        installedBar.TabIndex = 0; installed.TabIndex = 1;
        main.TabStop = top.TabStop = false;   // no invisible stop on the dividers
        BuildDashboard(body, page, actionBar);
        WireEvents();
        BuildDeviceMenu();
        BuildProgress(body, ribbon, header);
        foreach (var g in new[] { details, popupRows, popupMessages }) Tips.Grid(g);
        Tips.List(groupList); Tips.Combo(groupBy);
        foreach (var c in combos) Tips.Combo(c);
        state.MouseHover += (_, _) => { if (Tips.Cut(state.Text, state.Font, state.Width)) Tips.Show(state.Owner, state.Text); };
        state.MouseLeave += (_, _) => Tips.Hide();
        BuildScale(more);
        App.Progress = (s, pct) => BeginInvoke(() =>
        {
            if (cts != null && current != "") Track(current, "Download", "Running", s);
        });
        App.Status = (host, s) => BeginInvoke(() =>
        {
            var row = workData.Rows.Cast<DataRow>().FirstOrDefault(r => (string)r["item"] == host && (string)r["status"] == "Running");
            if (row != null) row["detail"] = s;
        });
        Load += (_, _) =>
        {
            main.SplitterDistance = main.Height * 68 / 100;
            top.SplitterDistance = Math.Min(Theme.Px(groupBy.SelectedIndex > 0 ? 740 : 580), top.Width / 2);
            Reload();
            ShowPage(false);   // devices page only
            if (App.Warning != "") { Say("", App.Warning, true); MessageBox.Show(this, App.Warning, App.Name); }
        };
        Shown += (_, _) => ApplyLock();
        FormClosing += (_, e) =>
        {
            var left = e.Cancel || cts != null ? new List<string>() : RemoteJobs.CleanupPending();
            if (left.Count == 0) return;
            if (MessageBox.Show(this, $"Cleanup is left on {left.Count} PC(s):\n\n{string.Join("\n", left.Take(15))}\n\nClean up now? No closes PatchBolt and reminds you next time.",
                App.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            e.Cancel = true;
            BeginInvoke(CleanNow);
        };
        ResumeLayout(true);
    }

    ToolStripButton Btn(string text, Action a) { var b = new ToolStripButton(text, null, (_, _) => a()); bar.Items.Add(b); return b; }
    List<string> Selected() => devices.SelectedRows.Cast<DataGridViewRow>().Select(r => r.Cells["name"].Value.ToString()).ToList();
}
