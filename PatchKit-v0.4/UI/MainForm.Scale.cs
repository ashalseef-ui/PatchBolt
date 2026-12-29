// Settings and behaviour that matter with hundreds of devices
partial class MainForm
{
    static string SpeedFile => Path.Combine(App.Data, "speed.txt");
    static string BandwidthFile => Path.Combine(App.Data, "bandwidth.txt");
    static readonly (string Name, int Factor)[] Speeds = { ("Normal", 1), ("Faster (2x)", 2), ("Fastest (4x, heavy on the network)", 4) };
    static readonly (string Name, int MBps)[] Bandwidths = { ("Unlimited", 0), ("50 MB/s (fast LAN)", 50), ("20 MB/s (shared LAN)", 20), ("10 MB/s (VPN / Wi-Fi)", 10) };
    int speed = 1;
    readonly System.Windows.Forms.Timer typing = new() { Interval = 300 };

    // Searching waits for a pause in typing, so the list is not rebuilt on every key
    void SearchSoon() { typing.Stop(); typing.Start(); }

    void BuildScale(ToolStripDropDownButton more)
    {
        typing.Tick += (_, _) => { typing.Stop(); Search(); };
        if (File.Exists(SpeedFile) && int.TryParse(File.ReadAllText(SpeedFile), out var saved) && Speeds.Any(s => s.Factor == saved)) speed = saved;
        if (File.Exists(BandwidthFile) && int.TryParse(File.ReadAllText(BandwidthFile), out var savedBw) && Bandwidths.Any(b => b.MBps == savedBw))
            RemoteJobs.BandwidthLimitMBps = savedBw;
        var menu = new ToolStripMenuItem("PCs at once");
        foreach (var (name, factor) in Speeds)
        {
            var item = new ToolStripMenuItem(name) { Checked = factor == speed };
            item.Click += (_, _) =>
            {
                speed = factor;
                foreach (ToolStripMenuItem other in menu.DropDownItems) other.Checked = other == item;
                try { File.WriteAllText(SpeedFile, factor.ToString()); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }   // not worth an error
            };
            menu.DropDownItems.Add(item);
        }
        menu.DropDown.Renderer = new FlatRenderer();
        more.DropDownItems.Add(menu);

        var bwMenu = new ToolStripMenuItem("Copy speed limit");
        foreach (var (name, mbps) in Bandwidths)
        {
            var item = new ToolStripMenuItem(name) { Checked = mbps == RemoteJobs.BandwidthLimitMBps };
            item.Click += (_, _) =>
            {
                RemoteJobs.BandwidthLimitMBps = mbps;
                foreach (ToolStripMenuItem other in bwMenu.DropDownItems) other.Checked = other == item;
                try { File.WriteAllText(BandwidthFile, mbps.ToString()); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            };
            bwMenu.DropDownItems.Add(item);
        }
        bwMenu.DropDown.Renderer = new FlatRenderer();
        more.DropDownItems.Add(bwMenu);
    }
}
