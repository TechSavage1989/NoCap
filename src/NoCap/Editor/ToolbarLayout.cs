using System;
using System.Collections.Generic;
using System.Linq;
using NoCap.Ui;

namespace NoCap.Editor
{
    /// <summary>One thing the editor toolbar can hold.</summary>
    internal sealed class ToolbarItemInfo
    {
        public string Id;
        public string Label;
        public string Icon;      // path data, or null for a text button (1:1)
        public int Priority;     // higher stays visible longer when the toolbar is narrow; int.MaxValue never moves to More
        public bool Locked;      // can be moved but not taken off (Save)
    }

    /// <summary>
    /// The editor toolbar's layout: which buttons it shows, in which order, on which side, and where the dividers go.
    /// Stored as two lists of ids (left and right side); "|" is a divider. Null means the built-in layout, so buttons
    /// added in later versions show up for everyone who hasn't customised theirs.
    /// </summary>
    internal static class ToolbarLayout
    {
        public const string Divider = "|";

        public static readonly IReadOnlyList<ToolbarItemInfo> Catalog = new List<ToolbarItemInfo>
        {
            I("select", "Select, move and resize", Icons.Select, 100),
            I("area", "Select area", EditorIcons.SelectArea, 90),
            I("arrow", "Arrow", Icons.Arrow, 95),
            I("line", "Line", Icons.Line, 95),
            I("rectangle", "Rectangle", Icons.Rectangle, 95),
            I("ellipse", "Ellipse", Icons.Ellipse, 95),
            I("pen", "Freehand pen", EditorIcons.Pen, 95),
            I("highlight", "Highlight", Icons.Highlight, 95),
            I("text", "Text", Icons.Text, 85),
            I("callout", "Callout", EditorIcons.Callout, 85),
            I("step", "Numbered step", Icons.Step, 85),
            I("stamp", "Stamp", EditorIcons.Stamp, 85),
            I("blur", "Blur", EditorIcons.Blur, 75),
            I("pixelate", "Pixelate", Icons.Pixelate, 75),
            I("spotlight", "Spotlight", EditorIcons.Spotlight, 75),
            I("magnify", "Magnify", EditorIcons.Magnify, 75),
            I("crop", "Crop", Icons.Crop, 55),
            I("cutout", "Cut out a strip", EditorIcons.CutOut, 55),
            I("image", "Image menu", EditorIcons.ImageOps, 55),
            I("effects", "Effects menu", EditorIcons.Effects, 55),
            I("eyedropper", "Pick a colour", EditorIcons.Eyedropper, 30),
            I("redact", "Smart redact", EditorIcons.Redact, 30),
            I("grabtext", "Grab text", EditorIcons.GrabText, 30),
            I("undo", "Undo", Icons.Undo, 65),
            I("redo", "Redo", Icons.Redo, 65),
            I("fit", "Fit to window", Icons.Fit, 65),
            I("actual", "Actual pixels (1:1)", null, 65),
            I("theme", "Light or dark theme", Icons.Moon, 10),
            I("open", "Open", Icons.Folder, 20),
            I("clipboard", "Open from clipboard", EditorIcons.FromClipboard, 19),
            I("library", "Library", EditorIcons.Library, 18),
            I("capture", "Capture", Icons.Camera, 50),
            I("send", "Send to", EditorIcons.Send, 45),
            I("copy", "Copy", Icons.Copy, int.MaxValue),
            I("saveas", "Save as", Icons.Folder, 40),
            new ToolbarItemInfo { Id = "save", Label = "Save", Icon = Icons.Save, Priority = int.MaxValue, Locked = true },
        };

        public static readonly IReadOnlyList<string> DefaultLeft = new[]
        {
            "select", "area", Divider,
            "arrow", "line", "rectangle", "ellipse", "pen", "highlight", Divider,
            "text", "callout", "step", "stamp", Divider,
            "blur", "pixelate", "spotlight", "magnify", Divider,
            "crop", "cutout", "image", "effects", Divider,
            "eyedropper", "redact", "grabtext", Divider,
            "undo", "redo", "fit", "actual",
        };

