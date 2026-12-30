// Industrial console layout, top to bottom: command header, search & status strip, device rack beside updates, action deck
partial class MainForm
{
    readonly ToolStrip chips = new() { GripStyle = ToolStripGripStyle.Hidden, Dock = DockStyle.Fill };
    static readonly string[] ChipNames = { "All", "Compliant", "Missing patches", "Restart or rescan", "Failed" };
    static readonly string[][] ChipStatuses = { null, new[] { DeviceStatus.Compliant }, new[] { DeviceStatus.MissingPatches }, new[] { DeviceStatus.RebootPending, DeviceStatus.DeployedRescan, DeviceStatus.Incomplete }, new[] { DeviceStatus.Failed, DeviceStatus.FailedRebootPending } };
    int chip;
    Button filterButton, resetFilterButton, scanButton, patchButton, actionsButton, adButton, stopBarButton;
    SplitContainer activity;
    ToolStripButton activityToggle;
    ToolStripLabel repoLink;

    static Padding Pad(int x, int y) => new(Theme.Px(x), Theme.Px(y), Theme.Px(x), Theme.Px(y));

    static string ShortPath(string full, int maxChars = 44)
    {
        if (string.IsNullOrEmpty(full) || full.Length <= maxChars) return full;
        int tail = Math.Min(26, Math.Max(12, maxChars - 14));
        int head = Math.Max(3, maxChars - tail - 4);
        return full[..head] + "...\\" + full[^tail..].TrimStart('\\');
    }

