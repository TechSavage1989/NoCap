# Development handoff

## Current state
- Latest release: **v0.1.2** (Dec 5 2026): own-window picking, GIF loop and quality presets, copy after every change, resizable editor sidebar and recent strip. v0.1.1 was from PR #4 (Send to apps and icons, smooth capture overlay, window/part picking, hold-to-scroll, tool presets, effect outlines, editor fit on resize, startup hotkey retry and fix notice). v0.1.0 was from main at 98061b0. Next code change bumps `<Version>` in `src/NoCap/NoCap.csproj`.
- Release assets: `NoCap.exe` (portable), `NoCap-Setup.exe` (per-user installer), `SHA256SUMS`; both programs signed by Azure Artifact Signing (CN=James Paull).
- Repository: https://github.com/TechSavage1989/NoCap (public). Update feed: this repo's GitHub Releases.
- Spec and feature matrix: the "Screenshot app spec and build plan" Claude Doc in the owner's no-cap channel.

## Built so far
Everything planned for phase 1 (the owner moved all of phase 2 in on Dec 5 2026). Each area is a folder plus a `NoCapApp.<Area>.cs` partial and a `SelfTest.<Area>.cs` partial; areas plug in through `NoCapApp.ActionHandlers`, `EditorExtensions` and `CapturePipeline.Captured`.

| Area | Folder | Settings `Order` | What it does |
| --- | --- | --- | --- |
| Core | root, `Capture/`, `Editor/`, `Updates/`, `Themes/`, `Ui/` | 1–99 | Tray app, single instance, hotkeys, region/last/window/full screen, editor basics, auto-save and copy, updater |
| Capture modes | `Capture/` | 100–149 (100–111 used) | Fixed, delayed, multi-region, scrolling capture, window child elements, open file or clipboard, presets, capture info |
| Editor tools | `Editor/` | 150–199 (150–170 used) | Pen, callouts, blur, spotlight, magnifier, stamps, cut out, border/shadow/torn edge, rotate/resize/auto-crop, colour picker, per-tool presets (`ToolPresets.cs`, `EditorWindow.Presets.cs`), effect outlines, quick styles for mixed selections, smart redact button, tabs, `.nocap` projects |
| Outputs | `Output/` | 200–249 | TIFF, GIF, WebP (lossless), PDF; Send to print, Outlook (MAPI), Word, PowerPoint, OneNote, Open with, copy as file |
| Library and text | `Library/`, `Text/` | 250–299 | Library window with search, tags and filters; grab text and smart redact via Windows OCR (Windows 10+, hidden on Windows 7) |
| Recording | `Recording/` | 300–349 (300–312 used) | MP4 (Media Foundation, WASAPI mic and system audio) and GIF recording, review and trim window, save a frame |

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
| v0.1.1 release: both EXEs signature Valid, SHA256SUMS matches downloaded assets | 026df86 | pass |

## v0.1.1 notes
- Region picker (`RegionSelector.cs`) paints from GDI DIB sections (`Capture/DibSurface.cs`) and invalidates only the strips that changed; the self-test holds the 95th-percentile frame under 8 ms on a 4K screen and checks for trails.
- Picking levels: screen, window, title bar / menu bar / content, then UI Automation elements from a cached `ElementTree` loaded on the probe worker; the UI thread only reads the cache.
- Send to: `Output/AppCatalog.cs` lists Start menu, Apps folder, App Paths and uninstall entries; Store apps launch through `shell:AppsFolder\Family!App` with `IApplicationActivationManager`.
- Hold to capture: `Capture/HoldWatcher.cs` polls the key with a 20 ms UI timer after the region hotkey (no hook, no background thread).
- Startup hotkeys: failures are retried at 2, 5, 10 and 20 seconds (`NoCapApp.Hotkeys.cs`), then a themed dialog offers the fix. Turning off Snipping Tool's PrtScn writes `HKCU\Control Panel\Keyboard\PrintScreenKeyForSnippingEnabled = 0`, only when the user presses that button.
- Why the owner's first capture failed before a restart isn't proven. Likely causes covered: shortcut held at startup (now retried and explained), and a picker opened behind another window (a second press now brings it forward). Hotkey presses are now logged.

## v0.1.2 notes
- Own windows in the picker: `ScreenCapture.IsCapturableOwnWindow` lets NoCap's own titled windows through (not tool, no-activate or click-through windows, and never the picker itself). Their parts come from the WPF visual tree on the UI thread (`Capture/OwnWindowParts.cs`), never UI Automation, which would deadlock on our own UI thread.
- GIF output: `GifOutput` (fps, max width, colours, dither, loop) is stored in settings 310–312; the review window re-encodes with it so the preview matches the saved file. Recording runs at the chosen fps, so the review can only lower it (`RecordingExport.ResampleFrames`).
- Copy after every change: `EditorWindow.QueueAutoCopy` waits 350 ms after the last change (and until a drag ends) before copying `RenderFinal`.
- Cut out seams: `SeamOptions` in `Editor/ImageOps.cs` (shape, depth, size, optional line with colour and width), settings 165–170; no line is the default. The magnifier drag preview runs `PlaceMagnifier` on a copy (`DraftPreview`), so release changes nothing.
- Resizable panes: `EditorWindow.Layout.cs` (sidebar 200–520 px, recent strip 44–240 px), saved in settings 163–164.

## v0.1.3 notes (repository move bridge)
- The repository will move from the TechSavage1989 account to the TechSavageWorks organization. `UpdateService.Owners` lists both; `IsOwnAssetUrl` (download links) and `SafeReleaseUrl` (release page link) accept either owner, case-sensitively as before. The feed (`ApiUrl`), `ReleasesPage`, `SettingsWindow.RepoUrl` and the installer URLs stay on TechSavage1989 until the move; GitHub redirects them afterwards (the API answers from `api.github.com/repositories/<id>/...`, same host, so no extra check is involved).
- App identity is unchanged: installer AppId, `AppPublisher`, `<Company>`.
- After the move, `docs/CODE_SIGNING.md`'s federated credential subject (`repo:TechSavage1989/NoCap:environment:release`) no longer matches the OIDC subject; the release workflow can't sign until the owner adds a credential for `repo:TechSavageWorks/NoCap:environment:release`. The workflows already use `github.repository`, so nothing else hard-codes the owner.
- Self-test `TestRepositoryMove` and download case 3b: old owner, TechSavageWorks, `/repositories/<id>` API answer accepted; `evil` owner, another repo, http and a mismatched file name refused.

## Not yet verified
- v0.1.1 hold-to-scroll with a real PrtScn key (CI can't press keys); the timer logic is tested with a fake key and clock.
- The Snipping Tool fix button on a real Windows 11 desktop.
- Running on real Windows 7 SP1 and on Windows 11 hardware (CI runs Windows Server).
- Installer install, uninstall and silent update on a real machine.
- Previous-version-to-new-release update path (needs two published releases).
- Print, Outlook (MAPI), Word, PowerPoint and OneNote hand-offs with those programs installed (CI has none of them).
- Recording with real audio devices (CI runners have no sound card; the self-test covers silent and synthetic audio).
- Windows OCR on a desktop edition (Server CI may lack the language pack; those checks skip when unavailable).

## Approved scope (history, not standing authorization)
- Dec 5 2026: owner asked to hold v0.1.0 until all of phase 1 was in; it was published once it was.
- Dec 5 2026: owner approved Azure signing and full releases (push, PR, merge, tag, publish signed builds once checks pass) for NoCap, and a public repository.
