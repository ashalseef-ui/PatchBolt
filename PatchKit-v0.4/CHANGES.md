# Changes in this copy (v0.4 package)

## Install order
- Servicing Stack, Windows cumulative, .NET, other updates, then Defender definitions and MSRT.
- If a Servicing Stack or Windows cumulative update fails, nothing further is installed on that PC
  ("does not apply" does not count as a failure for this).
- Updates with several .msu packages on build 26100+ are installed with DISM (checkpoint updates).
  Each update is copied into its own folder.

## Installer switches
- MSRT: /q. .NET (ndp*): /q /norestart. Defender definitions (mpam/mpas): none. Other .exe: /quiet /norestart.

## Progress
- Process name, PID, minutes running, child processes and Windows servicing processes.
- Warning after 45 minutes (MSI 30). Nothing is killed.

## Verification
- Every requested update is recorded per PC and compared with a new scan.
- Rescan after install when no restart is needed; otherwise after the restart.
- No verdict while a restart is pending.
- Final list per PC in Messages, saved as data/reports/verify-*.csv.
- "Patch selected PCs" reports Critical/Important updates that have no package.

## Other
- The default repository is the current user's Downloads\patch-repository.

## Tested
- Core and Remote code compiled and logic-tested on Linux with stand-ins for Windows libraries.
- deploy.ps1 run in PowerShell 7 with Windows commands simulated.
- NOT done: full build of the screens, or any run on real Windows PCs.

## Test on one spare PC first
1. build.bat finishes without errors.
2. Scan, deploy with "don't restart", then Restart, then Verify and rescan.
3. Deploy with automatic restart and read the verification report.
4. A Windows 11 24H2 PC with a cumulative update that has a checkpoint.

## Code cleanup
- Jobs return a typed JobResult (Done, Incomplete, Failed). Success is no longer read from message text.
  deploy.ps1 and msi.ps1 now report this as data (`failed` and `status`).
- The single App class is split: Database, Session, Repository, Catalog, RemoteJobs, OutcomeStore, Reports and others.
- Job steps moved from the form to Jobs/ (JobRunner, PcJobs). The form reaches them through IJobUi.
- One version number, set as ShortVersion in PatchKit.csproj. The exe is now PatchKit-v0.4.exe.
- Tested: Core, Remote and Jobs compiled on Linux with stand-ins, 25 logic tests pass.
  NOT done: build of the screens, PowerShell run, or any run on Windows.
