# Migrating the UI from v0.0.1

The v0.1 core is deliberately decoupled from the WinForms surface so the large UI can be ported incrementally.

## Replacement map

| v0.0.1 static                    | v0.1 equivalent                          |
|----------------------------------|------------------------------------------|
| `App.User` / `App.Pass`          | `kit.Session.User` / `.Password`         |
| `App.LoggedIn`                   | `kit.Session.IsLoggedIn`                 |
| `App.Log(...)`                   | `kit.Log.Info / .Error`                  |
| `App.Sql(...)`                   | `kit.Devices.Query / .Execute`           |
| `App.Repo`                       | `kit.RepoDirectory` / `kit.Repository`   |
| `App.Remote(...)`                | `kit.Remote.RunAsync(...)`               |
| `App.Progress` / `App.Status`    | `kit.Progress` / `kit.Status`            |
| `App.Name`                       | `KitContext.ProductName`                 |

## Recommended approach

1. Keep the existing `MainForm*.cs` files.
2. Give `MainForm` a `KitContext kit` field (passed from `Program`).
3. Replace static calls one partial file at a time.
4. Remote job helpers (Scan, Deploy, Msi, …) become thin wrappers around `kit.Remote.RunAsync` + the cleaned scripts.
5. Delete the old `Remote/Runner.cs` and the permanent `%SystemRoot%\PatchKit` logic once the new path is verified.

## Scripts

The new scripts under `Scripts/` already follow the minimal-footprint contract (`result.json` only).  
Point the UI at `ScriptLoader.Load("scan")` etc.

## What was intentionally left out

- Testing-ring / pilot-ring feature (per request)
- Any permanent agent or service on the target
- Automatic EDR exclusions
