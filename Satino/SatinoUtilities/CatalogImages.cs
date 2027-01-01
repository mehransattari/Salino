using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Satino.DataLayer;
using Satino.Models;

namespace Satino.SatinoUtilities
{
    /// <summary>
    /// Image files of the catalog. Replace() stores an upload that passed Check() and marks the old file; Commit() saves
    /// the database first, so a failed save leaves no new file and an old file goes only when no row uses it any more.
    /// </summary>
    public sealed class CatalogImages(SatinoContext db, ServerUtility server)
    {
        public const string ProductFolder = "imgpro";
        public const string GalleryFolder = "ImgGallery";
        public const string GroupFolder = "imggroup";

        private const long MaxBytes = 5 * 1024 * 1024;

        private readonly List<string> _added = new();
        private readonly HashSet<(string Folder, string Name)> _removed = new();

        /// <summary>The Persian error of an upload, or null when it is fine or no file was sent.</summary>
        public static string Check(IFormFile file)
        {
            if (file == null) return null;
            if (file.Length > MaxBytes) return "حجم تصویر باید حداکثر ۵ مگابایت باشد.";
            return Extension(Read(file)) == null ? "فقط تصویر سالم JPG، PNG یا WebP پذیرفته می‌شود." : null;
        }

        /// <summary>Returns the name to store: the current one when no file was sent.</summary>
        public string Replace(IFormFile file, string current, string folder, string prefix)
        {
            if (file == null) return current;
            var content = Read(file);
            var name = $"{prefix}-{Guid.NewGuid():N}" +
                (Extension(content) ?? throw new InvalidOperationException("The upload was not checked."));
            Add(folder, name, content);
            Remove(folder, current);
            return name;
        }

        /// <summary>Marks a file; Commit() deletes it when it is no longer used.</summary>
        public void Remove(string folder, string name)
        {
            if (!string.IsNullOrWhiteSpace(name) && Path.GetFileName(name) == name) _removed.Add((folder, name));
        }

        public void Commit(Action save = null)
        {
            try
            {
                if (save == null) db.SaveChanges();
                else save();
            }
            catch
            {
                _added.ForEach(TryDelete);
                throw;
            }
            foreach (var (folder, name) in _removed)
                if (!IsUsed(folder, name)) TryDelete(PathOf(folder, name));
        }

        // The main photo of a product and its gallery row share one name, each in its own folder.
        private bool IsUsed(string folder, string name) => folder switch
        {
            ProductFolder => db.Products.Any(p => p.ImgMain == name || p.ImgMainMob == name || p.Imgdetail == name || p.ImgdetailMob == name) ||
                             db.ProductVariants.Any(v => v.ImagePath == name || v.ImagePath.EndsWith("/" + name)),
            GalleryFolder => db.Galleries.Any(g => g.ImgPath == name),
            _ => db.groupProducts.Any(g => g.imagepath == name)
        };

        public bool Exists(string folder, string name) =>
            !string.IsNullOrWhiteSpace(name) && Path.GetFileName(name) == name && File.Exists(PathOf(folder, name));

        /// <summary>Copies the present main photo into the gallery folder, for products made before the gallery held it.</summary>
        public void CopyMainToGallery(string name)
        {
            if (!Exists(GalleryFolder, name)) Add(GalleryFolder, name, File.ReadAllBytes(PathOf(ProductFolder, name)));
        }

        /// <summary>Makes a gallery photo the main one: the full size and two smaller copies for lists and phones.</summary>
        public void SetMain(Product product, string galleryName)
        {
            var old = new[] { product.Imgdetail, product.ImgdetailMob, product.ImgMain, product.ImgMainMob };
            if (galleryName == null)
            {
                product.Imgdetail = product.ImgdetailMob = product.ImgMain = product.ImgMainMob = null;
            }
            else
            {
                var content = File.ReadAllBytes(PathOf(GalleryFolder, galleryName));
                if (!Exists(ProductFolder, galleryName)) Add(ProductFolder, galleryName, content);
                product.Imgdetail = galleryName;
                product.ImgMain = product.ImgdetailMob = Smaller(galleryName, content, "m", 720);
                product.ImgMainMob = Smaller(galleryName, content, "s", 240);
            }
            foreach (var name in old) Remove(ProductFolder, name);
        }

