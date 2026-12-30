// One suggested next step, shown in the action bar
partial class MainForm
{
    readonly Label hint = new() { AutoSize = false, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, UseMnemonic = false, Font = Theme.Bold, ForeColor = Theme.Ink, BackColor = Color.Transparent };
    readonly Button next = Theme.Button("", primary: true);
    Action nextAction = () => { };

    void Suggest(string text, string button, Action action, bool enabled = true)
    {
        hint.Text = text; next.Text = button; nextAction = action; next.Enabled = enabled;
    }

    // Uses the existing buttons, so every confirmation still applies
    void UpdateNextStep()
    {
        if (cts != null)
        {
            if (running && Session.LoggedIn) Suggest("Working.", "Show progress", () => { dismissed = false; ShowPopup(); });   // Stop is in that window
            else Suggest("Working.", "Stop task", () => cancel.PerformClick());
            return;
        }
        if (devices.Rows.Count == 0 && devices.DataSource is DataTable { Rows.Count: > 0 }) { Suggest("No device matches the filters.", "Clear filters", () => { ClearFilters(); Search(); }); return; }
        if (devices.Rows.Count == 0) { Suggest("Start by adding the PCs you look after.", "Add devices", () => add.PerformClick()); return; }
        if (!Session.LoggedIn) { Suggest("Log in to scan and install updates.", "Log in", () => login.PerformClick()); return; }
        var rows = devices.SelectedRows.Cast<DataGridViewRow>().ToList();
        if (rows.Count == 0) { Suggest("Select devices to see what you can do.", "Select all", () => devices.SelectAll()); return; }
        if (rows.Any(r => Cell(r, "status") is DeviceStatus.RebootPending or DeviceStatus.FailedRebootPending))
        { Suggest("Some selected PCs are waiting for a restart.", "Restart", () => reboot.PerformClick()); return; }
        if (rows.Any(r => Cell(r, "status") is DeviceStatus.DeployedRescan))
        { Suggest("Updates were installed. Check the result.", "Verify and rescan", () => restart.PerformClick()); return; }
        var ticked = Picked();
        if (ticked.Count > 0)
        {
            if (ticked.Any(r => (string)r["repo"] == "Not downloaded"))
                Suggest($"{ticked.Count} update(s) selected. Download them first.", "Download selected", () => download.PerformClick());
            else
                Suggest($"{ticked.Count} update(s) ready for {rows.Count} PC(s).", "Deploy selected", () => deploy.PerformClick(), deploy.Enabled);
            return;
        }
        if (missing.DataSource is DataTable { Rows.Count: > 0 } t)
        {
            int critical = t.Rows.Cast<DataRow>().Count(r => (string)r["severity"] == "Critical");
            Suggest($"{t.Rows.Count} update(s) missing, {critical} critical.", critical > 0 ? "Select critical updates" : "Select all updates",
                () => { level = critical > 0 ? "Critical" : "All"; Filter(); tabs.SelectedIndex = 0; SelectAll(true); });
            return;
        }
        Suggest("No missing updates recorded for this selection.", "Scan selected", () => scan.PerformClick());
    }
}
