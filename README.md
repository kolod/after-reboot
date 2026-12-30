# After Reboot

A Windows 11 app that starts after each restart and explains **why the computer restarted**: a Windows Update,
a user or app restart, a blue screen (BSOD), a critical process failure, a forced power-off or an unexpected
shutdown (power loss, hard reset, hang). It also keeps a detailed history of recent crashes.

UI languages: Ukrainian and English (follows the Windows display language; can be changed in Settings).

## What it shows

- **Last restart** — the reason for the current boot with an explanation, advice, and the facts behind it:
  boot type, previous session length, approximate crash time, initiating process and user, Windows' own shutdown
  reason text and code, installed updates, hardware/driver warnings and the errors logged just before the shutdown.
- **History** — every boot in the configured period (60 days by default) with statistics (crashes, blue screens,
  unexpected shutdowns, update restarts, most frequent stop codes) and a filter for crashes or updates.
- **Physical cores** — the core each blue screen surfaced on and WHEA errors per core for the whole period, with a
  warning when one core stands out.
- **Crash dumps** — minidumps, `MEMORY.DMP` and live kernel reports with the stop code read from the dump header.
  If the Debugging Tools for Windows are installed (`cdb.exe`), **Analyze dump** runs `!analyze -v` and shows the
  faulting module, image and failure bucket.
- Copy or save a plain-text report (saved to *Documents*).

## How the reason is determined

All data comes from the local event logs; no network access is needed (except symbol downloads for dump analysis).

| Evidence | Meaning |
| --- | --- |
| `Kernel-General 12`, `Kernel-Boot 27` | A boot and its type (full, fast startup, resume from hibernation) |
| `Kernel-Power 41`, `EventLog 6008` | The previous session did not end cleanly; 6008 carries the last-alive time |
| `Kernel-Power 41.BugcheckCode`, `WER-SystemErrorReporting 1001` | Blue screen: stop code, parameters, dump file |
| `Kernel-Power 41.PowerButtonTimestamp` | Forced power-off with the power button |
| `User32 1074` | Who requested the restart or shutdown and the `SHTDN_REASON_*` code |
| `WindowsUpdateClient 19/20` | Updates installed (or failed) around the restart |
| `WHEA-Logger`, `Display 4101`, `disk`, `Ntfs`, `volmgr` | Hardware and driver warnings before the failure |
| Minidump (KPRCB of the crashing processor), stop code `0x101` parameter 4 | Logical processor, mapped to its physical core |
| `WHEA-Logger` `ApicId` | Physical core that reported a hardware error |

Reading minidumps needs administrator rights. Memory controller and bus errors are not counted per core, because any
core can report them. The core is not read from `MEMORY.DMP` automatically; **Analyze dump** shows it. WHEA statistics
cover the 300 most recent events. Core numbers follow the current processor, so older records are misattributed after a
CPU replacement.

User32 1074 texts are localized by Windows, so the classification uses the numeric reason code
(for example `0x80020003` = *Operating System: Upgrade (Planned)*) and the initiating process
(`TrustedInstaller.exe`, `MoUsoCoreWorker.exe`, `MoNotificationUx.exe`, …).

## Autostart

*Settings → Start after every restart* creates the Task Scheduler task `AfterReboot` (trigger: sign-in of the current
user, 20 s delay, highest privileges). Running elevated from the task lets the app read `C:\Windows\Minidump` without
a UAC prompt at every boot. Creating or removing the task asks for administrator approval once.

The task starts `AfterReboot.exe --startup`. In this mode the window opens once per boot, depending on
*When to show the window after sign-in*: after every restart, only after crashes and updates, or only after crashes.

## Build and run

Requirements: Windows 11, .NET 10 SDK or later.

```powershell
dotnet build AfterReboot.slnx                 # Debug
dotnet test --solution AfterReboot.slnx       # unit tests
pwsh build/Publish.ps1                        # self-contained Release into artifacts/publish/win-x64
```

The Debug executable is `src/AfterReboot.App/bin/Debug/net10.0-windows10.0.26100.0/win-x64/AfterReboot.exe`.
Publish the app to its final folder before turning on autostart: the task stores the executable path.

The live event-log test is opt-in: `AFTERREBOOT_INTEGRATION=1` (add `AFTERREBOOT_REPORT=<file>` to write the
text report of this machine).

## Layout

- `src/AfterReboot.Core` — event log reading, analysis (`RebootAnalyzer`), stop code catalog, dump scanning and
  `cdb` analysis, Task Scheduler registration, settings, localization, text report.
- `src/AfterReboot.App` — WinUI 3 (Windows App SDK, unpackaged, self-contained) user interface.
- `tests/AfterReboot.Core.Tests` — xUnit v3 tests.
- `build/` — publish script and the icon generator.

## License

Copyright (C) 2026 Alexandr Kolodkin.

This program is free software: you can redistribute it and/or modify it under the terms of the
GNU General Public License as published by the Free Software Foundation, either version 3 of the License,
or (at your option) any later version. See [LICENSE](LICENSE).
