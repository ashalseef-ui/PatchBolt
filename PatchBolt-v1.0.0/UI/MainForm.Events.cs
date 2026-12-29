// Event wiring (status colours are in Theme.cs)
partial class MainForm
{
    void WireEvents()
    {
        messages.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.DisplayedCells;
        messages.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        messages.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) MessageBox.Show(this, messages.Rows[e.RowIndex].Cells["message"].Value.ToString(), "Message"); };
        messages.CellFormatting += (_, e) => { if (e.RowIndex >= 0 && messages.Rows[e.RowIndex].Cells["level"].Value?.ToString() == "ERROR") e.CellStyle.ForeColor = Theme.Bad; };
        devices.ReadOnly = false;
        devices.CurrentCellDirtyStateChanged += (_, _) => { if (devices.IsCurrentCellDirty) devices.CommitEdit(DataGridViewDataErrorContexts.Commit); };
        devices.CellValueChanged += (_, e) =>
        {
            if (loading || e.RowIndex < 0 || !devices.Columns.Contains("select") || devices.Columns[e.ColumnIndex].Name != "select") return;
            loading = true;
            devices.Rows[e.RowIndex].Selected = devices.Rows[e.RowIndex].Cells["select"].Value is true;
            loading = false;
            RefreshSelection();
        };
        devices.SelectionChanged += (_, _) =>
        {
            if (loading) return;
            if (devices.Columns.Contains("select"))
            {
                loading = true;
                foreach (DataGridViewRow r in devices.Rows) r.Cells["select"].Value = r.Selected;
                loading = false;
            }
            RefreshSelection();
        };
        devices.CellMouseDown += (_, e) => { if (e.RowIndex < 0 && e.ColumnIndex >= 0) { beforeSort = Selected(); loading = true; } };
        devices.MouseUp += (_, _) => { if (loading) BeginInvoke(() => { Reselect(beforeSort); loading = false; RefreshSelection(); }); };
        missing.ColumnHeaderMouseClick += (_, e) =>
        {
            if (e.Button != MouseButtons.Left || missing.Columns[e.ColumnIndex].Name != "severity" || missing.DataSource is not DataTable t) return;
            t.DefaultView.Sort = t.DefaultView.Sort == "rank ASC" ? "rank DESC" : "rank ASC";
        };
        installed.SelectionChanged += (_, _) => UpdateButtons();
        tabs.SelectedIndexChanged += (_, _) => UpdateButtons();
        missing.ReadOnly = false;
        missing.KeyDown += (_, e) =>   // Space selects the row from any column
        {
            if (e.KeyCode != Keys.Space || missing.CurrentCell is not { } cell || cell.OwningColumn.Name == "select") return;
            var box = cell.OwningRow.Cells["select"];
            box.Value = box.Value is not true;
            e.Handled = true;
        };
        missing.CurrentCellDirtyStateChanged += (_, _) => { if (missing.IsCurrentCellDirty) missing.CommitEdit(DataGridViewDataErrorContexts.Commit); };
        missing.CellValueChanged += (_, e) =>
        {
            if (e.RowIndex < 0 || missing.Columns[e.ColumnIndex].Name != "select") return;
            var row = missing.Rows[e.RowIndex];
            var title = row.Cells["title"].Value.ToString();
            if (row.Cells["select"].Value is true) picked.Add(title); else picked.Remove(title);
            UpdateButtons();
        };
    }
}
