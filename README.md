<p align="center">
  <img src="docs/images/logo.png" width="112" alt="NoCap logo: white capture corners around a blue square on a dark tile">
</p>

<h1 align="center">NoCap</h1>

<p align="center">A free screenshot and screen-recording tool for Windows, with an editor that opens right where you need it.</p>

<p align="center">
  <a href="#download">Download</a> · <a href="#getting-started">Get started</a> · <a href="#features">Features</a> · <a href="#screenshots">Screenshots</a> · <a href="#updates-and-settings">Updates</a> · <a href="#development">Development</a>
</p>

<p align="center">
  <img src="docs/images/hero.png" width="900" alt="The NoCap editor with arrows, a step number and a pixelated area on a sample dashboard">
</p>

## Features

NoCap is for anyone who takes a lot of screenshots and wants Snagit-style capture, markup and recording without paying for it.

- **Capture what you mean:** region with a magnifier and arrow-key nudge, the last region, a window or control, full screen, a fixed-size region, a delayed capture, several regions at once, or a scrolling capture of a long or wide page (you scroll with the mouse wheel and it joins, or NoCap scrolls for you). The area keeps an outline while a scrolling capture or recording runs.
- **Point and click:** while you pick a region, pointing at a title bar highlights the whole window and pointing inside highlights just its content. Click once to take it, or turn the mouse wheel to step to the screen or down to a single panel or button.
- **Hotkeys you choose:** press a combination to record it. NoCap warns when another app already owns it, including Windows 11's Snipping Tool on PrtScn. Hold the region shortcut for a scrolling capture (or another capture you choose). Your shortcuts keep working inside ScreenConnect, Remote Desktop and other remote-access windows.
- **NoCap Editor:** open it from the Start menu, the tray or Settings, or right-click any picture in File Explorer and pick **Edit with NoCap**. Drag pictures in, paste or use **Open from clipboard**, save back or as another format, or take a new capture from it. It has its own icon and taskbar button.
- **Your toolbar:** right-click the editor's toolbar and pick **Customize toolbar** to drag buttons into the order you like, take some off, or add dividers with **Add divider**. **Reset to default** puts it back.
- **Edit straight away:** the editor opens at the capture's real size, or scaled to fit your screen at the same proportions, and follows the window as you resize it. Hold Space and drag to move around a zoomed picture. Several captures can open as tabs, and you can drag the tool sidebar and recent captures strip to the size you like.
- **Select part of the picture:** mark a rectangle, an ellipse or a freehand outline, then drag it somewhere else, copy, cut, clear, duplicate, blur or crop to it.
- **Mark it up:** arrows, lines, shapes, pen, highlighter, text, callouts, step numbers, stamps, spotlight, magnifier, blur and pixelate, crop and cut out (joined cleanly, or with a torn, wavy or lined seam you can adjust), plus borders (sides, inside or outside, rounded corners, a gap), drop shadows (any direction or a glow, colour, softness, a fill behind) and torn edges (torn, wave, zigzag or fade, depth and tooth size), each with a live preview, then rotate and resize. Every tool has presets with live previews, and you can save your own. Blur, pixelate, spotlight and highlight areas can show an editor-only dashed border so you can see where they are (off by default; turn it on in the tool's settings or Settings > Editor).
- **Hide private details:** Smart redact finds email addresses, IP and MAC addresses, phone and card numbers, keys and tokens in the picture and covers them for you to check.
- **Grab text:** copy the text out of any part of the screen (Windows 10 and newer).
- **Record the screen:** MP4 video with microphone and system sound, or an animated GIF with quality presets (Small, Balanced, Smooth, Best), then trim it, loop it to check the timing, and save a frame as a picture.
- **Library:** every capture and recording in one searchable place, with the app, window, web address or remote computer it came from. Captures are named after the remote computer or app, or a pattern you choose.
- **Guides for runbooks and tutorials:** start a guide from the tray (**Guides**) and capture as usual: each capture becomes the next numbered step, with a marker where you clicked. Give every step its own instructions, a command block and an engineer-only note, reorder by dragging, hide client details, and export a Word document (Calibri), an interactive HTML checklist or Markdown, in an engineering or a client-facing version. Save any guide as a reusable template.
- **Save and share your way:** PNG, JPG, BMP, TIFF, GIF, WebP or PDF, and Send to print, Outlook, Word, PowerPoint, OneNote or any program you choose, including Microsoft Store apps, each with its own icon. Keep markup editable by saving a `.nocap` project.
- **Saved and copied:** every capture is saved under `Pictures\NoCap\yyyy-MM` and copied to the clipboard, unless you turn that off. Edits are copied again after every change, so the clipboard always holds the finished picture.
- **Light, dark or system theme** with a sun and moon toggle.
- **Safe updates:** NoCap tells you when a new version is out, downloads only when you ask, checks the download's hash and signature, and keeps your settings.

## Screenshots

<p align="center"><b>Library: every capture with where it came from</b><br><img src="docs/images/library.png" width="760" alt="NoCap library window, dark theme, a grid of captures with details and tags"></p>
<p align="center"><b>Settings</b><br><img src="docs/images/settings-general.png" width="700" alt="NoCap settings, General page, light theme"></p>
<p align="center"><b>Hotkeys you can record</b><br><img src="docs/images/settings-hotkeys.png" width="700" alt="NoCap settings, Hotkeys page, dark theme"></p>
<p align="center"><b>Update notice</b><br><img src="docs/images/update-notice.png" width="420" alt="NoCap update notice showing version 0.1.0 to 0.2.0"></p>

## Download

Get the latest release, [NoCap v0.1.1](https://github.com/TechSavage1989/NoCap/releases/latest), or see [all releases](https://github.com/TechSavage1989/NoCap/releases). Each release has:

- `NoCap-Setup.exe`: installs for your user account only, no admin rights needed.
- `NoCap.exe`: the portable edition. Put it anywhere and run it.
- `SHA256SUMS`: hashes for both. Both programs are code-signed.

## Requirements

- Windows 7 SP1 or newer (Windows Server 2008 R2 SP1 or newer), 32- or 64-bit.
- .NET Framework 4.8 (built into Windows 10 1903 and newer and Windows 11).
- On Windows 7, Microsoft's SHA-2 signing update (KB4474419) so Windows can show the publisher.
- Tested so far on Windows Server in CI only. Real Windows 7 and Windows 11 testing is still to do.

## Getting started

1. Run `NoCap-Setup.exe`, or copy `NoCap.exe` somewhere you keep programs and run it.
2. NoCap opens its settings the first time. Check the **Hotkeys** page; PrtScn captures a region by default.
3. Close settings. NoCap keeps running in the notification area.
4. Press PrtScn, drag around what you want, and the editor opens.

## How to use

- **Region:** drag a box, or click once to take what's highlighted: the title bar takes the whole window, inside takes its content. The mouse wheel steps out and back in. Arrow keys nudge by a pixel, Shift+arrows by ten, Esc cancels.
- **Scrolling capture:** by default you scroll the page yourself with the mouse wheel and NoCap joins the pieces as you go; press Enter when done. To have NoCap scroll for you instead, pick **NoCap scrolls automatically** in **Settings > Capture > Scrolling capture**; it scrolls down, right, or both, and steps back when it can't line up the next part. The tray and editor capture menus always offer the other way too, and **Scrolling capture: scroll it yourself** and **Scrolling capture: NoCap scrolls** can each have their own shortcut. Sidebars, headers and footers that stay put are kept once, and small buttons floating over the page (a chat's jump-to-newest arrow, a "3 PRs" chip, a back-to-top button) show only once, where they sat in the last view. A live preview beside the area shows the picture growing; Enter or **Stop** finishes with what's captured, Esc or **Cancel** throws it away.
- **Hold for scrolling:** hold PrtScn instead of tapping it for a scrolling capture of the window under the pointer. Change what holding does in **Settings > Hotkeys > Hold to capture**.
- **Editor:** pick a tool on the left, choose a preset on the right, draw on the image, then **Save** or **Copy**. Right-click a preset to rename, move or remove it. Ctrl+Z and Ctrl+Y undo and redo, Ctrl+0 fits the picture to the window. Hold Space (or the middle mouse button) and drag to pan.
- **Select area (Q):** drag over part of the picture with the **Select area** tool, next to Select on the toolbar. Pick **Rectangle**, **Ellipse** or **Freehand** in the panel on the right (Shift keeps a square or circle). Drag inside the area to move it, or Ctrl+drag to move a copy; it becomes a piece you can move and resize later like any other markup. Ctrl+C copies it (Ctrl+V pastes it back as a piece, other apps get the picture), Ctrl+X cuts, Del clears, Ctrl+D duplicates, Enter crops to it, arrow keys nudge the outline, Ctrl+A selects the whole picture and Esc lets go. **Space left behind** chooses whether a moved, cut or cleared part is filled with the colour around it (the default) or left see-through. Right-click the area for the same commands.
- **Right-click menus:** right-click a shape for Copy, Cut, Duplicate, Delete, Bring to front, Send to back, Edit style and Save as preset; right-click the picture for Paste, Copy image, Crop to selection, Select all, Undo, Redo, Add step marker, Blur / redact selection, Grab text and Add to guide. Captures in the editor's recent strip and the library have Open in editor, Copy, Send to, Show in folder, Rename, Add to guide and Delete. The Apps key or Shift+F10 opens them from the keyboard.
- **Drag captures out:** drag a thumbnail from the recent strip or the library into a chat, email, Word, Paint or a browser upload to drop the picture (with your unsaved edits), or onto the desktop or a folder to drop the file. A card with the thumbnail follows the pointer and shows **Copy** when the place under it takes the drop; Ctrl+click or Shift+click several in the recent strip or the library to drag them together as a stack, or to copy or delete them from the right-click menu. The original stays where it was.
- **Recent strip:** the mouse wheel scrolls it sideways (down goes to older captures), as do a tilt wheel and a touchpad swipe.
- **Tray menu:** right-click the NoCap icon for every capture type, settings, and **Exit NoCap**.

## Updates and settings

NoCap checks GitHub for a new version a few seconds after it starts and every five minutes while it runs. It never downloads or restarts without you clicking **Download update** and then **Install and restart**. Turn checks off, or check now, in **Settings > App updates**.

Settings are in `%APPDATA%\NoCap\settings.json`. Logs and update downloads are in `%LOCALAPPDATA%\NoCap`.

## Troubleshooting

- **PrtScn opens Snipping Tool:** Windows 11 gives PrtScn to Snipping Tool. If NoCap can't get the key at startup it offers to turn that Windows setting off for you; Settings > Hotkeys also has a button that opens the Windows setting.
- **PrtScn goes to the remote computer:** check **Settings > Hotkeys > Remote sessions** is on and the remote app is in its list.
- **A shortcut doesn't capture:** another screenshot app may hold it. NoCap retries for about 40 seconds after it starts, then explains which key is taken and lets you try again or pick other keys.
- **A window captures black:** some protected video and secure windows can't be captured on any app.

## Development

Read [AGENTS.md](AGENTS.md) and [DEVELOPMENT_HANDOFF.md](DEVELOPMENT_HANDOFF.md) first.

```bash
dotnet build src/NoCap/NoCap.csproj -c Release
```

```powershell
src\NoCap\bin\Release\net48\NoCap.exe --self-test C:\temp\nocap-selftest
```

Signing and publishing are described in [docs/CODE_SIGNING.md](docs/CODE_SIGNING.md).
