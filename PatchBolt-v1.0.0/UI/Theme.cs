using System.Drawing.Drawing2D;

// Industrial Design System: machined dark graphite chassis, crisp 1px steel hairlines,
// Signal Amber primary hardware switches, ISA-101 semantic LED states, and tabular Consolas readouts.
// Look and feel only: colours, fonts, renderers and small drawing helpers. No app logic here.
static class Theme
{
    public static Color
        Canvas = Hex(0x0E1013), Surface = Hex(0x15181D), Raised = Hex(0x1E2229), Well = Hex(0x0A0C0F),
        PanelHead = Hex(0x1A1E24), Line = Hex(0x2B313B),
        Ink = Hex(0xF3F5F7), Text = Hex(0xD8DDE4), Muted = Hex(0x8D97A5), Faint = Hex(0x555E6B),
        Accent = Hex(0xF59E0B), AccentDark = Hex(0xFBBF24), OnAccent = Hex(0x0E1013), AccentSoft = Hex(0x2C2314),
        Info = Hex(0x38BDF8), InfoSoft = Hex(0x102533),
        Good = Hex(0x22C55E), GoodSoft = Hex(0x0E2A1B),
        Bad = Hex(0xEF4444), BadSoft = Hex(0x301215),
        Warn = Hex(0xF59E0B), WarnSoft = Hex(0x2D220D),
        High = Hex(0xF97316), HighSoft = Hex(0x301A0D),
        NeutralSoft = Hex(0x20252E);
    public static void SetAccent(Color accent, Color dark, Color soft)
    {
        Accent = accent; AccentDark = dark; AccentSoft = soft;
    }
    public static readonly Color Edge = Hex(0x39414E), Hover = Hex(0x262C36);
    static Color Hex(int v) => Color.FromArgb(255, Color.FromArgb(v));

    public static readonly Font Body = new("Segoe UI", 9.25f), Bold = new("Segoe UI Semibold", 9.25f),
        Small = new("Segoe UI", 8.25f), Title = new("Segoe UI Semibold", 13.5f), Number = new("Consolas", 19f, FontStyle.Bold),
        Mono = new("Consolas", 9f), MonoBold = new("Consolas", 9f, FontStyle.Bold), MonoSmall = new("Consolas", 8.25f),
        Caption = new("Segoe UI Semibold", 7.5f);

    public static readonly int Radius = 2, CardRadius = 3;

    public static readonly Image Logo = LoadLogo();
    public static readonly Icon AppIcon = LoadIcon();

    static Image LoadLogo()
    {
        try
        {
            using var s = typeof(Theme).Assembly.GetManifestResourceStream("patchbolt-logo.png");
            if (s == null) return null;
            using var tmp = Image.FromStream(s);
            return new Bitmap(tmp);
        }
        catch { return null; }
    }

    static Icon LoadIcon()
    {
        try
        {
            using var s = typeof(Theme).Assembly.GetManifestResourceStream("patchbolt.ico");
            return s == null ? null : new Icon(s);
        }
        catch { return null; }
    }

