using System;
using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace NoCap
{
    internal static class ImageFiles
    {
        public static string DefaultName(string ext) => "NoCap " + DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss") + "." + ext;

        /// <summary>Pictures\NoCap\yyyy-MM\NoCap 2026-12-05 13.45.10.png, never overwriting an existing file.</summary>
        public static string NextCapturePath(AppSettings s, DateTime now)
        {
            string folder = s.EffectiveCaptureFolder;
            if (s.MonthlySubfolders) folder = Path.Combine(folder, now.ToString("yyyy-MM"));
            Directory.CreateDirectory(folder);
            string ext = Extension(s.ImageFormat);
            string stem = "NoCap " + now.ToString("yyyy-MM-dd HH.mm.ss");
            string path = Path.Combine(folder, stem + "." + ext);
            for (int i = 2; File.Exists(path); i++) path = Path.Combine(folder, stem + " (" + i + ")." + ext);
            return path;
        }

        public static string Extension(string format)
        {
            switch ((format ?? "png").ToLowerInvariant())
            {
                case "jpg": case "jpeg": return "jpg";
                case "bmp": return "bmp";
                default: return "png";
            }
        }

        public static void Write(BitmapSource image, string path, int jpegQuality)
        {
            BitmapEncoder encoder;
            switch (Path.GetExtension(path).ToLowerInvariant())
            {
                case ".jpg": case ".jpeg": encoder = new JpegBitmapEncoder { QualityLevel = Math.Max(10, Math.Min(100, jpegQuality)) }; image = Opaque(image); break;
                case ".bmp": encoder = new BmpBitmapEncoder(); image = Opaque(image); break;
                default: encoder = new PngBitmapEncoder(); break;
            }
            encoder.Frames.Add(BitmapFrame.Create(image));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + ".partial";
            using (var fs = File.Create(temp)) encoder.Save(fs);
            if (File.Exists(path)) File.Delete(path);
            File.Move(temp, path);
        }

        private static BitmapSource Opaque(BitmapSource s)
        {
            var f = new FormatConvertedBitmap(s, System.Windows.Media.PixelFormats.Bgr24, null, 0);
            f.Freeze();
            return f;
        }

        public static BitmapSource ToBitmapSource(Bitmap bitmap)
        {
            IntPtr h = bitmap.GetHbitmap();
            try
            {
                var src = Imaging.CreateBitmapSourceFromHBitmap(h, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                // copy into a 96 DPI BGRA buffer so 1 pixel = 1 DIP everywhere in the editor
                var wb = new WriteableBitmap(src.PixelWidth, src.PixelHeight, 96, 96, System.Windows.Media.PixelFormats.Bgr32, null);
                var conv = new FormatConvertedBitmap(src, System.Windows.Media.PixelFormats.Bgr32, null, 0);
                int stride = src.PixelWidth * 4;
                var buf = new byte[stride * src.PixelHeight];
                conv.CopyPixels(buf, stride, 0);
                wb.WritePixels(new Int32Rect(0, 0, src.PixelWidth, src.PixelHeight), buf, stride, 0);
                wb.Freeze();
                return wb;
            }
            finally { Native.DeleteObject(h); }
        }
    }
}
