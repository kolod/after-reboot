# Agent notes

## Build, test, run

- Build: `dotnet build AfterReboot.slnx` (Debug) or `dotnet build AfterReboot.slnx -c Release` (warnings are errors).
- Test: `dotnet test --solution AfterReboot.slnx`. Live event-log test is opt-in: `AFTERREBOOT_INTEGRATION=1`.
- Do not pass `-p:Platform=...` for x64; the app defaults to `win-x64`. Use `-p:Platform=ARM64` only for ARM64.
- Debug app: `src/AfterReboot.App/bin/Debug/net10.0-windows10.0.26100.0/win-x64/AfterReboot.exe`.
- Close the running app before building the App project; the build cannot overwrite a locked executable.

## Rules

- Code, comments and docs in English; UI text only through `T.Get`/`T.F` (or `{v:L Key=...}` in XAML).
- New UI strings go into both dictionaries in `src/AfterReboot.Core/Localization/Strings.cs` with the same
  placeholders; `LocalizationTests` enforce this.
- Classification logic stays pure in `RebootAnalyzer` and is covered by tests built with `EventFactory`.
  Never classify by localized event text (User32 1074 `param3`/`param5` are localized); use codes and process names.
- `build/New-AppIcon.ps1` regenerates the icon (Windows PowerShell 5.1).
