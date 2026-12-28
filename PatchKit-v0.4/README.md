# PatchKit

Scans Windows PCs for missing updates, installs them over the network and verifies the result.

## Build and test

Needs the .NET 8 SDK on Windows.

- `build.bat` publishes a single self-contained exe to `publish\`.
- `..\PatchKit.Tests\test.bat` runs the logic tests.

The app keeps its data in a `data` folder next to the exe.

## Layout

```
Core/     database, devices, login, catalog, wake, AD, reports
Remote/   what runs against a PC (SMB and Task Scheduler)
Jobs/     per-PC job steps and the job runner (no screen code)
Scripts/  PowerShell embedded into the exe
UI/       Windows Forms screens
docs/     redesign proposals, not applied to the code
```