        public static readonly IReadOnlyList<string> DefaultRight = new[] { "theme", "open", "clipboard", "library", "capture", "send", "copy", "saveas", "save" };

        private static ToolbarItemInfo I(string id, string label, string icon, int priority) =>
            new ToolbarItemInfo { Id = id, Label = label, Icon = icon, Priority = priority };

        public static ToolbarItemInfo Find(string id) => Catalog.FirstOrDefault(c => c.Id == id);

        /// <summary>
        /// Cleans a stored layout: drops unknown ids and repeats, collapses dividers, trims dividers at the ends, and
        /// puts Save back at the right end if it went missing. Null or empty lists give the built-in layout.
        /// </summary>
        public static (List<string> Left, List<string> Right) Normalize(IEnumerable<string> left, IEnumerable<string> right)
        {
            bool custom = (left != null && left.Any()) || (right != null && right.Any());
            if (!custom) return (DefaultLeft.ToList(), DefaultRight.ToList());
            var seen = new HashSet<string>();
            List<string> Clean(IEnumerable<string> src)
            {
                var o = new List<string>();
                foreach (var raw in src ?? Enumerable.Empty<string>())
                {
                    string id = (raw ?? "").Trim().ToLowerInvariant();
                    if (id == Divider) { if (o.Count > 0 && o[o.Count - 1] != Divider) o.Add(Divider); continue; }
                    if (Find(id) == null || !seen.Add(id)) continue;
                    o.Add(id);
                }
                while (o.Count > 0 && o[o.Count - 1] == Divider) o.RemoveAt(o.Count - 1);
                return o;
            }
            var l = Clean(left);
            var r = Clean(right);
            foreach (var locked in Catalog.Where(c => c.Locked)) if (!seen.Contains(locked.Id)) r.Add(locked.Id);
            return (l, r);
        }

        /// <summary>True when the lists are the built-in layout (then nothing is stored).</summary>
        public static bool IsDefault(IList<string> left, IList<string> right) =>
            left.SequenceEqual(DefaultLeft) && right.SequenceEqual(DefaultRight);

        /// <summary>Items in the catalog that the layout doesn't show (the customise window's "Available" list).</summary>
        public static List<string> Unused(IEnumerable<string> left, IEnumerable<string> right)
        {
            var used = new HashSet<string>(left.Concat(right));
            return Catalog.Where(c => !used.Contains(c.Id)).Select(c => c.Id).ToList();
        }

        /// <summary>Splits a side into groups at its dividers.</summary>
        public static List<List<string>> Groups(IEnumerable<string> side)
        {
            var groups = new List<List<string>> { new List<string>() };
            foreach (var id in side)
            {
                if (id == Divider) { if (groups[groups.Count - 1].Count > 0) groups.Add(new List<string>()); }
                else groups[groups.Count - 1].Add(id);
            }
            if (groups[groups.Count - 1].Count == 0) groups.RemoveAt(groups.Count - 1);
            return groups;
        }

        /// <summary>
        /// Moves an item (or a new divider when id is "|" and fromIndex is -1) to a place in a side. Used by drag and
        /// drop and by the keyboard; returns the index it landed at.
        /// </summary>
        /// <summary>The place nearest <paramref name="desired"/> where a divider can go (between two buttons, not beside another divider), or -1 when there's none.</summary>
        public static int DividerSpot(IList<string> side, int desired)
        {
            for (int d = 0; d <= side.Count; d++)
                foreach (int p in new[] { desired + d, desired - d })
                    if (p > 0 && p < side.Count && side[p - 1] != Divider && side[p] != Divider) return p;
            return -1;
        }

        public static int Move(List<string> from, int fromIndex, List<string> to, int toIndex)
        {
            if (from == null || fromIndex < 0) throw new ArgumentException("nothing to move");
            string id = from[fromIndex];
            from.RemoveAt(fromIndex);
            if (ReferenceEquals(from, to) && toIndex > fromIndex) toIndex--;
            toIndex = Math.Max(0, Math.Min(to.Count, toIndex));
            to.Insert(toIndex, id);
            return toIndex;
        }
    }
}
