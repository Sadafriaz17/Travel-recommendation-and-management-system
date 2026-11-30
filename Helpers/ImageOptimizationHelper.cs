using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Web;

namespace TourwebsiteFYP.Helpers
{
    /// <summary>
    /// Built-in .NET System.Drawing image optimizer for uploaded files.
    /// Resizes oversized uploads to maxWidth (default 1200px), compresses JPEGs
    /// at quality 78, and optionally generates a 400px thumbnail alongside the file.
    /// </summary>
    public static class ImageOptimizationHelper
    {
        public static void SaveOptimizedImage(
            HttpPostedFileBase file,
            string physicalDestinationPath,
            int maxWidth = 1200,
            long quality = 78L,
            bool createThumbnail = true)
        {
            if (file == null || file.ContentLength == 0)
                return;

            string dir = Path.GetDirectoryName(physicalDestinationPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            string ext = (Path.GetExtension(physicalDestinationPath) ?? string.Empty).ToLowerInvariant();
            if (ext != ".jpg" && ext != ".jpeg" && ext != ".png")
            {
                file.SaveAs(physicalDestinationPath);
                return;
            }

            try
            {
                if (file.InputStream.CanSeek)
                    file.InputStream.Position = 0;

                using (var srcImage = Image.FromStream(file.InputStream, true, true))
                {
                    FixExifOrientation(srcImage);

                    bool isJpeg = (ext == ".jpg" || ext == ".jpeg");
                    SaveResized(srcImage, physicalDestinationPath, maxWidth, isJpeg, quality);

                    if (createThumbnail)
                    {
                        string fileNameNoExt = Path.GetFileNameWithoutExtension(physicalDestinationPath);
                        string thumbPath = Path.Combine(dir ?? string.Empty, fileNameNoExt + "_thumb" + ext);
                        SaveResized(srcImage, thumbPath, 400, isJpeg, quality);
                    }
                }
            }
            catch
            {
                // Fallback to direct save if System.Drawing cannot decode an unusual image
                if (file.InputStream.CanSeek)
                    file.InputStream.Position = 0;
                file.SaveAs(physicalDestinationPath);
            }
        }

        private static void SaveResized(Image srcImage, string destPath, int maxWidth, bool isJpeg, long quality)
        {
            int targetW = srcImage.Width;
            int targetH = srcImage.Height;

            if (targetW > maxWidth && maxWidth > 0)
            {
                double ratio = (double)maxWidth / targetW;
                targetW = maxWidth;
                targetH = Math.Max(1, (int)Math.Round(targetH * ratio));
            }

            using (var bmp = new Bitmap(targetW, targetH))
            {
                bmp.SetResolution(72, 72);
                using (var g = Graphics.FromImage(bmp))
                {
                    g.CompositingQuality = CompositingQuality.HighQuality;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.SmoothingMode = SmoothingMode.HighQuality;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;

                    if (isJpeg)
                        g.Clear(Color.White);

                    g.DrawImage(srcImage, 0, 0, targetW, targetH);
                }

                if (isJpeg)
                {
                    var jpegCodec = GetEncoder(ImageFormat.Jpeg);
                    if (jpegCodec != null)
                    {
                        using (var encParams = new EncoderParameters(1))
                        {
                            encParams.Param[0] = new EncoderParameter(Encoder.Quality, quality);
                            bmp.Save(destPath, jpegCodec, encParams);
                            return;
                        }
                    }
                    bmp.Save(destPath, ImageFormat.Jpeg);
                }
                else
                {
                    bmp.Save(destPath, ImageFormat.Png);
                }
            }
        }

        private static ImageCodecInfo GetEncoder(ImageFormat format)
        {
            return ImageCodecInfo.GetImageDecoders().FirstOrDefault(c => c.FormatID == format.Guid);
        }

        private static void FixExifOrientation(Image img)
        {
            const int orientationId = 0x0112;
            if (!img.PropertyIdList.Contains(orientationId))
                return;

            var prop = img.GetPropertyItem(orientationId);
            int val = BitConverter.ToUInt16(prop.Value, 0);
            RotateFlipType rot = RotateFlipType.RotateNoneFlipNone;

            switch (val)
            {
                case 2: rot = RotateFlipType.RotateNoneFlipX; break;
                case 3: rot = RotateFlipType.Rotate180FlipNone; break;
                case 4: rot = RotateFlipType.Rotate180FlipX; break;
                case 5: rot = RotateFlipType.Rotate90FlipX; break;
                case 6: rot = RotateFlipType.Rotate90FlipNone; break;
                case 7: rot = RotateFlipType.Rotate270FlipX; break;
                case 8: rot = RotateFlipType.Rotate270FlipNone; break;
            }

            if (rot != RotateFlipType.RotateNoneFlipNone)
            {
                img.RotateFlip(rot);
                img.RemovePropertyItem(orientationId);
            }
        }
    }
}