    // ---- dark window chrome ----

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attribute, ref int value, int size);
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h, string app, string id);

    static void WithHandle(Control c, Action<IntPtr> a)
    {
        if (c.IsHandleCreated) a(c.Handle);
        c.HandleCreated += (_, _) => a(c.Handle);
    }

    static int ColorRef(Color c) => c.R | (c.G << 8) | (c.B << 16);

    public static void DarkTitle(Form f) => WithHandle(f, h =>
    {
        int on = 1;
        _ = DwmSetWindowAttribute(h, 20, ref on, sizeof(int));
        int border = ColorRef(Line), caption = ColorRef(Surface), text = ColorRef(Ink);
        _ = DwmSetWindowAttribute(h, 34, ref border, sizeof(int));   // Win11 border
        _ = DwmSetWindowAttribute(h, 35, ref caption, sizeof(int));  // Win11 caption
        _ = DwmSetWindowAttribute(h, 36, ref text, sizeof(int));     // Win11 title text
    });

    public static void DarkScroll(Control c) => WithHandle(c, h => _ = SetWindowTheme(h, "DarkMode_Explorer", null));

    static readonly float scale = ReadScale();
    static float ReadScale() { using var g = Graphics.FromHwnd(IntPtr.Zero); return g.DpiX / 96f; }
    public static int Px(int v) => (int)Math.Round(v * scale);

    public static GraphicsPath Round(Rectangle r, int radius)
    {
        var p = new GraphicsPath();
        int w = Math.Max(1, r.Width), h = Math.Max(1, r.Height);
        if (radius <= 0) { p.AddRectangle(new Rectangle(r.X, r.Y, w, h)); return p; }
        int d = Math.Max(2, Math.Min(radius * 2, Math.Min(w, h)));
        p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.X + w - d, r.Y, d, d, 270, 90);
        p.AddArc(r.X + w - d, r.Y + h - d, d, d, 0, 90); p.AddArc(r.X, r.Y + h - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static void Fill(Graphics g, Rectangle r, int radius, Color back, Color? border = null)
    {
        if (r.Width < 1 || r.Height < 1) return;
        var mode = g.SmoothingMode;
        g.SmoothingMode = radius > 0 ? SmoothingMode.AntiAlias : SmoothingMode.None;
        using var path = Round(r, radius);
        using (var b = new SolidBrush(back)) g.FillPath(b, path);
        if (border is { } c) { using var pen = new Pen(c); g.DrawPath(pen, path); }
        g.SmoothingMode = mode;
    }

    public static void Corners(Graphics g, Rectangle r, Color c, int len, int thick = 1)
    {
        if (r.Width < len * 2 || r.Height < len * 2) return;
        using var pen = new Pen(c, thick);
        g.DrawLines(pen, new[] { new Point(r.Left, r.Top + len), new Point(r.Left, r.Top), new Point(r.Left + len, r.Top) });
        g.DrawLines(pen, new[] { new Point(r.Right - len, r.Top), new Point(r.Right, r.Top), new Point(r.Right, r.Top + len) });
        g.DrawLines(pen, new[] { new Point(r.Left, r.Bottom - len), new Point(r.Left, r.Bottom), new Point(r.Left + len, r.Bottom) });
        g.DrawLines(pen, new[] { new Point(r.Right - len, r.Bottom), new Point(r.Right, r.Bottom), new Point(r.Right, r.Bottom - len) });
    }

    // ---- grids ----

    public static void Style(DataGridView g)
    {
        g.BorderStyle = BorderStyle.None;
        foreach (Control child in g.Controls) DarkScroll(child);
        g.BackgroundColor = Surface;
        g.GridColor = Hex(0x222730);
        g.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        g.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
        g.EnableHeadersVisualStyles = false;
        g.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        g.ColumnHeadersHeight = Px(28);
        g.RowTemplate.Height = Px(28);
        g.AllowUserToResizeRows = false;
        var h = g.ColumnHeadersDefaultCellStyle;
        h.BackColor = h.SelectionBackColor = PanelHead; h.ForeColor = h.SelectionForeColor = Muted; h.Font = Caption;
        h.Padding = new Padding(Px(6), 0, Px(4), 0); h.WrapMode = DataGridViewTriState.False;
        var c = g.DefaultCellStyle;
        c.BackColor = Surface; c.ForeColor = Text; c.SelectionBackColor = AccentSoft; c.SelectionForeColor = Ink;
        c.Padding = new Padding(Px(6), 0, Px(4), 0); c.WrapMode = DataGridViewTriState.False;
        g.AlternatingRowsDefaultCellStyle.BackColor = Hex(0x181C22);
        g.AlternatingRowsDefaultCellStyle.SelectionBackColor = AccentSoft;
        g.AlternatingRowsDefaultCellStyle.SelectionForeColor = Ink;
        g.RowHeadersDefaultCellStyle.BackColor = PanelHead;
        // crisp steel bottom rule under the column header band
        g.CellPainting += (_, e) =>
        {
            if (e.RowIndex != -1 || e.ColumnIndex < 0) return;
            e.Paint(e.CellBounds, DataGridViewPaintParts.All);
            using var rule = new Pen(Line);
            e.Graphics.DrawLine(rule, e.CellBounds.Left, e.CellBounds.Bottom - 1, e.CellBounds.Right, e.CellBounds.Bottom - 1);
            e.Handled = true;
        };
    }

    // Colours of a machined status tag, or null for a cell drawn as normal text
    static (Color Fore, Color Back, Color Border)? Badge(string column, string v) => column switch
    {
        "status" => v is DeviceStatus.Compliant or "Done" ? (Good, GoodSoft, Hex(0x1A5233))
            : v is DeviceStatus.Failed or DeviceStatus.FailedRebootPending ? (Bad, BadSoft, Hex(0x632227))
            : v is "Running" or "Waking" ? (Info, InfoSoft, Hex(0x1B4D6B))
            : v is DeviceStatus.MissingPatches or DeviceStatus.Incomplete or DeviceStatus.RebootPending or DeviceStatus.DeployedRescan or "Restart needed" or "Waiting to verify" ? (Warn, WarnSoft, Hex(0x5C4315))
            : (Muted, NeutralSoft, Line),
        "severity" => v == "Critical" ? (Bad, BadSoft, Hex(0x632227))
            : v == "Important" ? (High, HighSoft, Hex(0x613214))
            : v == "Moderate" ? (Warn, WarnSoft, Hex(0x5C4315))
            : (Muted, NeutralSoft, Line),
        "results" => v == "Current" ? null : (High, HighSoft, Hex(0x613214)),
        "repo" => v == "Ready" ? (Good, GoodSoft, Hex(0x1A5233))
            : v == "Not downloaded" ? (Warn, WarnSoft, Hex(0x5C4315))
            : (Muted, NeutralSoft, Line),
        "cleanup" => v == "Pending" ? (Warn, WarnSoft, Hex(0x5C4315)) : null,
        "size_source" => v == "Catalog" ? (Info, InfoSoft, Hex(0x1B4D6B)) : (Muted, NeutralSoft, Line),
        "protection" => v.StartsWith(KbProtection.Blocked) ? (Bad, BadSoft, Hex(0x632227)) : (Warn, WarnSoft, Hex(0x5C4315)),
        "level" => v == "ERROR" ? (Bad, BadSoft, Hex(0x632227)) : null,
        _ => null
    };

    public static void Badges(DataGridView g) => g.CellPainting += (_, e) =>
    {
        if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
        if (g.Columns[e.ColumnIndex].Name == "select") { CheckCell(e); return; }
        var v = e.FormattedValue as string;
        if (string.IsNullOrEmpty(v) || Badge(g.Columns[e.ColumnIndex].Name, v) is not { } colors) return;
        e.Paint(e.CellBounds, DataGridViewPaintParts.Background | DataGridViewPaintParts.SelectionBackground | DataGridViewPaintParts.Border);
        var label = v.ToUpperInvariant();
        var size = TextRenderer.MeasureText(label, Caption);
        int h = Math.Min(Px(19), Math.Max(Px(14), e.CellBounds.Height - Px(6)));
        int dotPad = Px(13);
        var box = new Rectangle(e.CellBounds.X + Px(6), e.CellBounds.Y + (e.CellBounds.Height - h) / 2,
            Math.Max(0, Math.Min(size.Width + dotPad + Px(8), e.CellBounds.Width - Px(12))), h);
        if (box.Width > Px(16))
        {
            Fill(e.Graphics, box, Px(Radius), colors.Back, colors.Border);
            // tiny hardware LED square inside the left side of the tag
            int led = Px(5);
            using (var lb = new SolidBrush(colors.Fore))
                e.Graphics.FillRectangle(lb, box.X + Px(5), box.Y + (box.Height - led) / 2, led, led);
            var tr = new Rectangle(box.X + Px(12), box.Y, Math.Max(0, box.Width - Px(15)), box.Height);
            TextRenderer.DrawText(e.Graphics, label, Caption, tr, colors.Fore,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
        e.Handled = true;
    };

    static void CheckCell(DataGridViewCellPaintingEventArgs e)
    {
        e.Paint(e.CellBounds, DataGridViewPaintParts.Background | DataGridViewPaintParts.SelectionBackground | DataGridViewPaintParts.Border);
        int sz = Px(15);
        var r = new Rectangle(e.CellBounds.X + (e.CellBounds.Width - sz) / 2, e.CellBounds.Y + (e.CellBounds.Height - sz) / 2, sz, sz);
        bool on = e.FormattedValue is true;
        Fill(e.Graphics, r, Px(Radius), on ? Accent : Well, on ? Accent : Edge);
        if (on)
        {
            var mode = e.Graphics.SmoothingMode;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var pen = new Pen(OnAccent, Math.Max(1.6f, Px(2)));
            e.Graphics.DrawLines(pen, new[] { new Point(r.X + Px(3), r.Y + Px(7)), new Point(r.X + Px(6), r.Y + Px(11)), new Point(r.X + Px(12), r.Y + Px(4)) });
            e.Graphics.SmoothingMode = mode;
        }
        e.Handled = true;
    }

    // Message shown in the middle of a grid that has no rows
    public static void EmptyText(DataGridView g, Func<string> text)
    {
        g.Paint += (_, e) =>
        {
            if (g.Rows.Count > 0) return;
            var r = g.ClientRectangle;
            r.Inflate(-Px(24), -Px(16));
            if (r.Width < Px(120) || r.Height < Px(48)) return;
            var frame = new Rectangle(r.X + (r.Width - Math.Min(r.Width, Px(380))) / 2, r.Y + (r.Height - Math.Min(r.Height, Px(84))) / 2,
                Math.Min(r.Width, Px(380)), Math.Min(r.Height, Px(84)));
            Corners(e.Graphics, frame, Edge, Px(10));
            TextRenderer.DrawText(e.Graphics, text(), MonoSmall, Rectangle.Inflate(frame, -Px(14), -Px(8)), Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
        };
        g.Resize += (_, _) => g.Invalidate();
    }

    // ---- toolbars ----

    public static void Style(ToolStrip s, Color back)
    {
        s.Renderer = new FlatRenderer();
        s.BackColor = back;
        s.GripStyle = ToolStripGripStyle.Hidden;
        s.Font = Body;
    }

    public static void Roomy(ToolStripItem i)
    {
        i.Padding = new Padding(Px(8), Px(3), Px(8), Px(3));
        i.Margin = new Padding(Px(2), Px(1), Px(2), Px(1));
    }

    // Tab reaches the toolbar once, arrow keys move inside it, Enter presses the highlighted button
    public static void Keyboard(ToolStrip s)
    {
        s.TabStop = true;
        s.GotFocus += (_, _) =>
        {
            var items = s.Items.Cast<ToolStripItem>().Where(i => i.CanSelect && i.Enabled).ToList();
            if (!items.Any(i => i.Selected)) items.FirstOrDefault()?.Select();
        };
    }

    // ---- buttons & dialogs ----

    public static Button Button(string text, bool primary = false, bool danger = false)
    {
        var b = new Button
        {
            Text = text, FlatStyle = FlatStyle.Flat, Font = primary ? Bold : Body,
            Height = 32, Width = 96, UseVisualStyleBackColor = false, Cursor = Cursors.Hand
        };
        void Paint()
        {
            bool fill = primary || danger;
            b.BackColor = !b.Enabled ? NeutralSoft : fill ? (danger ? Bad : Accent) : Raised;
            b.ForeColor = !b.Enabled ? Faint : fill ? OnAccent : Text;
            b.FlatAppearance.BorderSize = 1;
            b.FlatAppearance.BorderColor = !b.Enabled ? Line : fill ? (danger ? Bad : Accent) : Edge;
            b.FlatAppearance.MouseOverBackColor = !b.Enabled ? NeutralSoft : fill ? (danger ? Hex(0xF87171) : AccentDark) : Hover;
            b.FlatAppearance.MouseDownBackColor = !b.Enabled ? NeutralSoft : fill ? (danger ? Hex(0xDC2626) : Hex(0xD97706)) : Line;
        }
        b.EnabledChanged += (_, _) => Paint();
        Paint();
        b.GotFocus += (_, _) => { b.FlatAppearance.BorderSize = 2; b.FlatAppearance.BorderColor = primary || danger ? Ink : Accent; };
        b.LostFocus += (_, _) => Paint();
        return b;
    }

    // Industrial modal dialog with top signal stripe, sharp hairline divider, and recessed footer deck.
    // Controls are placed in 96 DPI units starting around Top = 50..66.
    public static (Form Form, FlowLayoutPanel Footer) Dialog(string title, string heading, int width, int height)
    {
        var f = new Form { Text = title, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, StartPosition = FormStartPosition.CenterParent };
        f.SuspendLayout();
        f.AutoScaleDimensions = new SizeF(96, 96); f.AutoScaleMode = AutoScaleMode.Dpi;
        f.Font = Body; f.BackColor = Surface; f.ForeColor = Text; DarkTitle(f); f.ClientSize = new Size(width, height);
        var stripe = new Panel { Dock = DockStyle.Top, Height = 3, BackColor = Accent };
        var head = new Panel { Dock = DockStyle.Top, Height = 41, BackColor = PanelHead };
        head.Paint += (_, e) => { using var pen = new Pen(Line); e.Graphics.DrawLine(pen, 0, head.Height - 1, head.Width, head.Height - 1); };
        head.Controls.Add(new Label { Left = 20, Top = 7, Width = width - 40, Height = 26, Font = Title, ForeColor = Ink, BackColor = Color.Transparent, Text = heading, UseMnemonic = false, AutoEllipsis = true });
        var footer = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 56, FlowDirection = FlowDirection.RightToLeft, BackColor = Canvas, Padding = new Padding(16, 12, 16, 10), WrapContents = false };
        footer.Paint += (_, e) => { using var pen = new Pen(Line); e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0); };
        f.Controls.Add(footer);
        f.Controls.Add(head);
        f.Controls.Add(stripe);
        return (f, footer);
    }

    public static DialogResult Show(Form f, IWin32Window owner = null)
    {
        if (owner == null) f.StartPosition = FormStartPosition.CenterScreen;
        DarkInputs(f);
        // Tab order in every dialog: fields, then the action button, then Cancel last
        if (f.CancelButton is Control { Parent: FlowLayoutPanel row } last) last.TabIndex = row.Controls.Count;
        if (f.CancelButton == null)
        {
            f.KeyPreview = true;
            f.KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) f.DialogResult = DialogResult.Cancel; };
        }
        f.ResumeLayout(false); f.PerformLayout();
        return f.ShowDialog(owner);
    }

    static void DarkInputs(Control parent)
    {
        foreach (Control c in parent.Controls)
        {
            if (c is TextBox t) { t.BackColor = Well; t.ForeColor = Ink; t.BorderStyle = BorderStyle.FixedSingle; DarkScroll(t); }
            else if (c is ListBox lb) { lb.BackColor = Well; lb.ForeColor = Text; lb.BorderStyle = BorderStyle.FixedSingle; DarkScroll(lb); }
            else if (c is ComboBox cb) { cb.BackColor = Well; cb.ForeColor = Ink; cb.FlatStyle = FlatStyle.Flat; }
            else if (c is Label or CheckBox or RadioButton) c.BackColor = Color.Transparent;
            DarkInputs(c);
        }
    }
}

