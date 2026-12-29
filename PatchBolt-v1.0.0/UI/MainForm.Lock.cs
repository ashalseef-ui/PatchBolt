// Industrial security lock faceplate shown while logged out (nothing about the fleet is exposed)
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

        var card = new Panel { Size = new Size(Theme.Px(480), Theme.Px(264)), BackColor = Theme.Surface };
        card.Paint += (_, e) =>
        {
            var g = e.Graphics;
            using (var border = new Pen(Theme.Edge)) g.DrawRectangle(border, 0, 0, card.Width - 1, card.Height - 1);
            using (var stripe = new SolidBrush(Theme.Accent)) g.FillRectangle(stripe, 1, 1, card.Width - 2, Math.Max(3, Theme.Px(3)));
            Theme.Corners(g, Rectangle.Inflate(card.ClientRectangle, -Theme.Px(8), -Theme.Px(10)), Theme.Line, Theme.Px(10));
            // PatchBolt branding emblem (falls back to geometric padlock if resource missing)
            int cx = card.Width / 2;
            if (Theme.Logo != null)
            {
                int sz = Theme.Px(52);
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.DrawImage(Theme.Logo, cx - sz / 2, Theme.Px(16), sz, sz);
            }
            else
            {
                int top = Theme.Px(28);
                using var pen = new Pen(Theme.Accent, Math.Max(2, Theme.Px(2)));
                g.DrawArc(pen, cx - Theme.Px(9), top, Theme.Px(18), Theme.Px(16), 180, 180);
                Theme.Fill(g, new Rectangle(cx - Theme.Px(13), top + Theme.Px(10), Theme.Px(26), Theme.Px(20)), Theme.Px(2), Theme.AccentSoft, Theme.Accent);
                using var key = new SolidBrush(Theme.Accent);
                g.FillRectangle(key, cx - Theme.Px(2), top + Theme.Px(17), Theme.Px(4), Theme.Px(7));
            }
        };

        var eyebrow = new Label { Text = "ACCESS CONTROL  \u00B7  CONSOLE LOCKED", Font = Theme.Caption, ForeColor = Theme.Accent, BackColor = Color.Transparent, TextAlign = ContentAlignment.MiddleCenter };
        var title = new Label { Text = App.Name.ToUpperInvariant(), Font = Theme.Number, ForeColor = Theme.Ink, BackColor = Color.Transparent, TextAlign = ContentAlignment.MiddleCenter };
        var text = new Label { Text = "Authenticate to view fleet inventory, catalogs, and remote job controls.", Font = Theme.Body, ForeColor = Theme.Muted, BackColor = Color.Transparent, TextAlign = ContentAlignment.MiddleCenter };
        unlock = Theme.Button("Log in", primary: true);
        unlock.Size = new Size(Theme.Px(180), Theme.Px(38));
        unlock.Click += (_, _) => LoginOut();

        card.Controls.AddRange(new Control[] { eyebrow, title, text, unlock });
        eyebrow.SetBounds(Theme.Px(24), Theme.Px(72), card.Width - Theme.Px(48), Theme.Px(16));
        title.SetBounds(Theme.Px(24), Theme.Px(92), card.Width - Theme.Px(48), Theme.Px(38));
        text.SetBounds(Theme.Px(32), Theme.Px(136), card.Width - Theme.Px(64), Theme.Px(40));
        unlock.Location = new Point((card.Width - unlock.Width) / 2, Theme.Px(194));

        lockPage.Controls.Add(card);
        lockPage.Resize += (_, _) => card.Location = new Point((lockPage.Width - card.Width) / 2, (lockPage.Height - card.Height) / 2);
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
