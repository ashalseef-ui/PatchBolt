# PatchKit Architecture (redesign proposal)

> **Design target, not current behavior.** The code does not implement all of this. Do not rely on it as a description of what PatchKit does today.

## Goals

- **Modular**: focused services, no static god-class, no 20-partial MainForm
- **Minimal remote footprint**: unique `%TEMP%\pk-{guid}\`, deleted after every job
- **Stronger remote commands**: private ACLs, lock file, guaranteed task + directory cleanup
- **Documented**: this file + SECURITY + REMOTE + MIGRATION
- **No testing-ring feature**

## Layers

```
UI (MainForm, Dialogs, Theme)
        │
KitContext ── Session, DeviceStore, Protection, Catalog, Repository,
        │     Logger, Audit, Wake, ActiveDirectory, Reports, RemoteExecutor
        │
RemoteJobs ── Scan / Deploy / MSI / Restart / List / Remove
        │
RemoteExecutor ── SMB + one-shot SYSTEM task + ephemeral job dir
        │
Target PC ── %TEMP%\pk-{guid}\  (gone when job ends)
```

## Core services

| Service                 | Role |
|-------------------------|------|
| `KitContext`            | Root; owns all services and UI callbacks |
| `Session`               | Login, DPAPI restore, credential lifetime |
| `DeviceStore`           | SQLite devices + patches (WAL) |
| `Protection`            | Protected KB list |
| `Catalog`               | Package download + integrity |
| `Repository`            | Local package cache |
| `RemoteExecutor`        | Minimal-footprint remote runner |
| `RemoteJobs`            | High-level Scan/Deploy/MSI/Restart… |
| `WakeService`           | Wake-on-LAN |
| `ActiveDirectoryService`| Computer + group import |
| `FailureBrake`          | Stop rollout after N failures |
| `Logger` / `AuditLog`   | Rotating log + append-only audit.csv |
| `Reports`               | CSV / compliance summaries |
| `Servers`               | Server/DC protection helpers |
| `Errors`                | Human-readable error explanations |

## UI

Single `MainForm` (not split into 20 partials) + `Dialogs` + thin `Theme`.  
Toolbar actions: Scan, Patch, Restart, Install MSI, Import AD, Add devices, Wake, More.

## Data (console)

```
data/
  patchkit.db      SQLite (WAL)
  patchkit.log     rotating
  audit.csv        never truncated
  login.dat        DPAPI (optional)
  protected.txt
  repo.txt         optional repo override
repo/
  <packages>
  <hostname>/patchkit.log   collected from targets
```

## Remote footprint

See [REMOTE.md](REMOTE.md). Summary: one unique temp directory per job, deleted on completion. No permanent `%SystemRoot%\PatchKit`.
