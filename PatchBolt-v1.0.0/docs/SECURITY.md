# Security Model – PatchKit redesign proposal

> **Design target, not current behavior.** The code does not implement all of this. Do not rely on it as a description of what PatchKit does today.

## Threat model (summary)

We assume:

- The console machine is used by a trusted administrator.
- Target machines are domain-joined Windows endpoints/servers.
- An attacker may try to:
  - Steal the credentials used by the console
  - Read a site token left on a target
  - Leave malware in the temporary job folder
  - Cause a server to be patched/rebooted without confirmation
  - Interfere with an in-progress job from a second console

We do **not** claim protection against a fully compromised console or against an attacker who already has SYSTEM on the target.

## Mitigations

### Credentials

| Item                         | Behaviour                                                                 |
|------------------------------|---------------------------------------------------------------------------|
| Primary path                 | Password kept only in memory (`Session.Password`)                         |
| “Keep me logged in”          | DPAPI (`DataProtectionScope.CurrentUser`) → `data/login.dat`              |
| Logs                         | Never contain the password or site token                                  |
| Remote authentication        | WNetAddConnection2 / TaskScheduler COM using the in-memory credentials    |
| Session end                  | Password reference is cleared; DPAPI file can be deleted on explicit logout|

### Remote job isolation

- Every job uses a **unique** directory: `%TEMP%\pk-{guid}\`
- Directory ACL is set to **Administrators + SYSTEM only** (inheritance disabled)
- A `console.lock` file with `FileShare.None` + `DeleteOnClose` prevents two consoles from operating on the same job directory
- After the job the entire directory is deleted (best-effort with retries)
- Logs that were written on the target are appended to the console’s `repo\<host>\patchkit.log` and then removed from the target

### Package integrity

- Microsoft updates: Authenticode must be **Valid** and Subject must contain `O=Microsoft`
- MSI: Authenticode must be Valid + SHA-256 hash of the local file is verified after copy
- Site token for SentinelOne (or similar) is written only into the ephemeral `job.json` and is removed before the result is returned; it is never written to any log

### Server protection

- Scripts refuse to act on ProductType ≠ 1 unless an `allow-server.flag` is present
- The console only creates that flag after the operator types the word `SERVERS`
- Deploy never schedules an automatic reboot of a server

### Failure containment

- `FailureBrake` stops further installs once a configurable number of failures has been recorded
- Pre-checks (pending reboot, battery, free disk space) run before any package is copied
- Operator can send a stop flag; install scripts honour it between packages

### Logging & audit

- Application log (`data/patchkit.log`) is rotated at 5 MB
- Audit trail (`data/audit.csv`) is append-only; the application never truncates it
- Device “Forget” also removes that device’s lines from the current and previous log

## Residual risks (explicitly accepted)

1. **EDR detection**  
   Creating a short-lived SYSTEM scheduled task that runs PowerShell with `-ExecutionPolicy Bypass` is still visible to modern EDR.  
   Mitigations: unique job names, immediate deletion, minimal lifetime.  
   Full elimination would require a different remote execution model (agent or constrained WinRM).

2. **Console compromise**  
   If an attacker obtains the interactive session of the operator, they can use the already-authenticated credentials.

3. **Incomplete cleanup after crash**  
   If the console process is killed, a temp directory may remain until the next successful job against that host (or a manual cleanup).  
   A background “orphan cleaner” can be added later.

4. **Protected list file**  
   `data/protected.txt` can still be edited by anyone who can write to the data folder.  
   Operators should lock the data folder with NTFS permissions.

## Hardening recommendations for operators

- Run the console under a dedicated admin account that has no other daily-use privileges.
- Place the `data\` folder on a volume with restricted ACLs.
- Code-sign the PatchKit binary before distribution.
- Add the temporary path pattern `%TEMP%\pk-*` and the short-lived task name `PatchKit_*` to EDR allow-lists only after review.
- Prefer running large rollouts from a jump host that is itself tightly controlled.
