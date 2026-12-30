partial class MainForm
{
    async Task Scan(CancellationToken ct)
    {
        var names = Selected();
        if (names.Count == 0) { Say("", "Select devices first"); return; }
        var recent = names.Where(n => RemoteJobs.RecentlyScanned(n, 24)).ToList();
        if (recent.Count > 0 && Dialogs.Ask(this, "Scan", $"{recent.Count} PC(s) were scanned in the last 24 hours.\n\nReuse those results, or scan them again?", "Reuse", "Scan again"))
        {
            foreach (var n in recent) Track(n, "Scan", "Done", "Recent scan reused");
            names = names.Except(recent).ToList();
        }
        if (names.Count > 0) await Each(names, "Scan", 8, ct, async (n, t) => { await RemoteJobs.Scan(n, t); return JobResult.Done("Scanned"); }, true);
        await CheckSizes(ct);
        var eolRows = Database.Sql("SELECT name, eol FROM devices WHERE IFNULL(eol,'')<>''").Rows.Cast<DataRow>()
            .Where(r => Selected().Contains(r[0].ToString(), StringComparer.OrdinalIgnoreCase)).ToList();
        if (eolRows.Count > 0)
            Dialogs.Alert(this, "End of Service (EOL) Devices", string.Join("\n", eolRows.Select(r => $"• {r[0]}: {r[1]}")), warn: true);
    }

    async Task Download(CancellationToken ct)
    {
        var all = Picked().Select(r => (Row: r, Urls: r["urls"].ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries))).ToList();
        var usable = all.Where(u => Repository.Installable(u.Urls)).ToList();
        var urls = usable.SelectMany(u => u.Urls).Distinct().ToList();
        if (urls.Count == 0) { Tell("Nothing to download. Scan first, then select updates that have an installable package."); return; }
        if (usable.Count < all.Count) Say("", $"{all.Count - usable.Count} selected update(s) have no installable package and are not downloaded");
        {
            var size = usable.Sum(u => u.Row["size"] is DBNull ? 0 : Convert.ToInt64(u.Row["size"]));
            int unknown = usable.Count(u => u.Row["size"] is DBNull);
            state.Text = "Checking existing files...";
            var have = await Task.Run(() => urls.Where(u => Repository.Exists(Repository.RepoFile(u))).ToHashSet(), ct);
            if (!Dialogs.Ask(this, "Confirm download", $"Folder: {Repository.Repo}\nSelected updates: {Format.Size(size)}{(unknown > 0 ? $" plus {unknown} of unknown size" : "")}\n\nAlready there (will skip): {have.Count}\nTo download: {urls.Count - have.Count}", "Download", "Cancel")) { Logger.Log("", "Download not confirmed"); return; }
            foreach (var u in have)
            {
                var name = Path.GetFileName(Repository.RepoFile(u));
                Track(name, "Download", "Done", "Already exists, skipped"); Say(name, "Already exists, skipped");
            }
            urls.RemoveAll(have.Contains);
        }
        continueWith = new();
        await Fetch(urls, ct);
        continueWith = usable.Select(u => (string)u.Row["title"]).ToList();
    }

    readonly Dictionary<string, CancellationTokenSource> downloads = new(StringComparer.OrdinalIgnoreCase);

    void CancelDownload(string name) { if (downloads.TryGetValue(name, out var one)) one.Cancel(); }

    // Three files at a time; each one can be cancelled on its own
    async Task<bool> Fetch(List<string> urls, CancellationToken ct)
    {
        bool ok = true;
        var files = urls.Select(u => (Url: u, File: Repository.RepoFile(u))).DistinctBy(f => Path.GetFileName(f.File), StringComparer.OrdinalIgnoreCase).ToList();
        foreach (var f in files)
        {
            var name = Path.GetFileName(f.File);
            downloads[name] = CancellationTokenSource.CreateLinkedTokenSource(ct);
            Track(name, "Download", "Waiting");
        }
        using var gate = new SemaphoreSlim(3);
        state.Text = $"Downloading {files.Count} file(s)...";
        try
        {
            await Task.WhenAll(files.Select(async f =>
            {
                var name = Path.GetFileName(f.File);
                var token = downloads[name].Token;
                bool entered = false;
                try
                {
                    await gate.WaitAsync(token); entered = true;
                    Track(name, "Download", "Running");
                    await Task.Run(() => Repository.Download(f.Url, f.File, token, text => BeginInvoke(() =>
                    {
                        if (!token.IsCancellationRequested && downloads.ContainsKey(name)) Track(name, "Download", "Running", text);
                    })), token);
                    Track(name, "Download", "Done", Repository.Repo); Say(name, "Downloaded");
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested) { ok = false; Track(name, "Download", "Stopped", "Cancelled"); Say(name, "Download cancelled"); }
                catch (Exception ex) when (ex is not OperationCanceledException) { ok = false; var why = Errors.Explain(ex); Track(name, "Download", "Failed", why); Say(name, why, true); }
                finally { if (entered) gate.Release(); }
            }));
        }
        finally
        {
            foreach (var one in downloads.Values) one.Dispose();
            downloads.Clear();
        }
        return ok;
    }

    // One click: scan, select Critical and Important, then deploy through to the end
    async Task Patch(CancellationToken ct)
    {
        if (Selected().Count == 0) { Say("", "Select devices first"); return; }
        await Scan(ct);
        var ok = workData.Rows.Cast<DataRow>().Where(r => (string)r["task"] == "Scan" && (string)r["status"] == "Done").Select(r => (string)r["item"]).ToList();
        Reload();
        if (ok.Count == 0) { Say("", "No PC could be scanned. No changes were made.", true); return; }
        loading = true; Reselect(ok); loading = false;
        RefreshSelection();
        if (missing.DataSource is not DataTable t) return;

        var allMissing = t.Rows.Cast<DataRow>().ToList();
        var criticalOrImportant = allMissing.Where(r =>
            (string)r["severity"] is "Critical" or "Important"
            || ((string)r["severity"] == "Unspecified" && UpdateCategory.Of((string)r["title"]) is "Security / Cumulative" or "Servicing Stack")).ToList();
        var otherMissing = allMissing.Except(criticalOrImportant).ToList();

        picked.Clear();
        // updates without an installable package are selected too, so the report names them as left out
        picked.UnionWith(criticalOrImportant.Select(r => (string)r["title"]));
        ShowMissing();

        var noPackage = criticalOrImportant.Where(r => !Repository.Installable(r["urls"].ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries))).ToList();
        if (criticalOrImportant.Count > 0 && noPackage.Count == criticalOrImportant.Count)
        {
            foreach (var r in noPackage) Say("", "NOT INSTALLED (no installable package): " + (string)r["title"], true);
            Track("Result", "Patch", "Incomplete", $"{noPackage.Count} Critical or Important update(s) have no installable package");
            return;
        }

        if (picked.Count == 0)
        {
            // Clear industrial outcome when automatic patching has nothing to install
            if (allMissing.Count == 0)
            {
                Track("Result", "Patch", "Done", "No changes required");
                Say("", "No changes required. All selected devices are up to date.");
            }
            else
            {
                bool hasUnspecified = otherMissing.Any(r => (string)r["severity"] == "Unspecified");
                Track("Result", "Patch", hasUnspecified ? "Incomplete" : "Done",
                    hasUnspecified ? $"{otherMissing.Count} update(s) without severity left unselected" : "No Critical or Important updates");
                Say("", (hasUnspecified ? "Some updates have blank/Unspecified severity and were left unselected. " : "No changes required for Critical or Important updates. ") +
                    $"{otherMissing.Count} update(s) remain — select them manually in Missing updates if you want them installed.", hasUnspecified);
            }
            return;
        }

        // Updates present → full pipeline (download if needed, deploy, restart options, verify)
        await Deploy(ct);
    }

    async Task Deploy(CancellationToken ct)
    {
        var names = Selected();
        var titles = Picked().Select(r => (string)r["title"]).ToHashSet();
        if (names.Count == 0 || titles.Count == 0) { Tell("Select at least one update in the Missing updates list first."); return; }
        state.Text = "Checking downloaded files...";
        var urls = Picked().Select(r => r["urls"].ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries)).ToList();
        int noPackage = urls.Count(u => !Repository.Installable(u));
        var need = await Task.Run(() => urls.Where(Repository.Installable).SelectMany(u => u).Distinct().Where(u => !Repository.Exists(Repository.RepoFile(u))).ToList(), ct);
        if (!ConfirmDeploy(names, titles, need.Count, noPackage, out var mode, out var startAt, out var who, out var pilotFirst)) { Say("", "Deploy not started"); return; }
        if (need.Count > 0 && !await Fetch(need, ct) && !Dialogs.Ask(this, "Download failed", "Some downloads failed (see Messages). Deploy only the updates that are ready?", "Deploy ready", "Cancel", danger: true, defaultNo: true)) return;
        var pilots = new List<string>();
        if (pilotFirst && (pilots = ChoosePilots(names)).Count == 0) { Say("", "Deploy not started: no pilot PCs chosen"); return; }
        var restart = mode == RestartAuto;
        var brake = new FailureBrake(BrakeLimit);
        if (await AsConfirmed("deploy", names, async () =>
        {
            if (startAt != null) await WaitUntil(startAt.Value, names, titles, ct);
            OutcomeStore.PlanOutcomes(names, titles);
            Task<IReadOnlyDictionary<string, JobResult>> Install(List<string> pcs) => Each(pcs, "Deploy", InstallsAtOnce, ct, (n, t) => Reports.Audited(n, "Deploy: " + string.Join("; ", titles),
                () => PcJobs.DeployAndVerify(this, n, titles, restart, t)), true, abandon: false, wake: startAt == null ? "ask" : "auto", brake: brake);
            var rest = names.Except(pilots).ToList();
            if (pilots.Count > 0)
            {
                Say("", "Pilot first: " + string.Join(", ", pilots));
                var results = await Install(pilots);
                if (mode == RestartAsk) await RestartWhenAsked(pilots, ct);
                var bad = Pilot.NotPassed(pilots, results);
                if (bad.Count > 0)
                {
                    Say("", $"Pilot did not pass on {string.Join(", ", bad)}. The other {rest.Count} PC(s) were not changed. See each pilot PC's result above", true);
                    foreach (var n in rest) { OutcomeStore.SetUnfinished(n, "the pilot did not pass"); Track(n, "Deploy", "Stopped", "Not started: the pilot did not pass"); }
                    await CheckSizes(ct);
                    SayResult(names);
                    return;
                }
                Say("", $"Pilot passed. Continuing with {rest.Count} PC(s)");
            }
            await Install(rest);
            if (mode == RestartAsk) await RestartWhenAsked(rest, ct);
            await CheckSizes(ct);
            SayResult(names);
        }, who))
            foreach (var n in names) installedCache.Remove(n);   // out of date after a deploy
    }

    // Waits for each PC to go down and come back, then rescans it
    async Task Verify(List<string> names, CancellationToken ct)
    {
        if (names.Count == 0) return;
        ct.ThrowIfCancellationRequested();
        await Each(names, "Verify after restart", 16, ct, PcJobs.VerifyAfterRestart, wake: "none");
        await CheckSizes(ct);
    }

    // Everything about a deploy on one screen. startAt stays null for "now".
    bool ConfirmDeploy(List<string> names, HashSet<string> titles, int downloads, int noPackage, out int mode, out DateTime? startAt, out (string User, string Pass)? who, out bool pilotFirst)
    {
        mode = RestartAsk; startAt = null; who = null; pilotFirst = false;
        var (f, footer) = Theme.Dialog("Deploy", $"Install {titles.Count} update(s) on {names.Count} PC(s)", 560, 570);
        using var owned = f;
        var list = new ListBox { Left = 20, Top = 56, Width = 520, Height = 100, HorizontalScrollbar = true, IntegralHeight = false };
        list.Items.AddRange(titles.Cast<object>().Append($"PCs ({names.Count}):").Concat(names.Select(n => (object)("    " + n))).ToArray());
        var bw = RemoteJobs.BandwidthLimitMBps > 0 ? $" Copy limit: {RemoteJobs.BandwidthLimitMBps} MB/s." : "";
        var info = new Label { Left = 20, Top = 164, Width = 520, Height = 44, Text = (downloads > 0 ? $"{downloads} file(s) will be downloaded first. " : "All files are downloaded. ") + (noPackage > 0 ? $"{noPackage} update(s) have no package and will be skipped." : "") + bw };
        var auto = new ComboBox { Left = 20, Top = 210, Width = 520, DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, BackColor = Theme.Canvas, ForeColor = Theme.Ink };
        auto.Items.AddRange(new object[] { "Restart: ask me after installing", "Restart: automatically if needed (5 minute warning)", "Restart: don't restart" });
        auto.SelectedIndex = RestartAsk;
        int servers = names.Count(ServerGuard.IsServer);
        var serverNote = new Label { Left = 20, Top = 318, Width = 520, Height = 36, Visible = servers > 0, Text = $"{servers} server(s), domain controller(s) or PC(s) of unknown type are selected. Type SERVERS to include them." };
        var word = new TextBox { Left = 20, Top = 356, Width = 520, Visible = servers > 0 };
        var user = new TextBox { Left = 20, Top = 394, Width = 520, PlaceholderText = @"DOMAIN\user", Text = Session.User != "" ? Session.User : Environment.UserDomainName + "\\" + Environment.UserName };
        var pass = new TextBox { Left = 20, Top = 430, Width = 520, PlaceholderText = "Password", UseSystemPasswordChar = true };
        var error = new Label { Left = 20, Top = 462, Width = 520, Height = 40, ForeColor = Theme.Bad, UseMnemonic = false };
        var later = new CheckBox { Left = 20, Top = 242, Width = 240, Text = "Install later, at:" };
        var time = new DateTimePicker { Left = 270, Top = 242, Width = 100, Format = DateTimePickerFormat.Custom, CustomFormat = "HH:mm", ShowUpDown = true, Value = DateTime.Today.AddHours(22), Enabled = false };
        var note = new Label { Left = 20, Top = 274, Width = 520, Height = 40, Text = $"No more PCs are started after installs fail on {BrakeLimit}. For a later start, keep PatchBolt open and this PC on." };
        later.CheckedChanged += (_, _) => { time.Enabled = later.Checked; if (later.Checked && auto.SelectedIndex == RestartAsk) auto.SelectedIndex = RestartNone; };
        var pilot = new CheckBox { Left = 390, Top = 242, Width = 150, Text = "Pilot first", Visible = names.Count > 1 };
        var ok = Theme.Button("Install", primary: true);
        ok.Click += (_, _) =>
        {
            if (later.Checked && auto.SelectedIndex == RestartAsk) error.Text = "A later install cannot ask. Choose automatic or no restart";
            else if (pilot.Checked && auto.SelectedIndex == RestartNone) error.Text = "Pilot first needs a restart option (ask or automatic) so pilot PCs can be verified";
            else if (servers > 0 && !word.Text.Trim().Equals("SERVERS", StringComparison.OrdinalIgnoreCase)) error.Text = "Type SERVERS, or cancel and deselect them";
            else
                try { Session.CheckLogin(user.Text.Trim(), pass.Text); f.DialogResult = DialogResult.OK; }
                catch (Exception ex) { error.Text = ex.Message; pass.Clear(); }
        };
        var no = Theme.Button("Cancel"); no.DialogResult = DialogResult.Cancel;
        f.Controls.AddRange(new Control[] { list, info, auto, later, time, note, serverNote, word, user, pass, error, pilot }); footer.Controls.AddRange(new Control[] { no, ok }); f.CancelButton = no; f.AcceptButton = ok;
        if (Theme.Show(f, this) != DialogResult.OK) return false;
        mode = auto.SelectedIndex; who = (user.Text.Trim(), pass.Text); pilotFirst = pilot.Checked;
        if (later.Checked)
        {
            var at = DateTime.Today + new TimeSpan(time.Value.Hour, time.Value.Minute, 0);
            startAt = at > DateTime.Now ? at : at.AddDays(1);
        }
        return true;
    }

    // Empty means cancelled. At least one PC must be left to follow the pilot.
    List<string> ChoosePilots(List<string> names)
    {
        var (f, footer) = Theme.Dialog("Pilot PCs", "Tick the PCs to patch first", 460, 400);
        using var owned = f;
        var list = new CheckedListBox { Left = 20, Top = 56, Width = 420, Height = 230, CheckOnClick = true, IntegralHeight = false };
        list.Items.AddRange(names.Cast<object>().ToArray());
        var error = new Label { Left = 20, Top = 294, Width = 420, Height = 36, ForeColor = Theme.Bad };
        var ok = Theme.Button("Start pilot", primary: true);
        ok.Click += (_, _) =>
        {
            if (list.CheckedItems.Count == 0 || list.CheckedItems.Count == names.Count) error.Text = "Tick at least one PC, but not all of them";
            else f.DialogResult = DialogResult.OK;
        };
        var no = Theme.Button("Cancel"); no.DialogResult = DialogResult.Cancel;
        f.Controls.AddRange(new Control[] { list, error }); footer.Controls.AddRange(new Control[] { no, ok }); f.AcceptButton = ok; f.CancelButton = no;
        return Theme.Show(f, this) == DialogResult.OK ? list.CheckedItems.Cast<string>().ToList() : new();
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint flags);

    async Task WaitUntil(DateTime at, List<string> names, HashSet<string> titles, CancellationToken ct)
    {
        foreach (var n in names) Database.Sql("INSERT INTO jobs VALUES('Scheduled deploy',@p0,@p1,@p2)", n, string.Join("\n", titles), at.ToString("yyyy-MM-dd HH:mm"));
        Say("", $"Deploy scheduled for {at:ddd HH:mm}");
        SetThreadExecutionState(0x80000001);   // stop this PC sleeping while it waits
        try
        {
            while (DateTime.Now < at)
            {
                foreach (var n in names) Track(n, "Deploy", "Waiting", $"Scheduled for {at:ddd HH:mm}");
                state.Text = $"Deploy starts in {at - DateTime.Now:hh\\:mm}";
                await Task.Delay(TimeSpan.FromSeconds(Math.Clamp((at - DateTime.Now).TotalSeconds, 1, 30)), ct);
            }
        }
        finally { SetThreadExecutionState(0x80000000); }
        Database.Sql("DELETE FROM jobs WHERE task='Scheduled deploy'");
    }

    async Task ShowInstalled(CancellationToken ct)
    {
        var names = Selected();
        if (names.Count != 1) { Say("", "Select exactly one device"); return; }
        installedCache.Remove(names[0]); ShowCached(); tabs.SelectedIndex = 1;
        await Each(names, "Read installed", 1, ct, async (n, t) =>
        {
            var table = Table("KB", "name", "type", "details", "installed_on", "installed_by", "support_link");
            foreach (var row in await RemoteJobs.Installed(n, t)) table.Rows.Add(row);
            table.Columns.Add("protection").SetOrdinal(1);
            MarkProtection(table);
            Invoke(() => { installedCache[n] = (table, DateTime.Now.ToString("HH:mm")); ShowCached(); });
            return JobResult.Done($"{table.Rows.Count} installed updates");
        });
    }

    async Task Uninstall(CancellationToken ct)
    {
        var kbs = installed.SelectedRows.Cast<DataGridViewRow>().Select(r => r.Cells["KB"].Value.ToString()).ToList();
        var device = installedDevice;
        if (device == "" || kbs.Count != 1) { Say("", "Click Show installed, then select one update"); return; }
        if (!MayRemove(SelectedUpdate())) return;
        if (!Dialogs.Ask(this, "Uninstall", $"Uninstall {kbs[0]} from {device}?\nThis can remove a security fix.", "Uninstall", "Cancel", danger: true, defaultNo: true)) { Logger.Log(device, "Uninstall not confirmed: " + kbs[0]); return; }
        if (await AsConfirmed("uninstall", new() { device }, () => Each(new() { device }, "Uninstall " + kbs[0], 1, ct, (n, t) => Reports.Audited(n, "Uninstall " + kbs[0], async () =>
            await RemoteJobs.Uninstall(n, kbs[0], t)
                ? JobResult.Done(kbs[0] + " removed. Restart the PC to finish") with { RestartNeeded = true } : JobResult.Done(kbs[0] + " removed")))))
            installedCache.Remove(device);
    }

    async Task RestartPcs(CancellationToken ct)
    {
        var names = Selected();
        if (names.Count == 0) { Say("", "Select devices first"); return; }
        var waiting = devices.SelectedRows.Cast<DataGridViewRow>().Where(r => Cell(r, "status") is "Reboot pending" or "Failed, reboot pending")
            .Select(r => Cell(r, "name")).ToList();
        var only = "";
        if (waiting.Count > 0 && waiting.Count < names.Count)
        {
            only = $"Only the {waiting.Count} waiting for a restart will be restarted. The other {names.Count - waiting.Count} selected PC(s) are left alone.\n\n";
            names = waiting;
        }
        if (!Dialogs.Ask(this, "Restart PCs", $"{only}Restart {names.Count} PC(s) in 60 seconds?\nUnsaved work on them will be lost. Stop task cancels the restart during the countdown.\n\n{string.Join("\n", names.Take(10))}{(names.Count > 10 ? $"\nand {names.Count - 10} more" : "")}", "Restart", "Cancel", danger: true, defaultNo: true)) return;
        await AsConfirmed("restart", names, async () =>
        {
            var results = await Each(names, "Restart", 16, ct, (n, t) => PcJobs.Restart(n, 60, t), abandon: false);
            var restarted = results.Where(r => r.Value.RestartStarted).Select(r => r.Key).ToList();
            await Verify(restarted, ct);
            SayResult(restarted.Where(n => OutcomeStore.Outcomes(n).Rows.Count > 0).ToList());
        });
    }

    async Task EnableWake(CancellationToken ct)
    {
        var names = Selected();
        if (names.Count == 0) { Say("", "Select devices first"); return; }
        if (!Dialogs.Ask(this, "Enable Wake-on-LAN", $"Change settings on {names.Count} PC(s) so they can be woken?\nFast Startup is turned off and wake is enabled on wired network cards.", "Enable", "Cancel")) return;
        await AsConfirmed("enable wake", names, () => Each(names, "Enable wake", 8, ct, (n, t) => Reports.Audited(n, "Enable Wake-on-LAN", async () => JobResult.Done(await RemoteJobs.EnableWake(n, t)))));
    }

    // Fresh login, used for this job only
    async Task<bool> AsConfirmed(string action, List<string> names, Func<Task> job, (string User, string Pass)? given = null)
    {
        var servers = names.Where(ServerGuard.IsServer).ToList();
        if (given == null && servers.Count > 0 && !Dialogs.TypeToConfirm(this, $"{servers.Count} of {names.Count} device(s) are servers, domain controllers or of unknown type: "
            + string.Join(", ", servers.Take(5)) + (servers.Count > 5 ? ", ..." : "") + $"\nThis will {action} on them.", "SERVERS",
            "Servers selected", "Change servers?"))
        { Say("", "Servers or devices of unknown type are selected. Nothing was changed. Deselect them, or type SERVERS to include them"); return false; }
        if ((given ?? Dialogs.Confirm(this, action)) is not { } who) { Say("", "Login cancelled, nothing changed"); return false; }
        var (user, pass) = (Session.User, Session.Pass);
        (Session.User, Session.Pass) = who;
        try
        {
            ServerGuard.ServerOk.UnionWith(servers);
            if (servers.Count > 0) Reports.Audit("all", $"Allow {action} on servers: {string.Join(", ", servers)}", "Done");
            Say("", $"{action} authorised by {who.User}"); await job(); return true;
        }
        finally { ServerGuard.ServerOk.Clear(); (Session.User, Session.Pass) = (user, pass); }
    }

    async Task CheckSizes(CancellationToken ct)
    {
        state.Text = "Checking package sizes in the Microsoft Update Catalog...";
        const string row = "Package sizes";
        Track(row, "Update Catalog", "Running", "Looking up sizes and download links...");
        await Catalog.VerifyPackages((kb, message, error) => { Track(row, "Update Catalog", "Running", kb + ": " + message); Say(kb, message, error); }, ct);
        Track(row, "Update Catalog", "Done", "Finished");
    }

    // Scans only the devices that no longer need a restart
    async Task CheckRestart(CancellationToken ct)
    {
        var names = Selected();
        await Each(names, "Check restart", 4, ct, PcJobs.CheckRestart);
        await CheckSizes(ct);
        SayResult(names.Where(n => OutcomeStore.Outcomes(n).Rows.Count > 0).ToList());
        foreach (var n in names) installedCache.Remove(n);
    }
}
