// Progress popup while a task runs: an overall bar for the current step, one bar per PC or file, and the messages.
// It is drawn inside the main window, so it cannot disappear or end up behind it. Questions open on top of it.
partial class MainForm
{
    readonly ProgressView banner = new() { Dock = DockStyle.Top };
    readonly System.Windows.Forms.Timer animation = new() { Interval = 40 };
    readonly System.Diagnostics.Stopwatch elapsed = new();
    readonly DataGridView popupRows = Grid();
    readonly Dictionary<string, double> reached = new(StringComparer.OrdinalIgnoreCase);   // a bar never moves back within a step
    readonly Panel overlay = new() { Visible = false, BackColor = Theme.Canvas };
    readonly Panel box = new() { BackColor = Theme.Surface, Padding = new Padding(Theme.Px(14)) };
    readonly DataGridView popupMessages = Grid();
    readonly Label messageTitle = new() { Dock = DockStyle.Top, Height = Theme.Px(26), ForeColor = Theme.Muted, BackColor = Theme.PanelHead, Font = Theme.Caption, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(Theme.Px(8), 0, 0, 0), UseMnemonic = false };
    DataView popupLog;
    Button stopButton, hideButton, filterMessages, continueButton;
    Control[] blocked = Array.Empty<Control>();
    string runName = "", latestTask = "";
    bool running, dismissed;   // dismissed: the user pressed Hide
    int stage, seen, ticks;

