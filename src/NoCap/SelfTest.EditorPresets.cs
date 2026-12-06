using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NoCap.Editor;

namespace NoCap
{
    /// <summary>Tool presets with live previews, effect outlines and fit-to-window on resize.</summary>
    internal static partial class SelfTest
    {
        private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
        {
            if (root == null) yield break;
            int n = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < n; i++)
            {
                var c = VisualTreeHelper.GetChild(root, i);
                yield return c;
                foreach (var d in Descendants(c)) yield return d;
            }
        }

        private static List<string> NamedButtons(Window w, string prefix) =>
            Descendants(w).OfType<Button>().Select(b => AutomationProperties.GetName(b) ?? "").Where(n => n.StartsWith(prefix, StringComparison.Ordinal)).ToList();

        private static int Diff(BitmapSource a, BitmapSource b)
        {
            var pa = ReadPixels(a); var pb = ReadPixels(b);
            int count = 0;
            for (int i = 0; i < Math.Min(pa.Length, pb.Length); i++)
                if (Math.Abs(R(pa[i]) - R(pb[i])) + Math.Abs(G(pa[i]) - G(pb[i])) + Math.Abs(Bl(pa[i]) - Bl(pb[i])) > 24) count++;
            return count;
        }

        private static void EditorPresets(EditorWindow editor, AppSettings settings)
        {
            settings.EditorPresets = null; settings.EditorToolStyles = null;
            foreach (Tool t in Enum.GetValues(typeof(Tool)))
            {
                bool has = ToolPresets.Has(t);
                if (has) Check(ToolPresets.BuiltIn(t).Count >= 4, t + " ships with at least four presets");
            }
            Check(!ToolPresets.Has(Tool.Crop) && !ToolPresets.Has(Tool.Select) && ToolPresets.Has(Tool.Blur) && ToolPresets.Has(Tool.Spotlight), "presets are offered for drawing and effect tools only");

            // live previews: drawn by the real effect code, and different looks look different
            var plain = EditorWindow.PreviewSample();
            BitmapSource Preview(Tool t, string name) => EditorWindow.PresetPreview(ToolPresets.BuiltIn(t).First(p => p.Name == name));
            var blurLight = Preview(Tool.Blur, "Light"); var blurHeavy = Preview(Tool.Blur, "Heavy"); var frosted = Preview(Tool.Blur, "Frosted");
            Check(blurLight.PixelWidth == 240 && blurLight.PixelHeight == 144, "preset previews are sharp at 2x (" + blurLight.PixelWidth + " x " + blurLight.PixelHeight + ")");
            int lh = Diff(blurLight, blurHeavy), hf = Diff(blurHeavy, frosted);
            Check(lh > 200 && hf > 200, "blur presets preview differently: light vs heavy " + lh + " px, heavy vs frosted " + hf + " px");
            int pc = Diff(Preview(Tool.Pixelate, "Fine"), Preview(Tool.Pixelate, "Blocky"));
            Check(pc > 200, "pixelate fine vs blocky previews differ (" + pc + " px)");
            int sp = Diff(Preview(Tool.Spotlight, "Soft oval"), Preview(Tool.Spotlight, "Dark box"));
            Check(sp > 200, "spotlight presets preview differently (" + sp + " px)");
            var big = new RenderTargetBitmap(240, 144, 192, 192, PixelFormats.Pbgra32);
            var img = new Image { Source = plain, Width = 120, Height = 72 }; img.Measure(new Size(120, 72)); img.Arrange(new Rect(0, 0, 120, 72)); big.Render(img);
            int failed = 0;
            foreach (Tool t in Enum.GetValues(typeof(Tool)))
                foreach (var p in ToolPresets.BuiltIn(t))
                    if (Diff(EditorWindow.PresetPreview(p), big) < 40) { failed++; Line("  preview shows nothing: " + t + " / " + p.Name); }
            Check(failed == 0, "every shipped preset shows its effect in its preview (" + failed + " blank)");

            // the panel shows the presets as tiles, and marks the one in use
            editor.SelectTool(Tool.Blur); Pump();
            var tiles = NamedButtons(editor, "Blur preset ");
            Check(tiles.Count == ToolPresets.BuiltIn(Tool.Blur).Count && tiles.Count(n => n.EndsWith(", in use")) == 1, "blur panel shows " + tiles.Count + " preset tiles with one marked in use");
            Check(NamedButtons(editor, "Quick style ").Count == 0, "effect tools no longer show the Aa quick-style chips");
            Save(Render(editor), System.IO.Path.Combine(WorkDir("editor"), "editor-blur-presets.png"));
            editor.SelectTool(Tool.Pixelate); Pump();
            Check(NamedButtons(editor, "Pixelate preset ").Count >= 4, "pixelate panel shows its presets");

            // each tool remembers its own look
            editor.SelectTool(Tool.Blur);
            editor.ApplyPreset(ToolPresets.BuiltIn(Tool.Blur).First(p => p.Name == "Heavy"));
            Check(editor.CurrentLook(Tool.Blur).Stroke == 12, "choosing a preset sets the tool's look");
            editor.SelectTool(Tool.Arrow);
            editor.ApplyPreset(ToolPresets.BuiltIn(Tool.Arrow).First(p => p.Name == "Blue"));
            editor.SelectTool(Tool.Blur);
            Check(editor.CurrentLook(Tool.Blur).Stroke == 12, "blur keeps its preset after using another tool");
            editor.SelectTool(Tool.Arrow);
            Check(editor.CurrentLook(Tool.Arrow).Colour == "#1E88E5", "arrow keeps its own colour");
            Check(settings.Clone().EditorToolStyles.Any(s => s.Tool == "Blur" && s.Stroke == 12), "each tool's last look survives a settings round trip");
            editor.SelectTool(Tool.Blur); Pump();
            Check(NamedButtons(editor, "Blur preset Heavy, in use").Count == 1, "the last used preset is marked when the tool is picked again");

            // applying to a selection is one undo step
            var blur = new Annotation { Kind = Tool.Blur, A = new Point(100, 100), B = new Point(220, 160), Stroke = 3 };
            editor.AddAnnotation(blur);
            editor.SelectTool(Tool.Select);
            editor.SetSelection(new[] { blur });
            editor.ApplyPreset(ToolPresets.BuiltIn(Tool.Blur).First(p => p.Name == "Frosted"));
            var styled = editor.Items.Last();
            Check(styled.Stroke == 16 && styled.Fill.A > 0, "a preset restyles the selected blur (strength and frost tint)");
            var withTint = editor.RenderFinal();
            editor.Undo();
            Check(editor.Items.Last().Stroke == 3 && editor.Items.Last().Fill.A == 0, "a preset change is one undo step");
            Check(Diff(withTint, editor.RenderFinal()) > 100, "the frost tint shows in the saved image");
            editor.Undo();

            // save, rename, move, remove, restore
            editor.SelectTool(Tool.Blur);
            editor.SetStroke(8);
            var mine = editor.SavePreset(Tool.Blur, "Self-test blur");
            var list = editor.PresetsFor(Tool.Blur).ToList();
            Check(mine != null && list.Last().Name == "Self-test blur" && list.Last().Stroke == 8 && list.Count == ToolPresets.BuiltIn(Tool.Blur).Count + 1, "save as preset adds the current look at the end");
            Check(settings.Clone().EditorPresets.Any(p => p.Name == "Self-test blur"), "saved preset survives a settings round trip");
            editor.MovePreset(Tool.Blur, "Self-test blur", -1);
            list = editor.PresetsFor(Tool.Blur).ToList();
            Check(list[list.Count - 2].Name == "Self-test blur", "a preset can be moved");
            Check(editor.RenamePreset(Tool.Blur, "Self-test blur", "Mine") && editor.PresetsFor(Tool.Blur).Any(p => p.Name == "Mine"), "a preset can be renamed");
            Check(!editor.RenamePreset(Tool.Blur, "Mine", "heavy"), "renaming refuses a name already used");
            editor.RemovePreset(Tool.Blur, "Light");
            Check(editor.PresetsFor(Tool.Blur).All(p => p.Name != "Light"), "a shipped preset can be removed");
            Check(ToolPresets.BuiltIn(Tool.Pixelate).Count == editor.PresetsFor(Tool.Pixelate).Count, "other tools keep their own lists");
            editor.RestorePresets(Tool.Blur);
            Check(!ToolPresets.IsCustomised(settings, Tool.Blur) && editor.PresetsFor(Tool.Blur).Any(p => p.Name == "Light"), "the shipped presets can be restored");

            // spotlight dim and highlight strength are part of the look and the project file
            editor.SelectTool(Tool.Spotlight);
            editor.ApplyPreset(ToolPresets.BuiltIn(Tool.Spotlight).First(p => p.Name == "Dark box"));
            var look = editor.CurrentLook(Tool.Spotlight);
            Check(look.Amount == 80 && look.Shape == "Rectangle", "spotlight preset sets its dim and shape");
            settings.EditorPresets = null; settings.EditorToolStyles = null;
            editor.SelectTool(Tool.Arrow);
        }

