static class Dialogs
{
    public static bool Login()
    {
        var (f, footer) = Theme.Dialog(App.Name + " login", "Sign in", 400, 300);
        using var owned = f;
        var ul = new Label { Left = 20, Top = 56, Width = 360, Height = 18, Text = "User name", ForeColor = Theme.Muted };
        var u = new TextBox { Left = 20, Top = 76, Width = 360, PlaceholderText = @"DOMAIN\user", Text = Session.User };
        var pl = new Label { Left = 20, Top = 110, Width = 360, Height = 18, Text = "Password", ForeColor = Theme.Muted };
        var p = new TextBox { Left = 20, Top = 130, Width = 360, UseSystemPasswordChar = true };
        var err = new Label { Left = 20, Top = 162, Width = 360, Height = 36, ForeColor = Theme.Bad, UseMnemonic = false };
        var keep = new CheckBox { Text = "Keep me logged in", Left = 20, Top = 202, Width = 220 };
        var ok = Theme.Button("Log in", primary: true);
        var win = Theme.Button("Use my Windows account"); win.Width = 200;
        ok.Click += (_, _) =>
        {
            try { Session.CheckLogin(u.Text.Trim(), p.Text); Session.User = u.Text.Trim(); Session.Pass = p.Text; Session.SignedIn(keep.Checked); f.DialogResult = DialogResult.OK; }
            catch (Exception ex) { err.Text = ex.Message; }
        };
        win.Click += (_, _) => { Session.User = Session.Pass = ""; Session.SignedIn(keep.Checked); f.DialogResult = DialogResult.OK; };
        f.Controls.AddRange(new Control[] { ul, u, pl, p, err, keep }); footer.Controls.AddRange(new Control[] { ok, win }); f.AcceptButton = ok;
        u.TabIndex = 0; p.TabIndex = 1; keep.TabIndex = 2; footer.TabIndex = 3;
        return Theme.Show(f) == DialogResult.OK;
    }

    public static bool TypeToConfirm(IWin32Window owner, string warning, string word,
        string caption = "Confirm removal", string heading = "Remove a protected kind of update?")
    {
        var (f, footer) = Theme.Dialog(caption, heading, 460, 290);
        using var owned = f;
        var info = new Label { Left = 20, Top = 56, Width = 420, Height = 98, Text = $"{warning}\nType {word} to continue.", UseMnemonic = false };
        var box = new TextBox { Left = 20, Top = 164, Width = 420 };
        var ok = Theme.Button("Continue", danger: true); ok.Enabled = false; ok.DialogResult = DialogResult.OK;
        var no = Theme.Button("Cancel"); no.DialogResult = DialogResult.Cancel;
        box.TextChanged += (_, _) => ok.Enabled = box.Text.Trim().Equals(word, StringComparison.OrdinalIgnoreCase);
        f.Controls.AddRange(new Control[] { info, box }); footer.Controls.AddRange(new Control[] { no, ok }); f.CancelButton = no;
        box.TabIndex = 0; footer.TabIndex = 1;
        return Theme.Show(f, owner) == DialogResult.OK;
    }

    // Asked again before every deploy and uninstall. Returns null when cancelled.
    public static (string User, string Pass)? Confirm(IWin32Window owner, string action, bool needAdmin = false)
    {
        var (f, footer) = Theme.Dialog("Log in to " + action, "Confirm it's you", 400, 278);
        using var owned = f;
        var why = new Label { Left = 20, Top = 50, Width = 360, Height = 20, Text = "Log in to " + action, ForeColor = Theme.Muted, UseMnemonic = false };
        var u = new TextBox { Left = 20, Top = 80, Width = 360, PlaceholderText = @"DOMAIN\user", Text = Session.User != "" ? Session.User : Environment.UserDomainName + "\\" + Environment.UserName };
        var p = new TextBox { Left = 20, Top = 118, Width = 360, PlaceholderText = "Password", UseSystemPasswordChar = true };
        var err = new Label { Left = 20, Top = 154, Width = 360, Height = 36, ForeColor = Theme.Bad, UseMnemonic = false };
        var ok = Theme.Button("Log in", primary: true);
        var no = Theme.Button("Cancel"); no.DialogResult = DialogResult.Cancel;
        ok.Click += (_, _) =>
        {
            try { Session.CheckLogin(u.Text.Trim(), p.Text, needAdmin); f.DialogResult = DialogResult.OK; }
            catch (Exception ex) { err.Text = ex.Message; p.Clear(); }
        };
        f.Controls.AddRange(new Control[] { why, u, p, err }); footer.Controls.AddRange(new Control[] { no, ok }); f.AcceptButton = ok; f.CancelButton = no;
        u.TabIndex = 0; p.TabIndex = 1; footer.TabIndex = 2;
        f.Shown += (_, _) => p.Focus();
        return Theme.Show(f, owner) == DialogResult.OK ? (u.Text.Trim(), p.Text) : null;
    }
}