// Industrial dark dropdown color table
class DarkColors : ProfessionalColorTable
{
    public override Color ToolStripDropDownBackground => Theme.Raised;
    public override Color ImageMarginGradientBegin => Theme.Raised;
    public override Color ImageMarginGradientMiddle => Theme.Raised;
    public override Color ImageMarginGradientEnd => Theme.Raised;
    public override Color MenuBorder => Theme.Edge;
    public override Color MenuItemBorder => Theme.Accent;
    public override Color MenuItemSelected => Theme.AccentSoft;
    public override Color SeparatorDark => Theme.Line;
    public override Color SeparatorLight => Theme.Raised;
}

// Sharp industrial toolbar & menu rendering. Item.Name picks the look: "primary", "danger", "outline" or normal.
class FlatRenderer : ToolStripProfessionalRenderer
{
    public FlatRenderer() : base(new DarkColors()) => RoundedEdges = false;

    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
    {
        if (e.ToolStrip is ToolStripDropDown) { base.OnRenderToolStripBackground(e); return; }
        using var b = new SolidBrush(e.ToolStrip.BackColor);
        e.Graphics.FillRectangle(b, e.AffectedBounds);
        using var pen = new Pen(Theme.Line);
        if (e.ToolStrip is StatusStrip)
            e.Graphics.DrawLine(pen, 0, 0, e.ToolStrip.Width, 0);
        else if (e.ToolStrip.Dock == DockStyle.Top)
            e.Graphics.DrawLine(pen, 0, e.ToolStrip.Height - 1, e.ToolStrip.Width, e.ToolStrip.Height - 1);
    }

    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
    {
        if (e.ToolStrip is ToolStripDropDown) base.OnRenderToolStripBorder(e);
    }

