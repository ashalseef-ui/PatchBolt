static partial class Errors
{
    // Turns technical errors into what happened and what to check
    public static string Explain(Exception ex)
    {
        if (ex is AggregateException { InnerException: { } inner }) ex = inner;
        if (ex is SocketException s) return s.SocketErrorCode switch
        {
            SocketError.HostNotFound or SocketError.NoData => "Device not found. Check the name or IP address, and DNS.",
            SocketError.ConnectionRefused => "The PC is on, but refuses file sharing (port 445). Turn on File and Printer Sharing in its firewall.",
            SocketError.HostUnreachable or SocketError.NetworkUnreachable => "Network unreachable. Check the network or VPN connection.",
            SocketError.TimedOut => "No answer. The PC is off, asleep, or a firewall blocks it.",
            _ => "Network error: " + s.Message
        };
        int code = ex is Win32Exception w ? w.NativeErrorCode : (ex.HResult & 0xFFFF0000) == 0x80070000 ? ex.HResult & 0xFFFF : 0;
        string text = code switch
        {
            5 => "Access denied. The account must be an administrator on that PC. For local (non-domain) accounts, UAC may also block remote admin.",
            53 or 67 => "The PC was reached but its ADMIN$ share was not. Check File and Printer Sharing and admin shares.",
            86 or 1326 => "Wrong user name or password.",
            112 => "Not enough disk space.",
            1219 => "Windows already has a connection to this PC with another account. Disconnect it and retry.",
            1311 => "No domain controller could be reached to check the login.",
            1327 or 1385 => "This account is not allowed to sign in this way (policy restriction).",
            1330 or 1907 => "The password has expired or must be changed.",
            1331 => "This account is disabled.",
            1722 or 1726 or 1727 => "Remote services did not answer (RPC). Check the firewall on that PC.",
            1909 => "This account is locked out.",
            _ => null
        };
        if (text != null) return $"{text} (code {code})";
        if (ex is System.Net.Http.HttpRequestException) return "Could not reach the download server. Check the internet or proxy. " + ex.Message;
        return ex.Message;
    }
}
