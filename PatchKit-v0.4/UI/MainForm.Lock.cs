// While logged out nothing about the fleet is on screen: only this page with a Log in button.
partial class MainForm
{
    AuroraPanel lockPage;
    Button unlock;
    Control[] covered = Array.Empty<Control>();
    bool recovered;

    void BuildLock(params Control[] behind)
    {
        covered = behind;
        lockPage = new AuroraPanel { Dock = DockStyle.Fill, Visible = false };
        var title = new Label { Text = $"{App.Name} is locked", Font = Theme.Number, ForeColor = Theme.Ink, BackColor = Color.Transparent, TextAlign = ContentAlignment.MiddleCenter };
        var text = new Label { Text = "Log in to see devices, updates and messages.", ForeColor = Theme.Muted, BackColor = Color.Transparent, TextAlign = ContentAlignment.MiddleCenter };
        unlock = Theme.Button("Log in", primary: true);
        unlock.Click += (_, _) => LoginOut();
        lockPage.Controls.AddRange(new Control[] { title, text, unlock });
        lockPage.Resize += (_, _) =>
        {
            int w = Theme.Px(460), x = (lockPage.Width - w) / 2, y = lockPage.Height / 2 - Theme.Px(80);
            title.SetBounds(x, y, w, Theme.Px(44));
            text.SetBounds(x, y + Theme.Px(52), w, Theme.Px(26));
            unlock.SetBounds((lockPage.Width - Theme.Px(180)) / 2, y + Theme.Px(100), Theme.Px(180), Theme.Px(40));
        };
        Controls.Add(lockPage);
    }

    void ApplyLock()
    {
        if (lockPage == null) return;
        bool locked = !Session.LoggedIn;
        if (lockPage.Visible != locked)
        {
            if (locked) ClosePopup();
            lockPage.Visible = locked;
            foreach (var c in covered) c.Visible = !locked;
            AcceptButton = locked ? unlock : null;
            if (locked) BeginInvoke(() => unlock.Focus());
        }
        // unfinished work from last time lists PC names, so it waits for the login
        if (!locked && !recovered && IsHandleCreated) { recovered = true; BeginInvoke(Recover); }
    }

    // Empties what was on screen, so the next user starts clean
    void ForgetScreen()
    {
        ClearFilters(); installedCache.Clear(); lastSelection = ""; picked.Clear(); workData.Clear(); messageData.Clear(); ClearInstalled();
        level = "All"; errors = 0; state.Text = "Ready";
        devices.ClearSelection();
    }
}
