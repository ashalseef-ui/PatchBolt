// Actions follow the selection; a greyed one says why in the Actions menu
partial class MainForm
{
    readonly Dictionary<ToolStripItem, string> why = new();

    // Each button is on only when it has something to do. The number is how many it applies to, and the filled one is the suggested step.
    void SmartButtons(bool idle, bool on)
    {
        var rows = devices.SelectedRows.Cast<DataGridViewRow>().ToList();
        int chosen = rows.Count;
        int Count(params string[] statuses) => rows.Count(r => statuses.Contains(Cell(r, "status")));
        int pending = Count(DeviceStatus.RebootPending, DeviceStatus.FailedRebootPending);
        int unchecked_ = pending + Count(DeviceStatus.DeployedRescan, DeviceStatus.Incomplete);
        int wakeable = rows.Count(r => Cell(r, "mac") != "");
        var ticked = Picked();
        int toGet = ticked.Count(r => (string)r["repo"] == "Not downloaded");
        int toInstall = ticked.Count(r => (string)r["repo"] != "No repo package");
        int failed = last.Job == null ? 0 : last.Devices.Count;
        bool some = on && chosen > 0;

        ToolStripButton best = !idle ? null
            : devices.Rows.Count == 0 ? add
            : chosen == 0 ? null
            : pending > 0 ? reboot
            : unchecked_ > 0 ? restart
            : toGet > 0 ? download
            : toInstall > 0 ? deploy
            : rows.Any(r => Cell(r, "lastscan") == "") ? scan
            : Count(DeviceStatus.MissingPatches) > 0 ? patch
            : null;

        void Set(ToolStripButton b, string text, bool enabled, int count, string reason, string look = "outline")
        {
            b.Text = enabled && count > 0 ? $"{text}  ({count})" : text;
            b.Enabled = enabled;
            b.Name = b == best && enabled ? "primary" : look;
            why[b] = !idle ? "task running" : reason;
        }
        const string pick = "select devices first";
        Set(patch, "Patch selected PCs", some, chosen, some ? "Scan, then install Critical and Important updates" : pick);
        Set(add, "Add devices by name or IP...", idle, 0, "Add PCs by name, IP or range");
        Set(scan, "Scan", some, chosen, some ? "Check for missing updates" : pick);
        Set(download, "Download selected updates", some && toGet > 0, toGet,
            !some ? pick : ticked.Count == 0 ? "select updates first" : toGet == 0 ? "already downloaded" : "Download the selected updates");
        Set(deploy, "Deploy selected updates", some && toInstall > 0, toInstall,
            !some ? pick : ticked.Count == 0 ? "select updates first" : toInstall == 0 ? "no package to install" : "Install the selected updates");
        Set(restart, "Verify and rescan", some && unchecked_ > 0, unchecked_,
            !some ? pick : unchecked_ == 0 ? "nothing waiting, use Scan" : "Check restart state and rescan");
        Set(reboot, "Restart", some, pending > 0 ? pending : chosen, !some ? pick : pending > 0 ? $"Restart the {pending} PC(s) waiting for a restart" : "Restart all selected PCs");
        Set(retry, "Retry failed", idle && failed > 0, failed, failed == 0 ? "nothing failed" : "Run the last task again on the PCs that failed");
        Set(wake, "Wake on LAN", some && wakeable > 0, wakeable,
            !some ? pick : wakeable == 0 ? "no MAC address, scan first" : "Wake the selected PCs");
        Set(remove, "Remove selected", some, chosen, some ? "Remove from the list, after you confirm" : pick, "danger");
        bool messy = workData.Rows.Count > 0 || messageData.Rows.Count > 0 || last.Job != null
            || devices.Rows.Cast<DataGridViewRow>().Any(r => Cell(r, "note") != "");
        Set(wipe, "Clear messages", idle && messy, 0, messy ? "Clear the processing and message lists" : "nothing to clear");
        bar.Invalidate();
    }
}
