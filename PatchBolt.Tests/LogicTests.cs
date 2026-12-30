using Xunit;

// Pure logic only: no PC, network or database is touched
public class LogicTests
{
    [Theory]
    [InlineData("Servicing Stack Update for Windows (KB5000001)", 0)]
    [InlineData("2026-12 Cumulative Update for Windows 11 (KB5000002)", 1)]
    [InlineData("2026-12 Security Update (KB5000003) (26100.1234)", 1)]
    [InlineData("2026-12 Cumulative Update for .NET Framework (KB5000004)", 2)]
    [InlineData("Some other update (KB5000005)", 3)]
    [InlineData("Security Intelligence Update for Microsoft Defender Antivirus (KB2267602)", 4)]
    public void InstallRank(string title, int rank) => Assert.Equal(rank, InstallOrder.Rank(title));

    [Fact]
    public void ServicingStackInstallsFirst()
    {
        var titles = new[] { "Other (KB1)", "Cumulative Update (KB2)", "Servicing Stack (KB3)" };
        Assert.Equal(new[] { titles[2], titles[1], titles[0] }, InstallOrder.Sort(titles, t => t));
    }

    [Fact]
    public void CatalogNeedsTheExactTitle()
    {
        const string id = "01234567-89ab-cdef-0123-456789abcdef";
        var page = $"<a id='{id}_link' href='#'> Update A &amp; B </a>";
        Assert.Equal(id, Catalog.MatchId(page, "Update A & B"));
        Assert.Null(Catalog.MatchId(page, "Update A"));
    }

    [Fact]
    public void CatalogPutsPrerequisitesFirst()
    {
        var dialog = "a.url = 'https://x.test/kb5000002.msu'; b.url = 'https://x.test/kb5000001.msu';";
        Assert.Equal(new[] { "https://x.test/kb5000001.msu", "https://x.test/kb5000002.msu" }, Catalog.PackageUrls(dialog, "KB5000002"));
    }

    [Fact]
    public void MacAddresses()
    {
        Assert.Equal(new[] { "AA:BB:CC:DD:EE:FF" }, WakeOnLan.ParseMacs("aa-bb-cc-dd-ee-ff, aabb.ccdd.eeff, 000000000000, junk"));
        var packet = WakeOnLan.MagicPacket("AA:BB:CC:DD:EE:FF");
        Assert.Equal(102, packet.Length);
        Assert.Equal(0xFF, packet[5]);
        Assert.Equal(0xAA, packet[6]);
    }

    [Theory]
    [InlineData("ok", "verified", "Installed and verified")]
    [InlineData("ok", "missing", "STILL MISSING although the installer reported success")]
    [InlineData("failed", "missing", "FAILED, still missing: x")]
    [InlineData("planned", "", "NOT CONFIRMED: x")]
    public void VerificationWording(string install, string check, string expected) =>
        Assert.Equal(expected, OutcomeStore.Describe(install, check, "x"));

    [Theory]
    [InlineData("", "", true)]
    [InlineData("Windows Server 2025", "", true)]
    [InlineData("Windows 11 Pro", "Domain controller", true)]
    [InlineData("Windows 11 Pro", "Endpoint", false)]
    public void ServerDetection(string os, string role, bool server) => Assert.Equal(server, ServerGuard.IsServerType(os, role));

    [Fact]
    public void FailureBrakeTripsOnce()
    {
        var brake = new FailureBrake(2);
        Assert.False(brake.Record());
        Assert.False(brake.Tripped);
        Assert.True(brake.Record());
        Assert.False(brake.Record());
        Assert.True(brake.Tripped);
    }

    [Theory]
    [InlineData(1, 4, 1)]
    [InlineData(8, 1, 8)]
    [InlineData(8, 8, 32)]
    public void ParallelSlots(int normal, int factor, int slots) => Assert.Equal(slots, Speed.Slots(normal, factor));

