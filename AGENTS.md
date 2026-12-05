# NoCap standing instructions

Read first, in this order: this file, [DEVELOPMENT_HANDOFF.md](DEVELOPMENT_HANDOFF.md), then [docs/REPOSITORY_STANDARDS.md](docs/REPOSITORY_STANDARDS.md) (identical in every TechSavage1989 app repo; change it everywhere or nowhere).

## What this is
NoCap is a free Windows screenshot and screen-recording tool in the spirit of Snagit and Greenshot. C# WPF (plus a little WinForms for the tray icon and folder picker) on .NET Framework 4.8, so it runs on Windows 7 SP1 through Windows 11. One self-contained `NoCap.exe` with no NuGet runtime dependencies.

## Working with the owner
- The owner never merges or releases by hand. Claude pushes, opens the PR, merges when checks are green, and publishes signed releases.
- Messages that need the owner start with **⚠️ ACTION NEEDED:**; a published release starts with **🚀 PUBLISHED:**. Every message ends with a short status line.
- Dec 5 2026: the owner asked to hold the first release (v0.1.0) until every phase 1 feature is built, including the items moved in from phase 2.

## Rules
- Never re-run checks that already passed on unchanged code. Record what was verified, at which commit, in DEVELOPMENT_HANDOFF.md.
- No plain `MessageBox`: use `Ui/NcDialog`. Every window uses `Themes/Controls.xaml` styles and the `Nc.*` brushes so light and dark both work; `SelfTest` checks contrast for both.
- Never auto-download or auto-restart for an update. The update card and the install dialog are the only way in. No background services or scheduled tasks.
- Settings live in `%APPDATA%\NoCap\settings.json`; logs, update cache and downloads in `%LOCALAPPDATA%\NoCap`. Unknown settings fields are preserved (IExtensibleDataObject) so an older version never wipes a newer one's settings.
- Release asset names (`NoCap.exe`, `NoCap-Setup.exe`, `SHA256SUMS`), the single-instance mutex `Local\NoCap.SingleInstance.v1`, the healthy event `Local\NoCap.UpdateHealthy.v1` and the `--apply-update` / `--updated` / `--update-failed` arguments are an update contract with already-installed copies. Don't rename them.
- Bump `<Version>` in `src/NoCap/NoCap.csproj` for a release; the release workflow refuses a mismatch and never replaces an existing release.

## Layout
- `src/NoCap/` the app. `Updates/` checker, verifier, portable swap, update card, notice and install dialog. `Editor/` the image editor. `Capture/` capture pipeline and file output. `Themes/` colors and control styles. `Ui/` dialogs and helpers. `SelfTest.cs` the built-in test suite (`NoCap.exe --self-test <dir>`).
- `installer/NoCap.iss` Inno Setup script (per-user, no admin).
- `scripts/check-root.sh` the tracked-root allowlist; `--self-test` proves it rejects a stray file. `scripts/generate_icon.py` draws `assets/NoCap.ico`.
- `.github/workflows/` `checks.yml` (layout, Windows build, self-test, installer build), `release.yml` (sign and publish), `delete-merged-branches.yml` (shared).
- Root allowlist: README.md, AGENTS.md, CLAUDE.md, DEVELOPMENT_HANDOFF.md, LICENSE, .gitignore, .gitattributes, .github, assets, docs, installer, scripts, src. A new root entry needs a reason here and an update to `scripts/check-root.sh` in the same PR.

## Gotchas
- Builds on Linux too (`dotnet build -c Release` with `EnableWindowsTargeting`) but WPF can't run there; the self-test runs on the Windows CI runner.
- `System.IO.Path` vs `System.Windows.Shapes.Path`, and WPF vs WinForms `Button`, `Keys`, `Application`: qualify the type.
- The .NET SDK appends `+<commit>` to ProductVersion; compare only the part before `+`.
