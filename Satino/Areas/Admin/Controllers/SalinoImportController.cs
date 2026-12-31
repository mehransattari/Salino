using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Satino.DataLayer;
using Satino.Models;

namespace Satino.Areas.Admin.Controllers
{
    [Area("Admin")]
    [Authorize(Roles = "Admin1")]
    public class SalinoImportController(IWebHostEnvironment env) : Controller
    {
        private readonly SatinoContext db = new();
        private static readonly HashSet<string> AllowedHosts = new(StringComparer.OrdinalIgnoreCase) { "salinotbz.ir", "www.salinotbz.ir" };
        private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg", ".png", ".webp" };
        private const long MaxImageBytes = 5 * 1024 * 1024; // 5 MB safety limit

        private string DefaultJsonPath => Path.Combine(env.ContentRootPath, "DataLayer", "DemoData", "salinotbz_public_sample.json");

        public IActionResult Index()
        {
            var records = LoadRecords();
            var preview = BuildPreview(records);
            ViewBag.Preview = preview;
            ViewBag.SourceFile = "salinotbz_public_sample.json";
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Apply(bool downloadImages = true)
        {
            var records = LoadRecords();
            int imported = 0, skipped = 0, variantsAdded = 0, failed = 0;
            int imagesDownloaded = 0, imagesSkipped = 0, imagesFailed = 0;
            var logs = new List<string>();

            var proDir = Path.Combine(env.WebRootPath, "Content", "imgpro");
            var galDir = Path.Combine(env.WebRootPath, "Content", "ImgGallery");
            Directory.CreateDirectory(proDir);
            Directory.CreateDirectory(galDir);

            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };

            foreach (var rec in records)
            {
                try
                {
                    if (string.IsNullOrWhiteSpace(rec.Code) || string.IsNullOrWhiteSpace(rec.Title))
                    {
                        failed++;
                        logs.Add($"ردیف ناقص نادیده گرفته شد: {rec.Title ?? "(بدون نام)"}");
                        continue;
                    }

                    var product = db.Products.FirstOrDefault(p => p.CodeKala == rec.Code || (!string.IsNullOrEmpty(rec.SourceUrl) && p.SourceUrl == rec.SourceUrl));
                    if (product != null)
                    {
                        skipped++;
                        logs.Add($"تکراری (بدون بازنویسی محصول): کد {rec.Code} — {rec.Title}");
                    }
                    else
                    {
                        int groupId = db.groupProducts
                            .Where(g => g.GroupTitle == rec.Group)
                            .Select(g => g.Id)
                            .FirstOrDefault();
                        if (groupId == 0)
                            groupId = db.groupProducts.Select(g => g.Id).FirstOrDefault();
                        if (groupId == 0)
                        {
                            var newG = new GroupProduct { GroupTitle = string.IsNullOrWhiteSpace(rec.Group) ? "روسری" : rec.Group, GroupNotShow = true };
                            db.groupProducts.Add(newG);
                            db.SaveChanges();
                            groupId = newG.Id;
                        }

                        product = new Product
                        {
                            Name = rec.Title.Trim(),
                            CodeKala = rec.Code.Trim(),
                            GroupId = groupId,
                            CollectionName = string.IsNullOrWhiteSpace(rec.Collection) ? null : rec.Collection.Trim(),
                            Description = rec.Description ?? "",
                            SourceUrl = rec.SourceUrl,
                            IsShow = true,
                            CreateDateEnglish = DateTime.Now
                        };
                        db.Products.Add(product);
                        db.SaveChanges();
                        imported++;

                        int sort = 0;
                        foreach (var v in rec.Variants ?? new List<ImportVariantDto>())
                        {
                            var parsed = CompositeAttributeParser.Parse(v.CompositeLabel);
                            var key = $"{rec.Code}|{v.ProductType}|{parsed.Original}";
                            if (db.ProductVariants.Any(x => x.ProductId == product.Id && x.SourceVariationKey == key))
                                continue;

                            db.ProductVariants.Add(new ProductVariant
                            {
                                ProductId = product.Id,
                                Sku = string.IsNullOrWhiteSpace(v.Sku) ? null : v.Sku.Trim(),
                                ProductType = (v.ProductType ?? "").Trim(),
                                CompositeLabel = parsed.Original,
                                FabricName = parsed.Fabric,
                                SizeLabel = parsed.SizeLabel,
                                SizeWidth = parsed.Width,
                                SizeHeight = parsed.Height,
                                SizeUnit = parsed.Unit,
                                Price = Math.Max(0, v.Price),
                                StockQty = v.StockQty,
                                InStock = v.InStock,
                                SortOrder = sort++,
                                IsActive = true,
                                SourceVariationKey = key,
                                UpdatedAt = DateTime.Now
                            });
                            variantsAdded++;
                        }
                        db.SaveChanges();
                        logs.Add($"درج موفق: کد {rec.Code} — {rec.Title} ({rec.Variants?.Count ?? 0} تنوع)");
                    }

                    // Safe, bounded, idempotent image download mapped to ImgMain/Imgdetail + ordered Galleries
                    if (downloadImages && rec.Images != null && rec.Images.Count > 0)
                    {
                        for (int idx = 0; idx < rec.Images.Count; idx++)
                        {
                            var rawUrl = rec.Images[idx]?.Trim();
                            var safeCode = new string((rec.Code ?? "item").Where(char.IsLetterOrDigit).ToArray());
                            if (!Uri.TryCreate(rawUrl, UriKind.Absolute, out var uri) ||
                                uri.Scheme != Uri.UriSchemeHttps ||
                                !AllowedHosts.Contains(uri.Host) ||
                                !uri.AbsolutePath.StartsWith("/wp-content/uploads/", StringComparison.OrdinalIgnoreCase))
                            {
                                imagesFailed++;
                                logs.Add($"تصویر غیرمجاز یا نامعتبر رد شد ({rec.Code}): {rawUrl}");
                                continue;
                            }

                            var ext = Path.GetExtension(uri.AbsolutePath);
                            if (string.IsNullOrEmpty(ext) || !AllowedExtensions.Contains(ext))
                            {
                                imagesFailed++;
                                logs.Add($"پسوند تصویر غیرمجاز ({rec.Code}): {rawUrl}");
                                continue;
                            }

                            var fileName = $"salino-{safeCode}-{idx + 1}{ext.ToLowerInvariant()}";
                            var galPath = Path.Combine(galDir, fileName);
                            var mainPath = Path.Combine(proDir, fileName);

                            bool alreadyOnDisk = System.IO.File.Exists(galPath) && new FileInfo(galPath).Length > 0;
                            if (!alreadyOnDisk)
                            {
                                try
                                {
                                    using var resp = await http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead);
                                    if (!resp.IsSuccessStatusCode)
                                    {
                                        imagesFailed++;
                                        logs.Add($"خطای دانلود ({(int)resp.StatusCode}) در {rec.Code}: {rawUrl}");
                                        continue;
                                    }

                                    var mediaType = resp.Content.Headers.ContentType?.MediaType ?? "";
                                    if (!mediaType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
                                    {
                                        imagesFailed++;
                                        logs.Add($"محتوای غیرتصویری رد شد ({rec.Code}): {mediaType}");
                                        continue;
                                    }

                                    if (resp.Content.Headers.ContentLength.HasValue && resp.Content.Headers.ContentLength.Value > MaxImageBytes)
                                    {
                                        imagesFailed++;
                                        logs.Add($"حجم تصویر بیش از ۵ مگابایت است ({rec.Code}): {rawUrl}");
                                        continue;
                                    }

                                    await using var stream = await resp.Content.ReadAsStreamAsync();
                                    using var ms = new MemoryStream();
                                    var buffer = new byte[16384];
                                    int read;
                                    while ((read = await stream.ReadAsync(buffer)) > 0)
                                    {
                                        if (ms.Length + read > MaxImageBytes)
                                            throw new InvalidOperationException("حجم تصویر از حد مجاز ۵ مگابایت عبور کرد.");
                                        ms.Write(buffer, 0, read);
                                    }

                                    var bytes = ms.ToArray();
                                    await System.IO.File.WriteAllBytesAsync(galPath, bytes);
                                    if (idx == 0)
                                        await System.IO.File.WriteAllBytesAsync(mainPath, bytes);
                                    imagesDownloaded++;
                                }
                                catch (Exception imgEx)
                                {
                                    imagesFailed++;
                                    logs.Add($"خطا در دریافت تصویر {rec.Code} (#{idx + 1}): {imgEx.Message}");
                                    continue;
                                }
                            }
                            else
                            {
                                imagesSkipped++;
                            }

                            // Assign first image as ImgMain/Imgdetail only if product does not already have one
                            if (idx == 0)
                            {
                                if (string.IsNullOrWhiteSpace(product.ImgMain)) product.ImgMain = fileName;
                                if (string.IsNullOrWhiteSpace(product.Imgdetail)) product.Imgdetail = fileName;
                                if (!System.IO.File.Exists(mainPath) && System.IO.File.Exists(galPath))
                                    System.IO.File.Copy(galPath, mainPath, overwrite: false);
                                db.SaveChanges();
                            }

                            // Attach to Galleries idempotently with deterministic SortOrder
                            if (!db.Galleries.Any(g => g.ProductId == product.Id && g.ImgPath == fileName))
                            {
                                db.Galleries.Add(new Gallery
                                {
                                    ProductId = product.Id,
                                    ImgPath = fileName,
                                    SortOrder = idx + 1
                                });
                                db.SaveChanges();
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    failed++;
                    logs.Add($"خطا در کد {rec.Code}: {ex.Message}");
                }
            }

            TempData["ImportSummary"] = $"ورود انجام شد: {imported} محصول جدید، {variantsAdded} تنوع، {skipped} محصول تکراری (رد شده)، {failed} ناموفق | تصاویر: {imagesDownloaded} دانلود، {imagesSkipped} تکراری، {imagesFailed} ناموفق.";
            TempData["ImportLogs"] = string.Join("\n", logs);
            return RedirectToAction(nameof(Index));
        }

        private List<ImportProductDto> LoadRecords()
        {
            if (!System.IO.File.Exists(DefaultJsonPath)) return new List<ImportProductDto>();
            var json = System.IO.File.ReadAllText(DefaultJsonPath);
            return JsonSerializer.Deserialize<List<ImportProductDto>>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new();
        }

        private List<ImportPreviewRow> BuildPreview(List<ImportProductDto> records)
        {
            var rows = new List<ImportPreviewRow>();
            foreach (var r in records)
            {
                bool exists = db.Products.Any(p => p.CodeKala == r.Code || (!string.IsNullOrEmpty(r.SourceUrl) && p.SourceUrl == r.SourceUrl));
                rows.Add(new ImportPreviewRow
                {
                    Code = r.Code,
                    Title = r.Title,
                    Group = r.Group,
                    Collection = r.Collection,
                    VariantCount = r.Variants?.Count ?? 0,
                    ImageCount = r.Images?.Count ?? 0,
                    Exists = exists,
                    Warning = r.Warning
                });
            }
            return rows;
        }

        public class ImportProductDto
        {
            public string Code { get; set; }
            public string Title { get; set; }
            public string Group { get; set; }
            public string Collection { get; set; }
            public string SourceUrl { get; set; }
            public string Description { get; set; }
            public bool InStock { get; set; }
            public List<string> Images { get; set; }
            public string Warning { get; set; }
            public List<ImportVariantDto> Variants { get; set; }
        }

        public class ImportVariantDto
        {
            public string ProductType { get; set; }
            public string CompositeLabel { get; set; }
            public long Price { get; set; }
            public bool InStock { get; set; }
            public int? StockQty { get; set; }
            public string Sku { get; set; }
        }

        public class ImportPreviewRow
        {
            public string Code { get; set; }
            public string Title { get; set; }
            public string Group { get; set; }
            public string Collection { get; set; }
            public int VariantCount { get; set; }
            public int ImageCount { get; set; }
            public bool Exists { get; set; }
            public string Warning { get; set; }
        }
    }
}