    protected override void OnRenderButtonBackground(ToolStripItemRenderEventArgs e) => Back(e);
    protected override void OnRenderDropDownButtonBackground(ToolStripItemRenderEventArgs e) => Back(e);

    static void Back(ToolStripItemRenderEventArgs e)
    {
        var i = e.Item;
        var r = new Rectangle(0, 0, i.Width - 1, i.Height - 1);
        if (r.Width < 2 || r.Height < 2) return;
        bool hot = i.Enabled && (i.Selected || i.Pressed), chosen = i is ToolStripButton { Checked: true };
        Color? back = null, border = null;
        if (i.Name == "primary")
        {
            back = !i.Enabled ? Theme.NeutralSoft : hot ? Theme.AccentDark : Theme.Accent;
            border = !i.Enabled ? Theme.Line : back;
        }
        else if (i.Name == "danger" && i.Enabled)
        {
            back = hot ? Theme.BadSoft : Color.Transparent;
            border = Theme.Bad;
        }
        else if (chosen)
        {
            back = Theme.AccentSoft;
            border = hot ? Theme.Ink : Theme.Accent;
        }
        else if (hot)
        {
            back = Theme.Hover;
            border = Theme.Edge;
        }
        else if (i.Name == "outline")
        {
            back = Theme.Raised;
            border = Theme.Edge;
        }
        if (back == null && border == null) return;
        Theme.Fill(e.Graphics, r, Theme.Px(Theme.Radius), back ?? Color.Transparent, border);
        if (chosen && i.Name != "primary" && i.Name != "danger")
        {
            using var bar = new SolidBrush(Theme.Accent);
            e.Graphics.FillRectangle(bar, r.X + 1, r.Bottom - Theme.Px(2), Math.Max(0, r.Width - 1), Theme.Px(2));
        }
    }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        if (e.Item is ToolStripButton or ToolStripDropDownButton)
        {
            var color = !e.Item.Enabled ? Theme.Faint
                : e.Item.Name == "primary" ? Theme.OnAccent
                : e.Item.Name == "danger" ? Theme.Bad
                : e.Item is ToolStripButton { Checked: true } ? Theme.Ink
                : Theme.Text;
            TextRenderer.DrawText(e.Graphics, e.Text, e.TextFont, e.TextRectangle, color, e.TextFormat | TextFormatFlags.EndEllipsis);
            return;
        }
        if (e.Item is ToolStripMenuItem && e.Item.ForeColor != Theme.Bad) e.TextColor = e.Item.Enabled ? Theme.Text : Theme.Faint;
        base.OnRenderItemText(e);
    }

    protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
    {
        int sz = Theme.Px(6);
        var r = e.ImageRectangle;
        using var b = new SolidBrush(Theme.Accent);
        e.Graphics.FillRectangle(b, r.X + (r.Width - sz) / 2, r.Y + (r.Height - sz) / 2, sz, sz);
    }

    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e) { e.ArrowColor = Theme.Muted; base.OnRenderArrow(e); }

    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
    {
        using var pen = new Pen(Theme.Line);
        if (e.Vertical) e.Graphics.DrawLine(pen, e.Item.Width / 2, Theme.Px(5), e.Item.Width / 2, e.Item.Height - Theme.Px(5));
        else e.Graphics.DrawLine(pen, Theme.Px(6), e.Item.Height / 2, e.Item.Width - Theme.Px(6), e.Item.Height / 2);
    }
}

