# PatchBolt v1.0.0

Scans Windows PCs for missing updates (online or offline via `wsusscn2.cab`), installs them over the network with strict dependency ordering, and verifies the result.

## Build and test

Needs Windows and the .NET 8 SDK (`build.bat` auto-detects and installs it via `winget` if missing).

- `build.bat` publishes a single self-contained exe to `publish\PatchBolt-v1.0.0.exe`.
- `..\PatchBolt.Tests\test.bat` runs the xUnit logic tests.

The app keeps its data in a `data` folder next to the exe (`patchbolt.db`, `patchbolt.log`, `audit.csv`, `reports\`).

## Layout

```text
Core/     database, devices, OS lifecycle, update categories, login, catalog, wake, AD, reports
Remote/   what runs against a PC (SMB, Task Scheduler, per-job pk-{guid} folders, bandwidth cap)
Jobs/     per-PC job steps and the job runner (no screen code)
Scripts/  PowerShell embedded into the exe
UI/       Industrial Design Windows Forms screens
docs/     design documents
```

See the root [README.md](../README.md) for full details and v1.0.0 upgrade notes.
