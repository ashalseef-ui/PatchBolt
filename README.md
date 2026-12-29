# PatchBolt v1.0.0

<p align="center">
  <img src="assets/patchbolt-logo.png" alt="PatchBolt Logo" width="140" />
</p>

Zero-agent Windows patch management console built for domain LANs and restricted endpoints. Scans PCs for missing updates (online or offline via `wsusscn2.cab`), downloads standalone packages once to a local repository, installs them silently over SMB + Task Scheduler, and verifies the result after restart.

## Key Features

- **Full Patch Cycle (`Scan → Download → Deploy → Restart → Verify`)**
  - Strict install sequencing (`Servicing Stack` → `Windows Cumulative` → `.NET` → `Other` → `Defender / MSRT`), with KB ordering and Windows 11 24H2 / Server 2025 (`26100+`) multi-`.msu` DISM checkpoint support.
  - Typed `JobResult` (`Done`, `Incomplete`, `Failed`) and persistent `OutcomeStore` verification (`data/reports/verify-*.csv`).
  - Optional **Pilot first** ring (enforces a restart option so pilot PCs are always verified) and `FailureBrake` rollout stop.
- **Enterprise-Grade Checks & Resilience**
  - **Edition-aware OS Lifecycle / EOL detection** (`OsLifecycle.cs`): flags End-of-Service Windows 11 (`21H2`/`22H2`/`23H2`) and Windows 10 builds instead of counting them as `Compliant` in compliance reports.
  - **Update classification** (`UpdateCategory.cs`): groups updates into `Security / Cumulative`, `Feature Upgrade`, `Servicing Stack`, `.NET`, `Driver`, `Defender / MSRT`, and `Other` in SQLite and scan CSV reports.
  - **Pre-patch health checks**: checks `wuauserv`, `BITS`, and `cryptsvc` for disabled status, battery power, `3× + 2 GB` disk space, and full reboot-pending state (`CBS`, `WindowsUpdate`, `JoinDomain`, `PendingFileRenameOperations`).
  - **Auto-retry on `1618`**: retries transient installer-busy errors up to 2 times (60s delay).
  - **Offline scanning (`wsusscn2.cab`)**: scans endpoints with zero internet access via `Microsoft.Update.ServiceManager`, unregisters the temporary service in `finally`, and warns if `wsusscn2.cab` is >35 days old.
- **Network & Remote Execution**
  - **Per-job isolated remote folders** (`%SystemRoot%\PatchBolt\pk-{guid}\`) and unique task names (`PatchBolt_{job}_{id}`), with private ACLs (`Administrators` + `SYSTEM`) and `console.lock`.
  - **Shared SMB bandwidth cap** (`More tools → Copy speed limit`: `Unlimited`, `50`, `20`, `10 MB/s`) and retry copy-skipping for unchanged files.
  - **Device identity protection**: records hardware `UUID` (filtering dummy OEM values) and AD `objectGUID`; automatically archives old `repo\<host>\` and `data\reports\<host>\` data if a hostname is reused by a different machine.
  - **Fail-fast SMB `1219` handling** and SQLite `WAL` mode (`busy_timeout=5000`).
- **Safety & Security**
  - Dual-side **ServerGuard** (`SERVERS` confirmation in UI + `ProductType` / `allow-server.flag` enforcement on target); deploy never auto-restarts a server.
  - Microsoft **Authenticode** (`O=Microsoft`) + **SHA-1** download verification; **DPAPI** optional saved login; append-only `data/audit.csv`.
  - **Industrial Design UI** (WinForms): machined graphite chassis, Signal Amber actions, ISA-101 LED status badges, tabular `Consolas` readouts, clickable `Repo:` header link, live `N of M selected (size) · K no pkg` counter, `Last outcome` column (`X/Y verified`), `Stop task` on the Action Bar, and `Ctrl+F` / `Esc` search.

## Build & Test

Requires **Windows** and the **.NET 8 SDK** (`build.bat` auto-detects `C:\Program Files\dotnet` and installs `.NET 8 SDK` via `winget` if missing).

```bat
PatchBolt-v1.0.0\build.bat
PatchBolt.Tests\test.bat
```

- Published single-file executable: `PatchBolt-v1.0.0\publish\PatchBolt-v1.0.0.exe`
- Runtime data folder (next to the exe): `data\patchbolt.db`, `data\patchbolt.log`, `data\audit.csv`, `data\reports\`
- Default package repository: `%USERPROFILE%\Downloads\patch-repository`

> **Upgrading from `PatchKit v0.4`:** Runtime files were rebranded to `patchbolt.db` / `patchbolt.log` and remote folders to `%SystemRoot%\PatchBolt`. Existing `data\patchkit.db` can be renamed to `data\patchbolt.db` to carry over history. Cleanup tasks still recognize and remove legacy `PatchKit_*` tasks automatically.

## Verification & Test Status

- **Logic unit tests (`PatchBolt.Tests\LogicTests.cs`):** 25 pure-logic xUnit tests covering `InstallOrder`, `Catalog`, `WakeOnLan`, `OutcomeStore`, `ServerGuard`, `FailureBrake`, `Speed`, `Repository.Installable`, `JobResult`, `JobRunner.Label`, `Reports.ComplianceHtml`, and `Pilot` (including the `xUnit2009` fix to `Assert.Contains`).
- **Windows compile & runtime smoke test:** Verified by the author on Windows during v0.4 iteration.
- **Note for `v1.0.0` rebrand:** Please pull `main` and re-run `PatchBolt-v1.0.0\build.bat` and `PatchBolt.Tests\test.bat` to confirm the `v1.0.0` rebrand builds and all tests pass before tagging a release.

## Layout

```text
assets/
  patchbolt-logo.png   PatchBolt branding logo
PatchBolt-v1.0.0/
  Core/     database, devices, OS lifecycle, update categories, login, catalog, wake, AD, reports
  Remote/   SMB + Task Scheduler execution, per-job isolation, bandwidth throttle, cleanup
  Jobs/     per-PC workflow steps (DeployAndVerify, Restart, CheckRestart) and JobRunner
  Scripts/  PowerShell scripts embedded into the exe (using $PSScriptRoot)
  UI/       Industrial Design Windows Forms console
  docs/     redesign proposal documents
PatchBolt.Tests/
  LogicTests.cs   xUnit logic tests
```
