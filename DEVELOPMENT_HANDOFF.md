# Development handoff

## Current state
- Next release: **v0.1.11** (overlay right-click menu stays open, Open image from clipboard on the editor menus, drag out fixes, library button, centre-drawn circle tools with more shapes, zoom modes, Windows 11 top-level Explorer entry). See `docs/releases/v0.1.11.md`.
- Latest release: **v0.1.10** (Dec 6 2026, PR #17): guide builder, scrolling capture without repeats + live preview, single-item picking, right-click menus, drag out of the recent strip, shortcuts ahead of every app, tray order, shortcut icons. Before that **v0.1.9** (Dec 5 2026, PR #12): steady hover, app icon choice. Before that **v0.1.8** (Dec 5 2026, SERVER2025, PR #11): hold PrtScn via a key hook, editor fits each capture, open menus as capture targets, window vs content, plus the v0.1.7 items (v0.1.7 itself never published: SERVER2025 lost GitHub twice). Before that v0.1.6. v0.1.6: the editor's own icon and taskbar identity, drag and drop toolbar, Open from clipboard, Select at open. v0.1.5 was the TechSavageWorks move bridge (PR #6). Earlier: v0.1.4, v0.1.2, v0.1.1 (PR #4), v0.1.0 (98061b0). Every code change bumps `<Version>` in `src/NoCap/NoCap.csproj`.
- Release assets: `NoCap.exe` (portable), `NoCap-Setup.exe` (per-user installer), `SHA256SUMS`; both programs signed by Azure Artifact Signing (CN=James Paull).
- Repository: https://github.com/TechSavage1989/NoCap (public). Update feed: this repo's GitHub Releases.
- Spec and feature matrix: the "Screenshot app spec and build plan" Claude Doc in the owner's no-cap channel.

## Built so far
Everything planned for phase 1 (the owner moved all of phase 2 in on Dec 5 2026). Each area is a folder plus a `NoCapApp.<Area>.cs` partial and a `SelfTest.<Area>.cs` partial; areas plug in through `NoCapApp.ActionHandlers`, `EditorExtensions` and `CapturePipeline.Captured`.

| Area | Folder | Settings `Order` | What it does |
| --- | --- | --- | --- |
| Core | root, `Capture/`, `Editor/`, `Updates/`, `Themes/`, `Ui/` | 1–99 | Tray app, single instance, hotkeys, region/last/window/full screen, editor basics, auto-save and copy, updater |
| Capture modes | `Capture/` | 100–149 (100–118 used) | Fixed, delayed, multi-region, scrolling capture, window child elements, open file or clipboard, presets, capture info |
| Editor tools | `Editor/` | 150–199 (150–173 used) | Pen, callouts, blur, spotlight, magnifier, stamps, cut out, border/shadow/torn edge, rotate/resize/auto-crop, colour picker, per-tool presets (`ToolPresets.cs`, `EditorWindow.Presets.cs`), effect outlines, quick styles for mixed selections, smart redact button, tabs, `.nocap` projects |
| Outputs | `Output/` | 200–249 | TIFF, GIF, WebP (lossless), PDF; Send to print, Outlook (MAPI), Word, PowerPoint, OneNote, Open with, copy as file |
| Library and text | `Library/`, `Text/` | 250–299 | Library window with search, tags and filters; grab text and smart redact via Windows OCR (Windows 10+, hidden on Windows 7) |
| Recording | `Recording/` | 300–349 (300–312 used) | MP4 (Media Foundation, WASAPI mic and system audio) and GIF recording, review and trim window, save a frame |
| Guides | `Guides/` | 350–399 (350–352 used) | Guide builder: steps mode, numbered steps with commands and engineer notes, Word/HTML/Markdown export, client-facing and engineering versions, templates |

The installer registers `.nocap` for the current user; the library opens projects in the editor and indexes recordings.

## Guide builder (v0.1.10)
Process and tutorial documents (James: "process and tutorial building features ... I build a lot of those"). Branch `feat/guide-builder`, merged into `feat/v0.1.10`.

- Files: `Guides/GuideModel.cs` (Guide, GuideStep, GuideMarker, GuideBox, variants, `GuideJson`, `GuideSanitizer`), `Guides/GuideStore.cs` (folders on disk), `Guides/GuideRender.cs` (markers and hidden areas drawn in on export), `Guides/GuideExport.cs` (Word, HTML checklist, Markdown), `Guides/GuideSession.cs` (steps mode, click points, editor saves), `Guides/GuideWindow.cs` (builder and Save as template dialog), `Guides/GuidesHomeWindow.cs` (`GuideHost` plus the guides and templates list), `NoCapApp.Guides.cs` (wiring), `SelfTest.Guides.cs`.
- Storage: `%LOCALAPPDATA%\NoCap\Guides\<id>\guide.json` with `images\<step id>.png`; templates the same under `GuideTemplates`. `guide.json` is DataContract JSON (`Format` 1; `Id`, `Title`, `Summary`, `IsTemplate`, `Created`/`Modified` ISO UTC, `FromTemplate`, `Steps`). A step has `Id`, `Title`, `Text`, `Command`, `CommandEngineerOnly` (default true), `EngineerNote`, `EngineerOnly`, `Image` (file name in `images`), `Markers` (`X`, `Y`, `Kind`), `Hidden` (`X`, `Y`, `Width`, `Height`, picture pixels), `Source`. Every class is IExtensibleDataObject, so fields from a newer NoCap are kept. Writes go to `guide.json.tmp` first.
- Steps mode: `CapturePipeline.TakeCapture` (new hook at the top of `Deliver`) hands each capture to `GuideSession.TryTake`; while a guide collects ("Add captures as steps", on for a new guide) the capture becomes its next step and nothing else happens (no auto-save, copy or editor). The pointer position becomes a click marker when it is inside the capture and not on its edge (the corner of a dragged rectangle), for Region, LastRegion, FullScreen, ActiveWindow, FixedRegion and DelayedRegion. Markers and hidden areas are a layer in `guide.json`, burned in only by export (`GuideRender`).
- Entry points: tray item **Guides** (inserted after Open editor by `NoCapApp.Guides.cs` through `TrayIcon.TrayMenu`; `TrayIcon.cs` itself is unchanged; it reads "Guide: <title> (n steps)" while one collects and opens that guide), editor **Send to > Add as a guide step** (group "Guide": the collecting guide, else the last opened, else a new one), and the builder's Capture a step (minimises, runs a region capture, restores).
- Builder: autosaves 0.7 s after each change and on close. Steps reorder by drag, Up/Down or Alt+Up/Down; Ctrl+D duplicates; Delete asks first. Picture tools: Place click marker (Shift adds another), Hide an area (drag), right-click removes, Hide client details (`EditorExtensions.SmartRedact`, Windows 10+ OCR; hidden otherwise), Edit in editor (opens the step's PNG in an `EditorWindow` with that file as its saved path; `EditorExtensions.Saved` refreshes the step. The library also indexes that file, as it does every editor save).
- Export: `GuideExport.Prepare` numbers the steps of the variant (client-facing drops `EngineerOnly` steps, commands marked engineer-only and every engineer note) and renders pictures. Word is OOXML written with `ZipArchive` (Calibri 11, Letter, Heading 2 per step, checklist, commands in a shaded Consolas `NcCode` paragraph, pictures at most 6.5 x 7 in). HTML is one file: Slate colours (dark, light by `prefers-color-scheme`, print styles), a checkbox and progress bar kept in `localStorage`, copy buttons, pictures as data URIs, no outside URLs. Markdown writes `<name>-images\step-NN.png` beside the `.md`. PDF isn't offered (`PdfImageWriter` writes one picture per page, no text).
- Templates: More > Save as template (`GuideStore.Copy`, pictures optional, `GuideSanitizer` swaps emails, IP/MAC addresses, keys and similar for placeholders such as `<ip-address>`, on by default). Using a template copies it into a new guide (pictures included) that records `FromTemplate`.
- Settings 350-399 (guides): 350 `GuideMarkPointer` (true), 351 `GuideExportVariant` ("Engineering" or "Client"), 352 `GuideExportFolder`.
- Self-test section "Guide builder" (registered after "Choose the app icon"): model and unknown-field round trip, reorder/duplicate/delete, click points, rendering, docx parts and text (Calibri, Consolas, embedded pictures), HTML (checkboxes, copy buttons, data URIs, no URLs), Markdown (fences, image links), sanitizing and templates, both variants, the builder in dark and light (steps mode, markers, editor save refresh, faked smart redact, Send to, export) and the guides window. Writes `images/guide-builder.png`.
- Not verified on a real desktop: steps mode with real PrtScn and tray captures, the click marker position on mixed-DPI monitors, drag reordering with a real mouse, Edit in editor then Ctrl+S, the .docx opened in real Word (checked as XML only), the HTML page in a real browser (clipboard copy and localStorage), OCR Hide client details (CI fakes it).

## CI runners

- Release (build, sign, installer, publish) and the Checks build job run on SERVER2025 (self-hosted, label `server2025`) since Dec 5, when GitHub's hosted queue stalled. Fork pull requests are routed to `windows-latest`. The self-test job stays on `windows-latest` (it needs a desktop session).
- Signing there uses the job's OIDC token with workload identity (`AZURE_FEDERATED_TOKEN_FILE`), the same federated credential as before; `azure/login` is used only where the Azure CLI exists.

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

## v0.1.4 notes
- Scrolling capture (`Capture/ScrollingCapture.cs`, `ScrollStitcher.cs`): frames are grabbed only once two grabs match (`GrabSettledAsync`). The stitcher matches the moving band only (floating bars like a chat's message box are found and kept once, `OverlayRows`), ignores blank rows as evidence, and with `AppendWithoutOverlap = false` rejects a frame it can't line up; the capture then scrolls back and halves the step. Directions: Down, Right, Both (columns: `JoinColumns`, lined up by a horizontal stitch of each column's top view) in setting 115; `CaptureAction.ScrollingManual` lets the user scroll (Enter or Esc finishes).
- Scrolling capture v0.1.10: the stitcher finds the moving band first (`DetectBand`: columns that change between the first two different frames; a sidebar stays out) and matches only that; rows that occur once in the previous view must agree (`Match.Proof`), repeated rows (card edges) prove nothing, and two equally good shifts are `Ambiguous` and rejected. Fixed columns are kept from the first view; below it they carry on in their own bottom colour (`SideFill`). The footer rows come from the last frame but the side strips are drawn once (`ComposeSides`), so a footer that grew (a floating bar, `Match.Trail`) never repeats the sidebar; a bar counts only if its pixels stayed put (`Stays`). A match tolerates up to four small spots that changed (caret, hover) when enough pinned rows agree, and rows only a shade off (`NearRow`, channel within 24) agree. A rejected frame is looked at once more, then the step is undone and halved, and at one notch it stops. When the wheel moves nothing (a hotkey TextBox keeps WPF wheel events), `TryAnotherSpot` tries the band's margin, middle and scrollbar edge before calling it the end, and the pointer stays on the spot until the page moves (Windows can handle injected wheel input late). `ScrollingCapture.Trace` is a test hook: the self-test prints it when a settings capture check fails. On the CI runner a "Screen Snipping" overlay is sometimes left up (another section's PrtScn?); it takes clicks and the wheel, so the scrolling tests click it away first and say so. `Capture/ScrollPreview.cs` is the live preview (WinForms, no-activate, excluded from capture, `Arrange` places it); Enter/Stop finish, Esc/Cancel cancel (`Outcome.Cancelled`). Setting 119 `ShowScrollPreview`. Self-test section "Scrolling capture: fixed parts once, live preview" (SelfTest.Scrolling.cs, SelfTest.ScrollFrames.cs) scroll-captures Settings > Hotkeys three ways and counts each row label.
- Capture outline: `Capture/AreaMarker.cs` (the recording border plus optional dim panels, all click-through and excluded from capture), used by scrolling, video and GIF; dimming is setting 116.
- Panning: `Editor/EditorWindow.Pan.cs`. Space+drag or middle-drag on the scroller, handled in Preview events so tools never see the press.
- NoCap Editor: `Editor/EditorWindow.Standalone.cs` (blank picture, drop, paste, Capture menu), `--editor [file]`, tray "Open editor", Start menu "NoCap Editor". "Edit with NoCap" is `HKCU\Software\Classes\SystemFileAssociations\image\shell\NoCap.Edit` (installer, or Settings > Editor via `Editor/ExplorerVerb.cs`).
- Remote windows: `Capture/RemoteKeyHook.cs` sets a low-level keyboard hook only while a listed remote-access app is in front and takes only NoCap's own shortcuts (press and release); settings 112–113.
- Picker default level: `RegionSelector.DefaultIndex`. A title or menu bar level, or a pointer where every level touches the window's top edge (a browser's tabs), highlights the window; otherwise the first level starting below the top edge (client area, a browser's page). Setting 117 `PickSmallestPart` restores the deepest level.
- Naming: `ImageFiles.NameFromPattern` (setting 114, default `{source} {date} {time}`); `CaptureInfo.Host` comes from the remote client's title (`CaptureInfoBuilder.RemoteHost`) and is stored and searched in the library (`LibraryItem` 17).

## v0.1.5 notes (repository move bridge)
- The repository will move from the TechSavage1989 account to the TechSavageWorks organization. `UpdateService.Owners` lists both; `IsOwnAssetUrl` (download links) and `SafeReleaseUrl` (release page link) accept either owner, case-sensitively as before. The feed (`ApiUrl`), `ReleasesPage`, `SettingsWindow.RepoUrl` and the installer URLs stay on TechSavage1989 until the move; GitHub redirects them afterwards (the API answers from `api.github.com/repositories/<id>/...`, same host, so no extra check is involved).
- App identity is unchanged: installer AppId, `AppPublisher`, `<Company>`.
- After the move, `docs/CODE_SIGNING.md`'s federated credential subject (`repo:TechSavage1989/NoCap:environment:release`) no longer matches the OIDC subject; the Azure app also has org-wide credentials for `repo:TechSavageWorks*:environment:release` (owner id 365274365), so signing keeps working after the move. The workflows already use `github.repository`, so nothing else hard-codes the owner.
- Self-test `TestRepositoryMove` and download case 3b: old owner, TechSavageWorks, `/repositories/<id>` API answer accepted; `evil` owner, another repo, http and a mismatched file name refused.

## v0.1.6 notes
- Editor icon: `assets/NoCapEditor.ico`/`.png` from `scripts/generate_icon.py` (draws both icons). `AppIcons.EditorIcon` for the window, `EditorTrayIcon` for the tray item, `EditorIconFile()` for Windows (the installer's copy next to NoCap.exe, or one written to `%LOCALAPPDATA%\NoCap` by a portable copy). `ExplorerVerb.RefreshIcon` updates an Edit with NoCap entry made by 0.1.4 or 0.1.5 at start.
- Taskbar: `Editor/EditorIdentity.cs` sets AppUserModelID `TechSavage1989.NoCap.Editor` plus relaunch command, icon and name on every editor window (cleared on WM_DESTROY). The installer's NoCap Editor shortcut carries the same ID and icon, so pinned and grouped editors show the editor icon.
- Toolbar: `Editor/ToolbarLayout.cs` (catalog of ids with overflow priorities, defaults, `Normalize`), stored in settings 172–173 (null = built-in, so new buttons appear for everyone who hasn't customised). `EditorWindow.ApplyToolbarLayout` rebuilds the OverflowPanel from it; left side in groups, right side one item at a time. `Editor/ToolbarCustomizer.cs` is the drag and drop window (right-click the toolbar, the More menu, or Settings > Editor); every change applies to all open editors at once. Save is locked on.
- Open from clipboard: `CaptureModes.ClipboardHasImage` (no decoding) greys the button; editors listen with `AddClipboardFormatListener`.

## v0.1.7 notes
- Settings sidebar: `SettingsWindow._editorButton` (docked at the bottom above the theme switch, right of it in the narrow layout) calls `NoCapApp.OpenEditorWindow`; Settings > Editor has the same button.
- Add divider: `ToolbarCustomizer.AddDivider(afterId)` uses `ToolbarLayout.DividerSpot` (between two buttons, never beside another divider) and selects the new divider; the toolbar's right-click menu passes the clicked button from `EditorWindow.ToolbarItemAt`.
- Colour picker: `SquareW` 244, Opacity box 54. The self-test types each field's widest value and checks the text box's extent fits its viewport.
- Tray: `ShowImageMargin` was false, so no item could show an icon. Now true, and Open editor is bold with the editor icon.
- Next (v0.1.8): open context menus, submenus and tooltips as capture targets without closing them, and window vs content detection across Win32, WPF, UWP/WinUI, Chromium/Electron, Office, Explorer and consoles. Needs a real-desktop check.

## v0.1.10 notes (branch feat/v0.1.10, one build)
- Built in parallel branches merged into feat/v0.1.10: guides (feat/guide-builder, PR #13), menus/drag/strip wheel (feat/v0110-menus, PR #14), picker items + overlay menu (feat/v0110-picker, PR #15), scrolling stitch + preview (feat/v0110-scroll, PR #16). Each passed the full self-test on its own.
- Shortcuts: `RemoteKeyHook` now runs on its own thread, goes first for every foreground window (not only the remote list; the list is hidden in Settings), re-installs itself every 2 s and on each foreground change, and takes nothing while Settings records keys (`HotkeysSuspended`). If Windows drops the hook, registered hotkeys still work. Injected keys are never taken (CI injects PrtScn/F24 for other tests). Elevated foreground windows are out of reach of a non-elevated hook (UIPI); not handled yet.
- Shortcut icons: `Ui/ShortcutIcons.cs` writes `%LOCALAPPDATA%\NoCap\icons\NoCap-<style>-<version>.ico` and repoints .lnk files that open this NoCap.exe (desktop, public desktop, Start menu, taskbar pins; not `--editor`), then SHChangeNotify + `ie4uinit -show`. A new file name per version defeats Windows' icon cache. Runs on icon switch and once per version at start.
- Tray: `TrayIcon.Arrange()` puts groups in order whatever order areas add items; `AddFileItem` for library/files items (Guides).
- Moved to v0.1.11: Win11 top-level Explorer entry (needs IExplorerCommand + sparse package); real-desktop checks of everything below.

## v0.1.9 notes (branch fix/steady-hover)
- Hover flicker (James, on v0.1.8): every move rebuilt the chain from the cached tree, which can stop above a part the probe found a moment earlier (always for Chromium page parts found by MSAA hit testing, which aren't in the tree), so the outline jumped to the page and back. `RegionSelector` now keeps every chain the probe returned during the pick (`_seen`, 400 per window) and answers a move from the deepest one that still holds the point (`DeepestKnown`); a probe answer that ran short of a known deeper chain with the same levels keeps the deeper one. Self-tests: DeepestKnown cases, and a live Notepad pick that moves 20 times inside a found part without leaving it.
- App icon (James: "add them all as configurable in the app, and use a as the default"): `assets/NoCap.ico` is A (viewfinder on navy, also the EXE/installer/shortcut icon), `NoCap-B.ico` (blue tile), `NoCap-C.ico` (window with lifted part); PNGs beside them. Setting 22 `AppIcon` ("A"/"B"/"C"). `AppIcons.SetStyle` swaps the icon on every open window still showing the old one and raises `AppIcons.Changed`, which the tray follows. Editor windows keep `NoCapEditor.ico`. Icons are drawn by script in Slate colours (#151d29 tile, #1765c5 blue, #e6edf8 white).

## v0.1.8 notes (branch feat/menu-targets)
- `Capture/PopupTargets.cs`: open menus (#32768, Windows 11 XAML, Office, browser, Qt), drop-down lists and tooltips become top-level `SnapTarget`s with `IsPopup`, read in `ScreenCapture.SnapTargets` before the picker covers the screen (the frozen picture keeps them after they close). Win32 menu items come from MN_GETHMENU + GetMenuItemRect; other pop-ups from UI Automation with a 350 ms limit (700 ms in total); NoCap's own tray menu from its ToolStrip items.
- The picker highlights the whole menu first; one wheel turn (or Smallest first) reaches an item. UI Automation isn't asked about pop-ups at hover time.
- Self-test section "Open menus and pop-ups" (SelfTest.Popups.cs) opens a real Win32 menu on a second thread and a tray-style menu. Not yet run on CI.
- `Capture/ContentAreas.cs`: windows whose client area is the whole window (they draw their own title bar) get a content area from known child windows: Chromium page (`Chrome_RenderWidgetHostHWND`), store apps (under `ApplicationFrameTitleBarWindow`), Office (from the `MsoDockTop` ribbon dock down), Explorer (`ShellTabWindowClass`). `RegionSelector.CustomFramePart` turns it into "Window content" or "Title bar and toolbars", so `DefaultIndex` picks content inside and the window over the bars without waiting for UI Automation. Cached per window for one picker session. Windows Terminal, WPF WindowChrome and Electron apps whose page covers the title bar still rely on UI Automation.
- Self-test section "Window and content in apps with their own title bar" (SelfTest.ContentAreas.cs) checks the rules with synthetic child windows.
- Hold to capture: James's real PrtScn hold always came out as a tap (likely: the shortcut arrives on release, or `GetAsyncKeyState` doesn't see the key as down on his keyboard; on CI an injected PrtScn does show as down, so the exact cause on his machine is unproven). `Capture/KeyHoldHook.cs` is a low-level keyboard hook on its own thread that watches only the region shortcut's key (down/up times, nothing else kept). If the shortcut arrives on release after a press of at least the hold time, that's a hold (`NoCapApp.HeldBeforeRelease`). Keyboards that send press and release together on let-go get a one-time tray tip naming the scrolling shortcut (setting 118 `HoldTipShown`).
- Editor sizing: `EditorWindow.CaptureWindowBounds` sizes the window to picture + chrome (no more 1000 x 660 comfort minimum, only `MinWidth`/`MinHeight`), and `AdoptTab` calls `SizeToNewCapture` so a capture joining as a tab resizes the window on its monitor.
- Self-test "Window and content in a real Edge window" (SelfTest.RealEdge.cs) opens Edge with two tabs on the CI desktop and drives the real picker (default and smallest first): the page or a part is highlighted and clicked, never the whole window. On GitHub's runners Edge gives no page parts to UI Automation or MSAA hit testing (Chromium's page tree stays off with no screen reader), so the smallest-first depth check skips there. `Capture/ChromiumAccess.cs` asks the page window for its MSAA object (`Wake`) and hit-tests it (`HitChain`) when UI Automation stops at the page; `ElementTree` re-asks empty elements for 4 s. Tried and dropped: a UI Automation focus listener during the pick (didn't help, and it could stall the probe thread).

## Not yet verified
- v0.1.8: holding a physical PrtScn (the hook is tested with injected PrtScn and F24 presses); menu, submenu, drop-down list and tooltip targets in real apps (Windows 11 and classic menus, Office, browsers); content areas in real Chrome, Office, Explorer and store app windows (rules are checked with synthetic child windows; Edge's page was checked for real on CI); Highlight the smallest part inside a Chromium page on a real desktop.
- v0.1.6: the editor's own taskbar group and pinned icon on a real desktop (the window's identity is read back in the self-test), the Start menu shortcut icon after a real install, dragging chips with a real mouse (drop positions and moves are tested through the same code).
- v0.1.4: the remote-window hook inside a real ScreenConnect or RDP session; scrolling capture on real chat pages and in the Both and manual modes (the stitcher and column joining are tested with synthetic pages); Space panning with a real key press (the pan itself is tested); Edit with NoCap from Explorer.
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