    // Top industrial command bar: wordmark, mode tag, repo link, activity log, tools, account
    ToolStrip BuildHeader(ToolStripDropDownButton more)
    {
        var header = new ToolStrip { ShowItemToolTips = false, Dock = DockStyle.Top, AutoSize = false, Height = Theme.Px(48) };
        Theme.Style(header, Theme.PanelHead);
        header.Padding = Pad(10, 4);

        ToolStripItem badge = Theme.Logo != null
            ? new ToolStripLabel { Image = Theme.Logo, ImageScaling = ToolStripItemImageScaling.SizeToFit, AutoSize = false, Size = new Size(Theme.Px(30), Theme.Px(30)), Margin = new Padding(0, Theme.Px(1), Theme.Px(8), 0) }
            : new ToolStripLabel("\u25A0") { Font = Theme.Bold, ForeColor = Theme.Accent, Margin = new Padding(0, 0, Theme.Px(6), 0) };
        var name = new ToolStripLabel(App.Name.ToUpperInvariant()) { Font = Theme.Title, ForeColor = Theme.Ink, Margin = new Padding(0, 0, Theme.Px(10), 0) };
        var div = new ToolStripSeparator { Margin = new Padding(Theme.Px(2), Theme.Px(6), Theme.Px(10), Theme.Px(6)) };
        var role = new ToolStripLabel("ZERO-AGENT PATCH CONSOLE") { Font = Theme.Caption, ForeColor = Theme.Muted, Margin = new Padding(0, Theme.Px(2), Theme.Px(16), 0) };
        header.Items.AddRange(new ToolStripItem[] { badge, name, div, role });

        activityToggle = new ToolStripButton("Activity log", null, (_, _) => { ShowPage(false); ShowActivity(activity.Panel2Collapsed); }) { Name = "outline" };
        more.Name = "outline";
        login.Name = "outline";

        repoLink = new ToolStripLabel
        {
            IsLink = true, LinkColor = Theme.Accent, ActiveLinkColor = Theme.AccentDark, VisitedLinkColor = Theme.Accent,
            Font = Theme.MonoSmall, Margin = new Padding(0, 0, Theme.Px(12), 0), LinkBehavior = LinkBehavior.HoverUnderline
        };
        repoLink.Click += (_, _) =>
        {
            try
            {
                Directory.CreateDirectory(Repository.Repo);
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Repository.Repo) { UseShellExecute = true });
            }
            catch (Exception ex) { Say("", "Cannot open repository: " + ex.Message, true); }
        };
        SyncRepoLink();

        foreach (var i in new ToolStripItem[] { login, more, activityToggle, repoLink })
        {
            Theme.Roomy(i);
            i.Alignment = ToolStripItemAlignment.Right;
            header.Items.Add(i);
        }
        var palette = new ToolStripDropDownButton("\u25A0") { Name = "outline", ToolTipText = "Change accent color", ForeColor = Theme.Accent, Alignment = ToolStripItemAlignment.Right, Margin = new Padding(Theme.Px(2), Theme.Px(1), Theme.Px(6), Theme.Px(1)) };
        palette.DropDown.Renderer = new FlatRenderer();
        foreach (var (label, ac, dk, sf) in new[]
        {
            ("Signal Amber", Color.FromArgb(245, 158, 11), Color.FromArgb(251, 191, 36), Color.FromArgb(44, 35, 20)),
            ("Electric Cyan", Color.FromArgb(14, 165, 233), Color.FromArgb(56, 189, 248), Color.FromArgb(16, 37, 51)),
            ("Emerald", Color.FromArgb(34, 197, 94), Color.FromArgb(74, 222, 128), Color.FromArgb(14, 42, 27)),
            ("Violet", Color.FromArgb(139, 92, 246), Color.FromArgb(167, 139, 250), Color.FromArgb(34, 26, 56)),
            ("Crimson", Color.FromArgb(239, 68, 68), Color.FromArgb(248, 113, 113), Color.FromArgb(48, 18, 21))
        })
        {
            var item = new ToolStripMenuItem(label) { ForeColor = ac };
            item.Click += (_, _) => { Theme.SetAccent(ac, dk, sf); palette.ForeColor = ac; repoLink.LinkColor = ac; Invalidate(true); };
            palette.DropDownItems.Add(item);
        }
        header.Items.Insert(header.Items.IndexOf(login), palette);
        repoLink.MouseEnter += (_, _) => Tips.Show(header, "Open repository folder:\n" + Repository.Repo);
        repoLink.MouseLeave += (_, _) => Tips.Hide();
        return header;
    }

    void SyncRepoLink()
    {
        if (repoLink == null) return;
        repoLink.Text = "REPO: " + ShortPath(Repository.Repo);
        repoLink.ToolTipText = "Open repository folder: " + Repository.Repo;
    }

    // Search box, status chips, filters and device import triggers
    Control BuildToolbar(Control filterPanel)
    {
        Theme.Style(chips, Theme.PanelHead);
        chips.ShowItemToolTips = false;
        chips.Padding = Pad(4, 2);
        for (int i = 0; i < ChipNames.Length; i++)
        {
            int at = i;
            var b = new ToolStripButton(ChipNames[i], null, (_, _) => PickChip(at))
            {
                Font = Theme.Caption, Margin = Pad(2, 1), Padding = Pad(7, 4)
            };
            chips.Items.Add(b);
        }

        find.PlaceholderText = "Search device, status, OS... (Ctrl+F)";
        find.BackColor = Theme.Well;
        find.ForeColor = Theme.Ink;
        find.BorderStyle = BorderStyle.None;
        find.Font = Theme.MonoSmall;
        find.Dock = DockStyle.Fill;
        find.TextChanged += (_, _) => SearchSoon();
        find.KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape && find.Text != "") { find.Clear(); e.Handled = true; } };
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.Control && e.KeyCode == Keys.F && Session.LoggedIn) { find.Focus(); find.SelectAll(); e.Handled = true; } };

        // recessed industrial search well with crisp border and vector lens icon
        var searchBox = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Well, Padding = new Padding(Theme.Px(26), Theme.Px(6), Theme.Px(6), Theme.Px(4)), Margin = new Padding(0, 0, Theme.Px(8), 0) };
        searchBox.Paint += (_, e) =>
        {
            var g = e.Graphics;
            using (var pen = new Pen(find.Focused ? Theme.Accent : Theme.Edge))
                g.DrawRectangle(pen, 0, 0, searchBox.Width - 1, searchBox.Height - 1);
            var mode = g.SmoothingMode;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            int cy = searchBox.Height / 2;
            using var lens = new Pen(find.Focused ? Theme.Accent : Theme.Muted, Math.Max(1.3f, Theme.Px(1)));
            g.DrawEllipse(lens, Theme.Px(8), cy - Theme.Px(5), Theme.Px(8), Theme.Px(8));
            g.DrawLine(lens, Theme.Px(15), cy + Theme.Px(2), Theme.Px(19), cy + Theme.Px(6));
            g.SmoothingMode = mode;
        };
        find.GotFocus += (_, _) => searchBox.Invalidate();
        find.LostFocus += (_, _) => searchBox.Invalidate();
        searchBox.Controls.Add(find);

        resetFilterButton = BarButton("Reset filters", 104);
        resetFilterButton.Click += (_, _) => { ClearFilters(); Search(); SyncToolbar(); };
        filterButton = BarButton("Filters", 96);
        filterButton.Click += (_, _) => { filterPanel.Visible = !filterPanel.Visible; SyncToolbar(); };

        var addButton = BarButton("+ Add devices", 122);
        addButton.Click += (_, _) => add.PerformClick();
        adButton = BarButton("Add from AD", 114, primary: true);
        adButton.Click += (_, _) => adImport.PerformClick();

        var row = new TableLayoutPanel
        {
            Dock = DockStyle.Top, Height = Theme.Px(40), ColumnCount = 6, RowCount = 1,
            BackColor = Theme.PanelHead, Padding = new Padding(Theme.Px(6), Theme.Px(5), Theme.Px(6), Theme.Px(5)), Margin = Padding.Empty
        };
        row.Paint += (_, e) => { using var pen = new Pen(Theme.Line); e.Graphics.DrawRectangle(pen, 0, 0, row.Width - 1, row.Height - 1); };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Theme.Px(246)));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Theme.Px(112)));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Theme.Px(104)));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Theme.Px(130)));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Theme.Px(122)));
        row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        row.Controls.Add(searchBox, 0, 0); row.Controls.Add(chips, 1, 0); row.Controls.Add(resetFilterButton, 2, 0); row.Controls.Add(filterButton, 3, 0); row.Controls.Add(addButton, 4, 0); row.Controls.Add(adButton, 5, 0);
        find.TabIndex = 0; chips.TabIndex = 1; resetFilterButton.TabIndex = 2; filterButton.TabIndex = 3; addButton.TabIndex = 4; adButton.TabIndex = 5;
        return row;
    }

    // Word / Excel style tabbed ribbon toolbar organized by feature group
    Control BuildRibbon(ToolStripDropDownButton more)
    {
        var ribbonTabs = new FlatTabs { Dock = DockStyle.Top, Height = Theme.Px(68) };

        ToolStrip MakeStrip()
        {
            var s = new ToolStrip { Dock = DockStyle.Fill, GripStyle = ToolStripGripStyle.Hidden, ShowItemToolTips = true, Padding = new Padding(Theme.Px(8), Theme.Px(4), Theme.Px(8), Theme.Px(4)) };
            Theme.Style(s, Theme.Surface);
            return s;
        }

        ToolStripButton Rib(ToolStrip s, string text, Action a, string look = "outline")
        {
            var b = new ToolStripButton(text, null, (_, _) => a()) { Name = look, Font = Theme.Small, Padding = new Padding(Theme.Px(8), Theme.Px(3), Theme.Px(8), Theme.Px(3)), Margin = new Padding(Theme.Px(2), Theme.Px(1), Theme.Px(2), Theme.Px(1)) };
            s.Items.Add(b);
            return b;
        }

        // Tab 1: Home (daily fleet operations)
        var home = MakeStrip();
        Rib(home, "+ Add devices", () => add.PerformClick());
        Rib(home, "Add from AD", () => adImport.PerformClick(), "primary");
        home.Items.Add(new ToolStripSeparator());
        Rib(home, "Scan", () => scan.PerformClick());
        Rib(home, "Patch selected", () => patch.PerformClick());
        Rib(home, "Verify & rescan", () => restart.PerformClick());
        Rib(home, "Restart", () => reboot.PerformClick());
        Rib(home, "Retry failed", () => retry.PerformClick());
        home.Items.Add(new ToolStripSeparator());
        Rib(home, "Wake on LAN", () => wake.PerformClick());
        Rib(home, "Remove selected", () => remove.PerformClick(), "danger");
        Rib(home, "Stop task", () => cancel.PerformClick(), "danger");

        // Tab 2: Deploy & Tools
        var dep = MakeStrip();
        Rib(dep, "Download updates", () => download.PerformClick());
        Rib(dep, "Deploy selected", () => deploy.PerformClick(), "primary");
        dep.Items.Add(new ToolStripSeparator());
        Rib(dep, "Install MSI...", () => msi.PerformClick());
        Rib(dep, "Enable wake...", () => wakeSetup.PerformClick());
        Rib(dep, "Set MAC...", () => setMac.PerformClick());
        dep.Items.Add(new ToolStripSeparator());
        Rib(dep, "Clean up leftovers", CleanNow);
        Rib(dep, "Repository...", () => repo.PerformClick());

        // Tab 3: Reports & Logs (surfaces reports that were previously hidden inside More tools)
        var rep = MakeStrip();
        Rib(rep, "Compliance report (HTML)", SaveCompliance, "primary");
        Rib(rep, "Export missing CSV", ExportCsv);
        rep.Items.Add(new ToolStripSeparator());
        Rib(rep, "Audit log", OpenAudit);
        Rib(rep, "Open app log", OpenLog);
        Rib(rep, "Open reports folder", () =>
        {
            try
            {
                var dir = Path.Combine(App.Data, "reports");
                Directory.CreateDirectory(dir);
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(dir) { UseShellExecute = true });
            }
            catch (Exception ex) { Say("", "Cannot open reports folder: " + ex.Message, true); }
        });

        // Tab 4: View & Settings
        var view = MakeStrip();
        Rib(view, "Reset filters", () => { ClearFilters(); Search(); SyncToolbar(); });
        Rib(view, "Toggle activity log", () => { ShowPage(false); ShowActivity(activity.Panel2Collapsed); });
        Rib(view, "Clear messages", () => wipe.PerformClick());
        view.Items.Add(new ToolStripSeparator());
        Rib(view, "More settings...", () => more.ShowDropDown());

        ribbonTabs.TabPages.Add(Page("Home", home));
        ribbonTabs.TabPages.Add(Page("Deploy", dep));
        ribbonTabs.TabPages.Add(Page("Reports", rep));
        ribbonTabs.TabPages.Add(Page("View", view));
        return ribbonTabs;
    }

    static Button BarButton(string text, int width, bool primary = false)
    {
        var b = Theme.Button(text, primary);
        b.Width = Theme.Px(width); b.Height = Theme.Px(28);
        b.Anchor = AnchorStyles.Right; b.Margin = new Padding(Theme.Px(6), 0, 0, 0);
        return b;
    }

    // Bottom elevated industrial Action Deck: selection readout, suggested step, hardware switches
    Control BuildActionBar()
    {
        next.Click += (_, _) => nextAction();
        patchButton = Theme.Button("Patch selected"); patchButton.Click += (_, _) => patch.PerformClick();
        scanButton = Theme.Button("Scan"); scanButton.Click += (_, _) => scan.PerformClick();
        stopBarButton = Theme.Button("Stop task", danger: true); stopBarButton.Click += (_, _) => StopTask();
        actionsButton = Theme.Button("All actions  \u25B4");

        var menu = new ContextMenuStrip { Renderer = new FlatRenderer(), ShowImageMargin = false };
        actionsButton.Click += (_, _) =>
        {
            menu.Items.Clear();
            ToolStripItem[] steps = { patch, null, scan, download, deploy, restart, reboot, retry, null, wake, remove };
            foreach (var source in steps)
            {
                if (source == null) { menu.Items.Add(new ToolStripSeparator()); continue; }
                var label = source.Enabled || !why.TryGetValue(source, out var reason) ? source.Text : $"{source.Text}  \u2013  {reason}";
                var item = new ToolStripMenuItem(label, null, (_, _) => source.PerformClick()) { Enabled = source.Enabled };
                menu.Items.Add(item);
            }
            menu.Show(actionsButton, new Point(actionsButton.Width, 0), ToolStripDropDownDirection.AboveLeft);
        };

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, WrapContents = false, BackColor = Color.Transparent, Margin = Padding.Empty, Padding = new Padding(0, Theme.Px(4), 0, 0) };
        foreach (var (b, width) in new[] { (stopBarButton, 108), (scanButton, 92), (patchButton, 134), (next, 196), (actionsButton, 126) })
        {
            b.Width = Theme.Px(width); b.Height = Theme.Px(32); b.Margin = new Padding(Theme.Px(6), 0, 0, 0);
            buttons.Controls.Add(b);
        }

        chosenLabel.Font = Theme.MonoSmall;
        chosenLabel.ForeColor = Theme.Accent;
        var text = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent };
        text.Controls.Add(chosenLabel); text.Controls.Add(hint);
        text.Resize += (_, _) =>
        {
            chosenLabel.Location = new Point(0, Theme.Px(2));
            hint.SetBounds(0, Theme.Px(18), Math.Max(0, text.Width - Theme.Px(8)), Theme.Px(20));
        };

        var inner = new AuroraPanel { Frosted = true, Dock = DockStyle.Fill, Padding = Pad(12, 6) };
        inner.Controls.Add(text); inner.Controls.Add(buttons);
        var outer = new Panel { Dock = DockStyle.Bottom, Height = Theme.Px(58), BackColor = Color.Transparent, Padding = new Padding(0, Theme.Px(6), 0, 0) };
        outer.Controls.Add(inner);
        return outer;
    }

    void ShowActivity(bool on)
    {
        activity.Panel2Collapsed = !on;
        if (activityToggle != null) activityToggle.Checked = on;
    }

    // Keeps the labels and the action bar in step with the screen
    void SyncToolbar()
    {
        if (filterButton == null) return;
        int active = combos.Count(c => c.SelectedIndex > 0);
        filterButton.Text = active == 0 ? "Filters" : $"Filters ({active})";
        for (int i = 0; i < chips.Items.Count; i++) ((ToolStripButton)chips.Items[i]).Checked = i == chip;
        if (lamps != null) for (int i = 0; i < lamps.Length; i++) lamps[i].Active = i > 0 && i == chip;
        bool some = devices.SelectedRows.Count > 0;
        stopBarButton.Visible = cts != null;
        scanButton.Visible = cts == null && some && next.Text != "Scan selected";
        patchButton.Visible = cts == null && some;
        scanButton.Enabled = scan.Enabled; patchButton.Enabled = patch.Enabled;
        actionsButton.Enabled = cts == null;
    }

    void SetChips(params object[] counts)
    {
        int N(int i) => counts[i] is DBNull or null ? 0 : Convert.ToInt32(counts[i]);
        if (lamps != null) for (int i = 0; i < lamps.Length; i++) lamps[i].Set(N(i), N(0), N(1));
        for (int i = 0; i < chips.Items.Count; i++)
            chips.Items[i].Text = $"{ChipNames[i].ToUpperInvariant()}  {N(i)}";
    }

    string ChipText() => ChipStatuses[chip] is { } wanted ? $"status IN ({string.Join(",", wanted.Select(s => $"'{s}'"))})" : "";

    // A chip shows only those devices and selects them, ready for an action
    void PickChip(int which)
    {
        ClearFilters();
        chip = which;
        Search();
        devices.SelectAll();
        SyncToolbar();
    }
}
