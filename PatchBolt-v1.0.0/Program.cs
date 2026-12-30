static class Program
{
    [STAThread]
    static void Main()
    {
        var owner = System.Security.Principal.WindowsIdentity.GetCurrent().User?.Value
            ?? Regex.Replace(Environment.UserName, @"[^A-Za-z0-9_.-]", "_");
        // One process per Windows identity, even when the same account opens multiple RDP sessions.
        using var one = new Mutex(true, @"Global\PatchBolt-" + owner, out bool first);
        if (!first) { MessageBox.Show(App.Name + " is already running.", App.Name); return; }
        ApplicationConfiguration.Initialize();
        Application.ThreadException += (_, e) =>
        {
            // Known Windows Forms tooltip fault: only a tooltip fails to show, so carry on
            if (e.Exception.StackTrace?.Contains("KeyboardToolTipStateMachine") == true) return;
            Logger.Log("", "Unhandled error: " + e.Exception, "ERROR");
            MessageBox.Show(e.Exception.ToString(), App.Name + " error");
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Logger.Log("", "Crash: " + e.ExceptionObject, "ERROR");
        Logger.Log("", $"{App.Name} started by {Environment.UserDomainName}\\{Environment.UserName} on {Environment.MachineName}");
        try
        {
            App.Init();
            if (Session.RestoreLogin() || Dialogs.Login()) Application.Run(new MainForm());
        }
        catch (Exception ex) { Logger.Log("", "Fatal error: " + ex, "ERROR"); MessageBox.Show(ex.ToString(), App.Name + " error"); }
        Logger.Log("", App.Name + " closed");
    }
}