    [Fact]
    public void OnlyKnownPackageTypesInstall()
    {
        Assert.True(Repository.Installable(new[] { "https://x.test/a.msu", "https://x.test/b.CAB" }));
        Assert.False(Repository.Installable(new[] { "https://x.test/a.psf" }));
        Assert.False(Repository.Installable(Array.Empty<string>()));
    }

    [Fact]
    public void ResultStateOnlyGetsWorse()
    {
        var failed = JobResult.Failed("a").Add(" b", JobState.Incomplete);
        Assert.Equal(JobState.Failed, failed.State);
        Assert.Equal("a b", failed.Text);
        Assert.Equal(JobState.Incomplete, JobResult.Done("a").Add("b", JobState.Incomplete).State);
    }

    [Fact]
    public void StatusDoesNotDependOnWording()
    {
        Assert.Equal("Done", JobRunner.Label(JobResult.Done("FAILED SKIPPED Reboot required")));
        Assert.Equal("Failed", JobRunner.Label(JobResult.Failed("x") with { RestartNeeded = true }));
        Assert.Equal("Restart needed", JobRunner.Label(JobResult.Done("x") with { RestartNeeded = true }));
        Assert.Equal("Waiting to verify", JobRunner.Label(JobResult.Done("x") with { RestartStarted = true }));
    }

    [Fact]
    public void ComplianceReport()
    {
        var now = new DateTime(2026, 12, 28);
        var ok = new Reports.PcRow("pc<1>", "Compliant", now, 0, 0, 0);
        Assert.Equal(Reports.PcState.Compliant, Reports.StateOf(ok, now));
        Assert.Equal(Reports.PcState.NotSeen, Reports.StateOf(ok with { LastScan = now.AddDays(-15) }, now));
        Assert.Equal(Reports.PcState.Failed, Reports.StateOf(ok with { Status = "Failed, reboot pending" }, now));
        var html = Reports.ComplianceHtml(new List<Reports.PcRow> { ok, ok with { Name = "pc2", Status = "Missing patches" } }, now);
        Assert.Contains(">50%<", html);
        Assert.Contains("pc&lt;1&gt;", html);
        Assert.True(html.IndexOf("pc2") < html.IndexOf("pc&lt;1&gt;"));
    }

    [Fact]
    public void PilotNeedsSuccessAndVerification()
    {
        var verified = new[] { "verified" };
        Assert.True(Pilot.Passed(JobResult.Done("x"), verified));
        Assert.False(Pilot.Passed(JobResult.Failed("x"), verified));
        Assert.True(Pilot.Passed(JobResult.Incomplete("x"), verified));
        Assert.False(Pilot.Passed(JobResult.Done("x"), new[] { "verified", "" }));
        Assert.False(Pilot.Passed(JobResult.Done("x"), new string[0]));
        Assert.False(Pilot.Passed(null, verified));
    }

    [Theory]
    [InlineData("Windows 11 Pro", "26100", 2026, 12, true)]
    [InlineData("Windows 11 Enterprise", "26100", 2026, 12, false)]
    [InlineData("Windows 11 Pro", "22621", 2026, 12, true)]
    [InlineData("Windows Server 2012 R2 Standard", "9600", 2026, 12, true)]
    [InlineData("Windows Server 2016 Standard", "14393", 2026, 12, false)]
    [InlineData("Windows Server 2016 Standard", "14393", 2027, 2, true)]
    [InlineData("Windows Server 2022 Standard", "20348", 2026, 12, false)]
    public void LifecycleDates(string os, string build, int year, int month, bool eol)
    {
        var result = OsLifecycle.Check(os, build, new DateTime(year, month, 1));
        Assert.Equal(eol, result != null);
    }

    [Fact]
    public void UnreachableExceptionsAreNotFailed()
    {
        Assert.True(JobRunner.IsUnreachable(new TimeoutException()));
        Assert.True(JobRunner.IsUnreachable(new System.Net.Sockets.SocketException()));
        Assert.True(JobRunner.IsUnreachable(new System.ComponentModel.Win32Exception(53)));
        Assert.False(JobRunner.IsUnreachable(new System.ComponentModel.Win32Exception(5)));
    }

