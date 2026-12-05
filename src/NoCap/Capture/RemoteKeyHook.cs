using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Windows.Threading;

namespace NoCap.Capture
{
    /// <summary>
    /// Keeps NoCap's shortcuts working while a remote-access window (Remote Desktop, ScreenConnect, AnyDesk...) has focus.
    /// Those clients hook the keyboard and send PrtScn to the remote machine, so a registered hotkey never fires.
    /// While such a window is in front, NoCap puts its own low-level keyboard hook ahead of the client's (the newest hook
    /// is asked first, so it's put back each time the window comes to the front), takes its own shortcuts and lets every
    /// other key through. It runs on the UI thread's message loop: no extra thread, and no hook at all with other apps in front.
    /// </summary>
    internal sealed class RemoteKeyHook : IDisposable
    {
        /// <summary>Remote-access clients by process name (without .exe), compared ignoring case.</summary>
        public static readonly string[] DefaultApps =
        {
            "mstsc", "msrdc", "Windows365", "RDCMan", "mRemoteNG", "RemoteDesktopManager", "RemoteDesktopManager64", "royalts",
            "ScreenConnect.WindowsClient", "ConnectWiseControl.Client", "AnyDesk", "TeamViewer", "rustdesk", "parsecd",
            "strwinclt", "SRDesktop", "vmconnect", "vmware", "vmplayer", "VirtualBoxVM", "wfica32", "CDViewer", "vncviewer", "tvnviewer",
        };

        private readonly Dispatcher _ui;
        private readonly Func<bool> _enabled;
        private readonly Func<IEnumerable<string>> _apps;
        private readonly Func<IReadOnlyList<KeyValuePair<HotkeyGesture, Action>>> _bindings;
        private readonly WinEventDelegate _winEvent;
        private readonly LowLevelKeyboardProc _keyProc;
        private readonly HashSet<Keys> _held = new HashSet<Keys>();
        private readonly DispatcherTimer _rehook;
        private IntPtr _eventHook, _keyHook;

        /// <summary>Process name of the remote window that's in front, or null.</summary>
        public string ActiveRemoteApp { get; private set; }
        public bool Hooked => _keyHook != IntPtr.Zero;
        /// <summary>Shortcuts taken from a remote window since start (for the log and the self-test).</summary>
        public int Taken { get; private set; }

        public RemoteKeyHook(Func<bool> enabled, Func<IEnumerable<string>> apps, Func<IReadOnlyList<KeyValuePair<HotkeyGesture, Action>>> bindings)
        {
            _ui = Dispatcher.CurrentDispatcher;
            _enabled = enabled; _apps = apps; _bindings = bindings;
            _winEvent = OnWinEvent;
            _keyProc = OnKey;
            // the client puts its own hook back when it's activated; ours goes in just after so it's asked first
            _rehook = new DispatcherTimer(DispatcherPriority.Input, _ui) { Interval = TimeSpan.FromMilliseconds(250) };
            _rehook.Tick += (s, e) => { _rehook.Stop(); if (ActiveRemoteApp != null) Hook(); };
        }

        public void Start()
        {
            if (_eventHook != IntPtr.Zero) return;
            _eventHook = SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, _winEvent, 0, 0, WINEVENT_OUTOFCONTEXT);
            Refresh(GetForegroundWindow());
        }

        /// <summary>Checks the window in front again (after the settings change).</summary>
        public void Refresh() => Refresh(GetForegroundWindow());

        /// <summary>True while one of NoCap's shortcut keys, taken from a remote window, is held (hold to capture).</summary>
        public bool IsHeld(Keys key) => _held.Contains(key);

        public static bool IsRemoteApp(string process, IEnumerable<string> apps) =>
            !string.IsNullOrEmpty(process) && apps != null && apps.Any(a => string.Equals(a?.Trim(), process, StringComparison.OrdinalIgnoreCase));

        private void OnWinEvent(IntPtr hook, uint ev, IntPtr hwnd, int obj, int child, uint thread, uint time) => Refresh(hwnd);