        private string Smaller(string name, byte[] content, string prefix, int side)
        {
            var small = Resize(content, side);
            if (small == null) return name;
            var smallName = $"{prefix}-{Path.GetFileNameWithoutExtension(name)}.jpg";
            if (!Exists(ProductFolder, smallName)) Add(ProductFolder, smallName, small);
            return smallName;
        }

        /// <summary>A JPEG that fits in a square; null when the photo is small already or this host cannot decode it (WebP).</summary>
        private static byte[] Resize(byte[] content, int side)
        {
            const int orientation = 0x0112;
            try
            {
                using var source = Image.FromStream(new MemoryStream(content));
                // Phones store a turned photo with a note; the smaller copy loses the note, so it is turned for real.
                if (source.PropertyIdList.Contains(orientation))
                    source.RotateFlip(BitConverter.ToUInt16(source.GetPropertyItem(orientation)!.Value!) switch
                    {
                        3 => RotateFlipType.Rotate180FlipNone,
                        6 => RotateFlipType.Rotate90FlipNone,
                        8 => RotateFlipType.Rotate270FlipNone,
                        _ => RotateFlipType.RotateNoneFlipNone
                    });
                var scale = (double)side / Math.Max(source.Width, source.Height);
                if (scale >= 1) return null;
                using var target = new Bitmap(Math.Max(1, (int)(source.Width * scale)), Math.Max(1, (int)(source.Height * scale)));
                using (var canvas = Graphics.FromImage(target))
                {
                    canvas.Clear(System.Drawing.Color.White);
                    canvas.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    canvas.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    canvas.DrawImage(source, 0, 0, target.Width, target.Height);
                }
                using var output = new MemoryStream();
                using var quality = new EncoderParameters(1) { Param = { [0] = new EncoderParameter(Encoder.Quality, 86L) } };
                target.Save(output, ImageCodecInfo.GetImageEncoders().First(e => e.FormatID == ImageFormat.Jpeg.Guid), quality);
                return output.ToArray();
            }
            catch
            {
                return null;
            }
        }

        private void Add(string folder, string name, byte[] content)
        {
            var path = PathOf(folder, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            _added.Add(path);
            File.WriteAllBytes(path, content);
        }

        private string PathOf(string folder, string name) => server.MapPath($"~/Content/{folder}/{name}");

        private static void TryDelete(string path)
        {
            try { File.Delete(path); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // a locked file must not fail a saved change
        }

        private static byte[] Read(IFormFile file)
        {
            using var content = new MemoryStream();
            file.CopyTo(content);
            return content.ToArray();
        }

        /// <summary>The extension of the real content, or null when it is not an accepted image. The sent name is ignored.</summary>
        private static string Extension(byte[] content)
        {
            ReadOnlySpan<byte> bytes = content;
            if (bytes.StartsWith(new byte[] { 0xFF, 0xD8, 0xFF })) return Decodes(content) ? ".jpg" : null;
            if (bytes.StartsWith(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A })) return Decodes(content) ? ".png" : null;
            return IsWebP(bytes) ? ".webp" : null;
        }

        private static bool Decodes(byte[] content)
        {
            try
            {
                using var image = System.Drawing.Image.FromStream(new MemoryStream(content));
                return true;
            }
            catch (Exception e) when (e is TypeInitializationException or DllNotFoundException or PlatformNotSupportedException)
            {
                return true; // no GDI+ on this host: the signature is all we can check
            }
            catch
            {
                return false;
            }
        }

        // GDI+ cannot decode WebP everywhere, so its container and first chunk are checked instead.
        private static bool IsWebP(ReadOnlySpan<byte> bytes)
        {
            if (bytes.Length < 30 || !bytes.StartsWith("RIFF"u8) || !bytes[8..].StartsWith("WEBP"u8) ||
                BitConverter.ToUInt32(bytes[4..]) + 8L > bytes.Length) return false;
            var chunk = bytes[12..];
            return chunk.StartsWith("VP8X"u8) ||
                (chunk.StartsWith("VP8L"u8) && bytes[20] == 0x2F) ||
                (chunk.StartsWith("VP8 "u8) && bytes[23..].StartsWith(new byte[] { 0x9D, 0x01, 0x2A }));
        }
    }
}