    [Fact]
    public void CatalogRejectsDifferentOsOrServerWithSameKb()
    {
        const string id = "01234567-89ab-cdef-0123-456789abcdef";
        var page = $"<a id='{id}_link' href='#'>2026-10 Dynamic Update for Windows 10 Version 21H2 (KB5001234)</a>";
        Assert.Null(Catalog.MatchId(page, "2026-10 Cumulative Update for Windows 10 Version 22H2 (KB5001234)"));
    }

    [Theory]
    [InlineData("2026-10 Cumulative Update for Windows 11 (KB5127648)", "Security / Cumulative")]
    [InlineData("Servicing Stack Update (KB5000001)", "Servicing Stack")]
    [InlineData("Windows 11, version 24H2 x64", "Feature Upgrade")]
    [InlineData("2026-10 Cumulative Update for .NET Framework (KB5127690)", ".NET")]
    [InlineData("2026-10 Cumulative Update for .NET Framework 3.5 and 4.8.1 for Windows 11, version 24H2 (KB5127690)", ".NET")]
    [InlineData("2026-10 Cumulative Update for Windows 11, version 24H2 for x64-based Systems (KB5127648)", "Security / Cumulative")]
    [InlineData("Security Intelligence Update for Microsoft Defender Antivirus (KB2267602)", "Defender / MSRT")]
    public void UpdateCategories(string title, string expected) => Assert.Equal(expected, UpdateCategory.Of(title));
    [Theory]
    [InlineData("10.20.30.255", "", "10.20.30.255")]
    [InlineData("10.20.30.255", "10.20.40.255", "10.20.40.255")]
    [InlineData("", "10.20.40.255", "10.20.40.255")]
    public void ScanPreservesExistingWakeBroadcast(string current, string reported, string expected) =>
        Assert.Equal(expected, WakeOnLan.PreserveBroadcast(current, reported));

    [Fact]
    public void NullJobResultBecomesIncomplete()
    {
        var result = JobRunner.EnsureResult(null);
        Assert.Equal(JobState.Incomplete, result.State);
        Assert.Contains("without a result", result.Text);
    }

    [Fact]
    public void CsvProtectsFormulasAfterWhitespace()
    {
        var row = Reports.Csv(" =1+1", "\t@SUM(A1:A2)", "normal");
        Assert.Contains("' =1+1", row);
        Assert.Contains("'\t@SUM(A1:A2)", row);
    }

    [Fact]
    public void ScheduledTaskOwnershipRequiresExactMarkerAndGeneratedName()
    {
        const string marker = "PatchBolt managed remote job v1";
        Assert.True(RemoteJobs.IsOwnedTaskIdentity("PatchBolt_scan_012345abcdef", marker));
        Assert.False(RemoteJobs.IsOwnedTaskIdentity("PatchBolt_scan_012345abcdef", "other"));
        Assert.False(RemoteJobs.IsOwnedTaskIdentity("PatchBolt_scan_012345abc", marker));
        Assert.False(RemoteJobs.IsOwnedTaskIdentity("Other_scan_012345abcdef", marker));
        Assert.False(RemoteJobs.IsOwnedTaskIdentity("PatchBolt_scan_012345abcdef_extra", marker));
    }

    [Fact]
    public void EsuUnknownIsLifecycleReviewNotConfirmedEol()
    {
        var note = OsLifecycle.Check("Windows 10 Pro", "19045", new DateTime(2026, 12, 1));
        Assert.Contains("ESU status not verified", note);
        var pc = new Reports.PcRow("pc1", "Compliant", new DateTime(2026, 12, 1), 0, 0, 0, "", note);
        Assert.Equal(Reports.PcState.LifecycleReview, Reports.StateOf(pc, new DateTime(2026, 12, 2)));
    }

    [Fact]
    public async Task RemoteWaitHonorsCancellation()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var result = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "result.json");
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            RemoteJobs.WaitForResult(result, () => 2, 1, cts.Token));
    }

}
