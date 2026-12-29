// Precision dark industrial tooltip shown when text does not fit on screen
static class Tips
{
    static readonly ToolTip tip = new() { ShowAlways = true, OwnerDraw = true, BackColor = Theme.Well, ForeColor = Theme.Ink };
    static Control shownOn;
    static string shownText, shownWrapped = "";
    static long shownAt;
    static Point shownPointer;
    const int Life = 15000;

    static Tips()
    {
        tip.Popup += (_, e) =>
        {
            var text = string.IsNullOrEmpty(shownWrapped) ? tip.GetToolTip(e.AssociatedControl) ?? "" : shownWrapped;
            var sz = TextRenderer.MeasureText(text, Theme.MonoSmall, new Size(Theme.Px(680), int.MaxValue), TextFormatFlags.NoPrefix);
            e.ToolTipSize = new Size(Math.Max(Theme.Px(40), sz.Width + Theme.Px(16)), Math.Max(Theme.Px(22), sz.Height + Theme.Px(10)));
        };
        tip.Draw += (_, e) =>
        {
            var text = string.IsNullOrEmpty(shownWrapped) ? e.ToolTipText ?? "" : shownWrapped;
            Theme.Fill(e.Graphics, new Rectangle(0, 0, e.Bounds.Width - 1, e.Bounds.Height - 1), Theme.Px(Theme.Radius), Theme.Well, Theme.Accent);
            TextRenderer.DrawText(e.Graphics, text, Theme.MonoSmall, Rectangle.Inflate(e.Bounds, -Theme.Px(8), -Theme.Px(4)), Theme.Ink,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        };
    }

    public static void Show(Control c, string text)
    {
        if (string.IsNullOrEmpty(text)) { Hide(); return; }
        // after it times out, show it again once the pointer moves
        if (c == shownOn && text == shownText && (Environment.TickCount64 - shownAt < Life || Cursor.Position == shownPointer)) return;
        Hide();
        shownOn = c; shownText = text; shownWrapped = Wrap(text);
        shownAt = Environment.TickCount64; shownPointer = Cursor.Position;
        var at = c.PointToClient(Cursor.Position);
        tip.Show(shownWrapped, c, at.X + Theme.Px(12), at.Y + Theme.Px(20), Life);
    }

    public static void Hide()
    {
        if (shownOn is { IsDisposed: false }) tip.Hide(shownOn);
        shownOn = null; shownText = null; shownWrapped = "";
    }

    public static void Hide(Control c) { if (c == shownOn) Hide(); }

    static string Wrap(string text) => Regex.Replace(text, @"(.{1,100})(\s+|$)|(.{100})", "$1$3\n").TrimEnd();

    public static bool Cut(string text, Font font, int width) => TextRenderer.MeasureText(text, font, Size.Empty, TextFormatFlags.NoPrefix).Width > width;

    public static void Grid(DataGridView g)
    {
        g.CellMouseEnter += (_, e) =>
        {
            if (e.ColumnIndex < 0) return;
            var cell = e.RowIndex < 0 ? g.Columns[e.ColumnIndex].HeaderCell : g.Rows[e.RowIndex].Cells[e.ColumnIndex];
            var text = cell.FormattedValue as string;
            if (string.IsNullOrEmpty(text)) return;
            var style = cell.InheritedStyle;
            var font = style.Font ?? g.Font;
            int width = g.Columns[e.ColumnIndex].Width - style.Padding.Horizontal - Theme.Px(8);
            bool cut = style.WrapMode == DataGridViewTriState.True
                ? TextRenderer.MeasureText(text, font, new Size(Math.Max(1, width), int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height > (e.RowIndex < 0 ? g.ColumnHeadersHeight : g.Rows[e.RowIndex].Height)
                : text.Contains('\n') || Cut(text, font, width);
            if (cut) Show(g, text);
        };
        g.CellMouseLeave += (_, _) => Hide();
        g.Scroll += (_, _) => Hide();
        g.DataSourceChanged += (_, _) => Hide(g);
        g.RowsRemoved += (_, _) => Hide(g);
    }

    public static void List(ListBox list)
    {
        list.MouseMove += (_, e) =>
        {
            int i = list.IndexFromPoint(e.Location);
            var text = i < 0 ? null : list.GetItemText(list.Items[i]);
            if (text != null && Cut(text, list.Font, list.ClientSize.Width - Theme.Px(4))) Show(list, text); else Hide();
        };
        list.MouseLeave += (_, _) => Hide();
    }

    public static void Combo(ComboBox box)
    {
        box.MouseEnter += (_, _) => { if (Cut(box.Text, box.Font, box.Width - Theme.Px(26))) Show(box, box.Text); };
        box.MouseLeave += (_, _) => Hide();
        box.DropDown += (_, _) => Hide();
    }
}
