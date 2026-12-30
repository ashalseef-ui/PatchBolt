static partial class Session
{
    public static string User = "", Pass = "";   // kept in memory; saved encrypted with Windows DPAPI only when "Keep me logged in" is ticked
    public static bool LoggedIn;
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool LogonUser(string user, string domain, string pass, int type, int provider, out IntPtr token);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

    public static void CheckLogin(string user, string pass, bool needAdmin = false)
    {
        var p = user.Split('\\');
        if (!LogonUser(p[^1], p.Length > 1 ? p[0] : null, pass, 3, 0, out var token))
        {
            var refused = new Win32Exception(Marshal.GetLastWin32Error());
            Logger.LogError("", "Login failed for " + user, refused);
            throw refused;
        }
        Logger.Log("", "Password accepted for " + user);
        try
        {
            if (!needAdmin) return;
            using var id = new System.Security.Principal.WindowsIdentity(token);
            if (!new System.Security.Principal.WindowsPrincipal(id).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator))
            {
                Logger.Log("", user + " is not an administrator of this PC", "ERROR");
                throw new UnauthorizedAccessException("This needs an administrator of this PC");
            }
        }
        finally { CloseHandle(token); }
    }

    static string LoginFile => Path.Combine(App.Data, "login.dat");

    // "Keep me logged in": encrypted with Windows DPAPI, readable only by this Windows account on this PC
    public static void SignedIn(bool keep)
    {
        LoggedIn = true;
        Logger.Log("", $"Signed in as {(User == "" ? Environment.UserName + " (Windows account)" : User)}{(keep ? ", kept logged in" : "")}");
        File.Delete(LoginFile);
        if (keep) File.WriteAllBytes(LoginFile, ProtectedData.Protect(Encoding.UTF8.GetBytes(User + "\n" + Pass), null, DataProtectionScope.CurrentUser));
    }

    public static bool RestoreLogin()
    {
        if (!File.Exists(LoginFile)) return false;
        try
        {
            var s = Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(LoginFile), null, DataProtectionScope.CurrentUser)).Split('\n', 2);
            if (s[0] != "") CheckLogin(s[0], s[1]);
            User = s[0]; Pass = s[1];
            Logger.Log("", "Saved login restored");
            return LoggedIn = true;
        }
        catch (Exception ex)
        {
            // Delete only for a damaged file or a refused account; keep it if the domain is just unreachable
            Logger.LogError("", "Saved login could not be used", ex);
            bool refused = ex is Win32Exception w && w.NativeErrorCode is 1326 or 1327 or 1330 or 1331 or 1793 or 1907 or 1909;
            if (refused || ex is CryptographicException or IndexOutOfRangeException) File.Delete(LoginFile);
            return false;
        }
    }

    public static void Logout() { Logger.Log("", "Logged out"); User = Pass = ""; LoggedIn = false; File.Delete(LoginFile); }
}
