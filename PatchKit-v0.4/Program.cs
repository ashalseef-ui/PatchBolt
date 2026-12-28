static class Program
{
    [STAThread]
    static void Main()
    {
        using var one = new Mutex(true, @"Local\PatchKit", out bool first);   // same name as earlier versions: they share data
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
