# Development handoff

## Current state
- Version in source: **0.1.0**, not released. The owner asked (Dec 5 2026) to hold v0.1.0 until every phase 1 feature is built, including the items moved in from phase 2.
- Repository: https://github.com/TechSavage1989/NoCap (public). Update feed: this repo's GitHub Releases.
- Spec and feature matrix: the "Screenshot app spec and build plan" Claude Doc in the owner's no-cap channel.

## Built so far
- Tray app, single instance, global hotkeys with a recorder, start with Windows, Slate light/dark/system theme.
- Region (magnifier, crosshair, arrow-key nudge), last region, full screen, active window capture; cursor option.
- Editor: arrow, line, rectangle, ellipse, highlight, text, step numbers, pixelate, crop, undo/redo; opens at capture size or fitted to the monitor's work area.
- Auto-save (PNG/JPG/BMP, filename pattern, Pictures\NoCap\yyyy-MM) and copy to clipboard.
- Updater per the runbook: checks, notice, settings card, install dialog, verified download, portable swap with rollback, silent installer update.

## Still to build for v0.1.0 (phase 1)
Scrolling capture; window child elements; fixed-size, delayed and multi-area capture; open from file/clipboard; presets; grab text (Windows 10+); MP4 and GIF recording with mic/system audio and trim; editor freehand, callouts, blur, spotlight, magnify, resize/rotate/auto-crop, cut-out strip, border/shadow/torn edge, colour picker, multi-select/align, tabs and recent strip, stamps, capture info, smart redact, quick styles, project file; TIFF/GIF/WebP/PDF output, print, Outlook email, open with, Word/PowerPoint/OneNote; library with search, tags and filters.

## Commands
```bash
dotnet build src/NoCap/NoCap.csproj -c Release      # builds on Windows or Linux (EnableWindowsTargeting)
bash scripts/check-root.sh --self-test && bash scripts/check-root.sh
```
```powershell
src\NoCap\bin\Release\net48\NoCap.exe --self-test C:\temp\nocap-selftest   # Windows only; exit code 0 = pass
```

## Paths
- Settings: `%APPDATA%\NoCap\settings.json` (unknown fields kept; an unreadable file is kept as `settings.json.unreadable`).
- Logs, update cache, downloads, one rollback backup: `%LOCALAPPDATA%\NoCap`.
- `NOCAP_PROFILE_DIR` redirects both for tests.

## Verified
| What | Commit | Result |
| --- | --- | --- |
| Linux build, 0 warnings | foundation (uncommitted at the time) | pass |

## Not yet verified
- Running on real Windows 7 SP1 and on Windows 11 hardware (CI runs Windows Server).
- Installer install, uninstall and silent update on a real machine.
- Previous-version-to-new-release update path (needs two published releases).

## Approved scope (history, not standing authorization)
- Dec 5 2026: owner approved Azure signing and full releases (push, PR, merge, tag, publish signed builds once checks pass) for NoCap, and a public repository.
