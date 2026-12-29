partial class MainForm
{
    void LoginOut()
    {
        if (Session.LoggedIn) { Session.Logout(); ForgetScreen(); } else Dialogs.Login();
        UpdateButtons();
    }

    void RepoSettings()
    {
        var (f, footer) = Theme.Dialog("Repository location", "Repository location", 540, 220);
        using var owned = f;
        var path = new TextBox { Left = 20, Top = 62, Width = 396, Text = Repository.Repo };
        var browse = Theme.Button("Browse..."); browse.SetBounds(424, 59, 96, 30);
        long bytes = 0;
        try { bytes = new DirectoryInfo(Repository.Repo).EnumerateFiles().Sum(x => x.Length); } catch (IOException) { }
        var info = new Label { Left = 20, Top = 100, Width = 500, Height = 44, Text = $"Current folder size: {Format.Size(bytes)}. Existing files are not moved.", ForeColor = Theme.Muted, UseMnemonic = false };
        var ok = Theme.Button("Save", primary: true); ok.DialogResult = DialogResult.OK;
        var no = Theme.Button("Cancel"); no.DialogResult = DialogResult.Cancel;
        browse.Click += (_, _) =>
        {
            using var d = new FolderBrowserDialog { SelectedPath = path.Text };
            if (d.ShowDialog(f) == DialogResult.OK) path.Text = d.SelectedPath;
        };
        f.Controls.AddRange(new Control[] { path, browse, info }); footer.Controls.AddRange(new Control[] { no, ok }); f.AcceptButton = ok; f.CancelButton = no;
        path.TabIndex = 0; browse.TabIndex = 1; footer.TabIndex = 2;
        if (Theme.Show(f, this) != DialogResult.OK) return;
        try
        {
            if (!Path.IsPathFullyQualified(path.Text.Trim())) throw new ArgumentException("Enter a full path, such as D:\\Repo or \\\\server\\share");
            Repository.SetRepo(path.Text.Trim()); SyncRepoLink(); Say("", "Repository: " + Repository.Repo); RefreshSelection();
        }
        catch (Exception ex) { Say("", ex.Message, true); }
    }

    void ClearAll()
    {
        var (f, footer) = Theme.Dialog("Master clear all", "Clear everything?", 480, 290);
        using var owned = f;
        var info = new Label { Left = 20, Top = 56, Width = 440, Height = 76, Text = "Deletes all devices, scan results, logs, saved login and settings. The audit log and protected list are kept.\nThis cannot be undone. Type CLEAR to confirm." };
        var files = new CheckBox { Left = 20, Top = 140, Width = 440, Text = "Also delete downloaded update files in the repository", Checked = true };
        var word = new TextBox { Left = 20, Top = 176, Width = 440 };
        var ok = Theme.Button("Clear all", danger: true); ok.Enabled = false; ok.DialogResult = DialogResult.OK;
        var no = Theme.Button("Cancel"); no.DialogResult = DialogResult.Cancel;
        word.TextChanged += (_, _) => ok.Enabled = word.Text == "CLEAR";
        f.Controls.AddRange(new Control[] { info, files, word }); footer.Controls.AddRange(new Control[] { no, ok }); f.CancelButton = no;
        files.TabIndex = 0; word.TabIndex = 1; footer.TabIndex = 2;
        if (Theme.Show(f, this) != DialogResult.OK) return;
        try
        {
            DeviceStore.ClearAll(files.Checked);
            installedCache.Clear(); lastSelection = ""; picked.Clear(); workData.Clear(); messageData.Clear(); ClearInstalled(); level = "All"; errors = 0; state.Text = "Ready";
        }
        catch (Exception ex) { Say("", ex.Message, true); }
        Reload();
    }

    void ClearInstalled()
    {
        Grids.Bind(installed, null); installedDevice = ""; tabs.TabPages[1].Text = "Installed updates"; tabs.SelectedIndex = 0;
    }

    void AddDevices()
    {
        var (f, footer) = Theme.Dialog("Add devices", "Add devices", 440, 400);
        using var owned = f;
        var hint = new Label { Left = 20, Top = 52, Width = 400, Height = 22, Text = "Names, IPs or ranges (pcd-001:010), one per line", ForeColor = Theme.Muted };
        var t = new TextBox { Left = 20, Top = 80, Width = 400, Height = 246, Multiline = true, ScrollBars = ScrollBars.Vertical, AcceptsReturn = true };
        var ok = Theme.Button("Add", primary: true); ok.DialogResult = DialogResult.OK;
        var no = Theme.Button("Cancel"); no.DialogResult = DialogResult.Cancel;
        f.Controls.AddRange(new Control[] { hint, t }); footer.Controls.AddRange(new Control[] { no, ok }); f.CancelButton = no;
        t.TabIndex = 0; footer.TabIndex = 1;
        if (Theme.Show(f, this) == DialogResult.OK) { Say("", $"Processed {DeviceStore.AddDevices(t.Text)} devices"); Reload(); }
    }

    void Remove()
    {
        var names = Selected();
        if (names.Count == 0 || !Dialogs.Ask(this, App.Name, $"Remove {names.Count} device(s)?\n\nAlso deletes their scan results, log entries and downloads no other device needs.", "Remove", "Cancel", danger: true, defaultNo: true)) return;
        foreach (var n in names)
        {
            try { DeviceStore.RemoveDevice(n); } catch (Exception ex) { Say(n, ex.Message, true); continue; }
            foreach (var table in new[] { workData, messageData })
                foreach (var r in table.Rows.Cast<DataRow>().Where(r => string.Equals(r[table == workData ? "item" : "target"].ToString(), n, StringComparison.OrdinalIgnoreCase)).ToList())
                    table.Rows.Remove(r);
            installedCache.Remove(n);
        }
        picked.IntersectWith(Database.Sql("SELECT title FROM patches").Rows.Cast<DataRow>().Select(r => r[0].ToString()));
        Reload();
    }

    void ExportCsv()
    {
        using var d = new SaveFileDialog { Filter = "CSV|*.csv", FileName = $"{App.Name}-missing-updates-{DateTime.Now:yyyy-MM-dd}.csv" };
        if (d.ShowDialog(this) != DialogResult.OK) return;
        try { Reports.ExportMissing(d.FileName, Selected()); Say("", "Exported " + d.FileName); }
        catch (Exception ex) { Say("", ex.Message, true); }
    }

    void SaveCompliance()
    {
        using var d = new SaveFileDialog { Filter = "Web page|*.html", FileName = $"{App.Name}-compliance-{DateTime.Now:yyyy-MM-dd}.html" };
        if (d.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            Reports.SaveCompliance(d.FileName); Say("", "Report saved: " + d.FileName);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(d.FileName) { UseShellExecute = true });
        }
        catch (Exception ex) { Say("", ex.Message, true); }
    }

    void OpenLog()
    {
        try
        {
            Logger.Log("", "Log opened");
            var copy = Path.Combine(Path.GetTempPath(), $"{App.Name}-log-{DateTime.Now:HHmmss}.txt");   // a copy, so the real log is never locked
            File.Copy(Logger.LogFile, copy, true);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(copy) { UseShellExecute = true });
        }
        catch (Exception ex) { Say("", ex.Message, true); }
    }

    void OpenAudit()
    {
        if (!File.Exists(Reports.AuditFile)) { Say("", "Nothing has been audited yet"); return; }
        try
        {
            var copy = Path.Combine(Path.GetTempPath(), $"{App.Name}-audit-{DateTime.Now:HHmmss}.csv");   // a copy, so the real log is never locked
            File.Copy(Reports.AuditFile, copy, true);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(copy) { UseShellExecute = true });
        }
        catch (Exception ex) { Say("", ex.Message, true); }
    }
}
