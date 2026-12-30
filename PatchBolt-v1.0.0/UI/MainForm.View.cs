partial class MainForm
{
    readonly TextBox find = new() { Dock = DockStyle.Fill, BorderStyle = BorderStyle.FixedSingle };

    // Hidden rows drop out of the selection, so actions only reach devices you can see
    void FilterDevices(DataTable t)
    {
        var q = Regex.Replace(find.Text.Trim(), @"[\[\]*%]", "[$0]").Replace("'", "''");
        var text = q == "" ? "" : $"name LIKE '%{q}%' OR status LIKE '%{q}%' OR grp LIKE '%{q}%' OR os LIKE '%{q}%' OR ou LIKE '%{q}%' OR subnet LIKE '%{q}%' OR role LIKE '%{q}%' OR memberof LIKE '%{q}%' OR location LIKE '%{q}%'";
        var chosen = string.Join(" AND ", new[] { FilterText(), ChipText() }.Where(x => x != ""));
        var both = text == "" ? chosen : chosen == "" ? text : $"({text}) AND {chosen}";
        var group = FillGroups(t, both);
        t.DefaultView.RowFilter = group == "" ? both : both == "" ? group : $"({both}) AND ({group})";
    }

    void Search()
    {
        if (devices.DataSource is not DataTable t) return;
        var keep = Selected().ToHashSet();
        loading = true;
        FilterDevices(t);
        devices.ClearSelection();
        Reselect(keep);
        loading = false;
        RefreshSelection();
    }

    // Keeps the device selection after a refresh
    void Reload()
    {
        var keep = Selected().ToHashSet();
        loading = true;
        var dt = Grids.Typed(Database.Sql(@"SELECT d.name, d.status, (SELECT COUNT(*) FROM patches p WHERE p.device=d.name) AS missing,
            (SELECT SUM(size) FROM patches p WHERE p.device=d.name) AS size, (SELECT COUNT(*) FROM patches p WHERE p.device=d.name AND p.size IS NULL) AS size_unknown, CASE WHEN EXISTS(SELECT 1 FROM cleanup c WHERE c.device=d.name) THEN 'Pending' ELSE '' END AS cleanup, d.os, d.lastscan,
            CASE WHEN IFNULL(d.note,'')<>'' THEN d.note WHEN IFNULL(d.eol,'')<>'' THEN d.eol WHEN EXISTS(SELECT 1 FROM outcome o WHERE o.device=d.name) THEN (SELECT SUM(CASE WHEN o.checked='verified' THEN 1 ELSE 0 END) || '/' || COUNT(*) || ' verified' FROM outcome o WHERE o.device=d.name) ELSE '' END AS note,
            d.mac, d.grp, d.ou, d.subnet, d.role, d.build, d.location, d.memberof, d.adgroups FROM devices d ORDER BY d.name"));
        dt.Columns.Add("select", typeof(bool)).SetOrdinal(0);
        foreach (DataRow r in dt.Rows) r["select"] = keep.Contains(r["name"].ToString());
        Grids.Bind(devices, dt);
        if (devices.DataSource is DataTable list) { FillFilters(list); FilterDevices(list); }
        Reselect(keep);
        loading = false;
        var staleCutoff = DateTime.Now.AddDays(-Reports.StaleDays).ToString("yyyy-MM-dd HH:mm");
        var c = Database.Sql(@"SELECT COUNT(*),
            SUM(status='Compliant' AND IFNULL(eol,'')='' AND lastscan>=@p0),
            SUM(status='Missing patches'),
            SUM(status IN ('Reboot pending','Deployed, rescan','Incomplete')),
            SUM(status IN ('Failed','Failed, reboot pending'))
            FROM devices", staleCutoff).Rows[0];
        SetChips(c[0], c[1], c[2], c[3], c[4]);
        RefreshSelection();
    }

    // Everything on screen follows the selected device(s)
    void RefreshSelection()
    {
        var names = Selected();
        var key = string.Join("|", names.OrderBy(n => n));
        if (key != lastSelection) { lastSelection = key; missing.EndEdit(); picked.Clear(); level = "All"; }
        ShowMissing();
        ShowCached();
        ShowDetails();

        // Hide processing rows and messages that belong to devices not selected
        var others = names.Count == 0 ? new List<string>() : devices.Rows.Cast<DataGridViewRow>().Select(r => r.Cells["name"].Value.ToString())
            .Except(names, StringComparer.OrdinalIgnoreCase).Select(n => $"'{n.Replace("'", "''")}'").ToList();
        string Hide(string column) => others.Count == 0 ? "" : $"{column} NOT IN ({string.Join(",", others)})";
        workData.DefaultView.RowFilter = Hide("item");
        messageData.DefaultView.RowFilter = Hide("target");
        UpdateButtons();
    }

    // Installed list of the one selected device, if it was read in this session
    void ShowCached()
    {
        var names = Selected();
        bool found = installedCache.TryGetValue(names.Count == 1 ? names[0] : "", out var c);
        installedDevice = found ? names[0] : "";
        if (installed.DataSource != c.Table) Grids.Bind(installed, c.Table);
        tabs.TabPages[1].Text = found ? $"Installed (read {c.Time})" : "Installed";
    }

    void ShowMissing()
    {
        var names = Selected();
        if (names.Count == 0) { Grids.Bind(missing, null); Filter(); return; }
        var t = Grids.Typed(Database.Sql($@"SELECT COALESCE(NULLIF(MAX(p.severity),''),'Unspecified') AS severity, p.kb, p.title, MAX(p.size) AS size, COUNT(*) AS devices,
            MAX(CASE WHEN d.status IN ('Failed','Failed, reboot pending','Reboot pending','Deployed, rescan','Incomplete') THEN 'Old, rescan' ELSE 'Current' END) AS results, MIN(d.lastscan) AS lastscan,
            CASE WHEN MAX(p.verified)=1 THEN 'Catalog' ELSE 'Not verified' END AS size_source,
            MAX(p.urls) AS urls, {Database.SeverityRank} AS rank FROM patches p JOIN devices d ON d.name=p.device
            WHERE p.device IN ({string.Join(",", names.Select((_, i) => "@p" + i))}) GROUP BY p.kb, p.title
            ORDER BY rank, p.title NOT LIKE '%Servicing Stack%'", names.ToArray<object>()));
        t.Columns.Add("select", typeof(bool)).SetOrdinal(0);
        t.Columns.Add("repo", typeof(string));
        foreach (DataRow r in t.Rows)
        {
            var urls = r["urls"].ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
            r["select"] = picked.Contains(r["title"].ToString());
            r["repo"] = !Repository.Installable(urls) ? "No repo package" : urls.All(u => File.Exists(Repository.RepoFileFast(u))) ? "Ready" : "Not downloaded";
        }
        Grids.Bind(missing, t);
        Filter();
    }

    // All selected updates, including those hidden by the severity filter
    List<DataRow> Picked() => missing.DataSource is DataTable t ? t.Rows.Cast<DataRow>().Where(r => picked.Contains((string)r["title"])).ToList() : new();

    // Selects or deselects the rows shown under the current severity filter
    void SelectAll(bool on)
    {
        if (missing.DataSource is not DataTable t) return;
        missing.EndEdit();
        BindingContext[t].EndCurrentEdit();
        foreach (var v in t.DefaultView.Cast<DataRowView>().ToList())
        {
            var title = (string)v.Row["title"];
            if (on) picked.Add(title); else picked.Remove(title);
            v.Row["select"] = on;
        }
        UpdateButtons();
    }

    void SelectCriticalImportant()
    {
        if (missing.DataSource is not DataTable t) return;
        missing.EndEdit();
        BindingContext[t].EndCurrentEdit();
        foreach (DataRow r in t.Rows)
            if ((string)r["severity"] is "Critical" or "Important") { picked.Add((string)r["title"]); r["select"] = true; }
        UpdateButtons();
    }

    void ClearPicked()
    {
        picked.Clear();
        if (missing.DataSource is DataTable t)
        {
            missing.EndEdit();
            BindingContext[t].EndCurrentEdit();
            foreach (DataRow r in t.Rows) r["select"] = false;
        }
        UpdateButtons();
    }

    void Filter()
    {
        var t = missing.DataSource as DataTable;
        foreach (var b in filters.Items.OfType<ToolStripButton>().Where(x => x.Tag != null))
        {
            var l = (string)b.Tag;
            int n = t == null ? 0 : t.Rows.Cast<DataRow>().Count(r => l == "All" || (string)r["severity"] == l);
            b.Text = $"{l} ({n})"; b.Checked = l == level;
            b.Visible = l == "All" || l == level || n > 0;   // empty severities take no room
        }
        if (t != null) t.DefaultView.RowFilter = level == "All" ? "" : $"severity = '{level}'";
        UpdateButtons();
    }

    // Enables only what makes sense right now. While a task runs, only Cancel.
    void UpdateButtons()
    {
        bool idle = cts == null, on = idle && devices.Rows.Count > 0;
        int chosen = devices.SelectedRows.Count;
        bool rows = on && tabs.SelectedIndex == 0 && missing.Rows.Count > 0, ticked = on && Picked().Count > 0;
        ApplyLock();
        SyncProgress();
        login.Text = Session.LoggedIn ? "Logout" + (Session.User == "" ? "" : $" ({Session.User})") : "Login";
        login.Enabled = adImport.Enabled = groupMenu.Enabled = add.Enabled = repo.Enabled = clear.Enabled = audit.Enabled = idle;
        SmartButtons(idle, on);
        wakeSetup.Enabled = msi.Enabled = on && chosen > 0;
        setMac.Enabled = on && chosen == 1;
        show.Enabled = on && Session.LoggedIn && chosen == 1;
        var missingTable = missing.DataSource as DataTable;
        var selRows = Picked();
        int totalUpdates = missingTable?.Rows.Count ?? 0, selCount = selRows.Count;
        long selBytes = selRows.Sum(r => r["size"] is DBNull ? 0L : Convert.ToInt64(r["size"]));
        int selUnknown = selRows.Count(r => r["size"] is DBNull), noPkg = selRows.Count(r => (string)r["repo"] == "No repo package");
        bool anyVisibleUnchecked = missingTable != null && missingTable.DefaultView.Cast<DataRowView>().Any(v => v.Row["select"] is not true);
        bool anyCritImpUnchecked = missingTable != null && missingTable.Rows.Cast<DataRow>().Any(r => (string)r["severity"] is "Critical" or "Important" && r["select"] is not true);
        all.Enabled = rows && anyVisibleUnchecked;
        critImp.Enabled = on && tabs.SelectedIndex == 0 && anyCritImpUnchecked;
        none.Enabled = on && tabs.SelectedIndex == 0 && selCount > 0;
        none.Text = selCount > 0 ? $"Clear ({selCount})" : "Clear";
        pickedLabel.Text = totalUpdates == 0 ? "" : $"{selCount} of {totalUpdates} selected"
            + (selCount > 0 && selBytes > 0 ? $" ({Format.Size(selBytes)}{(selUnknown > 0 ? "+" : "")})" : "")
            + (noPkg > 0 ? $" · {noPkg} no pkg" : "");
        uninstall.Enabled = on && Session.LoggedIn && tabs.SelectedIndex == 1 && installedDevice != "" && installed.SelectedRows.Count == 1 && !Cell(SelectedUpdate(), "protection").StartsWith(KbProtection.Blocked);
        protect.Enabled = idle && installedDevice != "" && installed.SelectedRows.Count == 1;
        export.Enabled = on && missing.Rows.Count > 0;
        cancel.Enabled = !idle;
        chosenLabel.Text = devices.Rows.Count == 0 ? "" : $"{chosen} of {devices.Rows.Count} selected";
        SyncToolbar();
        if (adButton != null) adButton.Enabled = idle;
        foreach (var g in new[] { devices, missing, installed }) g.Invalidate();   // empty-grid hints depend on selection and login
        devices.Enabled = tabs.Enabled = devices.Rows.Count > 0;   // stays scrollable while a task runs
        UpdateNextStep();
    }

    void Reselect(ICollection<string> keep)
    {
        if (keep.Count == 0) return;
        devices.ClearSelection();
        foreach (DataGridViewRow r in devices.Rows) r.Selected = keep.Contains(r.Cells["name"].Value.ToString());
    }
}
