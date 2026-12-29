using System.Drawing.Drawing2D;

// Industrial HMI annunciator strip above the device list: compliance gauge + 4 status readout tiles
partial class MainForm
{
    Lamp[] lamps;

    Control BuildCockpit()
    {
        var row = new TableLayoutPanel
        {
            Dock = DockStyle.Top, Height = Theme.Px(90), ColumnCount = 5, RowCount = 1,
            BackColor = Color.Transparent, Padding = new Padding(0, 0, 0, Theme.Px(6)), Margin = Padding.Empty
        };
        row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var colors = new[] { Theme.Accent, Theme.Good, Theme.Warn, Theme.High, Theme.Bad };
        lamps = new Lamp[ChipNames.Length];
        for (int i = 0; i < lamps.Length; i++)
        {
            int at = i;
            var lamp = lamps[i] = new Lamp(ChipNames[i], colors[i], i == 0)
            {
                Dock = DockStyle.Fill, Margin = new Padding(0, 0, i == 4 ? 0 : Theme.Px(6), 0), TabIndex = i
            };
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
        bool active, hovered;

        public Lamp(string title, Color color, bool gauge)
        {
            this.title = title; this.color = color; this.gauge = gauge;
            FlatStyle = FlatStyle.Flat;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public void Set(int count, int total, int compliant)
        {
            this.count = count; this.total = total; this.compliant = compliant;
            AccessibleName = gauge ? $"Fleet health: {compliant} of {total} compliant" : $"{title}: {count}";
            Invalidate();
        }

        public bool Active { set { if (active != value) { active = value; Invalidate(); } } }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hovered = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hovered = false; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Theme.Canvas);
            if (Width < 8 || Height < 8) return;
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            var bg = active ? Theme.AccentSoft : hovered ? Theme.Raised : Theme.Surface;
            var border = active ? color : Focused ? Theme.Accent : hovered ? Theme.Edge : Theme.Line;
            Theme.Fill(g, r, Theme.Px(Theme.CardRadius), bg, border);
            const TextFormatFlags flags = TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            int pad = Theme.Px(12);

            if (!gauge)
            {
                // 3px top LED annunciator strip
                var ledColor = count > 0 ? color : Theme.Line;
                using (var strip = new SolidBrush(ledColor))
                    g.FillRectangle(strip, 1, 1, Math.Max(0, Width - 2), Math.Max(2, Theme.Px(3)));

                // top-right square indicator lamp
                int dot = Theme.Px(6);
                using (var db = new SolidBrush(count > 0 ? color : Theme.Faint))
                    g.FillRectangle(db, Width - pad - dot, Theme.Px(11), dot, dot);

                TextRenderer.DrawText(g, title.ToUpperInvariant(), Theme.Caption,
                    new Rectangle(pad, Theme.Px(9), Math.Max(0, Width - pad * 2 - dot - Theme.Px(6)), Theme.Px(14)),
                    active ? Theme.Ink : Theme.Muted, flags);

                TextRenderer.DrawText(g, count.ToString(), Theme.Number,
                    new Point(pad, Theme.Px(25)),
                    count > 0 ? (active ? Theme.Ink : color) : Theme.Faint);

                // proportional fleet share meter along bottom edge
                int mw = Math.Max(0, Width - pad * 2), my = Height - Theme.Px(11), mh = Math.Max(2, Theme.Px(3));
                using (var track = new SolidBrush(Theme.Well)) g.FillRectangle(track, pad, my, mw, mh);
                if (total > 0 && count > 0)
                {
                    int fw = Math.Max(Theme.Px(3), (int)((long)mw * Math.Min(count, total) / total));
                    using var fill = new SolidBrush(color);
                    g.FillRectangle(fill, pad, my, fw, mh);
                }
                return;
            }

            // Fleet compliance arc gauge with semantic health color
            int percent = total == 0 ? 0 : compliant * 100 / total;
            var ringColor = total == 0 ? Theme.Line : percent >= 90 ? Theme.Good : percent >= 50 ? Theme.Warn : Theme.Bad;
            using (var strip = new SolidBrush(ringColor))
                g.FillRectangle(strip, 1, 1, Math.Max(0, Width - 2), Math.Max(2, Theme.Px(3)));

            int size = Math.Max(16, Height - Theme.Px(24));
            var ring = new Rectangle(pad, Theme.Px(14), size, size);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int thick = Math.Max(4, Theme.Px(6));
            using (var track = new Pen(Theme.Well, thick)) g.DrawArc(track, ring, 0, 360);
            using (var guide = new Pen(Theme.Line, 1)) g.DrawEllipse(guide, Rectangle.Inflate(ring, thick / 2, thick / 2));
            if (total > 0 && percent > 0)
            {
                using var fill = new Pen(ringColor, thick) { StartCap = LineCap.Flat, EndCap = LineCap.Flat };
                g.DrawArc(fill, ring, -90, percent * 3.6f);
            }

            int x = ring.Right + pad;
            int textW = Math.Max(0, Width - x - pad);
            TextRenderer.DrawText(g, "FLEET COMPLIANCE", Theme.Caption, new Rectangle(x, Theme.Px(11), textW, Theme.Px(14)), Theme.Muted, flags);
            TextRenderer.DrawText(g, total == 0 ? "--" : percent + "%", Theme.Number, new Point(x, Theme.Px(28)), Theme.Ink);
            TextRenderer.DrawText(g, total == 0 ? "NO DEVICES REGISTERED" : $"{compliant} / {total} COMPLIANT", Theme.MonoSmall,
                new Rectangle(x, Height - Theme.Px(22), textW, Theme.Px(15)), Theme.Muted, flags);
        }
    }
}