        private static void EditorOutlines(EditorWindow editor, AppSettings settings)
        {
            Check(!new AppSettings().EditorEffectOutlines, "effect area borders are off by default");
            Check(!AppSettings.FromJson("{\"EditorEffectOutlines\":true}").EditorEffectOutlines, "settings saved with the old always-on border start with it off");
            Check(AppSettings.FromJson("{\"EditorEffectBorders\":true}").EditorEffectOutlines, "a border turned on is kept");
            settings.EditorEffectOutlines = false;
            foreach (var k in new[] { Tool.Pixelate, Tool.Blur, Tool.Spotlight, Tool.Highlight })
            {
                editor.SelectTool(k); Pump();
                Check(editor.HasPanelCheck("Show border in the editor"), k + " settings have a border on/off");
            }
            editor.SelectTool(Tool.Arrow); Pump();
            Check(!editor.HasPanelCheck("Show border in the editor"), "arrow settings have no border on/off");
            editor.SetEffectBorders(true);
            Check(settings.EditorEffectOutlines, "the tool panel turns the border on");
            settings.EditorEffectOutlines = true;
            var items = new[]
            {
                new Annotation { Kind = Tool.Blur, A = new Point(40, 40), B = new Point(200, 120), Stroke = 6 },
                new Annotation { Kind = Tool.Pixelate, A = new Point(260, 40), B = new Point(420, 120), Stroke = 6 },
                new Annotation { Kind = Tool.Highlight, A = new Point(40, 200), B = new Point(200, 230), Colour = Hex("#FFEB3B") },
                new Annotation { Kind = Tool.Arrow, A = new Point(500, 300), B = new Point(600, 360), Colour = Colors.Red, Stroke = 4 },
            };
            var before = editor.RenderFinal();
            foreach (var a in items) editor.AddAnnotation(a);
            editor.SelectTool(Tool.Select);
            editor.SetSelection(new Annotation[0]);
            Pump();
            Check(editor.EffectOutlineCount == 6, "blur, pixelate and highlight areas get an editor outline, arrows don't (" + editor.EffectOutlineCount + " lines)");
            var withOutlines = editor.RenderFinal();
            Save(Render(editor), System.IO.Path.Combine(WorkDir("editor"), "editor-effect-outlines.png"));
            settings.EditorEffectOutlines = false;
            editor.SetSelection(new Annotation[0]);
            Pump();
            Check(editor.EffectOutlineCount == 0, "outlines can be turned off");
            var without = editor.RenderFinal();
            Check(Diff(withOutlines, without) == 0, "outlines are never part of the saved or copied image");
            var px = ReadPixels(withOutlines); int w = withOutlines.PixelWidth;
            var bpx = ReadPixels(before);
            Check(Px(px, w, 40, 80) == Px(bpx, w, 40, 80) || Math.Abs(R(Px(px, w, 40, 80)) - R(Px(bpx, w, 40, 80))) < 40, "the area's edge in the saved image has no line drawn on it");
            settings.EditorEffectOutlines = true;
            for (int i = 0; i < items.Length; i++) editor.Undo();
            editor.SelectTool(Tool.Arrow);
        }