    void BuildProgress(params Control[] behind)
    {
        blocked = behind;
        popupRows.Columns.Add("item", "PC or file");
        popupRows.Columns.Add("task", "Step");
        popupRows.Columns.Add("progress", "Progress");
        popupRows.Columns.Add("detail", "Detail");
        popupRows.Columns["item"].Width = Theme.Px(170);
        popupRows.Columns["task"].Width = Theme.Px(100);
        popupRows.Columns["progress"].Width = Theme.Px(190);
        popupRows.Columns["detail"].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
        foreach (DataGridViewColumn c in popupRows.Columns) c.SortMode = DataGridViewColumnSortMode.NotSortable;
        Theme.Style(popupRows);
        popupRows.RowTemplate.Height = Theme.Px(40);
        typeof(DataGridView).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(popupRows, true);
        popupRows.CellPainting += PaintProgress;
        popupRows.CellFormatting += (_, e) =>
        {
            if (e.RowIndex >= 0 && e.ColumnIndex >= 0 && popupRows.Columns[e.ColumnIndex].Name is "item" or "task")
                e.CellStyle.Font = e.ColumnIndex == 0 ? Theme.MonoBold : Theme.Caption;
        };
        var fileMenu = new ContextMenuStrip { Renderer = new FlatRenderer(), ShowImageMargin = false };
        var cancelFile = fileMenu.Items.Add("Cancel this download");
        string file = "";
        cancelFile.Click += (_, _) => CancelDownload(file);
        popupRows.CellMouseDown += (_, e) =>
        {
            if (e.Button != MouseButtons.Right || e.RowIndex < 0) return;
            file = popupRows.Rows[e.RowIndex].Cells["item"].Value?.ToString() ?? "";
            if (downloads.ContainsKey(file)) fileMenu.Show(Cursor.Position);
        };

        popupLog = new DataView(messageData);   // its own view: the device selection must not hide a message
        popupMessages.DataSource = popupLog;
        Theme.Style(popupMessages);
        popupMessages.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.DisplayedCells;
        popupMessages.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        popupMessages.DataBindingComplete += (_, _) =>
        {
            if (popupMessages.Columns["message"] is not { } text) return;
            popupMessages.Columns["time"].Width = Theme.Px(80);
            popupMessages.Columns["level"].Width = Theme.Px(70);
            popupMessages.Columns["target"].Width = Theme.Px(160);
            text.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
        };
        popupMessages.CellFormatting += (_, e) =>
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
            var col = popupMessages.Columns[e.ColumnIndex].Name;
            if (col is "time" or "target") e.CellStyle.Font = Theme.MonoSmall;
            else if (col == "level") e.CellStyle.Font = Theme.Caption;
            if (popupMessages.Rows[e.RowIndex].Cells["level"].Value?.ToString() == "ERROR") e.CellStyle.ForeColor = Theme.Bad;
        };
        popupMessages.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) MessageBox.Show(this, popupMessages.Rows[e.RowIndex].Cells["message"].Value.ToString(), "Message"); };

        stopButton = Theme.Button("Stop", danger: true);
        stopButton.Click += (_, _) => StopTask();
        hideButton = Theme.Button("Hide");
        hideButton.Click += (_, _) => { dismissed = running; ClosePopup(); };
        filterMessages = Theme.Button("Errors only");
        filterMessages.Click += (_, _) => ShowMessages(popupLog.RowFilter == "");
        continueButton = Theme.Button("Continue to deploy", primary: true);
        continueButton.Click += async (_, _) => await ContinueToDeploy();
        foreach (var b in new[] { hideButton, stopButton, filterMessages, continueButton }) b.Size = new Size(Theme.Px(b == filterMessages || b == continueButton ? 150 : 96), Theme.Px(32));
        var footer = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Theme.Px(50), FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, Theme.Px(10), 0, 0), BackColor = Theme.Surface };
        footer.Paint += (_, e) => { using var pen = new Pen(Theme.Line); e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0); };
        footer.Controls.AddRange(new Control[] { hideButton, stopButton, filterMessages, continueButton });

        var messagePane = new Panel { Dock = DockStyle.Bottom, Height = Theme.Px(210), BackColor = Theme.Surface };
        messageTitle.Paint += (_, e) => { using var pen = new Pen(Theme.Line); e.Graphics.DrawLine(pen, 0, messageTitle.Height - 1, messageTitle.Width, messageTitle.Height - 1); e.Graphics.DrawLine(pen, 0, 0, messageTitle.Width, 0); };
        popupRows.TabIndex = 0;
        messagePane.Controls.Add(popupMessages); messagePane.Controls.Add(messageTitle);
        messagePane.TabIndex = 1; footer.TabIndex = 2;
        box.Paint += (_, e) =>
        {
            using var border = new Pen(Theme.Edge);
            e.Graphics.DrawRectangle(border, 0, 0, box.Width - 1, box.Height - 1);
            var barCol = !running && errors > 0 ? Theme.Bad : !running ? Theme.Good : Theme.Accent;
            using var top = new SolidBrush(barCol);
            e.Graphics.FillRectangle(top, 1, 1, box.Width - 2, Math.Max(2, Theme.Px(3)));
        };
        box.Controls.Add(popupRows); box.Controls.Add(BuildRestartPanel()); box.Controls.Add(messagePane); box.Controls.Add(banner); box.Controls.Add(footer);
        overlay.Controls.Add(box);
        Controls.Add(overlay);
        overlay.Resize += (_, _) =>
        {
            int w = Math.Min(Theme.Px(960), overlay.Width - Theme.Px(32)), h = Math.Min(Theme.Px(760), overlay.Height - Theme.Px(24));
            box.SetBounds((overlay.Width - w) / 2, (overlay.Height - h) / 2, w, h);
            messagePane.Height = Math.Max(Theme.Px(120), h / 3);
        };
        SizeChanged += (_, _) => PlacePopup();

        banner.Stop += () => { if (running) StopTask(); else ClosePopup(); };
        state.Click += (_, _) => { if (running || messageData.Rows.Count > 0) { dismissed = false; ShowPopup(); } };   // the status bar brings it back
        animation.Tick += (_, _) => Animate();
    }

    void PlacePopup()
    {
        if (overlay.Visible) overlay.Bounds = new Rectangle(0, 0, ClientSize.Width, state.Owner.Top);   // the status bar stays in view
    }

    void ShowMessages(bool errorsOnly)
    {
        popupLog.RowFilter = errorsOnly ? "level = 'ERROR'" : "";
        filterMessages.Text = errorsOnly ? "All messages" : "Errors only";
        messageTitle.Text = (errorsOnly ? "EVENT LOG  \u00B7  ERRORS ONLY" : "EVENT LOG  \u00B7  ALL MESSAGES") + "   (DOUBLE-CLICK TO INSPECT)";
    }

    void ShowPopup()
    {
        if (!Session.LoggedIn) return;
        foreach (var c in blocked) c.Enabled = false;
        overlay.Visible = true;
        PlacePopup();
        overlay.BringToFront();
        stopButton.Visible = running;
        continueButton.Visible = !running && runName == "Downloading" && errors == 0 && continueWith.Count > 0;
        hideButton.Text = running ? "Hide" : "Close";
        CancelButton = running ? null : hideButton;   // Esc closes a finished result, never a running task
        ShowMessages(!running && errors > 0);
        Draw(Snapshot());
        popupRows.Focus();
    }

    void ClosePopup()
    {
        overlay.Visible = false;
        CancelButton = null;
        foreach (var c in blocked) c.Enabled = true;
        if (running) state.Text = runName + " is running. Click here to show progress.";
    }

    // Starts or finishes the popup to match whether a task is running
    void SyncProgress()
    {
        if (running == (cts != null)) return;
        running = cts != null;
        if (running)
        {
            bottom.SelectedIndex = 0; dismissed = false;
            stage = -1; seen = 0; ticks = 0; latestTask = "";
            reached.Clear(); popupRows.Rows.Clear(); banner.Now = null; banner.Finished = false;
            elapsed.Restart(); animation.Start();
            return;
        }
        animation.Stop(); elapsed.Stop();
        banner.Finished = true;
        // errors are always shown; otherwise a quick read, a cancelled task or a hidden popup needs no result screen
        if (errors > 0 || overlay.Visible && workData.Rows.Count > 0 && runName != "Reading installed updates") ShowPopup();
        else ClosePopup();
    }

    // Called for every PC or file a task starts on, so a question or a form alone never shows progress
    void WorkStarted()
    {
        if (running && !dismissed && !overlay.Visible) ShowPopup();
    }

    static int StageOf(string task) => task switch
    {
        "Scan" or "Update Catalog" => 0, "Download" => 1, "Deploy" => 2, "Restart" => 3, "Verify after restart" or "Check restart" => 4, _ => -1
    };

    // How far one PC or file has got, from 0 to 1. Below 0 means it is working but cannot say how far.
    static double Fraction(string status, string detail)
    {
        if (status is "Waiting" or "Stopped") return 0;
        if (status == "Waking") return -1;
        if (status != "Running") return 1;
        var percent = Regex.Match(detail, @"^(Downloading|Copying .*:) ?(\d+)%");
        if (percent.Success)
        {
            double p = int.Parse(percent.Groups[2].Value) / 100.0;
            return percent.Groups[1].Value == "Downloading" ? p : p * 0.2;   // copying is the first part of an install
        }
        var install = Regex.Match(detail, @"^Installing (\d+) of (\d+)");
        if (install.Success) return 0.2 + 0.8 * (int.Parse(install.Groups[1].Value) - 1) / Math.Max(1, int.Parse(install.Groups[2].Value));
        return -1;
    }

    double Reached(string item, string task, string status, string detail)
    {
        var key = task + "|" + item;
        double now = Fraction(status, detail), before = reached.GetValueOrDefault(key);
        if (status is "Waiting" or "Stopped") return before;
        if (now < 0) return before > 0 ? before : -1;
        return reached[key] = Math.Max(now, before);
    }

    // Reads where the task has got to from the Processing list and brings the popup's rows up to date
    Prog Snapshot()
    {
        var rows = workData.Rows.Cast<DataRow>().Select(r => (Item: (string)r["item"], Task: (string)r["task"], Status: (string)r["status"], Detail: r["detail"].ToString())).ToList();
        var shown = popupRows.Rows.Cast<DataGridViewRow>().ToDictionary(r => (string)r.Cells["item"].Value);
        var parts = new Dictionary<string, double>();
        foreach (var r in rows)
        {
            double f = Reached(r.Item, r.Task, r.Status, r.Detail);
            parts[r.Item] = f;
            var row = shown.TryGetValue(r.Item, out var found) ? found : popupRows.Rows[popupRows.Rows.Add(r.Item)];
            row.Cells["task"].Value = r.Task;
            row.Cells["progress"].Value = r.Status;
            row.Cells["progress"].Tag = f;
            row.Cells["detail"].Value = r.Detail;
        }

        // the current step while running; everything at the end
        var phase = rows.Where(r => banner.Finished ? r.Task != "Update Catalog" : r.Task == latestTask).ToList();
        if (phase.Count == 0) phase = rows;
        int failed = phase.Count(r => r.Status == "Failed"), busyNow = phase.Count(r => r.Status is "Running" or "Waking");
        int done = phase.Count(r => r.Status is "Done" or "Restart needed" or "Incomplete" or "Waiting to verify");
        int waiting = phase.Count(r => r.Status == "Waiting");
        double percent = phase.Count == 0 || latestTask == "Update Catalog" && !banner.Finished ? -1
            : phase.Sum(r => Math.Max(0, parts[r.Item])) / phase.Count;

        int step = StageOf(latestTask);
        if (step >= 0) { stage = runName is "Patching" or "Deploying" or "Restarting" ? Math.Max(stage, step) : step; seen |= 1 << step; }
        string unit = banner.Finished ? "items" : latestTask == "Download" ? "files" : "PCs";
        string detail = latestTask == "Update Catalog" && !banner.Finished ? "Looking up package sizes"
            : phase.Count == 0 ? state.Text ?? "" : $"{done + failed} of {phase.Count} {unit}" + (busyNow > 0 ? $", {busyNow} running" : "");
        var downloading = latestTask == "Download" && !banner.Finished ? phase.FirstOrDefault(r => r.Status == "Running") : default;
        if (downloading.Item != null) detail += $"  ·  {downloading.Item}: {downloading.Detail}";
        var title = !banner.Finished ? runName
            : runName + (rows.Any(r => r.Status == "Stopped") ? " stopped" : errors > 0 ? $" finished with {errors} error(s)" : " finished");
        return new Prog(title, detail, percent, done, failed, busyNow, waiting, unit, banner.Finished && stage >= 0 ? 5 : stage, seen, elapsed.Elapsed);
    }

    void Draw(Prog now)
    {
        banner.Now = now;
        banner.Look = runName is "Patching" or "Deploying" or "Restarting" && now.Stage >= 0 ? ProgStyle.Pipeline : ProgStyle.Banner;
        banner.Height = Theme.Px(banner.Look == ProgStyle.Pipeline ? 148 : 108);
        banner.Invalidate();
        popupRows.InvalidateColumn(popupRows.Columns["progress"].Index);
    }

    void Animate()
    {
        if (cts == null || !overlay.Visible) return;
        banner.Phase = (ticks % 40) / 40f;
        if (ticks++ % 5 == 0) Draw(Snapshot());   // the data five times a second, the movement every tick
        else { banner.Invalidate(); popupRows.InvalidateColumn(popupRows.Columns["progress"].Index); }
    }

    void PaintProgress(object sender, DataGridViewCellPaintingEventArgs e)
    {
        if (e.RowIndex < 0 || e.ColumnIndex < 0 || popupRows.Columns[e.ColumnIndex].Name != "progress") return;
        var status = e.Value as string ?? "";
        double f = popupRows.Rows[e.RowIndex].Cells[e.ColumnIndex].Tag as double? ?? 0;
        var color = status switch { "Done" => Theme.Good, "Failed" => Theme.Bad, "Running" or "Waking" => Theme.Info, "Waiting" or "Stopped" => Theme.Faint, _ => Theme.Warn };
        e.Paint(e.CellBounds, DataGridViewPaintParts.Background | DataGridViewPaintParts.SelectionBackground | DataGridViewPaintParts.Border);
        var cell = e.CellBounds;
        var label = (status == "Running" && f > 0 ? $"RUNNING  {(int)(f * 100)}%" : status).ToUpperInvariant();
        TextRenderer.DrawText(e.Graphics, label, Theme.Caption, new Rectangle(cell.X + Theme.Px(8), cell.Y + Theme.Px(6), cell.Width - Theme.Px(16), Theme.Px(16)), color,
            TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        ProgressView.Bar(e.Graphics, new Rectangle(cell.X + Theme.Px(8), cell.Bottom - Theme.Px(14), cell.Width - Theme.Px(18), Theme.Px(8)),
            f, banner.Phase, color, status is "Running" or "Waking" ? ProgressView.Violet : color);
        e.Handled = true;
    }
}
