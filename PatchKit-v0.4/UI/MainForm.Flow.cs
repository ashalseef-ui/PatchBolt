// One window from install to result: the restart question, the result line and download-then-deploy
partial class MainForm
{
    const int RestartAsk = 0, RestartAuto = 1, RestartNone = 2;
    List<string> continueWith = new();
    readonly Panel restartPanel = new() { Dock = DockStyle.Fill, Visible = false };
    readonly Label restartTitle = new() { Dock = DockStyle.Top, Height = 48, ForeColor = Theme.Ink, Font = Theme.Bold };
    readonly CheckedListBox restartList = new() { Dock = DockStyle.Fill, CheckOnClick = true, IntegralHeight = false, BorderStyle = BorderStyle.None, BackColor = Theme.Canvas, ForeColor = Theme.Ink };
    TaskCompletionSource<List<string>> restartAnswer;

    Panel BuildRestartPanel()
    {
        restartTitle.Height = Theme.Px(48);
        var now = Theme.Button("Restart now", primary: true);
        var later = Theme.Button("Later");
        now.Size = later.Size = new Size(Theme.Px(130), Theme.Px(32));
        now.Click += (_, _) =>
        {
            var chosen = restartList.CheckedItems.Cast<string>().ToList();
            int servers = chosen.Count(ServerGuard.IsServer);
            if (servers > 0 && MessageBox.Show(this, $"Restart {servers} server(s) or PC(s) of unknown type?", "Restart servers",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            restartAnswer?.TrySetResult(chosen);
        };
        later.Click += (_, _) => restartAnswer?.TrySetResult(new());
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Theme.Px(44), FlowDirection = FlowDirection.RightToLeft };
        buttons.Controls.AddRange(new Control[] { later, now });
        restartPanel.Controls.Add(restartList); restartPanel.Controls.Add(restartTitle); restartPanel.Controls.Add(buttons);
        return restartPanel;
    }

    static string StatusOf(string n) => Database.Sql("SELECT status FROM devices WHERE name=@p0", n).Rows is { Count: > 0 } r ? r[0][0].ToString() : "";

    async Task RestartWhenAsked(List<string> names, CancellationToken ct)
    {
        var waiting = names.Where(n => StatusOf(n) is "Reboot pending" or "Failed, reboot pending").ToList();
        if (waiting.Count == 0) return;
        restartList.Items.Clear();
        foreach (var n in waiting) restartList.Items.Add(n, !ServerGuard.IsServer(n));   // servers start unticked
        restartTitle.Text = $"{waiting.Count} PC(s) need a restart. Ticked PCs get a 5 minute warning.";
        restartAnswer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        popupRows.Visible = false; restartPanel.Visible = true;
        dismissed = false; ShowPopup();
        List<string> chosen;
        try
        {
            using (ct.Register(() => restartAnswer.TrySetCanceled())) chosen = await restartAnswer.Task;
        }
        finally { restartPanel.Visible = false; popupRows.Visible = true; }
        if (chosen.Count == 0) return;
        var results = await Each(chosen, "Restart", 16, ct, (n, t) => PcJobs.Restart(n, 300, t), abandon: false, wake: "none");
        await Verify(results.Where(r => r.Value.RestartStarted).Select(r => r.Key).ToList(), ct);
    }

    // Lists every requested update per PC, so nothing that was left out goes unnoticed
    void SayResult(List<string> names)
    {
        if (names.Count == 0) return;
        var (lines, summary) = Reports.Verification(names);
        foreach (var l in lines) Say(l.Device, $"{l.Result}  |  {l.Title}", l.Problem);
        try { Say("", "Verification report saved: " + Reports.SaveVerification(lines)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Say("", "Verification report not saved: " + ex.Message, true); }
        Say("", summary);   // last, so it is at the top of the newest-first list
    }

    async Task ContinueToDeploy()
    {
        var titles = continueWith.ToList();
        ClosePopup();
        picked.Clear(); picked.UnionWith(titles); ShowMissing();
        await Step("Deploying", Deploy);
    }
}
