// Devices page with the cockpit strip on top
partial class MainForm
{
    Control devicePage, nextRow;

    void BuildDashboard(Control body, Control lists, Control next)
    {
        devicePage = lists;
        lists.Controls.Add(BuildCockpit());   // added last, so it docks at the top
        nextRow = next;
        devicePage.Visible = true;
        nextRow.Visible = !banner.Visible;
    }

    void ShowPage(bool dashboard)
    {
        // Overview removed: always stay on the devices page
        devicePage.Visible = true;
        nextRow.Visible = !banner.Visible;
    }
}
