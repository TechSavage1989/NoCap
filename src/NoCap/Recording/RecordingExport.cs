using System;
using System.IO;
using System.Threading;

namespace NoCap.Recording
{
    /// <summary>
    /// Saving edited recordings: MP4 re-encoded through the source reader and sink writer with the trim plan applied,
    /// MP4 exported as GIF, and GIF encoded from the kept frames. Every method writes a temporary file next to the
    /// destination and moves it into place only when complete. Run these on a background (MTA) thread.
    /// </summary>
    internal static class RecordingExport
    {
        public static void TrimMp4(string source, string dest, TrimPlan plan, int bitrate, IProgress<double> progress, CancellationToken ct)
        {
            string temp = TempBeside(dest, ".mp4");
            try
            {
                using (var reader = new Mp4Reader(source))
                {
                    if (!reader.HasVideo) throw new InvalidDataException("The recording has no video.");
                    int w = reader.Width & ~1, h = reader.Height & ~1;
                    int fps = Math.Max(1, (int)Math.Round(reader.Fps));
                    var writer = new Mp4Writer(temp, w, h, fps, bitrate, reader.HasAudio);
                    try
                    {
                        long lastVideo = -1;
                        bool any = false;
                        long frameLength = 10_000_000L / fps;
                        DecodedSample s;
                        while ((s = reader.ReadNext()) != null)
                        {
                            ct.ThrowIfCancellationRequested();
                            if (plan.Duration > 0) progress?.Report(Math.Min(1, (double)s.Time / plan.Duration));
                            if (s.Kind == MediaSampleKind.Video)
                            {
                                long a = s.Time, b = s.Time + (s.Duration > 0 ? s.Duration : frameLength);
                                byte[] frame = reader.Width == w && reader.Height == h ? s.Bgra : Crop(s.Bgra, reader.Width, w, h);
                                foreach (var k in plan.Kept)
                                {
                                    long s0 = Math.Max(a, k.Start), e0 = Math.Min(b, k.End);
                                    if (e0 <= s0) continue;
                                    long t = plan.Map(s0);
                                    if (t <= lastVideo) continue;
                                    writer.WriteVideo(frame, t, e0 - s0);
                                    lastVideo = t;
                                    any = true;
                                }
                            }
                            else if (s.Kind == MediaSampleKind.Audio && writer.HasAudio)
                            {
                                foreach (var piece in plan.SplitAudio(s.Time, s.AudioFrames, Mp4Writer.AudioRate))
                                {
                                    var pcm = new short[piece.Item2 * 2];
                                    Array.Copy(s.Pcm, piece.Item1 * 2, pcm, 0, pcm.Length);
                                    writer.WriteAudio(pcm, piece.Item2, piece.Item3, piece.Item2 * 10_000_000L / Mp4Writer.AudioRate);
                                }
                            }
                        }
                        if (!any) throw new InvalidOperationException("Nothing is left to save: every part of the recording was cut.");
                        writer.Finish();
                    }
                    finally { writer.Dispose(); }
                }
                MoveInto(temp, dest);
                progress?.Report(1);
            }
            catch { TryDelete(temp); throw; }
        }

        public static void Mp4ToGif(string source, string dest, TrimPlan plan, int gifFps, int maxWidth, bool dither, IProgress<double> progress, CancellationToken ct)
        {
            string temp = TempBeside(dest, ".gif");
            try
            {
                using (var reader = new Mp4Reader(source, decodeVideo: true, decodeAudio: false))
                {
                    GifSize(reader.Width, reader.Height, maxWidth, out int gw, out int gh);
                    long step = 10_000_000L / Math.Max(1, gifFps);
                    using (var fs = File.Create(temp))
                    {
                        var gif = new GifEncoder(fs, gw, gh, new GifEncoderOptions { Dither = dither });
                        long frameLength = 10_000_000L / Math.Max(1, (int)Math.Round(reader.Fps));
                        DecodedSample s;
                        while ((s = reader.ReadNext()) != null)
                        {
                            ct.ThrowIfCancellationRequested();
                            if (s.Kind != MediaSampleKind.Video) continue;
                            if (plan.Duration > 0) progress?.Report(Math.Min(1, (double)s.Time / plan.Duration));
                            long a = s.Time, b = s.Time + (s.Duration > 0 ? s.Duration : frameLength);
                            uint[] pixels = null;
                            foreach (var k in plan.Kept)
                            {
                                long s0 = Math.Max(a, k.Start), e0 = Math.Min(b, k.End);
                                if (e0 <= s0) continue;
                                long o0 = plan.Map(s0), o1 = o0 + (e0 - s0);
                                long ticks = CeilDiv(o1, step) - CeilDiv(o0, step); // output ticks inside [o0, o1)
                                if (ticks <= 0) continue;
                                if (pixels == null) pixels = GifFrameStore.ToPixels(Scale(s.Bgra, reader.Width, reader.Height, gw, gh));
                                gif.AddFrame(pixels, ticks * step / 10_000.0);
                            }
                        }
                        try { gif.Finish(); }
                        catch (InvalidOperationException) { throw new InvalidOperationException("Nothing is left to save: every part of the recording was cut."); }
                    }
                }
                MoveInto(temp, dest);
                progress?.Report(1);
            }
            catch { TryDelete(temp); throw; }
        }

