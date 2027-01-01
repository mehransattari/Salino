using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Satino.Areas.Admin.Models;
using Satino.DataLayer;
using Satino.Models;
using Satino.SatinoUtilities;

namespace Satino.Areas.Admin.Controllers
{
    [Area("Admin")]
    [Authorize(Roles = "Admin1")]
    public class SalinoImportController(IWebHostEnvironment env, IHttpClientFactory clients, ILogger<SalinoImportController> log) : SatinoController
    {
        private readonly SatinoContext db = new();
        private static readonly HashSet<string> AllowedHosts = new(StringComparer.OrdinalIgnoreCase) { "salinotbz.ir", "www.salinotbz.ir" };
        private const long MaxImageBytes = 5 * 1024 * 1024;

        // Two runs at the same moment would both create the same products.
        private static readonly SemaphoreSlim Gate = new(1, 1);

        private string DefaultJsonPath => Path.Combine(env.ContentRootPath, "DataLayer", "DemoData", "salinotbz_public_sample.json");

        private ProductEditor Editor => new(db, Server, User.Identity.Name);

        public IActionResult Index()
        {
            ViewBag.Preview = BuildPreview(LoadRecords());
            ViewBag.SourceFile = "salinotbz_public_sample.json";
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Apply(bool downloadImages = false, bool updateChanged = false)
        {
            int imported = 0, updated = 0, skipped = 0, failed = 0, imagesDownloaded = 0, imagesFailed = 0;
            var logs = new List<string>();
            var http = clients.CreateClient("Salino");
            http.Timeout = TimeSpan.FromSeconds(10);

            await Gate.WaitAsync();
            try
            {
                foreach (var row in BuildPreview(LoadRecords()))
                {
                    if (row.Error != null)
                    {
                        failed++;
                        logs.Add($"خطا در کد {row.Code}: {row.Error}");
                        continue;
                    }
                    var form = row.Kind == TransferItem.Changed && !updateChanged ? Editor.Load(row.Form.Id) : row.Form;
                    var photos = new List<IFormFile>();
                    foreach (var url in downloadImages && row.NeedsPhotos ? row.Source.Images : new List<string>())
                    {
                        var (photo, error) = await Download(http, url?.Trim());
                        if (photo != null)
                        {
                            form.Images.Add(new ImageForm { File = photos.Count });
                            photos.Add(photo);
                            imagesDownloaded++;
                            continue;
                        }
                        imagesFailed++;
                        logs.Add($"تصویر کد {row.Code} دریافت نشد: {error}");
                    }
                    if (row.Kind != TransferItem.New && !(row.Kind == TransferItem.Changed && updateChanged) && photos.Count == 0)
                    {
                        skipped++;
                        continue;
                    }

                    var problem = Save(row, form, photos);
                    if (problem != null)
                    {
                        failed++;
                        logs.Add($"خطا در کد {row.Code}: {problem}");
                    }
                    else if (row.Kind == TransferItem.New) imported++;
                    else updated++;
                }
            }
            finally { Gate.Release(); }

            TempData["ImportSummary"] = $"ورود انجام شد: {imported} پیش‌نویس تازه، {updated} محصول به‌روز، {skipped} محصول بدون تغییر ماند، {failed} ناموفق | تصاویر: {imagesDownloaded} دریافت، {imagesFailed} ناموفق.";
            // Kept in a cookie, so only the first lines.
            TempData["ImportLogs"] = string.Join("\n", logs.Take(30));
            return RedirectToAction(nameof(Index));
        }

        private string Save(ImportPreviewRow row, ProductForm form, List<IFormFile> photos)
        {
            try
            {
                // An earlier row of the same file may have made this category already.
                if (form.GroupId == 0)
                    form.GroupId = db.groupProducts.AsNoTracking().ToList().FirstOrDefault(g => ProductTransfer.Same(g.GroupTitle, row.Group))?.Id ?? 0;
                int newGroup = 0;
                if (form.GroupId == 0)
                {
                    var group = new GroupProduct { GroupTitle = row.Group, SortOrder = db.groupProducts.Count() + 1 };
                    db.groupProducts.Add(group);
                    db.SaveChanges();
                    form.GroupId = newGroup = group.Id;
                }
                var result = Editor.Save(form, photos, SetSource(row));
                if (!result.Ok && newGroup > 0) db.groupProducts.Where(g => g.Id == newGroup).ExecuteDelete();
                return result.Ok ? null : result.Message;
            }
            catch (Exception e)
            {
                log.LogError(e, "Salino import of {Code} failed", row.Code);
                return "ذخیره نشد.";
            }
            finally { db.ChangeTracker.Clear(); }
        }

        private static Action<Product> SetSource(ImportPreviewRow row) => product => product.SourceUrl ??= ProductEditor.Clean(row.Source.SourceUrl);

        /// <summary>One photo of the source site; the type is checked by content, not by name.</summary>
        private static async Task<(IFormFile Photo, string Error)> Download(HttpClient http, string url)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || !IsAllowed(uri)) return (null, "نشانی مجاز نیست.");
            try
            {
                using var response = await http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead);
                if (!response.IsSuccessStatusCode) return (null, $"پاسخ {(int)response.StatusCode}");
                if (response.RequestMessage?.RequestUri is { } final && !IsAllowed(final)) return (null, "نشانی مجاز نیست.");
                await using var stream = await response.Content.ReadAsStreamAsync();
                var content = new MemoryStream();
                var buffer = new byte[16384];
                int read;
                while ((read = await stream.ReadAsync(buffer)) > 0)
                {
                    if (content.Length + read > MaxImageBytes) return (null, "حجم بیش از ۵ مگابایت است.");
                    content.Write(buffer, 0, read);
                }
                var photo = new FormFile(content, 0, content.Length, "files", Path.GetFileName(uri.AbsolutePath));
                return CatalogImages.Check(photo) is { } error ? (null, error) : (photo, null);
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException)
            {
                return (null, "سایت مبدأ پاسخ نداد.");
            }
        }

        private static bool IsAllowed(Uri uri) =>
            uri.Scheme == Uri.UriSchemeHttps && AllowedHosts.Contains(uri.Host) && uri.AbsolutePath.StartsWith("/wp-content/uploads/", StringComparison.OrdinalIgnoreCase);

        private List<ImportProductDto> LoadRecords()
        {
            if (!System.IO.File.Exists(DefaultJsonPath)) return new List<ImportProductDto>();
            var json = System.IO.File.ReadAllText(DefaultJsonPath);
            return JsonSerializer.Deserialize<List<ImportProductDto>>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new();
        }

        private List<ImportPreviewRow> BuildPreview(List<ImportProductDto> records)
        {
            var groups = db.groupProducts.Select(g => new { g.Id, g.GroupTitle }).ToList();
            var fabrics = db.FarbicTypes.Select(f => new { f.Id, f.tiltle }).AsEnumerable().Select(f => (f.Id, f.tiltle)).ToList();
            var codes = new HashSet<string>();
            var rows = new List<ImportPreviewRow>();
            foreach (var record in records)
            {
                var row = new ImportPreviewRow
                {
                    Source = record, Code = ProductEditor.Clean(record.Code), Title = ProductEditor.Clean(record.Title), Group = ProductEditor.Clean(record.Group),
                    Collection = record.Collection, VariantCount = record.Variants?.Count ?? 0, ImageCount = record.Images?.Count ?? 0, Warning = record.Warning
                };
                rows.Add(row);
                if (row.Code == null || row.Title == null || row.Group == null) row.Error = "کد، نام یا گروه ندارد.";
                else if (!codes.Add(row.Code)) row.Error = "این کد در فایل دو بار آمده است.";
                else Compare(row, groups.Find(g => ProductTransfer.Same(g.GroupTitle, row.Group))?.Id ?? 0, fabrics);
            }
            return rows;
        }

        /// <summary>The price and the choices of a product follow the source; its texts, photos and stock belong to the shop once it is here.</summary>
        private void Compare(ImportPreviewRow row, int groupId, List<(int Id, string Title)> fabrics)
        {
            var url = ProductEditor.Clean(row.Source.SourceUrl);
            var stored = db.Products.Where(p => p.CodeKala.Trim() == row.Code || (url != null && p.SourceUrl == url))
                .OrderBy(p => p.SourceUrl == url ? 0 : 1).Select(p => new { p.Id, p.SourceUrl }).FirstOrDefault();
            var form = row.Form = stored != null ? Editor.Load(stored.Id) : new ProductForm
            {
                Code = row.Code, Name = row.Title, GroupId = groupId, Collection = row.Collection, Description = row.Source.Description
            };
            row.NeedsPhotos = row.ImageCount > 0 && form.Images.Count == 0 && (stored == null || (url != null && stored.SourceUrl == url));

            var present = form.Variants.ToList();
            foreach (var source in row.Source.Variants ?? new List<ImportVariantDto>())
            {
                var parsed = CompositeAttributeParser.Parse(source.CompositeLabel);
                bool IsThis(VariantForm v) => ProductTransfer.Same(v.Type, source.ProductType) && ProductTransfer.Same(v.Size, parsed.SizeLabel) && ProductTransfer.Same(v.Fabric, parsed.Fabric);
                var title = ProductOffers.Describe(source.ProductType, parsed.SizeLabel, parsed.Fabric, null);
                if (form.Variants.Any(IsThis))
                {
                    foreach (var variant in present.Where(v => IsThis(v) && source.Price > 0 && v.Price != source.Price))
                    {
                        row.Changes.Add($"{title}: از {variant.Price:N0} به {source.Price:N0} تومان");
                        variant.Price = source.Price;
                    }
                    continue;
                }
                var fabric = fabrics.Find(f => ProductTransfer.Same(f.Title, parsed.Fabric));
                if (fabric.Id == 0 && parsed.Fabric != "") row.Changes.Add($"جنس «{parsed.Fabric}» در فهرست جنس‌ها نیست و فقط به‌صورت متن ثبت می‌شود");
                if (stored != null) row.Changes.Add($"تنوع تازه: {title}، {source.Price:N0} تومان");
                form.Variants.Add(new VariantForm
                {
                    Type = source.ProductType, FabricId = fabric.Id == 0 ? null : fabric.Id, Fabric = parsed.Fabric, Size = parsed.SizeLabel, Price = source.Price,
                    Stock = source.InStock ? source.StockQty : 0, Sku = source.Sku, Active = source.Price > 0
                });
            }
            if (stored == null)
            {
                row.Kind = TransferItem.New;
                if (groupId == 0) row.Changes.Add($"دستهٔ «{row.Group}» ساخته می‌شود");
            }
            else row.Kind = row.Changes.Count > 0 ? TransferItem.Changed : TransferItem.Same;
            row.Changes = row.Changes.Distinct().ToList();
            if (row.Kind != TransferItem.Same && form.GroupId > 0) row.Error = Editor.Check(form)?.Message;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) db.Dispose();
            base.Dispose(disposing);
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
            public string Kind { get; set; }
            public List<string> Changes { get; set; } = new();
            public string Error { get; set; }
            public string Warning { get; set; }
            public bool NeedsPhotos { get; set; }
            public ImportProductDto Source { get; set; }
            public ProductForm Form { get; set; }
        }
    }
}