// Machined rack tabs: recessed strip, raised active tab capped with a 2px Signal Amber bar
class FlatTabs : TabControl
{
    public FlatTabs()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Padding = new Point(Theme.Px(16), Theme.Px(7));
        Font = Theme.Bold;
    }

    protected override void OnControlAdded(ControlEventArgs e)
    {
        base.OnControlAdded(e);
        if (e.Control is not TabPage p) return;
        p.BackColor = Theme.Surface; p.Font = Theme.Body;
        p.TextChanged += (_, _) => Invalidate();
    }

    protected override void OnSelectedIndexChanged(EventArgs e) { Invalidate(); base.OnSelectedIndexChanged(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.PanelHead);
        if (TabCount == 0 || ClientSize.Width < 2 || ClientSize.Height < 2) return;
        int stripBottom = GetTabRect(0).Bottom;
        using (var rule = new Pen(Theme.Line))
            g.DrawLine(rule, 0, stripBottom, Width, stripBottom);
        for (int i = 0; i < TabCount; i++)
        {
            var r = GetTabRect(i);
            if (r.Width < 2 || r.Height < 2) continue;
            bool on = i == SelectedIndex;
            if (on)
            {
                var body = new Rectangle(r.X, r.Y + 1, r.Width, r.Height);
                using (var sb = new SolidBrush(Theme.Surface)) g.FillRectangle(sb, body);
                using (var pen = new Pen(Focused && ShowFocusCues ? Theme.Ink : Theme.Line))
                {
                    g.DrawLine(pen, body.Left, body.Top, body.Left, body.Bottom);
                    g.DrawLine(pen, body.Right - 1, body.Top, body.Right - 1, body.Bottom);
                }
                using (var cap = new SolidBrush(Theme.Accent))
                    g.FillRectangle(cap, body.Left, body.Top, body.Width, Math.Max(2, Theme.Px(2)));
            }
            TextRenderer.DrawText(g, TabPages[i].Text.ToUpperInvariant(), Theme.Caption, r, on ? Theme.Ink : Theme.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }
        // outer chassis border around content area
        using (var border = new Pen(Theme.Line))
        {
            g.DrawLine(border, 0, stripBottom, 0, Height - 1);
            g.DrawLine(border, Width - 1, stripBottom, Width - 1, Height - 1);
            g.DrawLine(border, 0, Height - 1, Width - 1, Height - 1);
        }
    }
}

