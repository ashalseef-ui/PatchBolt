static class Dialogs
{
    public static bool Login()
    {
        var (f, footer) = Theme.Dialog(App.Name + " login", "OPERATOR SIGN IN", 420, 310);
        using var owned = f;
        var ul = new Label { Left = 20, Top = 56, Width = 380, Height = 16, Text = "USER NAME", Font = Theme.Caption, ForeColor = Theme.Muted };
        var u = new TextBox { Left = 20, Top = 74, Width = 380, Font = Theme.Mono, PlaceholderText = @"DOMAIN\user", Text = Session.User };
        var pl = new Label { Left = 20, Top = 110, Width = 380, Height = 16, Text = "PASSWORD", Font = Theme.Caption, ForeColor = Theme.Muted };
        var p = new TextBox { Left = 20, Top = 128, Width = 380, UseSystemPasswordChar = true };
        var err = new Label { Left = 20, Top = 162, Width = 380, Height = 36, Font = Theme.MonoSmall, ForeColor = Theme.Bad, UseMnemonic = false };
        var keep = new CheckBox { Text = "Keep me logged in (DPAPI encrypted)", Left = 20, Top = 202, Width = 280, ForeColor = Theme.Text };
        var ok = Theme.Button("Log in", primary: true);
        var win = Theme.Button("Use Windows account"); win.Width = 178;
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
        string caption = "Confirm removal", string heading = "REMOVE PROTECTED UPDATE?")
    {
        var (f, footer) = Theme.Dialog(caption, heading.ToUpperInvariant(), 470, 294);
        using var owned = f;
        var info = new Label { Left = 20, Top = 56, Width = 430, Height = 96, Text = $"{warning}\n\nType {word} to continue.", ForeColor = Theme.Text, UseMnemonic = false };
        var box = new TextBox { Left = 20, Top = 164, Width = 430, Font = Theme.MonoBold };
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
        var (f, footer) = Theme.Dialog("Log in to " + action, "CONFIRM AUTHORIZATION", 420, 286);
        using var owned = f;
        var why = new Label { Left = 20, Top = 54, Width = 380, Height = 20, Text = ("Action: " + action).ToUpperInvariant(), Font = Theme.Caption, ForeColor = Theme.Accent, UseMnemonic = false };
        var u = new TextBox { Left = 20, Top = 82, Width = 380, Font = Theme.Mono, PlaceholderText = @"DOMAIN\user", Text = Session.User != "" ? Session.User : Environment.UserDomainName + "\\" + Environment.UserName };
        var p = new TextBox { Left = 20, Top = 120, Width = 380, PlaceholderText = "Password", UseSystemPasswordChar = true };
        var err = new Label { Left = 20, Top = 156, Width = 380, Height = 36, Font = Theme.MonoSmall, ForeColor = Theme.Bad, UseMnemonic = false };
        var ok = Theme.Button("Authorize", primary: true);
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

    public static void Alert(IWin32Window owner, string title, string message, bool warn = false)
    {
        int lines = Math.Clamp((message ?? "").Split('\n').Length, 3, 14);
        int h = Math.Clamp(136 + lines * 19, 200, 440);
        var (f, footer) = Theme.Dialog(title, title.ToUpperInvariant(), 500, h);
        using var owned = f;
        var box = new TextBox { Left = 20, Top = 56, Width = 460, Height = h - 124, Text = message ?? "", Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None, ForeColor = warn ? Theme.Warn : Theme.Text, BackColor = Theme.Surface };
        var ok = Theme.Button("OK", primary: !warn, danger: warn); ok.DialogResult = DialogResult.OK;
        f.Controls.Add(box); footer.Controls.Add(ok); f.AcceptButton = ok; f.CancelButton = ok;
        Theme.Show(f, owner);
    }

    public static bool Ask(IWin32Window owner, string title, string message, string yesText = "Yes", string noText = "No", bool danger = false, bool defaultNo = false)
    {
        int lines = Math.Clamp((message ?? "").Split('\n').Length, 3, 14);
        int h = Math.Clamp(136 + lines * 19, 210, 460);
        var (f, footer) = Theme.Dialog(title, title.ToUpperInvariant(), 500, h);
        using var owned = f;
        var box = new TextBox { Left = 20, Top = 56, Width = 460, Height = h - 124, Text = message ?? "", Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None, ForeColor = Theme.Text, BackColor = Theme.Surface };
        var yes = Theme.Button(yesText, primary: !danger, danger: danger); yes.DialogResult = DialogResult.Yes;
        var no = Theme.Button(noText); no.DialogResult = DialogResult.No;
        f.Controls.Add(box); footer.Controls.AddRange(new Control[] { no, yes }); f.AcceptButton = defaultNo ? no : yes; f.CancelButton = no;
        return Theme.Show(f, owner) == DialogResult.Yes;
    }
}
