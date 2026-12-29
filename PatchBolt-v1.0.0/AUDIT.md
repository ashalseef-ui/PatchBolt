# Audit of PatchKit-v0.0.1

Version numbers 4.3 and 4.5 below are from before the rename to v0.0.1.

Fixed in 4.5
- Unprotecting an update now needs an administrator of this PC
- Skipped updates show Incomplete, not Done
- Saved login is kept when the domain is unreachable
- A warning appears when the saved repository is offline
- Time limits for catalog checks and stalled downloads; short downloads are rejected
- Exit code 1641 counts as restart needed
- Protected list is written safely; log and layout write errors no longer interrupt

Fixed after the safety review
- Servers and unknown devices need a typed confirmation; a deploy never restarts a server
- Restart button restarts only the PCs waiting for a restart, when there are any
- Battery check, no time limit on install jobs, stronger failure brake (also for MSI), Stop cancels a deploy restart
- Wake relay skips servers; uninstall no longer reports success after a failure
- PC folder is private and locked to one console; old wake settings are logged

Still open
- Not yet built or tested on real Windows PCs
- EDR tools may flag the temporary SYSTEM tasks (PowerShell with ExecutionPolicy Bypass)
- data/protected.txt can be edited by hand: restrict the folder with NTFS permissions
- The shared App class is not yet split into separate services

Fixed after the cycle and hover check (not yet built or tested on Windows)
- Patch reports when no PC could be scanned
- A failed install stays Failed after the restart rescan
- A restart is detected only after 3 failed connection checks in a row
- Download skips updates that have no installable package
- Tooltips return after timing out, and are hidden when their content or view goes away

Single-window flow (type-checked only, not run)
- One setup screen with restart choice, SERVERS and login
- Restart question inside the progress window; 5 minute warning
- Restart and Verify steps are reported; result line at the end
- Continue to deploy after a download
