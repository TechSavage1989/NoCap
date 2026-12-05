using System;
using System.Collections.Generic;
using System.Linq;
using NoCap.Capture;

namespace NoCap
{
    /// <summary>NoCap's shortcuts win over remote-access windows (Remote Desktop, ScreenConnect and the like) that would send them to the remote machine.</summary>
    internal sealed partial class NoCapApp
    {
        internal RemoteKeyHook RemoteKeys { get; private set; }

        private void StartRemoteKeys()
        {
            RemoteKeys = new RemoteKeyHook(
                () => Settings.RemoteShortcutsFirst,
                () => Settings.RemoteApps ?? new List<string>(RemoteKeyHook.DefaultApps),
                ShortcutBindings,
                () => true); // ahead of every window, not only remote ones: apps and Windows that grab PrtScn too
            RemoteKeys.Start();
        }

        /// <summary>Every shortcut NoCap owns, with what pressing it does.</summary>
        internal IReadOnlyList<KeyValuePair<HotkeyGesture, Action>> ShortcutBindings()
        {
            var list = new List<KeyValuePair<HotkeyGesture, Action>>();
            if (HotkeysSuspended) return list; // Settings is recording new keys
            foreach (CaptureAction a in Enum.GetValues(typeof(CaptureAction)))
            {
                if (!HotkeyGesture.TryParse(Settings.GetHotkey(a), out var g) || g.IsEmpty) continue;
                var action = a;
                list.Add(new KeyValuePair<HotkeyGesture, Action>(g, () => OnHotkey(action)));
            }
            foreach (var p in Settings.CapturePresets ?? new List<CapturePreset>())
            {
                if (p == null || string.IsNullOrEmpty(p.Id) || !HotkeyGesture.TryParse(p.Hotkey, out var g) || g.IsEmpty) continue;
                if (list.Any(x => x.Key.Equals(g))) continue;
                var id = p.Id;
                list.Add(new KeyValuePair<HotkeyGesture, Action>(g, () => OnPresetHotkey(id)));
            }
            return list;
        }
    }
}
