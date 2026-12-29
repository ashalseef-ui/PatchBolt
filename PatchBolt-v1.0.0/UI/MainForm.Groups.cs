partial class MainForm
{
    ToolStripItem adImport;
    ToolStripMenuItem groupMenu;

    void BuildGroupMenu(ToolStripDropDownButton more)
    {
        groupMenu = new ToolStripMenuItem("Groups");
        groupMenu.DropDown.Renderer = new FlatRenderer();
        groupMenu.DropDownItems.Add("(loading)");
        groupMenu.DropDownOpening += (_, _) =>
        {
            groupMenu.DropDownItems.Clear();
            foreach (DataRow r in Database.Sql("SELECT grp, COUNT(*) FROM devices WHERE grp<>'' GROUP BY grp ORDER BY grp").Rows)
            {
                var name = r[0].ToString();
                groupMenu.DropDownItems.Add($"Select {name.Replace("&", "&&")} ({r[1]})", null, (_, _) => SelectGroup(name));
            }
            groupMenu.DropDownItems.Add("Set group for selected...", null, (_, _) => SetGroup()).Enabled = Selected().Count > 0;
        };
        more.DropDownItems.Add(groupMenu);
    }

    void SelectGroup(string name)
    {
        var members = Database.Sql("SELECT name FROM devices WHERE grp=@p0", name).Rows.Cast<DataRow>().Select(r => r[0].ToString()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        ClearFilters(); Search();   // all members must be visible to be selected
        loading = true;
        devices.ClearSelection();
        foreach (DataGridViewRow row in devices.Rows) row.Selected = members.Contains(row.Cells["name"].Value.ToString());
        loading = false;
        RefreshSelection();
    }

    void SetGroup()
    {
        var names = Selected();
        var (f, footer) = Theme.Dialog("Set group", $"Set group for {names.Count} device(s)", 400, 200);
        using var owned = f;
        var box = new TextBox { Left = 20, Top = 66, Width = 360, PlaceholderText = "Group name, for example Pilot (empty removes it)" };
        var ok = Theme.Button("Save", primary: true); ok.DialogResult = DialogResult.OK;
        var no = Theme.Button("Cancel"); no.DialogResult = DialogResult.Cancel;
        f.Controls.Add(box); footer.Controls.AddRange(new Control[] { no, ok }); f.AcceptButton = ok; f.CancelButton = no;
        box.TabIndex = 0; footer.TabIndex = 1;
        if (Theme.Show(f, this) != DialogResult.OK) return;
        foreach (var n in names) Database.Sql("UPDATE devices SET grp=@p1 WHERE name=@p0", n, box.Text.Trim());
        Reload();
    }

    async Task ImportFromAd(CancellationToken ct)
    {
        var (f, footer) = Theme.Dialog("Import from AD", "Import from Active Directory", 500, 420);
        using var owned = f;
        var where = new TextBox { Left = 20, Top = 76, Width = 460, PlaceholderText = "Empty = whole domain, or OU=PCs,DC=corp,DC=local" };
        var caption = new Label { Left = 20, Top = 54, Width = 460, Height = 18, Text = "Search in", ForeColor = Theme.Muted };
        var byOu = new CheckBox { Left = 20, Top = 118, Width = 460, Text = "Group by OU name (otherwise Servers / Workstations)" };
        var recent = new CheckBox { Left = 20, Top = 150, Width = 460, Text = "Skip computers not seen for 45 days", Checked = true };
        var typeCaption = new Label { Left = 20, Top = 186, Width = 460, Height = 18, Text = "Computers", ForeColor = Theme.Muted };
        var type = new ComboBox { Left = 20, Top = 208, Width = 460, DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, BackColor = Theme.Raised, ForeColor = Theme.Ink };
        type.Items.AddRange(new object[] { "All Windows computers", "Servers only", "Endpoints only" }); type.SelectedIndex = 0;
        var groupCaption = new Label { Left = 20, Top = 244, Width = 460, Height = 18, Text = "Only members of this AD group (sub-groups included)", ForeColor = Theme.Muted };
        var member = new TextBox { Left = 20, Top = 266, Width = 460, PlaceholderText = "Empty = no group limit" };
        var ok = Theme.Button("Search", primary: true); ok.DialogResult = DialogResult.OK;
        var no = Theme.Button("Cancel"); no.DialogResult = DialogResult.Cancel;
        f.Controls.AddRange(new Control[] { caption, where, byOu, recent, typeCaption, type, groupCaption, member }); footer.Controls.AddRange(new Control[] { no, ok }); f.AcceptButton = ok; f.CancelButton = no;
        where.TabIndex = 0; byOu.TabIndex = 1; recent.TabIndex = 2; type.TabIndex = 3; member.TabIndex = 4; footer.TabIndex = 5;
        if (Theme.Show(f, this) != DialogResult.OK) return;

        var (path, days, ou) = (where.Text.Trim(), recent.Checked ? 45 : 0, byOu.Checked);
        state.Text = "Reading Active Directory...";
        var (kind, group) = (type.SelectedIndex, member.Text.Trim());
        Track("Active Directory", "Import", "Running", "Reading computers...");
        var (found, skipped) = await Task.Run(() => ActiveDirectory.ReadAd(path, days, ct), ct);
        Track("Active Directory", "Import", "Done", $"{found.Count} computers found");
        if (kind != 0) found = found.Where(p => p.Server == (kind == 1)).ToList();
        if (group != "") found = found.Where(p => p.Groups.Any(g => g.Split(" / ").Contains(group, StringComparer.OrdinalIgnoreCase))).ToList();
        int servers = found.Count(p => p.Server);
        var question = $"Found {found.Count} Windows computers ({servers} servers, {found.Count - servers} workstations, {found.Count(p => p.Dc)} of the servers are domain controllers). Skipped {skipped} (stale, cluster or not Windows).\n\nImport them?";
        if (!ConfirmThemed("Import from AD", "Import computers?", question, "Import")) { workData.Clear(); return; }   // declined: no result to show
        Say("", $"Imported from AD: {ActiveDirectory.ImportAd(found, ou)} new devices");
    }

    bool ConfirmThemed(string title, string heading, string message, string okText)
    {
        var (f, footer) = Theme.Dialog(title, heading, 480, 230);
        using var owned = f;
        var info = new Label { Left = 20, Top = 58, Width = 440, Height = 96, Text = message, ForeColor = Theme.Text, UseMnemonic = false };
        var ok = Theme.Button(okText, primary: true); ok.DialogResult = DialogResult.OK;
        var no = Theme.Button("Cancel"); no.DialogResult = DialogResult.Cancel;
        f.Controls.Add(info); footer.Controls.AddRange(new Control[] { no, ok }); f.AcceptButton = ok; f.CancelButton = no;
        return Theme.Show(f, this) == DialogResult.OK;
    }
}
