using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Threading;
using NoCap.Capture;
using NoCap.Ui;

namespace NoCap
{
    /// <summary>Hotkey presses (tap or hold), and getting the shortcuts working when Windows or another app holds them at startup.</summary>
    internal sealed partial class NoCapApp
    {
        private HoldWatcher _hold;
        private DispatcherTimer _hotkeyRetry;
        private int _hotkeyRetries;
        private static readonly int[] RetrySeconds = { 2, 5, 10, 20 };

        private void OnHotkey(CaptureAction a)
        {
            Log.Info("Hotkey pressed: " + a);
            if (a == CaptureAction.Region && Settings.HoldTarget is CaptureAction target && !IsCapturing
                && HotkeyGesture.TryParse(Settings.GetHotkey(a), out var g) && !g.IsEmpty)
            {
                if (_hold != null && _hold.Running) return; // the key is still being watched from the first press
                _hold = new HoldWatcher(Settings.HoldMs, () => HoldWatcher.KeyDown(g.Key) || (RemoteKeys?.IsHeld(g.Key) ?? false)); // a key taken from a remote window isn't seen as down
                _hold.Start(outcome =>
                {
                    if (outcome == HoldWatcher.Outcome.Hold) Log.Info("Region shortcut held: " + target);
                    Capture(outcome == HoldWatcher.Outcome.Hold ? target : CaptureAction.Region);
                });
                return;
            }
            Capture(a);
        }

        /// <summary>
        /// Startup: shortcuts another copy of NoCap or Windows still held are tried again a few times, then explained once in a dialog
        /// with a fix (Snipping Tool's PrtScn setting, or other keys).
        /// </summary>
        private void RetryHotkeysAfterStartup(Dictionary<CaptureAction, string> failures)
        {
            if (failures.Count == 0) return;
            _hotkeyRetries = 0;
            _hotkeyRetry?.Stop();
            _hotkeyRetry = new DispatcherTimer { Interval = TimeSpan.FromSeconds(RetrySeconds[0]) };
            _hotkeyRetry.Tick += (s, e) =>
            {
                _hotkeyRetry.Stop();
                var still = _hotkeys.RegisterAll(Settings);
                if (still.Count == 0) { Log.Info("Shortcuts registered on retry " + (_hotkeyRetries + 1)); _hotkeyRetry = null; return; }
                _hotkeyRetries++;
                if (_hotkeyRetries < RetrySeconds.Length) { _hotkeyRetry.Interval = TimeSpan.FromSeconds(RetrySeconds[_hotkeyRetries]); _hotkeyRetry.Start(); return; }
                _hotkeyRetry = null;
                if (still.ContainsKey(CaptureAction.Region)) ShowHotkeyFix(still);
            };
            _hotkeyRetry.Start();
        }

        /// <summary>The main capture shortcut can't be registered: say why and offer the fix.</summary>
        internal void ShowHotkeyFix(Dictionary<CaptureAction, string> failures)
        {
            HotkeyGesture.TryParse(Settings.GetHotkey(CaptureAction.Region), out var g);
            bool snipping = g.Key == System.Windows.Forms.Keys.PrintScreen && HotkeyManager.SnippingToolOwnsPrintScreen();
            string details = string.Join("\n", failures.Select(f => HotkeyManager.Describe(f.Key) + ": " + f.Value)) + "\n\nLog: " + Log.FilePath;
            if (snipping)
            {
                var answer = NcDialog.Ask(null, g.DisplayText + " opens Snipping Tool, not NoCap",
                    "Windows is set to send the Print Screen key to Snipping Tool. NoCap can turn that Windows setting off for you (you can turn it back on in Windows keyboard settings), or you can pick other keys.",
                    details, "Turn it off and use PrtScn", "Pick other keys", false, DialogKind.Warning);
                if (answer == true)
                {
                    if (HotkeyManager.ReleasePrintScreenFromSnippingTool())
                    {
                        var after = _hotkeys.RegisterAll(Settings);
                        if (!after.ContainsKey(CaptureAction.Region)) { Tray?.Balloon("PrtScn now captures with NoCap", "Windows' Snipping Tool shortcut is off.", false); return; }
                        NcDialog.Show(null, "Windows needs a moment", "The setting is off, but Windows hasn't let go of the key yet. Sign out and back in, or pick other keys in Settings > Hotkeys.",
                            string.Join("\n", after.Select(f => HotkeyManager.Describe(f.Key) + ": " + f.Value)), "OK", null, false, DialogKind.Info);
                    }
                    else NcDialog.Show(null, "Couldn't change the Windows setting", "Turn off \"Use the Print screen key to open screen capture\" in Windows keyboard settings, or pick other keys in Settings > Hotkeys.", details, "OK", null, false, DialogKind.Warning);
                    return;
                }
                if (answer == false) ShowSettings("hotkeys");
                return;
            }
            var pick = NcDialog.Ask(null, "Your capture shortcut isn't working",
                g.DisplayText + " is held by another app or by Windows, so pressing it won't capture. Close the other screenshot app and try again, or pick other keys.",
                details, "Try again", "Pick other keys", false, DialogKind.Warning);
            if (pick == true)
            {
                var again = _hotkeys.RegisterAll(Settings);
                if (again.ContainsKey(CaptureAction.Region)) ShowHotkeyFix(again);
                else Tray?.Balloon("Shortcuts are working", g.DisplayText + " captures with NoCap again.", false);
            }
            else if (pick == false) ShowSettings("hotkeys");
        }
    }
}
