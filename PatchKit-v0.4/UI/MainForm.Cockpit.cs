using System.Drawing.Drawing2D;

// Fleet health above the device list: a compliance gauge and four status lamps that filter like the chips
partial class MainForm
{
    Lamp[] lamps;

    Control BuildCockpit()
    {
        var row = new TableLayoutPanel { Dock = DockStyle.Top, Height = Theme.Px(88), ColumnCount = 5, RowCount = 1, BackColor = Color.Transparent, Padding = new Padding(0, 0, 0, Theme.Px(6)) };
        row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var colors = new[] { Theme.Accent, Theme.Good, Theme.Warn, Theme.High, Theme.Bad };
        lamps = new Lamp[ChipNames.Length];
        for (int i = 0; i < lamps.Length; i++)
        {
            int at = i;
            var lamp = lamps[i] = new Lamp(ChipNames[i], colors[i], i == 0) { Dock = DockStyle.Fill, Margin = new Padding(0, 0, i == 4 ? 0 : Theme.Px(6), 0), TabIndex = i };
            lamp.Click += (_, _) =>
            {
                if (at > 0 && chip != at) { PickChip(at); return; }
                PickChip(0);
                devices.ClearSelection();
            };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, i == 0 ? 28 : 18));
            row.Controls.Add(lamp, i, 0);
        }
        return row;
    }

    sealed class Lamp : Button
    {
        readonly string title;
        readonly Color color;
        readonly bool gauge;
        int count, total, compliant;
        bool active;

        public Lamp(string title, Color color, bool gauge)
        {
            this.title = title; this.color = color; this.gauge = gauge;
            FlatStyle = FlatStyle.Flat; Cursor = Cursors.Hand; DoubleBuffered = true; ResizeRedraw = true;
        }

        public void Set(int count, int total, int compliant)
        {
            this.count = count; this.total = total; this.compliant = compliant;
            AccessibleName = gauge ? $"Fleet health: {compliant} of {total} compliant" : $"{title}: {count}";
            Invalidate();
        }

        public bool Active { set { if (active != value) { active = value; Invalidate(); } } }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Theme.Canvas);
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            Theme.Fill(g, r, Theme.Px(8), active ? Theme.AccentSoft : Theme.Surface, active || Focused ? color : Theme.Line);
            const TextFormatFlags flags = TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            int pad = Theme.Px(12), line = Theme.Px(20);
            if (!gauge)
            {
                using var bar = new SolidBrush(count > 0 ? color : Theme.Line);
                g.FillRectangle(bar, pad, Theme.Px(6), Math.Max(0, Width - pad * 2), Theme.Px(4));
                TextRenderer.DrawText(g, count.ToString(), Theme.Number, new Point(pad, Theme.Px(14)), count > 0 ? color : Theme.Faint);
                TextRenderer.DrawText(g, title, Theme.Body, new Rectangle(pad, Height - line - Theme.Px(6), Width - pad * 2, line), Theme.Muted, flags);
                return;
            }
            int size = Math.Max(1, Height - Theme.Px(20)), percent = total == 0 ? 0 : compliant * 100 / total;
            var ring = new Rectangle(pad, Theme.Px(10), size, size);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var track = new Pen(Theme.Line, Theme.Px(7))) g.DrawArc(track, ring, 0, 360);
            using (var fill = new Pen(Theme.Good, Theme.Px(7))) if (percent > 0) g.DrawArc(fill, ring, -90, percent * 3.6f);
            int x = ring.Right + pad;
            TextRenderer.DrawText(g, total == 0 ? "--" : percent + "%", Theme.Number, new Point(x, Theme.Px(12)), Theme.Ink);
            TextRenderer.DrawText(g, $"{compliant} of {total} compliant", Theme.Body, new Rectangle(x, Height - line - Theme.Px(12), Math.Max(0, Width - x - pad), line), Theme.Muted, flags);
        }
    }
}
