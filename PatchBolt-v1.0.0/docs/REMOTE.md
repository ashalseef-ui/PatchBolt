# Remote Execution Protocol – PatchKit redesign proposal

> **Design target, not current behavior.** The code does not implement all of this. Do not rely on it as a description of what PatchKit does today.

## Design goals

- **Barely any footprint** on the target.
- Strong, predictable commands.
- Guaranteed cleanup under normal operation.
- Clear failure modes.

## Connection

1. TCP connect to port 445 (5 s timeout) – quick liveness check.
2. `WNetAddConnection2` to `\\host\ADMIN$` (or `C$`) using the session credentials.
3. All subsequent file operations use the established share.

## Job directory

```
%TEMP%\pk-{guid}\
├── run.ps1          (always)
├── job.json         (only when the script needs parameters / token)
├── result.json      (written by the script)
├── progress.txt     (optional, polled by console)
├── console.lock     (held by the console process)
├── stop.flag        (created by console when operator presses Stop)
└── pkg\             (only for deploy / msi – the actual packages)
```

- GUID is a new `Guid.NewGuid("N")` for every job.
- Directory is created with ACL: Administrators + SYSTEM only (no inheritance).
- Never placed under `%SystemRoot%`.

## Execution

```csharp
// Conceptual – see RemoteExecutor.cs
1. Create job directory + lock
2. Write run.ps1 (and optional job.json / packages)
3. Register one-shot scheduled task:
     Name:    PatchKit_{jobId}
     User:    SYSTEM
     Trigger: once, almost immediately
     Action:  powershell.exe -NoProfile -ExecutionPolicy Bypass -File "...\run.ps1"
4. Start the task
5. Poll for result.json (or timeout)
6. Read result, collect any logs
7. Delete task + entire job directory
```

### Why scheduled task as SYSTEM?

- Guarantees elevation without interactive UAC.
- Works when the operator account is not a local admin on the target (domain admin / delegated rights are enough for ADMIN$).
- Short lifetime – the task is deleted immediately after the job.

### Stronger alternatives considered

| Approach                    | Pros                              | Cons (why not primary)          |
|-----------------------------|-----------------------------------|---------------------------------|
| `powershell -EncodedCommand`| Zero files for tiny jobs          | Size limit, harder debugging    |
| WinRM                       | Cleaner, modern                   | Often disabled, extra config    |
| PsExec-style service        | Familiar                          | Extra binary, more EDR noise    |
| Permanent agent             | Best long-term                    | Out of scope for this toolkit   |

EncodedCommand is used for the smallest jobs (check, restart, cancel) when the script fits comfortably.

## Result contract

Every script must finish by writing a UTF-8 JSON file `result.json`:

```json
{ "ok": true,  ... }
{ "ok": false, "error": "human readable message" }
```

The console parses this with `JsonDocument` and throws on `"ok": false`.

## Cleanup guarantees

| Situation                        | Behaviour                                              |
|----------------------------------|--------------------------------------------------------|
| Normal success / failure         | Task deleted, directory deleted, logs collected        |
| Operator presses Stop            | `stop.flag` written; scripts check between packages    |
| Console process killed           | Directory may remain; next job against the same host   |
|                                  | will attempt cleanup of old `pk-*` directories          |
| Network drop mid-job             | Task may still finish; next successful contact cleans  |

## Progress reporting

Scripts may write a single line to `progress.txt`.  
The console polls this file every few hundred milliseconds and surfaces it in the UI.  
The file is deleted with the rest of the job directory.

## Scripts (embedded resources)

| Resource name | Purpose                          | Needs packages? |
|---------------|----------------------------------|-----------------|
| check         | free space, pending reboot, battery | no           |
| scan          | Windows Update search + NIC info | no              |
| deploy        | install MSU/CAB/MSP              | yes             |
| msi           | install MSI + optional token     | yes             |
| list          | installed updates                | no              |
| remove        | uninstall by KB                  | no              |
| restart       | schedule / abort reboot          | no              |
| wol           | enable WoL on NICs (optional)    | no              |

All scripts are side-effect free except for the intended action and the writing of `result.json` / `progress.txt`.

## Operator-visible status messages

The console never shows raw PowerShell errors to the operator when a cleaner translation exists (see `Errors.cs`).  
Full technical detail is always written to the application log.
