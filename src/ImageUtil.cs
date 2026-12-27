using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Media.Imaging;

namespace LightPPT
{
    /// <summary>
    /// Image decoding, validation and format normalization.
    /// </summary>
    public static class ImageUtil
    {
        private static readonly ConditionalWeakTable<byte[], BitmapSource> Cache =
            new ConditionalWeakTable<byte[], BitmapSource>();
        private static readonly object CacheLock = new object();

        /// <summary>
        /// Validates image bytes and guarantees that the result can be written to a PPTX.
        /// PNG / JPEG / GIF / BMP keep their original bytes; other WPF-decodable formats
        /// (TIFF, ICO, ...) are converted to PNG.
        /// </summary>
        public static bool TryNormalize(byte[] input, out byte[] output, out string ext,
            out int pixelWidth, out int pixelHeight)
        {
            output = null;
            ext = "";
            pixelWidth = 0;
            pixelHeight = 0;
            if (input == null || input.Length < 8) return false;

            try
            {
                string detected = DetectFormat(input);
                BitmapDecoder decoder;
                using (MemoryStream ms = new MemoryStream(input, false))
                {
                    decoder = BitmapDecoder.Create(ms, BitmapCreateOptions.PreservePixelFormat,
                        BitmapCacheOption.OnLoad);
                }
                if (decoder.Frames.Count == 0) return false;
                BitmapFrame frame = decoder.Frames[0];
                pixelWidth = frame.PixelWidth;
                pixelHeight = frame.PixelHeight;
                if (pixelWidth <= 0 || pixelHeight <= 0) return false;

                if (detected == "png" || detected == "jpg" || detected == "gif" || detected == "bmp")
                {
                    ext = detected;
                    output = input;
                    return true;
                }

                PngBitmapEncoder encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(frame));
                using (MemoryStream png = new MemoryStream())
                {
                    encoder.Save(png);
                    output = png.ToArray();
                }
                ext = "png";
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static string DetectFormat(byte[] data)
        {
            if (data == null || data.Length < 4) return "";
            if (data.Length >= 8 && data[0] == 0x89 && data[1] == 0x50 && data[2] == 0x4E && data[3] == 0x47)
                return "png";
            if (data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF)
                return "jpg";
            if (data[0] == 0x47 && data[1] == 0x49 && data[2] == 0x46)
                return "gif";
            if (data[0] == 0x42 && data[1] == 0x4D)
                return "bmp";
            if ((data[0] == 0x49 && data[1] == 0x49 && data[2] == 0x2A && data[3] == 0x00) ||
                (data[0] == 0x4D && data[1] == 0x4D && data[2] == 0x00 && data[3] == 0x2A))
                return "tif";
            if (data[0] == 0x00 && data[1] == 0x00 && data[2] == 0x01 && data[3] == 0x00)
                return "ico";
            return "";
        }

        public static BitmapSource GetBitmap(byte[] data)
        {
            if (data == null || data.Length == 0) return null;
            lock (CacheLock)
            {
                BitmapSource cached;
                if (Cache.TryGetValue(data, out cached)) return cached;
            }

            BitmapSource result = Decode(data);
            if (result != null)
            {
                lock (CacheLock)
                {
                    BitmapSource cached;
                    if (Cache.TryGetValue(data, out cached)) return cached;
                    Cache.Add(data, result);
                }
            }
            return result;
        }

        private static BitmapSource Decode(byte[] data)
        {
            try
            {
                using (MemoryStream ms = new MemoryStream(data, false))
                {
                    BitmapDecoder decoder = BitmapDecoder.Create(ms,
                        BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                    if (decoder.Frames.Count == 0) return null;
                    BitmapFrame frame = decoder.Frames[0];
                    int maxDim = Math.Max(frame.PixelWidth, frame.PixelHeight);
                    if (maxDim <= 2200)
                    {
                        if (frame.CanFreeze) frame.Freeze();
                        return frame;
                    }

                    // Keep memory use reasonable for very large photos. The original
                    // bytes are still used when the presentation is saved.
                    BitmapImage scaled = new BitmapImage();
                    scaled.BeginInit();
                    scaled.CacheOption = BitmapCacheOption.OnLoad;
                    scaled.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                    scaled.DecodePixelWidth = Math.Max(1, (int)Math.Round(
                        frame.PixelWidth * 2200.0 / maxDim));
                    using (MemoryStream src = new MemoryStream(data, false))
                    {
                        scaled.StreamSource = src;
                        scaled.EndInit();
                    }
                    if (scaled.CanFreeze) scaled.Freeze();
                    return scaled;
                }
            }
            catch
            {
                return null;
            }
        }
    }
}
