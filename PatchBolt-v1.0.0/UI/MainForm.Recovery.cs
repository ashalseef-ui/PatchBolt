// Jobs are written to the database while they run. Rows still there at start-up mean PatchBolt closed mid-task.
partial class MainForm
{
    async void Recover()
    {
        var rows = Database.Sql("SELECT task, device, titles, startat FROM jobs").Rows.Cast<DataRow>().ToList();
        if (rows.Count == 0)
        {
            var left = RemoteJobs.CleanupPending();
            if (left.Count > 0 && MessageBox.Show(this, $"Cleanup is still left on {left.Count} PC(s):\n\n{string.Join("\n", left.Take(15))}\n\nTry again now?", "Cleanup", MessageBoxButtons.YesNo) == DialogResult.Yes) CleanNow();
            return;
        }
        var planned = rows.Where(r => (string)r["task"] == "Scheduled deploy").ToList();
        var affected = planned.Count > 0 ? planned : rows;
        var names = affected.Select(r => (string)r["device"]).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var what = planned.Count > 0
            ? $"A deploy scheduled for {planned[0]["startat"]} did not run.\nOpen the deploy screen for it again? Nothing installs until you confirm."
            : "PatchBolt closed while tasks were running.\nCheck these PCs now (restart pending, then rescan)?";
        Logger.Log("", "Interrupted jobs found for " + string.Join(", ", names), "ERROR");
        if (MessageBox.Show(this, $"{what}\n\n{string.Join("\n", names.Take(15))}\n\nNo discards this reminder.", "Recover", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
        {
            Database.Sql("DELETE FROM jobs");
            return;
        }
        loading = true; Reselect(names); loading = false;
        RefreshSelection();
        if (planned.Count == 0) { await Step("Checking restart", CheckRestart); return; }
        picked.Clear(); picked.UnionWith(planned[0]["titles"].ToString().Split('\n'));
        ShowMissing();
        await Step("Deploying", Deploy);
    }
}
