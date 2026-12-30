// Offers to wake devices that do not answer
partial class MainForm
{
    static readonly TimeSpan WakeLimit = TimeSpan.FromMinutes(3);
    // Keep probes and wake waiters bounded on large device lists without adding deployment delays.
    internal const int MaxWakeConcurrency = 64;

    // Checks before a remote job. Devices left asleep go on to the job and report their own error.
    async Task OfferWake(List<string> names, string task, CancellationToken ct, string mode = "ask")
    {
        if (mode == "none") return;
        state.Text = "Checking which devices are reachable...";
        var off = await Unreachable(names, ct);
        if (off.Count == 0) return;

        var can = off.Where(n => WakeOnLan.WakeInfo(n).Macs.Length > 0).ToList();
        foreach (var n in off.Except(can))
            Say(n, "Not reachable, and no MAC address is saved, so it cannot be woken. Scan it once while it is on, or use Set MAC", true);
        if (can.Count == 0) return;

        var list = string.Join("\n", can.Take(15)) + (can.Count > 15 ? $"\nand {can.Count - 15} more" : "");
        if (mode == "ask" && !Dialogs.Ask(this, "Wake on LAN", $"{can.Count} device(s) not reachable (off, asleep or blocked):\n\n{list}\n\nWake them up with Wake-on-LAN and wait up to {WakeLimit.TotalMinutes:0} minutes?", "Wake", "Skip"))
        {
            foreach (var n in can) Say(n, "Not reachable. Wake-up declined");
            return;
        }
        await Wake(can, task, ct);
    }

    async Task<List<string>> Unreachable(List<string> names, CancellationToken ct)
    {
        var results = new System.Collections.Concurrent.ConcurrentBag<(string Name, bool Up)>();
        await Parallel.ForEachAsync(names, new ParallelOptions
        {
            MaxDegreeOfParallelism = MaxWakeConcurrency,
            CancellationToken = ct
        }, async (n, token) => results.Add((n, await WakeOnLan.Reachable(n, token))));
        return results.Where(r => !r.Up).Select(r => r.Name).ToList();
    }

    async Task Wake(List<string> names, string task, CancellationToken ct)
    {
        state.Text = "Waking devices...";
        await Parallel.ForEachAsync(names, new ParallelOptions
        {
            MaxDegreeOfParallelism = MaxWakeConcurrency,
            CancellationToken = ct
        }, async (n, token) =>
        {
            Track(n, task, "Waking", "Wake-on-LAN sent, waiting for the PC");
            try
            {
                if (Session.LoggedIn && await Task.Run(() => RemoteJobs.RelayWake(n, token), ct) is { } helper)
                    Say(n, "Wake signal also sent by " + helper + " on the same subnet");
                bool up = await Task.Run(() => WakeOnLan.WakeAndWait(n, WakeLimit, token), ct);
                Track(n, task, up ? "Waiting" : "Failed", up ? "Awake" : "Did not wake up");
                Say(n, up ? "Awake" : "Did not wake up. Check Wake on LAN in its BIOS, use a network cable, and keep one scanned PC on in its subnet to relay the signal", !up);
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { Track(n, task, "Failed", ex.Message); Say(n, ex.Message, true); }
        });
    }

    // The Wake button
    async Task WakeSelected(CancellationToken ct)
    {
        var names = Selected();
        if (names.Count == 0) { Say("", "Select devices first"); return; }
        var off = await Unreachable(names, ct);
        foreach (var n in names.Except(off)) Say(n, "Already reachable");
        foreach (var n in off.Where(n => WakeOnLan.WakeInfo(n).Macs.Length == 0).ToList())
        {
            Say(n, "No MAC address is saved. Scan it once while it is on, or use Set MAC", true);
            off.Remove(n);
        }
        if (off.Count == 0) return;
        await Wake(off, "Wake on LAN", ct);
        foreach (DataRow r in workData.Rows) if ((string)r["status"] == "Waiting") r["status"] = "Done";
    }

    // For a PC that has never been scanned
    void SetMac()
    {
        var names = Selected();
        if (names.Count != 1) { Say("", "Select exactly one device"); return; }
        var (macs, broadcasts) = WakeOnLan.WakeInfo(names[0]);
        var (f, footer) = Theme.Dialog("Set MAC address", "MAC address of " + names[0], 460, 300);
        using var owned = f;
        var ml = new Label { Left = 20, Top = 56, Width = 420, Height = 18, Text = "MAC address (several separated by commas)", ForeColor = Theme.Muted };
        var mac = new TextBox { Left = 20, Top = 76, Width = 420, Text = string.Join(", ", macs), PlaceholderText = "AA:BB:CC:DD:EE:FF" };
        var bl = new Label { Left = 20, Top = 112, Width = 420, Height = 18, Text = "Subnet broadcast address (only for another subnet)", ForeColor = Theme.Muted };
        var cast = new TextBox { Left = 20, Top = 132, Width = 420, Text = string.Join(",", broadcasts), PlaceholderText = "192.168.10.255" };
        var err = new Label { Left = 20, Top = 166, Width = 420, Height = 36, ForeColor = Theme.Bad, UseMnemonic = false };
        var ok = Theme.Button("Save", primary: true);
        var no = Theme.Button("Cancel"); no.DialogResult = DialogResult.Cancel;
        ok.Click += (_, _) =>
        {
            var parsed = WakeOnLan.ParseMacs(mac.Text);
            var parts = mac.Text.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
            if (parsed.Length == 0 || parsed.Length < parts.Length) { err.Text = "Enter 12 hex digits, such as AA:BB:CC:DD:EE:FF"; return; }
            var b = cast.Text.Trim();
            if (b != "" && b.Split(',').Any(x => !Regex.IsMatch(x.Trim(), @"^(\d{1,3}\.){3}\d{1,3}$") || !IPAddress.TryParse(x.Trim(), out _))) { err.Text = "Broadcast must be an IPv4 address"; return; }
            WakeOnLan.SetWakeInfo(names[0], string.Join(",", parsed), b);
            f.DialogResult = DialogResult.OK;
        };
        f.Controls.AddRange(new Control[] { ml, mac, bl, cast, err }); footer.Controls.AddRange(new Control[] { no, ok }); f.AcceptButton = ok; f.CancelButton = no;
        mac.TabIndex = 0; cast.TabIndex = 1; footer.TabIndex = 2;
        if (Theme.Show(f, this) == DialogResult.OK) { Say(names[0], "MAC address saved"); Reload(); }
    }
}
