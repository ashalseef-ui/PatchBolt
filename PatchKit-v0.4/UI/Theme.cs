using System.Drawing.Drawing2D;

// Look and feel only: colours, fonts, renderers and small drawing helpers. No app logic here.
static class Theme
{
    // Aurora glass: night indigo under teal, violet and rose light, with frosted panels. Status colours stay distinct.
    public static readonly Color
        Canvas = Hex(0x0B1026), Surface = Hex(0x161B38), Raised = Hex(0x222950), Line = Hex(0x343D6B),
        Ink = Hex(0xF8FAFF), Text = Hex(0xE4E8FA), Muted = Hex(0xB0B8DC), Faint = Hex(0x737BA6),
        Accent = Hex(0x5EEAD4), AccentDark = Hex(0x99F6E4), OnAccent = Hex(0x0B1026), AccentSoft = Hex(0x2D3769),
        Good = Hex(0x4ADE80), GoodSoft = Hex(0x14403A),
        Bad = Hex(0xFB7185), BadSoft = Hex(0x4A2040),
        Warn = Hex(0xFBBF24), WarnSoft = Hex(0x453728),
        High = Hex(0xFB923C), HighSoft = Hex(0x472C30),
        NeutralSoft = Hex(0x2C3459);
    public static readonly Color Edge = Color.FromArgb(52, 255, 255, 255), Hover = Color.FromArgb(34, 255, 255, 255);
    static Color Hex(int v) => Color.FromArgb(255, Color.FromArgb(v));

    public static readonly Font Body = new("Segoe UI", 9.5f), Bold = new("Segoe UI Semibold", 9.5f),
        Small = new("Segoe UI", 8.5f), Title = new("Segoe UI Semibold", 14f), Number = new("Segoe UI Semibold", 20f);

