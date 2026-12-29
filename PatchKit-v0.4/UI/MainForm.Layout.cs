// The screen, top to bottom: header, search and status, device list beside its updates, action bar
partial class MainForm
{
    readonly ToolStrip chips = new() { GripStyle = ToolStripGripStyle.Hidden, Dock = DockStyle.Fill };
    static readonly string[] ChipNames = { "All", "Compliant", "Missing patches", "Restart or rescan", "Failed" };
    static readonly string[][] ChipStatuses = { null, new[] { "Compliant" }, new[] { "Missing patches" }, new[] { "Reboot pending", "Deployed, rescan", "Incomplete" }, new[] { "Failed", "Failed, reboot pending" } };
    int chip;   // which status chip narrows the list; 0 = all
    Button filterButton, scanButton, patchButton, actionsButton, adButton, stopBarButton;
    SplitContainer activity;
    ToolStripButton activityToggle;
    ToolStripLabel repoLink;

    static Padding Pad(int x, int y) => new(Theme.Px(x), Theme.Px(y), Theme.Px(x), Theme.Px(y));

    // Name, the two pages, then account, tools and the activity log on the right
    ToolStrip BuildHeader(ToolStripDropDownButton more)
    {
        var header = new ToolStrip { ShowItemToolTips = false, Dock = DockStyle.Top, AutoSize = false, Height = Theme.Px(42) };
        Theme.Style(header, Theme.Surface);
        header.Padding = Pad(8, 3);
        activityToggle = new ToolStripButton("Activity log", null, (_, _) => { ShowPage(false); ShowActivity(activity.Panel2Collapsed); });
        repoLink = new ToolStripLabel { IsLink = true, LinkColor = Theme.Accent, ActiveLinkColor = Theme.Ink, VisitedLinkColor = Theme.Accent, Font = Theme.Small, Margin = new Padding(0, 0, Theme.Px(14), 0) };
        repoLink.Click += (_, _) => { try { Directory.CreateDirectory(Repository.Repo); System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Repository.Repo) { UseShellExecute = true }); } catch (Exception ex) { Say("", "Cannot open repository: " + ex.Message, true); } };
        SyncRepoLink();
        var name = new ToolStripLabel(App.Name) { Font = Theme.Title, ForeColor = Theme.Ink, Margin = new Padding(0, 0, Theme.Px(24), 0) };
        header.Items.Add(name);
        foreach (var i in new ToolStripItem[] { login, more, activityToggle, repoLink }) { Theme.Roomy(i); i.Alignment = ToolStripItemAlignment.Right; header.Items.Add(i); }
        return header;
    }

    void SyncRepoLink()
    {
        if (repoLink == null) return;
        repoLink.Text = "Repo: " + Repository.Repo;
        repoLink.ToolTipText = "Open repository folder: " + Repository.Repo;
    }

    // Search, status chips, filters and add
    Control BuildToolbar(Control filterPanel)
    {
        Theme.Style(chips, Theme.Surface);
        chips.ShowItemToolTips = false;
        chips.Padding = Pad(4, 3);
        for (int i = 0; i < ChipNames.Length; i++)
        {
            int at = i;
            var b = new ToolStripButton(ChipNames[i], null, (_, _) => PickChip(at)) { Margin = Pad(2, 0), Padding = Pad(6, 3) };
            chips.Items.Add(b);
        }

        find.PlaceholderText = "Search name, status, group or OS (Ctrl+F)";
        find.BackColor = Theme.Raised; find.ForeColor = Theme.Ink;
        find.Dock = DockStyle.None; find.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        find.TextChanged += (_, _) => SearchSoon();
        find.KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape && find.Text != "") { find.Clear(); e.Handled = true; } };
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.Control && e.KeyCode == Keys.F && Session.LoggedIn) { find.Focus(); find.SelectAll(); e.Handled = true; } };

        filterButton = BarButton("Filters", 110);
        filterButton.Click += (_, _) => { filterPanel.Visible = !filterPanel.Visible; SyncToolbar(); };

        var addButton = BarButton("+ Add devices", 124);
        addButton.Click += (_, _) => add.PerformClick();
        adButton = BarButton("Add from AD", 112, primary: true);
        adButton.Click += (_, _) => adImport.PerformClick();

        var row = new TableLayoutPanel { Dock = DockStyle.Top, Height = Theme.Px(38), ColumnCount = 5, RowCount = 1, BackColor = Color.Transparent, Padding = new Padding(0, 0, 0, Theme.Px(4)), Margin = Padding.Empty };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Theme.Px(250)));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Theme.Px(118)));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Theme.Px(132)));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Theme.Px(120)));
        row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        find.Margin = new Padding(0, 0, Theme.Px(8), 0);
        row.Controls.Add(find, 0, 0); row.Controls.Add(chips, 1, 0); row.Controls.Add(filterButton, 2, 0); row.Controls.Add(addButton, 3, 0); row.Controls.Add(adButton, 4, 0);
        find.TabIndex = 0; chips.TabIndex = 1; filterButton.TabIndex = 2; addButton.TabIndex = 3; adButton.TabIndex = 4;
        return row;
    }

    static Button BarButton(string text, int width, bool primary = false)
    {
        var b = Theme.Button(text, primary);
        b.Width = Theme.Px(width); b.Height = Theme.Px(30);
        b.Anchor = AnchorStyles.Right; b.Margin = new Padding(Theme.Px(6), 0, 0, 0);
        return b;
    }

    // What is selected, the suggested next step, and the rest behind one menu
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
                // a greyed action says why, after its name
                var label = source.Enabled || !why.TryGetValue(source, out var reason) ? source.Text : $"{source.Text}  \u2013  {reason}";
                var item = new ToolStripMenuItem(label, null, (_, _) => source.PerformClick()) { Enabled = source.Enabled };
                menu.Items.Add(item);
            }
            menu.Show(actionsButton, new Point(actionsButton.Width, 0), ToolStripDropDownDirection.AboveLeft);
        };

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, WrapContents = false, BackColor = Color.Transparent, Margin = Padding.Empty };
        foreach (var (b, width) in new[] { (stopBarButton, 110), (scanButton, 100), (patchButton, 140), (next, 200), (actionsButton, 130) })
        {
            b.Width = Theme.Px(width); b.Height = Theme.Px(30); b.Margin = new Padding(Theme.Px(8), 0, 0, 0);
            buttons.Controls.Add(b);
        }
        var text = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent };
        text.Controls.Add(chosenLabel); text.Controls.Add(hint);
        text.Resize += (_, _) =>
        {
            chosenLabel.Location = new Point(0, 0);
            hint.SetBounds(0, Theme.Px(15), text.Width, Theme.Px(19));
        };
        var inner = new AuroraPanel { Frosted = true, Dock = DockStyle.Fill, Padding = Pad(10, 4) };
        inner.Controls.Add(text); inner.Controls.Add(buttons);
        var outer = new Panel { Dock = DockStyle.Bottom, Height = Theme.Px(48), BackColor = Color.Transparent, Padding = new Padding(0, Theme.Px(6), 0, 0) };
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
        filterButton.Text = active == 0 ? "Filters" : $"Filters ({active})";   // a closed panel must not hide that it is filtering
        for (int i = 0; i < chips.Items.Count; i++) ((ToolStripButton)chips.Items[i]).Checked = i == chip;
        if (lamps != null) for (int i = 0; i < lamps.Length; i++) lamps[i].Active = i > 0 && i == chip;
        bool some = devices.SelectedRows.Count > 0;
        // the suggested button never appears twice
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
            chips.Items[i].Text = $"{ChipNames[i]}  {(counts[i] is DBNull or null ? 0 : Convert.ToInt32(counts[i]))}";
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
