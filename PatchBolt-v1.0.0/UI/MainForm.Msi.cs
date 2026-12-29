partial class MainForm
{
    async Task InstallMsi(CancellationToken ct)
    {
        var names = Selected();
        var (f, footer) = Theme.Dialog("Install MSI", $"Install MSI on {names.Count} PC(s)", 540, 312);
        using var owned = f;
        Label Caption(string text, int top) => new() { Left = 20, Top = top, Width = 500, Height = 18, Text = text, ForeColor = Theme.Muted };
        var path = new TextBox { Left = 20, Top = 76, Width = 396, PlaceholderText = "MSI file" };
        var browse = Theme.Button("Browse..."); browse.SetBounds(424, 73, 96, 30);
        var token = new TextBox { Left = 20, Top = 132, Width = 500, UseSystemPasswordChar = true };
        var extra = new TextBox { Left = 20, Top = 188, Width = 500, PlaceholderText = "NAME=value NAME2=\"two words\"" };
        var err = new Label { Left = 20, Top = 222, Width = 500, Height = 28, ForeColor = Theme.Bad, UseMnemonic = false };
        var ok = Theme.Button("Install", primary: true);
        var no = Theme.Button("Cancel"); no.DialogResult = DialogResult.Cancel;
        browse.Click += (_, _) =>
        {
            using var d = new OpenFileDialog { Filter = "Windows Installer|*.msi" };
            if (d.ShowDialog(f) == DialogResult.OK) path.Text = d.FileName;
        };
        ok.Click += (_, _) =>
        {
            var file = path.Text.Trim();
            var key = token.Text.Trim();
            if (!File.Exists(file) || !file.EndsWith(".msi", StringComparison.OrdinalIgnoreCase)) err.Text = "Choose an .msi file";
            else if (key == "" && Path.GetFileName(file).Contains("Sentinel", StringComparison.OrdinalIgnoreCase)) err.Text = "SentinelOne needs the site token";
            else if (!Regex.IsMatch(key, @"^[A-Za-z0-9+/=_\-]*$")) err.Text = "The token has spaces or unexpected characters";
            else if (!Regex.IsMatch(extra.Text.Trim(), "^(\\s*[A-Za-z_][\\w.]*=(\"[^\"]*\"|[^\\s\"]+))*$")) err.Text = "Extra properties must look like NAME=value";
            else f.DialogResult = DialogResult.OK;
        };
        f.Controls.AddRange(new Control[] { Caption("Installer", 54), path, browse, Caption("SentinelOne site token (leave empty for other installers)", 112), token,
            Caption("Extra properties (optional)", 168), extra, err });
        footer.Controls.AddRange(new Control[] { no, ok }); f.AcceptButton = ok; f.CancelButton = no;
        path.TabIndex = 0; browse.TabIndex = 1; token.TabIndex = 2; extra.TabIndex = 3; footer.TabIndex = 4;
        if (Theme.Show(f, this) != DialogResult.OK) return;

        var msi = path.Text.Trim();
        var (siteToken, props) = (token.Text.Trim(), extra.Text.Trim());
        state.Text = "Reading the installer...";
        var hash = await Task.Run(() => { using var s = File.OpenRead(msi); return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(s)); }, ct);
        var action = $"Install MSI {Path.GetFileName(msi)} (SHA-256 {hash})";
        var brake = new FailureBrake(BrakeLimit);
        await AsConfirmed("install MSI", names, () => Each(names, "Install MSI", InstallsAtOnce, ct,
            (n, t) => Reports.Audited(n, action, () => RemoteJobs.InstallMsi(n, msi, hash, siteToken, props, t)), brake: brake));
    }
}
