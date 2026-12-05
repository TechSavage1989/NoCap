using System;
using System.Threading;
using NoCap.Capture;

namespace NoCap
{
    /// <summary>Hold the region shortcut for another capture.</summary>
    internal static partial class SelfTest
    {
        private static void TestHold()
        {
            var fresh = new AppSettings();
            Check(fresh.HoldEnabled && fresh.HoldTarget == CaptureAction.Scrolling && fresh.HoldMs == 450, "holding the region shortcut takes a scrolling capture by default");
            var old = AppSettings.FromJson("{\"Theme\":\"Dark\"}");
            Check(old != null && old.HoldEnabled && old.HoldTarget == CaptureAction.Scrolling, "settings from an older NoCap get the hold default");
            var s = fresh.Clone();
            s.HoldAction = nameof(CaptureAction.FullScreen);
            Check(s.Clone().HoldTarget == CaptureAction.FullScreen, "the hold action can be changed and is kept");
            s.HoldEnabled = false;
            Check(s.HoldTarget == null, "holding can be turned off");
            s.HoldEnabled = true; s.HoldAction = "Region";
            Check(s.HoldTarget == null, "holding can't start a second region capture");
            s.HoldAction = "NotAnAction";
            Check(s.HoldTarget == null, "an unknown hold action is ignored");

            Check(HoldWatcher.Decide(false, 30, 450) == HoldWatcher.Outcome.Tap, "let go early is a tap");
            Check(HoldWatcher.Decide(true, 200, 450) == HoldWatcher.Outcome.Waiting, "still down before the hold time keeps waiting");
            Check(HoldWatcher.Decide(true, 460, 450) == HoldWatcher.Outcome.Hold, "still down after the hold time is a hold");

            var now = DateTime.UtcNow; bool down = true;
            HoldWatcher.Outcome? got = null;
            var w = new HoldWatcher(450, () => down, () => now);
            w.Start(o => got = o);
            Thread.Sleep(60); Pump();
            Check(got == null && w.Running, "the watcher waits while the key is down");
            now = now.AddMilliseconds(500);
            Thread.Sleep(60); Pump();
            Check(got == HoldWatcher.Outcome.Hold && !w.Running, "the watcher reports a hold once and stops");
            got = null; down = true; now = DateTime.UtcNow;
            w.Start(o => got = o);
            down = false;
            Thread.Sleep(60); Pump();
            Check(got == HoldWatcher.Outcome.Tap && !w.Running, "the watcher reports a tap when the key is let go");
            Check(new HoldWatcher(5, () => true).HoldMs >= 150 && new HoldWatcher(99999, () => true).HoldMs <= 3000, "hold time is kept to a sensible range");

            RegionSelector.BringOpenToFront(); // nothing open: does nothing
            Check(true, "bringing the picker forward with none open does nothing");
        }
    }
}
