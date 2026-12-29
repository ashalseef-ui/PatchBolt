using System.Drawing.Drawing2D;

// What a running task looks like right now. Percent below 0 means there is nothing to count yet.
record Prog(string Title, string Detail, double Percent, int Done, int Failed, int Running, int Waiting, string Unit,
    int Stage, int Seen, TimeSpan Elapsed);

enum ProgStyle { Banner, Pipeline }

// Industrial telemetry progress console: precision meter banner or 5-stage process bus pipeline
class ProgressView : Control
{
    // Active telemetry secondary highlight (kept named Violet for compatibility with MainForm.Progress.cs)
    public static readonly Color Violet = Color.FromArgb(125, 211, 252);
    static readonly string[] Steps = { "SCAN", "DOWNLOAD", "DEPLOY", "RESTART", "VERIFY" };

    public Prog Now;
    public ProgStyle Look;
    public bool Finished;   // the task has ended: the Stop button becomes Close
    public float Phase;     // 0 to 1, drives the indicator motion
    public event Action Stop;
    Rectangle stop;
    readonly List<(Rectangle Box, string Text)> cut = new();

    public ProgressView()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Surface;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        Cursor = stop.Contains(e.Location) ? Cursors.Hand : Cursors.Default;
        var hit = cut.FirstOrDefault(c => c.Box.Contains(e.Location));
        if (hit.Text != null) Tips.Show(this, hit.Text); else Tips.Hide();
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (e.Button == MouseButtons.Left && stop.Contains(e.Location)) Stop?.Invoke();
    }

    static int P(int v) => Theme.Px(v);

    protected override void OnVisibleChanged(EventArgs e) { if (!Visible) Tips.Hide(this); base.OnVisibleChanged(e); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Tips.Hide(); }

    void Write(Graphics g, string s, Font f, Color c, Rectangle r, TextFormatFlags flags = TextFormatFlags.Left)
    {
        if (r.Width < 1 || r.Height < 1) return;
        if (Tips.Cut(s, f, r.Width)) cut.Add((r, s));
        TextRenderer.DrawText(g, s, f, r, c, flags | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    // Industrial recessed telemetry meter with crisp ticks or animated diagonal hatch when indeterminate
    public static void Bar(Graphics g, Rectangle r, double percent, float phase, Color from, Color to)
    {
        if (r.Width < 6 || r.Height < 4) return;
        Theme.Fill(g, r, P(1), Theme.Well, Theme.Line);
        var inner = Rectangle.Inflate(r, -1, -1);
        if (inner.Width < 2 || inner.Height < 2) return;
        Rectangle fill;
        if (percent < 0)
        {
            int piece = Math.Max(P(24), inner.Width / 4);
            int x = inner.X - piece + (int)((inner.Width + piece) * phase);
            fill = Rectangle.FromLTRB(Math.Max(inner.X, x), inner.Y, Math.Min(inner.Right, x + piece), inner.Bottom);
        }
        else
        {
            int fw = (int)(inner.Width * Math.Clamp(percent, 0, 1));
            fill = new Rectangle(inner.X, inner.Y, fw, inner.Height);
        }
        if (fill.Width >= 2)
        {
            using (var brush = new LinearGradientBrush(new Rectangle(inner.X, inner.Y, Math.Max(2, inner.Width), Math.Max(2, inner.Height)), from, to, 0f))
                g.FillRectangle(brush, fill);
            // animated diagonal telemetry chevrons inside active bar
            var saved = g.Save();
            g.SetClip(fill);
            int stripe = Math.Max(6, P(10)), shift = (int)(phase * stripe * 2);
            using var hatch = new Pen(Color.FromArgb(46, 255, 255, 255), Math.Max(1, P(2)));
            for (int sx = fill.X - inner.Height * 2 - stripe * 2 + shift; sx < fill.Right + inner.Height; sx += stripe)
                g.DrawLine(hatch, sx, inner.Bottom, sx + inner.Height, inner.Y);
            g.Restore(saved);
            // crisp leading-edge indicator
            using var tip = new SolidBrush(Color.FromArgb(200, 255, 255, 255));
            g.FillRectangle(tip, fill.Right - 2, fill.Y, 2, fill.Height);
        }
        // subtle quartile calibration ticks for precision instrument feel
        if (r.Width >= P(120))
        {
            using var tick = new Pen(Color.FromArgb(80, Theme.Line));
            for (int q = 1; q < 4; q++)
            {
                int tx = inner.X + inner.Width * q / 4;
                g.DrawLine(tick, tx, inner.Y, tx, inner.Bottom - 1);
            }
        }
    }

    void Spinner(Graphics g, int x, int y, int radius, int thick, Color color)
    {
        int r = P(radius);
        using var track = new Pen(Theme.Line, Math.Max(2, P(thick)));
        g.DrawEllipse(track, x - r, y - r, r * 2, r * 2);
        using var pen = new Pen(color, Math.Max(2, P(thick))) { StartCap = LineCap.Square, EndCap = LineCap.Square };
        g.DrawArc(pen, x - r, y - r, r * 2, r * 2, Phase * 720, 200);
    }

    void StopButton(Graphics g, Rectangle r)
    {
        stop = r;
        var fore = Finished ? Theme.Ink : Theme.Bad;
        var back = Finished ? Theme.Raised : Theme.BadSoft;
        var border = Finished ? Theme.Edge : Theme.Bad;
        Theme.Fill(g, r, P(Theme.Radius), back, border);
        Write(g, Finished ? "CLOSE" : "STOP", Theme.Caption, fore, r, TextFormatFlags.HorizontalCenter);
    }

    Color BarColor => Now.Failed > 0 ? Theme.Bad : Finished ? Theme.Good : Theme.Info;
    string Percent => Now.Percent < 0 ? "--" : (int)(Now.Percent * 100) + "%";
    string Time => Now.Elapsed.TotalHours >= 1 ? Now.Elapsed.ToString(@"h\:mm\:ss") : Now.Elapsed.ToString(@"mm\:ss");

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        cut.Clear();
        if (Now == null || Width < 8 || Height < 8) return;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var box = new Rectangle(0, 0, Width - 1, Height - 1 - P(8));
        Theme.Fill(g, box, P(Theme.CardRadius), Theme.PanelHead, Theme.Line);
        using (var topBar = new SolidBrush(BarColor))
            g.FillRectangle(topBar, box.X + 1, box.Y + 1, Math.Max(0, box.Width - 1), Math.Max(2, P(2)));
        if (Look == ProgStyle.Banner) Banner(g, box);
        else Pipeline(g, box);
    }

    void Banner(Graphics g, Rectangle box)
    {
        var activeColor = BarColor;
        if (!Finished) Spinner(g, P(34), P(36), 13, 3, activeColor);
        else
        {
            var led = new Rectangle(P(22), P(24), P(24), P(24));
            Theme.Fill(g, led, P(Theme.Radius), Now.Failed > 0 ? Theme.BadSoft : Theme.GoodSoft, activeColor);
            using var mark = new Pen(activeColor, Math.Max(2, P(2)));
            if (Now.Failed > 0)
            {
                g.DrawLine(mark, led.X + P(7), led.Y + P(7), led.Right - P(7), led.Bottom - P(7));
                g.DrawLine(mark, led.Right - P(7), led.Y + P(7), led.X + P(7), led.Bottom - P(7));
            }
            else
                g.DrawLines(mark, new[] { new Point(led.X + P(6), led.Y + P(12)), new Point(led.X + P(10), led.Y + P(17)), new Point(led.X + P(18), led.Y + P(7)) });
        }

        int right = box.Right - P(16);
        StopButton(g, new Rectangle(right - P(74), P(22), P(74), P(28)));
        right -= P(86);

        var pctBox = new Rectangle(right - P(84), P(16), P(84), P(40));
        Theme.Fill(g, pctBox, P(Theme.Radius), Theme.Well, Theme.Line);
        Write(g, Percent, Theme.Number, activeColor, pctBox, TextFormatFlags.HorizontalCenter);
        right -= P(94);

        // recessed status counters, right to left
        foreach (var (label, val, color) in new[] { ("WAIT", Now.Waiting, Theme.Muted), ("FAIL", Now.Failed, Now.Failed > 0 ? Theme.Bad : Theme.Muted), ("DONE", Now.Done, Now.Done > 0 ? Theme.Good : Theme.Muted) })
        {
            if (right - P(74) < P(300)) break;
            var chip = new Rectangle(right - P(72), P(18), P(72), P(36));
            Theme.Fill(g, chip, P(Theme.Radius), Theme.Well, Theme.Line);
            Write(g, label, Theme.Caption, Theme.Faint, new Rectangle(chip.X + P(4), chip.Y + P(2), chip.Width - P(8), P(13)), TextFormatFlags.HorizontalCenter);
            Write(g, val.ToString(), Theme.MonoBold, color, new Rectangle(chip.X + P(4), chip.Y + P(15), chip.Width - P(8), P(19)), TextFormatFlags.HorizontalCenter);
            right -= P(80);
        }

        Write(g, Now.Title.ToUpperInvariant(), Theme.Bold, Theme.Ink, new Rectangle(P(60), P(16), Math.Max(P(60), right - P(64)), P(22)));
        Write(g, $"{Now.Detail}  |  ELAPSED {Time}", Theme.MonoSmall, Theme.Muted, new Rectangle(P(60), P(39), Math.Max(P(60), right - P(64)), P(18)));
        Bar(g, new Rectangle(P(16), box.Bottom - P(26), box.Width - P(32), P(12)), Now.Percent, Phase, activeColor, Finished ? activeColor : Violet);
    }

    void Pipeline(Graphics g, Rectangle box)
    {
        var activeColor = BarColor;
        Write(g, $"{Now.Title.ToUpperInvariant()}", Theme.Bold, Theme.Ink, new Rectangle(P(18), P(9), box.Width - P(220), P(22)));
        var clk = new Rectangle(box.Right - P(194), P(10), P(96), P(22));
        Theme.Fill(g, clk, P(Theme.Radius), Theme.Well, Theme.Line);
        Write(g, $"T+ {Time}", Theme.MonoSmall, Theme.Accent, clk, TextFormatFlags.HorizontalCenter);
        StopButton(g, new Rectangle(box.Right - P(88), P(8), P(72), P(26)));

        int y = P(62), half = P(16), edge = P(66), gap = Math.Max(P(40), (box.Width - edge * 2) / (Steps.Length - 1));
        bool Passed(int i) => i < Now.Stage && (Now.Seen & (1 << i)) != 0;

        // heavy steel busbar linking process stages
        for (int i = 0; i < Steps.Length - 1; i++)
        {
            int x1 = edge + gap * i + half + P(2), x2 = edge + gap * (i + 1) - half - P(2);
            using var bus = new Pen(Passed(i) ? Theme.Good : Theme.Line, Math.Max(2, P(3)));
            g.DrawLine(bus, x1, y, x2, y);
        }
        // animated signal pulses traveling into active stage
        if (Now.Stage > 0 && Now.Stage < Steps.Length && !Finished)
        {
            int x1 = edge + gap * (Now.Stage - 1) + half + P(2), x2 = edge + gap * Now.Stage - half - P(2);
            for (int k = 0; k < 3; k++)
            {
                float u = (Phase + k / 3f) % 1;
                int px = x1 + (int)(u * Math.Max(0, x2 - x1));
                using var dot = new SolidBrush(Theme.Info);
                g.FillRectangle(dot, px - P(4), y - P(3), P(8), P(6));
            }
        }
        // 5 square machined stage modules
        for (int i = 0; i < Steps.Length; i++)
        {
            int x = edge + gap * i;
            var node = new Rectangle(x - half, y - half, half * 2, half * 2);
            bool active = i == Now.Stage && !Finished;
            bool done = Passed(i);
            var nFill = done ? Theme.GoodSoft : active ? Theme.InfoSoft : Theme.Well;
            var nBorder = done ? Theme.Good : active ? Theme.Info : Theme.Line;
            Theme.Fill(g, node, P(Theme.CardRadius), nFill, nBorder);
            if (done)
            {
                using var tick = new Pen(Theme.Good, Math.Max(2, P(2)));
                g.DrawLines(tick, new[] { new Point(x - P(6), y), new Point(x - P(2), y + P(5)), new Point(x + P(7), y - P(5)) });
            }
            else if (active) Spinner(g, x, y, 8, 2, Theme.Info);
            else Write(g, $"0{i + 1}", Theme.MonoBold, Theme.Faint, node, TextFormatFlags.HorizontalCenter);
            Write(g, Steps[i], Theme.Caption, active ? Theme.Info : done ? Theme.Good : Theme.Muted,
                new Rectangle(x - P(56), y + half + P(6), P(112), P(16)), TextFormatFlags.HorizontalCenter);
        }

        int barY = box.Bottom - P(24);
        Bar(g, new Rectangle(P(18), barY, Math.Max(P(60), box.Width - P(260)), P(10)), Now.Percent, Phase, activeColor, Finished ? activeColor : Violet);
        Write(g, Now.Detail, Theme.MonoSmall, activeColor, new Rectangle(box.Right - P(234), barY - P(4), P(218), P(18)), TextFormatFlags.Right);
    }
}