        public static void StoreToGif(GifFrameStore store, string dest, TrimPlan plan, bool dither, IProgress<double> progress, CancellationToken ct)
        {
            string temp = TempBeside(dest, ".gif");
            try
            {
                var frames = plan.MapFrames(store.Times, store.EndTime);
                if (frames.Count == 0) throw new InvalidOperationException("Nothing is left to save: every part of the recording was cut.");
                using (var fs = File.Create(temp))
                {
                    var gif = new GifEncoder(fs, store.Width, store.Height, new GifEncoderOptions { Dither = dither });
                    for (int i = 0; i < frames.Count; i++)
                    {
                        ct.ThrowIfCancellationRequested();
                        gif.AddFrame(store.ReadPixels(frames[i].Key), frames[i].Value / 10_000.0);
                        progress?.Report((i + 1.0) / frames.Count);
                    }
                    gif.Finish();
                }
                MoveInto(temp, dest);
            }
            catch { TryDelete(temp); throw; }
        }

        private static long CeilDiv(long a, long b) => a <= 0 ? -((-a) / b) : (a + b - 1) / b;

        /// <summary>GIF size within <paramref name="maxWidth"/> (0 = no limit), keeping the aspect ratio.</summary>
        public static void GifSize(int w, int h, int maxWidth, out int gw, out int gh)
        {
            if (maxWidth > 0 && w > maxWidth)
            {
                gw = maxWidth;
                gh = Math.Max(1, (int)Math.Round(h * (double)maxWidth / w));
            }
            else { gw = w; gh = h; }
        }

        /// <summary>Area-average downscale (plain copy when the size is the same).</summary>
        public static byte[] Scale(byte[] src, int w, int h, int nw, int nh)
        {
            if (nw == w && nh == h) return src;
            var dst = new byte[nw * nh * 4];
            for (int y = 0; y < nh; y++)
            {
                int sy0 = (int)((long)y * h / nh), sy1 = Math.Max(sy0 + 1, (int)((long)(y + 1) * h / nh));
                for (int x = 0; x < nw; x++)
                {
                    int sx0 = (int)((long)x * w / nw), sx1 = Math.Max(sx0 + 1, (int)((long)(x + 1) * w / nw));
                    int b = 0, g = 0, r = 0, n = 0;
                    for (int sy = sy0; sy < sy1 && sy < h; sy++)
                    {
                        int row = sy * w * 4;
                        for (int sx = sx0; sx < sx1 && sx < w; sx++)
                        {
                            int i = row + sx * 4;
                            b += src[i]; g += src[i + 1]; r += src[i + 2]; n++;
                        }
                    }
                    int d = (y * nw + x) * 4;
                    dst[d] = (byte)(b / n); dst[d + 1] = (byte)(g / n); dst[d + 2] = (byte)(r / n); dst[d + 3] = 255;
                }
            }
            return dst;
        }

        private static byte[] Crop(byte[] src, int srcWidth, int w, int h)
        {
            var dst = new byte[w * h * 4];
            for (int y = 0; y < h; y++) Buffer.BlockCopy(src, y * srcWidth * 4, dst, y * w * 4, w * 4);
            return dst;
        }

        private static string TempBeside(string dest, string ext)
        {
            string dir = Path.GetDirectoryName(Path.GetFullPath(dest));
            Directory.CreateDirectory(dir);
            // Media Foundation picks the container from the extension, so it must stay last
            return Path.Combine(dir, "." + Path.GetFileNameWithoutExtension(dest) + "." + Guid.NewGuid().ToString("N").Substring(0, 6) + ".partial" + ext);
        }

        public static void MoveInto(string temp, string dest)
        {
            if (File.Exists(dest)) File.Delete(dest);
            File.Move(temp, dest);
        }

        public static void TryDelete(string path)
        {
            try { if (path != null && File.Exists(path)) File.Delete(path); } catch { }
        }
    }
}