        private static void EditorFit(EditorWindow editor)
        {
            var oldW = editor.Width; var oldH = editor.Height;
            editor.FitToWindow(); Pump();
            Check(editor.FollowsWindow && editor.Zoom <= 1.0001, "fit to window never enlarges past 100% (" + Math.Round(editor.Zoom * 100) + "%)");
            editor.Width = 760; editor.Height = 560; Pump();
            var small = editor.Zoom;
            Check(small < 0.95, "making the editor smaller scales the picture down to fit (" + Math.Round(small * 100) + "%)");
            editor.Width = 1100; editor.Height = 800; Pump();
            Check(editor.Zoom > small, "making it bigger again scales the picture back up (" + Math.Round(editor.Zoom * 100) + "%)");
            editor.Width = 3000; editor.Height = 2000; Pump();
            Check(editor.Zoom <= 1.0001, "a big window still shows the picture at 100% at most");
            editor.ZoomTo(0.5); Pump();
            editor.Width = 800; editor.Height = 600; Pump();
            Check(!editor.FollowsWindow && Math.Abs(editor.Zoom - 0.5) < 0.001, "after zooming by hand the zoom stays put when the window changes");
            editor.FitToWindow(); Pump();
            Check(editor.FollowsWindow, "Fit to window follows the window again");
            editor.Width = oldW; editor.Height = oldH; Pump();
        }
    }
}