    // ---- dark window chrome ----

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attribute, ref int value, int size);
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h, string app, string id);

    static void WithHandle(Control c, Action<IntPtr> a)
    {
        if (c.IsHandleCreated) a(c.Handle);
        c.HandleCreated += (_, _) => a(c.Handle);
    }
    public static void DarkTitle(Form f) => WithHandle(f, h => { int on = 1; _ = DwmSetWindowAttribute(h, 20, ref on, sizeof(int)); });
    public static void DarkScroll(Control c) => WithHandle(c, h => _ = SetWindowTheme(h, "DarkMode_Explorer", null));

    static readonly float scale = ReadScale();
    static float ReadScale() { using var g = Graphics.FromHwnd(IntPtr.Zero); return g.DpiX / 96f; }
    public static int Px(int v) => (int)Math.Round(v * scale);

    public static GraphicsPath Round(Rectangle r, int radius)
    {
        var p = new GraphicsPath();
        int d = Math.Max(2, Math.Min(radius * 2, Math.Min(r.Width, r.Height)));
        p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static void Fill(Graphics g, Rectangle r, int radius, Color back, Color? border = null)
    {
        var mode = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = Round(r, radius);
        using (var b = new SolidBrush(back)) g.FillPath(b, path);
        if (border is { } c) { using var pen = new Pen(c); g.DrawPath(pen, path); }
        g.SmoothingMode = mode;
    }

    // ---- grids ----

    public static void Style(DataGridView g)
    {
        g.BorderStyle = BorderStyle.None;
        foreach (Control child in g.Controls) DarkScroll(child);
        g.BackgroundColor = Surface;
        g.GridColor = Line;
        g.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        g.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
        g.EnableHeadersVisualStyles = false;
        g.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        g.ColumnHeadersHeight = Px(30);
        g.RowTemplate.Height = Px(30);
        g.AllowUserToResizeRows = false;
        var h = g.ColumnHeadersDefaultCellStyle;
        h.BackColor = h.SelectionBackColor = Surface; h.ForeColor = h.SelectionForeColor = Muted; h.Font = Bold;
        h.Padding = new Padding(Px(4), 0, 0, 0); h.WrapMode = DataGridViewTriState.False;
        var c = g.DefaultCellStyle;
        c.BackColor = Surface; c.ForeColor = Text; c.SelectionBackColor = AccentSoft; c.SelectionForeColor = Ink;
        c.Padding = new Padding(Px(4), 0, Px(4), 0); c.WrapMode = DataGridViewTriState.False;
    }

    // Colours of a status badge, or null for a cell drawn as normal text
    static (Color Fore, Color Back)? Badge(string column, string v) => column switch
    {
        "status" => v is "Compliant" or "Done" ? (Good, GoodSoft) : v is "Failed" or "Failed, reboot pending" ? (Bad, BadSoft)
            : v is "Missing patches" or "Incomplete" or "Reboot pending" or "Running" or "Deployed, rescan" ? (Warn, WarnSoft) : (Muted, NeutralSoft),
        "severity" => v == "Critical" ? (Bad, BadSoft) : v == "Important" ? (High, HighSoft) : v == "Moderate" ? (Warn, WarnSoft) : (Muted, NeutralSoft),
        "results" => v == "Current" ? null : (High, HighSoft),
        "protection" => v.StartsWith(KbProtection.Blocked) ? (Bad, BadSoft) : (Warn, WarnSoft),
        "level" => v == "ERROR" ? (Bad, BadSoft) : null,
        _ => null
    };

    public static void Badges(DataGridView g) => g.CellPainting += (_, e) =>
    {
        if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
        if (g.Columns[e.ColumnIndex].Name == "select") { CheckCell(e); return; }
        var v = e.FormattedValue as string;
        if (string.IsNullOrEmpty(v) || Badge(g.Columns[e.ColumnIndex].Name, v) is not { } colors) return;
        e.Paint(e.CellBounds, DataGridViewPaintParts.Background | DataGridViewPaintParts.SelectionBackground | DataGridViewPaintParts.Border);
        var size = TextRenderer.MeasureText(v, Small);
        var box = new Rectangle(e.CellBounds.X + Px(8), e.CellBounds.Y + (e.CellBounds.Height - Px(20)) / 2,
            Math.Max(0, Math.Min(size.Width + Px(12), e.CellBounds.Width - Px(12))), Px(20));
        if (box.Width > Px(8))
        {
            Fill(e.Graphics, box, Px(10), colors.Back);
            TextRenderer.DrawText(e.Graphics, v, Small, box, colors.Fore,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
        e.Handled = true;
    };

    static void CheckCell(DataGridViewCellPaintingEventArgs e)
    {
        e.Paint(e.CellBounds, DataGridViewPaintParts.Background | DataGridViewPaintParts.SelectionBackground | DataGridViewPaintParts.Border);
        var r = new Rectangle(e.CellBounds.X + (e.CellBounds.Width - Px(16)) / 2, e.CellBounds.Y + (e.CellBounds.Height - Px(16)) / 2, Px(16), Px(16));
        bool on = e.FormattedValue is true;
        Fill(e.Graphics, r, Px(4), on ? Accent : Canvas, on ? Accent : Muted);
        if (on)
        {
            var mode = e.Graphics.SmoothingMode;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var pen = new Pen(OnAccent, Px(2));
            e.Graphics.DrawLines(pen, new[] { new Point(r.X + Px(3), r.Y + Px(8)), new Point(r.X + Px(7), r.Y + Px(11)), new Point(r.X + Px(13), r.Y + Px(5)) });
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
            var r = g.ClientRectangle; r.Inflate(-Px(24), -Px(12));
            TextRenderer.DrawText(e.Graphics, text(), Body, r, Muted,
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
        i.Padding = new Padding(Px(7), Px(3), Px(7), Px(3));
        i.Margin = new Padding(Px(1));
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

    // ---- dialogs ----

    public static Button Button(string text, bool primary = false, bool danger = false)
    {
        var b = new Button { Text = text, FlatStyle = FlatStyle.Flat, Font = primary ? Bold : Body, Height = 32, Width = 96, UseVisualStyleBackColor = false, Cursor = Cursors.Hand };
        void Paint()
        {
            bool fill = primary || danger;
            b.BackColor = !b.Enabled ? NeutralSoft : fill ? (danger ? Bad : Accent) : Raised;
            b.ForeColor = !b.Enabled ? Faint : fill ? OnAccent : Text;
            b.FlatAppearance.BorderColor = !b.Enabled ? Line : fill ? b.BackColor : Line;
        }
        b.EnabledChanged += (_, _) => Paint();
        Paint();
        // visible keyboard focus
        b.GotFocus += (_, _) => { b.FlatAppearance.BorderSize = 2; b.FlatAppearance.BorderColor = Ink; };
        b.LostFocus += (_, _) => { b.FlatAppearance.BorderSize = 1; Paint(); };
        return b;
    }

    // A dialog with a heading, room for fields, and a footer. Controls are placed in 96 DPI units.
    public static (Form Form, FlowLayoutPanel Footer) Dialog(string title, string heading, int width, int height)
    {
        var f = new Form { Text = title, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, StartPosition = FormStartPosition.CenterParent };
        f.SuspendLayout();
        f.AutoScaleDimensions = new SizeF(96, 96); f.AutoScaleMode = AutoScaleMode.Dpi;
        f.Font = Body; f.BackColor = Surface; f.ForeColor = Text; DarkTitle(f); f.ClientSize = new Size(width, height);
        f.BackgroundImage = Aurora.Render(new Size(width, height)); f.BackgroundImageLayout = ImageLayout.Stretch;
        var footer = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 58, FlowDirection = FlowDirection.RightToLeft, BackColor = Color.FromArgb(150, Canvas), Padding = new Padding(16, 10, 16, 10), WrapContents = false };
        f.Controls.Add(footer);
        f.Controls.Add(new Label { Left = 20, Top = 16, Width = width - 40, Height = 30, Font = Title, ForeColor = Ink, BackColor = Color.Transparent, Text = heading, UseMnemonic = false });
        return (f, footer);
    }

    public static DialogResult Show(Form f, IWin32Window owner = null)
    {
        if (owner == null) f.StartPosition = FormStartPosition.CenterScreen;
        DarkInputs(f);
        // Tab order in every dialog: fields, then the action button, then Cancel last
        if (f.CancelButton is Control { Parent: FlowLayoutPanel row } last) last.TabIndex = row.Controls.Count;
        if (f.CancelButton == null)   // no Cancel button: Esc still closes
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
            if (c is TextBox t) { t.BackColor = Canvas; t.ForeColor = Ink; t.BorderStyle = BorderStyle.FixedSingle; DarkScroll(t); }
            if (c is Label or CheckBox or RadioButton) c.BackColor = Color.Transparent;
            DarkInputs(c);
        }
    }
}

// Flat toolbar drawing. Item.Name picks the look: "primary", "danger" or normal.
class DarkColors : ProfessionalColorTable
{
    public override Color ToolStripDropDownBackground => Theme.Raised;
    public override Color ImageMarginGradientBegin => Theme.Raised;
    public override Color ImageMarginGradientMiddle => Theme.Raised;
    public override Color ImageMarginGradientEnd => Theme.Raised;
    public override Color MenuBorder => Theme.Line;
    public override Color MenuItemBorder => Theme.AccentSoft;
    public override Color MenuItemSelected => Theme.AccentSoft;
    public override Color SeparatorDark => Theme.Line;
    public override Color SeparatorLight => Theme.Raised;
}

// Flat toolbar drawing. Item.Name picks the look: "primary", "danger", "outline" or normal.
class FlatRenderer : ToolStripProfessionalRenderer
{
    public FlatRenderer() : base(new DarkColors()) => RoundedEdges = false;
    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
    {
        if (e.ToolStrip is ToolStripDropDown) { base.OnRenderToolStripBackground(e); return; }
        Aurora.Glass(e.Graphics, e.ToolStrip, e.ToolStrip.ClientRectangle);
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
        bool hot = i.Enabled && (i.Selected || i.Pressed), chosen = i is ToolStripButton { Checked: true };
        Color? back = null, border = null;
        if (i.Name == "primary") back = !i.Enabled ? Theme.NeutralSoft : hot ? Theme.AccentDark : Theme.Accent;
        else if (i.Name == "danger" && i.Enabled) { back = hot ? Theme.BadSoft : Color.Transparent; border = Theme.Bad; }
        else if (chosen) { back = Theme.AccentSoft; border = hot ? Theme.Ink : Theme.Accent; }
        else if (hot) back = Theme.Hover;
        else if (i.Name == "outline") border = Theme.Edge;
        if (back == null && border == null) return;
        Theme.Fill(e.Graphics, r, Theme.Px(10), back ?? Color.Transparent, border);
    }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        if (e.Item is ToolStripButton or ToolStripDropDownButton)
        {
            var color = !e.Item.Enabled ? Theme.Faint : e.Item.Name == "primary" ? Theme.OnAccent : e.Item.Name == "danger" ? Theme.Bad : Theme.Text;
            TextRenderer.DrawText(e.Graphics, e.Text, e.TextFont, e.TextRectangle, color, e.TextFormat | TextFormatFlags.EndEllipsis);
            return;
        }
        if (e.Item is ToolStripMenuItem && e.Item.ForeColor != Theme.Bad) e.TextColor = Theme.Text;
        base.OnRenderItemText(e);
    }

    // the built-in tick is black, which disappears on the dark menu
    protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e) =>
        TextRenderer.DrawText(e.Graphics, "\u2713", Theme.Bold, e.ImageRectangle, Theme.Accent, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e) { e.ArrowColor = Theme.Muted; base.OnRenderArrow(e); }

    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
    {
        using var pen = new Pen(Theme.Line);
        if (e.Vertical) e.Graphics.DrawLine(pen, e.Item.Width / 2, Theme.Px(6), e.Item.Width / 2, e.Item.Height - Theme.Px(6));
        else e.Graphics.DrawLine(pen, Theme.Px(6), e.Item.Height / 2, e.Item.Width - Theme.Px(6), e.Item.Height / 2);
    }
}

// Tabs drawn as underlined headings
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
        Aurora.Glass(e.Graphics, this, ClientRectangle);
        for (int i = 0; i < TabCount; i++)
        {
            var r = GetTabRect(i);
            bool on = i == SelectedIndex;
            if (on) Theme.Fill(e.Graphics, Rectangle.Inflate(r, -Theme.Px(2), -Theme.Px(3)), Theme.Px(14), Theme.AccentSoft, Focused && ShowFocusCues ? Theme.Ink : Theme.Accent);
            TextRenderer.DrawText(e.Graphics, TabPages[i].Text, Theme.Bold, r, on ? Theme.Ink : Theme.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }
}

// The backdrop. Every surface paints its own slice of one window-sized image, so the light runs unbroken behind the glass.
static class Aurora
{
    static Bitmap cache;

    public static Bitmap Render(Size size)
    {
        // drawn small and scaled up: cheap to redraw on resize, and soft by nature
        using var small = new Bitmap(160, 100);
        using (var g = Graphics.FromImage(small))
        {
            g.Clear(Theme.Canvas);
            Glow(g, new Rectangle(-50, -55, 150, 120), Color.FromArgb(30, 20, 184, 166));
            Glow(g, new Rectangle(50, -50, 140, 130), Color.FromArgb(32, 124, 58, 237));
            Glow(g, new Rectangle(85, 35, 130, 120), Color.FromArgb(24, 236, 72, 153));
            Glow(g, new Rectangle(-40, 50, 150, 100), Color.FromArgb(20, 59, 130, 246));
        }
        var big = new Bitmap(Math.Max(1, size.Width), Math.Max(1, size.Height), System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(big))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            using var edges = new System.Drawing.Imaging.ImageAttributes();
            edges.SetWrapMode(WrapMode.TileFlipXY);
            g.DrawImage(small, new Rectangle(Point.Empty, big.Size), 0, 0, small.Width, small.Height, GraphicsUnit.Pixel, edges);
        }
        return big;
    }

    static void Glow(Graphics g, Rectangle r, Color c)
    {
        using var path = new GraphicsPath();
        path.AddEllipse(r);
        using var b = new PathGradientBrush(path) { CenterColor = c, SurroundColors = new[] { Color.FromArgb(0, c) } };
        g.FillPath(b, path);
    }

    public static void Paint(Graphics g, Control c)
    {
        var form = c.FindForm();
        if (form == null || form.ClientSize.Width < 1 || form.ClientSize.Height < 1) { g.Clear(Theme.Canvas); return; }
        if (cache?.Size != form.ClientSize) { cache?.Dispose(); cache = Render(form.ClientSize); }
        var at = form.PointToClient(c.PointToScreen(Point.Empty));
        g.DrawImageUnscaled(cache, -at.X, -at.Y);
    }

    // Frosted pane: the backdrop, a thin white veil and a lit edge
    public static void Glass(Graphics g, Control c, Rectangle r)
    {
        Paint(g, c);
        using var veil = new SolidBrush(Color.FromArgb(20, 255, 255, 255));
        g.FillRectangle(veil, r);
        using var edge = new Pen(Theme.Edge);
        g.DrawRectangle(edge, r.X, r.Y, r.Width - 1, r.Height - 1);
    }
}

// A panel that shows the backdrop, frosted when Frosted is set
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
