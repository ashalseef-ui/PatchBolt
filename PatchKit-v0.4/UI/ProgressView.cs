using System.Drawing.Drawing2D;

// What a running task looks like right now. Percent below 0 means there is nothing to count yet.
record Prog(string Title, string Detail, double Percent, int Done, int Failed, int Running, int Waiting, string Unit,
    int Stage, int Seen, TimeSpan Elapsed);

enum ProgStyle { Banner, Pipeline }

// The animated progress drawing: a command banner or a step pipeline
class ProgressView : Control
{
    public static readonly Color Violet = Color.FromArgb(167, 139, 250);
    static readonly string[] Steps = { "Scan", "Download", "Deploy", "Restart", "Verify" };

    public Prog Now;
    public ProgStyle Look;
    public bool Finished;   // the task has ended: the Stop button becomes Close
    public float Phase;   // 0 to 1, moves the animation
    public event Action Stop;
    Rectangle stop;
    readonly List<(Rectangle Box, string Text)> cut = new();   // text that did not fit, shown on hover

    public ProgressView()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Canvas;
    }

    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); Cursor = stop.Contains(e.Location) ? Cursors.Hand : Cursors.Default;
        var hit = cut.FirstOrDefault(c => c.Box.Contains(e.Location));
        if (hit.Text != null) Tips.Show(this, hit.Text); else Tips.Hide(); }
    protected override void OnMouseClick(MouseEventArgs e) { base.OnMouseClick(e); if (e.Button == MouseButtons.Left && stop.Contains(e.Location)) Stop?.Invoke(); }

    static int P(int v) => Theme.Px(v);

    protected override void OnVisibleChanged(EventArgs e) { if (!Visible) Tips.Hide(this); base.OnVisibleChanged(e); }

    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Tips.Hide(); }

    void Write(Graphics g, string s, Font f, Color c, Rectangle r, TextFormatFlags flags = TextFormatFlags.Left)
    {
        if (Tips.Cut(s, f, r.Width)) cut.Add((r, s));
        TextRenderer.DrawText(g, s, f, r, c, flags | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    // A bar with a gradient fill and a light sweeping along it. Unknown amounts slide a piece back and forth.
    public static void Bar(Graphics g, Rectangle r, double percent, float phase, Color from, Color to)
    {
        if (r.Width < 4) return;
        Theme.Fill(g, r, r.Height / 2, Theme.Raised);
        var fill = r;
        if (percent < 0)
        {
            int piece = r.Width / 4, x = r.X - piece + (int)((r.Width + piece) * phase);
            fill = Rectangle.FromLTRB(Math.Max(r.X, x), r.Y, Math.Min(r.Right, x + piece), r.Bottom);
        }
        else fill.Width = (int)(r.Width * Math.Min(1, percent));
        if (fill.Width < 3) return;
        var mode = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = Theme.Round(fill, r.Height / 2);
        using (var brush = new LinearGradientBrush(new Rectangle(r.X - 1, r.Y, r.Width + 2, r.Height), from, to, 0f)) g.FillPath(brush, path);
        var saved = g.Save();
        g.SetClip(path);
        int w = P(70), at = fill.X - w + (int)((fill.Width + w) * phase);
        using (var light = new LinearGradientBrush(new Rectangle(at - 1, r.Y, w + 2, r.Height), Color.Transparent, Color.Transparent, 0f))
        {
            light.InterpolationColors = new ColorBlend { Colors = new[] { Color.FromArgb(0, 255, 255, 255), Color.FromArgb(170, 255, 255, 255), Color.FromArgb(0, 255, 255, 255) }, Positions = new[] { 0f, 0.5f, 1f } };
            g.FillRectangle(light, at, r.Y, w, r.Height);
        }
        g.Restore(saved);
        g.SmoothingMode = mode;
    }

    void Spinner(Graphics g, int x, int y, int radius, int thick)
    {
        using var pen = new Pen(Theme.Accent, P(thick)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawArc(pen, x - P(radius), y - P(radius), P(radius) * 2, P(radius) * 2, Phase * 720, 260);
    }

    void StopButton(Graphics g, Rectangle r)
    {
        stop = r;
        Theme.Fill(g, r, r.Height / 2, Finished ? Theme.AccentSoft : Theme.BadSoft, Finished ? Theme.Accent : Theme.Bad);
        Write(g, Finished ? "Close" : "Stop", Theme.Bold, Finished ? Theme.Ink : Theme.Bad, r, TextFormatFlags.HorizontalCenter);
    }

    string Percent => Now.Percent < 0 ? "" : (int)(Now.Percent * 100) + "%";
    string Time => Now.Elapsed.TotalHours >= 1 ? Now.Elapsed.ToString(@"h\:mm\:ss") : Now.Elapsed.ToString(@"mm\:ss");

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        cut.Clear();
        if (Now == null) return;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var box = new Rectangle(0, 0, Width - 1, Height - 1 - P(8));
        Theme.Fill(g, box, P(16), Theme.Surface, Theme.Line);
        if (Look == ProgStyle.Banner) Banner(g, box);
        else Pipeline(g, box);
    }

    void Banner(Graphics g, Rectangle box)
    {
        if (!Finished) Spinner(g, P(36), P(34), 15, 4);
        int right = box.Right - P(20);
        StopButton(g, new Rectangle(right - P(76), P(20), P(76), P(30)));
        right -= P(88);
        Write(g, Percent, Theme.Number, Theme.Accent, new Rectangle(right - P(96), P(12), P(96), P(46)), TextFormatFlags.Right);
        right -= P(106);
        // counts, right to left; left out when the window is narrow
        foreach (var (label, color) in new[] { ($"{Now.Waiting} waiting", Theme.Muted), ($"{Now.Failed} failed", Now.Failed > 0 ? Theme.Bad : Theme.Muted), ($"{Now.Done} done", Theme.Good) })
        {
            if (right - P(82) < P(340)) break;
            var chip = new Rectangle(right - P(82), P(23), P(82), P(24));
            Theme.Fill(g, chip, P(12), Theme.Raised);
            Write(g, label, Theme.Small, color, chip, TextFormatFlags.HorizontalCenter);
            right -= P(90);
        }
        Write(g, Now.Title, Theme.Title, Theme.Ink, new Rectangle(P(66), P(10), Math.Max(P(60), right - P(70)), P(30)));
        Write(g, $"{Now.Detail}  ·  Elapsed {Time}", Theme.Small, Theme.Muted, new Rectangle(P(68), P(40), Math.Max(P(60), right - P(72)), P(20)));
        Bar(g, new Rectangle(P(20), box.Bottom - P(26), box.Width - P(40), P(12)), Now.Percent, Phase, Theme.Accent, Violet);
    }

    void Pipeline(Graphics g, Rectangle box)
    {
        Write(g, $"{Now.Title}  ·  {Time}", Theme.Bold, Theme.Ink, new Rectangle(P(20), P(6), box.Width - P(130), P(26)));
        StopButton(g, new Rectangle(box.Right - P(92), P(8), P(72), P(26)));
        int y = P(58), r = P(18), edge = P(70), gap = (box.Width - edge * 2) / (Steps.Length - 1);
        bool Passed(int i) => i < Now.Stage && (Now.Seen & (1 << i)) != 0;
        for (int i = 0; i < Steps.Length - 1; i++)
        {
            using var line = new Pen(Passed(i) ? Theme.Accent : Theme.Line, P(4));
            g.DrawLine(line, edge + gap * i + r + P(4), y, edge + gap * (i + 1) - r - P(4), y);
        }
        if (Now.Stage > 0 && !Finished)   // lights flowing into the active step
            for (int k = 0; k < 3; k++)
            {
                float u = (Phase + k / 3f) % 1;
                float x = edge + gap * (Now.Stage - 1) + r + P(4) + u * (gap - 2 * r - P(8));
                using var halo = new SolidBrush(Color.FromArgb(90, Theme.Accent));
                g.FillEllipse(halo, x - P(7), y - P(7), P(14), P(14));
                using var dot = new SolidBrush(Theme.Ink);
                g.FillEllipse(dot, x - P(3), y - P(3), P(6), P(6));
            }
        for (int i = 0; i < Steps.Length; i++)
        {
            int x = edge + gap * i;
            var circle = new Rectangle(x - r, y - r, r * 2, r * 2);
            if (i == Now.Stage)
            {
                int grow = P(4) + (int)(P(5) * (1 + Math.Sin(Phase * 2 * Math.PI)) / 2);
                using var glow = new SolidBrush(Color.FromArgb(50, Theme.Accent));
                g.FillEllipse(glow, Rectangle.Inflate(circle, grow, grow));
            }
            using (var back = new SolidBrush(Passed(i) ? Theme.Accent : Theme.Raised)) g.FillEllipse(back, circle);
            using (var ring = new Pen(i == Now.Stage || Passed(i) ? Theme.Accent : Theme.Line, P(2))) g.DrawEllipse(ring, circle);
            if (Passed(i))
            {
                using var tick = new Pen(Theme.OnAccent, P(2));
                g.DrawLines(tick, new[] { new Point(x - P(6), y), new Point(x - P(2), y + P(5)), new Point(x + P(7), y - P(5)) });
            }
            else if (i == Now.Stage) Spinner(g, x, y, 10, 3);
            else Write(g, (i + 1).ToString(), Theme.Bold, Theme.Faint, circle, TextFormatFlags.HorizontalCenter);
            Write(g, Steps[i], i == Now.Stage ? Theme.Bold : Theme.Small, i == Now.Stage ? Theme.Ink : Theme.Muted,
                new Rectangle(x - P(60), y + r + P(6), P(120), P(20)), TextFormatFlags.HorizontalCenter);
        }
        int bottom = box.Bottom - P(24);
        Bar(g, new Rectangle(P(20), bottom, box.Width - P(220), P(8)), Now.Percent, Phase, Theme.Accent, Violet);
        Write(g, Now.Detail, Theme.Small, Theme.Accent, new Rectangle(box.Right - P(190), bottom - P(6), P(172), P(20)), TextFormatFlags.Right);
    }
}
