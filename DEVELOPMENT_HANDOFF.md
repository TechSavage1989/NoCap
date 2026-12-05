# Development handoff

## Current state
- Latest release: **v0.1.0** (Dec 5 2026), from main at 98061b0. Next code change bumps `<Version>` in `src/NoCap/NoCap.csproj`.
- Release assets: `NoCap.exe` (portable), `NoCap-Setup.exe` (per-user installer), `SHA256SUMS`; both programs signed by Azure Artifact Signing (CN=James Paull).
- Repository: https://github.com/TechSavage1989/NoCap (public). Update feed: this repo's GitHub Releases.
- Spec and feature matrix: the "Screenshot app spec and build plan" Claude Doc in the owner's no-cap channel.

## Built so far
Everything planned for phase 1 (the owner moved all of phase 2 in on Dec 5 2026). Each area is a folder plus a `NoCapApp.<Area>.cs` partial and a `SelfTest.<Area>.cs` partial; areas plug in through `NoCapApp.ActionHandlers`, `EditorExtensions` and `CapturePipeline.Captured`.

| Area | Folder | Settings `Order` | What it does |
| --- | --- | --- | --- |
| Core | root, `Capture/`, `Editor/`, `Updates/`, `Themes/`, `Ui/` | 1–99 | Tray app, single instance, hotkeys, region/last/window/full screen, editor basics, auto-save and copy, updater |
| Capture modes | `Capture/` | 100–149 | Fixed, delayed, multi-region, scrolling capture, window child elements, open file or clipboard, presets, capture info |
| Editor tools | `Editor/` | 150–199 | Pen, callouts, blur, spotlight, magnifier, stamps, cut out, border/shadow/torn edge, rotate/resize/auto-crop, colour picker, quick styles, smart redact button, tabs, `.nocap` projects |
| Outputs | `Output/` | 200–249 | TIFF, GIF, WebP (lossless), PDF; Send to print, Outlook (MAPI), Word, PowerPoint, OneNote, Open with, copy as file |
| Library and text | `Library/`, `Text/` | 250–299 | Library window with search, tags and filters; grab text and smart redact via Windows OCR (Windows 10+, hidden on Windows 7) |
| Recording | `Recording/` | 300–349 | MP4 (Media Foundation, WASAPI mic and system audio) and GIF recording, review and trim window, save a frame |

The installer registers `.nocap` for the current user; the library opens projects in the editor and indexes recordings.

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
| Foundation: Windows build, self-test, installer build, root check | 57cdf28 (PR #1) | pass |
| Phase 1: Windows build, self-test (all 591 checks), installer build, root check | f2b7dc6 (PR #2) | pass |
| v0.1.0 release: both EXEs signature Valid, ProductVersion 0.1.0, SHA256SUMS matches downloaded assets | 98061b0 | pass |

## Not yet verified
- Running on real Windows 7 SP1 and on Windows 11 hardware (CI runs Windows Server).
- Installer install, uninstall and silent update on a real machine.
- Previous-version-to-new-release update path (needs two published releases).
- Print, Outlook (MAPI), Word, PowerPoint and OneNote hand-offs with those programs installed (CI has none of them).
- Recording with real audio devices (CI runners have no sound card; the self-test covers silent and synthetic audio).
- Windows OCR on a desktop edition (Server CI may lack the language pack; those checks skip when unavailable).

## Approved scope (history, not standing authorization)
- Dec 5 2026: owner asked to hold v0.1.0 until all of phase 1 was in; it was published once it was.
- Dec 5 2026: owner approved Azure signing and full releases (push, PR, merge, tag, publish signed builds once checks pass) for NoCap, and a public repository.