        internal void Refresh(IntPtr hwnd)
        {
            string process = _enabled() ? ProcessOf(hwnd) : null;
            ActiveRemoteApp = IsRemoteApp(process, _apps()) ? process : null;
            if (ActiveRemoteApp == null) { _rehook.Stop(); Unhook(); return; }
            Hook();
            _rehook.Stop(); _rehook.Start();
        }

        private void Hook()
        {
            Unhook();
            _keyHook = SetWindowsHookEx(WH_KEYBOARD_LL, _keyProc, GetModuleHandle(null), 0);
            if (_keyHook == IntPtr.Zero) Log.Warn("Keyboard hook for remote windows not set: error " + Marshal.GetLastWin32Error());
        }

        private void Unhook()
        {
            if (_keyHook != IntPtr.Zero) { UnhookWindowsHookEx(_keyHook); _keyHook = IntPtr.Zero; }
            _held.Clear();
        }

        private IntPtr OnKey(int code, IntPtr wParam, IntPtr lParam)
        {
            if (code >= 0)
            {
                var k = (KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(KBDLLHOOKSTRUCT));
                bool injected = (k.flags & LLKHF_INJECTED) != 0;
                int msg = wParam.ToInt32();
                if (!injected && Decide((Keys)k.vkCode, msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN, ModifiersDown())) return new IntPtr(1);
            }
            return CallNextHookEx(_keyHook, code, wParam, lParam);
        }

        /// <summary>
        /// Whether to keep a key from the remote window, and fire the shortcut on the first press.
        /// A key whose press was taken has its release taken too, so the remote side never sees half a press.
        /// </summary>
        internal bool Decide(Keys key, bool down, (bool Ctrl, bool Shift, bool Alt, bool Win) mods)
        {
            if (!down) return _held.Remove(key);
            if (_held.Contains(key)) return true; // auto-repeat of a key we took
            foreach (var b in _bindings() ?? new List<KeyValuePair<HotkeyGesture, Action>>())
            {
                var g = b.Key;
                if (g.IsEmpty || g.Key != key || g.Ctrl != mods.Ctrl || g.Shift != mods.Shift || g.Alt != mods.Alt || g.Win != mods.Win) continue;
                _held.Add(key);
                Taken++;
                var fire = b.Value;
                Log.Info("Shortcut " + g + " taken from " + (ActiveRemoteApp ?? "a remote window"));
                _ui.BeginInvoke(fire);
                return true;
            }
            return false;
        }

        private static (bool, bool, bool, bool) ModifiersDown() =>
            (Down(VK_CONTROL), Down(VK_SHIFT), Down(VK_MENU), Down(VK_LWIN) || Down(VK_RWIN));

        private static bool Down(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

        internal static string ProcessOf(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return null;
            GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == 0) return null;
            try { using (var p = Process.GetProcessById((int)pid)) return p.ProcessName; }
            catch { return null; }
        }

        public void Dispose()
        {
            _rehook.Stop();
            Unhook();
            if (_eventHook != IntPtr.Zero) { UnhookWinEvent(_eventHook); _eventHook = IntPtr.Zero; }
        }

        // ---- native ----
        private const int WH_KEYBOARD_LL = 13, WM_KEYDOWN = 0x0100, WM_SYSKEYDOWN = 0x0104;
        private const uint LLKHF_INJECTED = 0x10, EVENT_SYSTEM_FOREGROUND = 0x0003, WINEVENT_OUTOFCONTEXT = 0;
        private const int VK_SHIFT = 0x10, VK_CONTROL = 0x11, VK_MENU = 0x12, VK_LWIN = 0x5B, VK_RWIN = 0x5C;

        [StructLayout(LayoutKind.Sequential)]
        private struct KBDLLHOOKSTRUCT { public uint vkCode, scanCode, flags, time; public IntPtr dwExtraInfo; }

        private delegate IntPtr LowLevelKeyboardProc(int code, IntPtr wParam, IntPtr lParam);
        private delegate void WinEventDelegate(IntPtr hook, uint ev, IntPtr hwnd, int obj, int child, uint thread, uint time);

        [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetWindowsHookEx(int id, LowLevelKeyboardProc fn, IntPtr mod, uint thread);
        [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll")] private static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventDelegate fn, uint pid, uint thread, uint flags);
        [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string name);
    }
}
