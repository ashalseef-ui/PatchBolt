partial class MainForm
{
    DataGridViewRow SelectedUpdate() => installed.SelectedRows.Count == 1 ? installed.SelectedRows[0] : null;
    static string Cell(DataGridViewRow r, string column) => r?.Cells[column].Value?.ToString() ?? "";

    void MarkProtection(DataTable table)
    {
        var list = KbProtection.ProtectedKbs();
        foreach (DataRow r in table.Rows)
            r["protection"] = KbProtection.Protection((string)r["KB"], (string)r["name"], (string)r["type"], list);
    }

    void ToggleProtection()
    {
        var kb = Cell(SelectedUpdate(), "KB");
        if (kb == "") return;
        try
        {
            bool on = !KbProtection.ProtectedKbs().Contains(kb);
            string by = "";
            if (!on)   // removing protection needs a fresh login
            {
                if (Dialogs.Confirm(this, "unprotect " + kb, true) is not { } who) return;
                by = " by " + who.User;
            }
            KbProtection.SetProtected(kb, on);
            Reports.Audit("all", (on ? "Protect " : "Unprotect ") + kb, "Done" + by);
            installed.EndEdit();
            foreach (var cached in installedCache.Values) MarkProtection(cached.Table);
            Say("", kb + (on ? " is now protected on all devices" : " is no longer protected"));
        }
        catch (Exception ex) { Say("", ex.Message, true); }
        UpdateButtons();
    }

    // False when the update must stay, or the person did not confirm
    bool MayRemove(DataGridViewRow row)
    {
        var kb = Cell(row, "KB");
        var rule = KbProtection.Protection(kb, Cell(row, "name"), Cell(row, "type"), KbProtection.ProtectedKbs());
        if (rule.StartsWith(KbProtection.Blocked)) { Say("", $"{kb} cannot be removed. {rule}", true); return false; }
        if (rule.StartsWith(KbProtection.Careful) && !Dialogs.TypeToConfirm(this, $"{kb} is a security or cumulative update. Removing it can leave the PC exposed.", kb))
            return false;
        return true;
    }
}
