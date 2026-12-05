using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;
using NoCap.Capture;

namespace NoCap.Editor
{
    /// <summary>The finished image and where it came from, handed to a "Send to" destination.</summary>
    internal sealed class EditorContext
    {
        public BitmapSource Image { get; set; }        // rendered with all markup
        public string SavedPath { get; set; }          // last saved file, or null
        public string Title { get; set; }
        public CaptureInfo Info { get; set; }          // may be null (opened from a file)
        public Window Owner { get; set; }
    }

    /// <summary>A destination in the editor's Send to menu (print, email, Word, open with ...).</summary>
    internal sealed class SendToAction
    {
        public string Label { get; set; }
        public string Group { get; set; } = "";          // menu section, e.g. "Office", "Open with"
        public string Glyph { get; set; }               // optional Ui/Icons key
        public Func<System.Windows.Media.ImageSource> Image { get; set; } // optional real icon (e.g. the app's own), used before Glyph
        public Func<bool> IsAvailable { get; set; } = () => true;
        public Action<EditorContext> Run { get; set; }
    }

    /// <summary>Hooks other areas register at startup so the editor doesn't depend on them directly.</summary>
    internal static class EditorExtensions
    {
        /// <summary>Destinations for the Send to menu. Output registers these.</summary>
        public static readonly List<SendToAction> SendTo = new List<SendToAction>();

        /// <summary>Finds emails, IP and MAC addresses, serials and similar in an image; returns pixel rectangles. Null when text recognition isn't available (Windows 7/8.1).</summary>
        public static Func<BitmapSource, Task<IList<Rect>>> SmartRedact { get; set; }

        /// <summary>Recognises the text in an image. Null when not available.</summary>
        public static Func<BitmapSource, Task<string>> GrabText { get; set; }

        /// <summary>Called after the editor saves a file (path, info) so the library can index it.</summary>
        public static Action<string, CaptureInfo> Saved { get; set; }
    }
}
