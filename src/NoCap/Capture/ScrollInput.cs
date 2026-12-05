using System;
using System.Drawing;
using System.Runtime.InteropServices;

namespace NoCap.Capture
{
    /// <summary>
    /// Pointer input for scrolling capture, sent through one input queue so it happens in order. The move to the
    /// spot and the wheel go together, so the wheel always lands where it was meant to even when Windows is slow to
    /// handle input; moving the pointer away afterwards goes through the same queue, so it can't overtake the wheel.
    /// </summary>
    internal static class ScrollInput
    {
        private const uint INPUT_MOUSE = 0;
        private const uint MOVE = 0x0001, WHEEL = 0x0800, HWHEEL = 0x01000, VIRTUALDESK = 0x4000, ABSOLUTE = 0x8000;
        private const int WHEEL_DELTA = 120;

        [StructLayout(LayoutKind.Sequential)]
        private struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }

        [StructLayout(LayoutKind.Sequential)]
        private struct INPUT { public uint type; public MOUSEINPUT mi; }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint count, INPUT[] inputs, int size);

        /// <summary>Normalised (0..65535) desktop coordinates that Windows maps back to exactly this pixel.</summary>
        private static INPUT MoveInput(Point p)
        {
            var vs = System.Windows.Forms.SystemInformation.VirtualScreen;
            int w = Math.Max(1, vs.Width), h = Math.Max(1, vs.Height);
            long x = Math.Max(0, Math.Min(w - 1, p.X - vs.Left)), y = Math.Max(0, Math.Min(h - 1, p.Y - vs.Top));
            return new INPUT
            {
                type = INPUT_MOUSE,
                mi = new MOUSEINPUT { dx = (int)((x * 65536 + w - 1) / w), dy = (int)((y * 65536 + h - 1) / h), dwFlags = MOVE | ABSOLUTE | VIRTUALDESK },
            };
        }

        /// <summary>Moves the pointer to <paramref name="at"/> and turns the wheel there. Negative = down (or left when horizontal).</summary>
        public static bool WheelAt(Point at, int notches, bool horizontal)
        {
            var wheel = new INPUT { type = INPUT_MOUSE, mi = new MOUSEINPUT { mouseData = unchecked((uint)(notches * WHEEL_DELTA)), dwFlags = horizontal ? HWHEEL : WHEEL } };
            var inputs = new[] { MoveInput(at), wheel };
            return SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(INPUT))) == inputs.Length;
        }

        /// <summary>Moves the pointer, after any input already sent.</summary>
        public static bool MoveTo(Point at)
        {
            var inputs = new[] { MoveInput(at) };
            return SendInput(1, inputs, Marshal.SizeOf(typeof(INPUT))) == 1;
        }
    }
}