// Machined graphite chassis backdrop (micro-grid pattern on dark steel). Keeps original type/method names for compatibility.
static class Aurora
{
    static Bitmap cache;

    public static Bitmap Render(Size size)
    {
        int w = Math.Max(1, size.Width), h = Math.Max(1, size.Height);
        var bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(bmp);
        g.Clear(Theme.Canvas);
        int step = Math.Max(16, Theme.Px(24));
        using var dot = new SolidBrush(Color.FromArgb(14, 255, 255, 255));
        for (int y = step / 2; y < h; y += step)
            for (int x = step / 2; x < w; x += step)
                g.FillRectangle(dot, x, y, 1, 1);
        return bmp;
    }

    public static void Paint(Graphics g, Control c)
    {
        var form = c.FindForm();
        if (form == null || !c.IsHandleCreated || !form.IsHandleCreated || form.ClientSize.Width < 1 || form.ClientSize.Height < 1)
        {
            g.Clear(Theme.Canvas);
            return;
        }
        if (cache?.Size != form.ClientSize) { cache?.Dispose(); cache = Render(form.ClientSize); }
        var at = form.PointToClient(c.PointToScreen(Point.Empty));
        g.DrawImageUnscaled(cache, -at.X, -at.Y);
    }

    // Elevated machined plate: solid Surface fill with crisp steel outer border and top highlight edge
    public static void Glass(Graphics g, Control c, Rectangle r)
    {
        if (r.Width < 1 || r.Height < 1) return;
        using (var bg = new SolidBrush(Theme.PanelHead)) g.FillRectangle(bg, r);
        using (var top = new Pen(Theme.Edge)) g.DrawLine(top, r.X, r.Y, r.Right - 1, r.Y);
        using (var edge = new Pen(Theme.Line)) g.DrawRectangle(edge, r.X, r.Y, r.Width - 1, r.Height - 1);
    }
}

// Chassis panel (machined graphite grid, or elevated control deck plate when Frosted is true)
class AuroraPanel : Panel
{
    public bool Frosted;
    public AuroraPanel() { DoubleBuffered = true; ResizeRedraw = true; }
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if (Frosted) Aurora.Glass(e.Graphics, this, ClientRectangle);
        else Aurora.Paint(e.Graphics, this);
    }
}
