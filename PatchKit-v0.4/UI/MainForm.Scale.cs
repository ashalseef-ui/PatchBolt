// Settings and behaviour that matter with hundreds of devices
partial class MainForm
{
    static string SpeedFile => Path.Combine(App.Data, "speed.txt");
    static readonly (string Name, int Factor)[] Speeds = { ("Normal", 1), ("Faster (2x)", 2), ("Fastest (4x, heavy on the network)", 4) };
    int speed = 1;
    readonly System.Windows.Forms.Timer typing = new() { Interval = 300 };

    // Searching waits for a pause in typing, so the list is not rebuilt on every key
    void SearchSoon() { typing.Stop(); typing.Start(); }

    void BuildScale(ToolStripDropDownButton more)
    {
        typing.Tick += (_, _) => { typing.Stop(); Search(); };
        if (File.Exists(SpeedFile) && int.TryParse(File.ReadAllText(SpeedFile), out var saved) && Speeds.Any(s => s.Factor == saved)) speed = saved;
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
    }
}
