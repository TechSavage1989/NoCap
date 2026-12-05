using System;
using System.Collections.Generic;
using System.Windows;
using NoCap.Editor;
using NoCap.Library;
using NoCap.Text;

namespace NoCap
{
    /// <summary>Library and text recognition: grab text, smart redact, the library window and its capture hooks.</summary>
    internal sealed partial class NoCapApp
    {
        partial void InitLibrary()
        {
            TextRecognizer.PreferredLanguage = () => Settings?.OcrLanguage ?? "";
            ActionHandlers[CaptureAction.OpenLibrary] = () => LibraryWindow.ShowFor(this);

            // Windows 10+ with an OCR language only; on Windows 7/8.1 these stay unset and every text feature is hidden.
            if (TextRecognizer.IsAvailable)
            {
                ActionHandlers[CaptureAction.GrabText] = () => GrabTextAction.Run(this);
                EditorExtensions.GrabText = image => TextRecognizer.GrabTextAsync(image, Settings.GrabTextKeepLineBreaks);
                EditorExtensions.SmartRedact = async image =>
                {
                    var result = await TextRecognizer.RecognizeAsync(image);
                    return (IList<Rect>)SmartRedactor.FindRects(result, 3, image.PixelWidth, image.PixelHeight);
                };
            }
            else Log.Info("Text recognition off: " + TextRecognizer.UnavailableReason);

            CapturePipeline.Captured += (path, info) => LibraryService.Record(path, info, Settings.EffectiveCaptureFolder, lookUpWindow: true);
            EditorExtensions.Saved += (path, info) => LibraryService.Record(path, info, Settings.EffectiveCaptureFolder, lookUpWindow: false);
            LibraryService.OpenProject = path =>
            {
                if (!Editor.ProjectFile.IsProject(path)) return false;
                Editor.EditorWindow.OpenPath(path, Settings, SaveSettingsSoon);
                return true;
            };
            Exit += (s, e) => LibraryService.Flush();
        }
    }
}
