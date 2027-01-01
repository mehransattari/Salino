using System.Text.Json;
using Satino.Areas.Admin.Models;
using Satino.DataLayer;
using Satino.Models;
using Satino.SatinoUtilities;

namespace Satino.Areas.Admin.Controllers
{
    [Area("Admin")]
    [Authorize(Roles = "Admin1")]
    [AutoValidateAntiforgeryToken]
    public class ProductsController : SatinoController
    {
        private const int PageSize = 20;

        private readonly SatinoContext db = new();

        private ProductEditor Editor => new(db, Server, User.Identity.Name);

        // ---------- List ----------

        public ActionResult Index(ProductFilter filter)
        {
            var all = db.Products.AsNoTracking();
            var counts = all.GroupBy(p => p.ArchivedAt != null ? "archived" : p.IsShow ? "published" : "draft")
                .Select(g => new { g.Key, Count = g.Count() }).ToDictionary(g => g.Key, g => g.Count);
            var rows = Filter(all, filter);
            var total = rows.Count();
            var page = Math.Clamp(filter.Page, 1, Math.Max(1, (total + PageSize - 1) / PageSize));
            var items = rows.OrderByDescending(p => p.CreateDateEnglish).ThenByDescending(p => p.Id).Skip((page - 1) * PageSize).Take(PageSize)
                .Select(p => new ProductRow
                {
                    Id = p.Id, Name = p.Name, Code = p.CodeKala, Group = p.GroupProduct.GroupTitle, Image = p.ImgMainMob ?? p.ImgMain ?? p.Imgdetail,
                    IsShow = p.IsShow, Archived = p.ArchivedAt != null
                }).ToList();
            FillPrices(items);

            ViewBag.Filter = filter;
            ViewBag.Counts = counts;
            ViewBag.Groups = db.groupProducts.AsNoTracking().OrderBy(g => g.SortOrder).ThenBy(g => g.GroupTitle).ToList();
            ViewBag.Occasions = db.Monasebats.AsNoTracking().OrderBy(m => m.MonasebatTitle).ToList();
            return View(new StaticPagedList<ProductRow>(items, page, PageSize, total));
        }

        private IQueryable<Product> Filter(IQueryable<Product> rows, ProductFilter filter)
        {
            rows = filter.Status switch
            {
                "archived" => rows.Where(p => p.ArchivedAt != null),
                "published" => rows.Where(p => p.ArchivedAt == null && p.IsShow),
                "draft" => rows.Where(p => p.ArchivedAt == null && !p.IsShow),
                _ => rows.Where(p => p.ArchivedAt == null)
            };
            if (filter.GroupId is { } group) rows = rows.Where(p => p.GroupId == group);
            if (filter.OccasionId is { } occasion) rows = rows.Where(p => db.MonasebatProducts.Any(m => m.ProductId == p.Id && m.MonasebatId == occasion));
            if (ProductEditor.Clean(filter.Search) is { } term)
                rows = rows.Where(p => p.Name.Contains(term) || p.CodeKala.Contains(term) ||
                    db.ProductVariants.Any(v => v.ProductId == p.Id && v.ArchivedAt == null && v.Sku.Contains(term)));

            var offers = ProductOffers.All(db, drafts: true);
            rows = filter.Stock switch
            {
                "in" => rows.Where(p => offers.Any(o => o.ProductId == p.Id)),
                "out" => rows.Where(p => !offers.Any(o => o.ProductId == p.Id)),
                "low" => rows.Where(p => db.ProductVariants.Any(v => v.ProductId == p.Id && v.ArchivedAt == null && v.IsActive && v.InStock &&
                    v.StockQty > 0 && v.StockQty <= (v.LowStockThreshold ?? Stock.Low))),
                _ => rows
            };
            return filter.Missing switch
            {
                "image" => rows.Where(p => (p.ImgMain ?? "") == "" && (p.Imgdetail ?? "") == ""),
                "price" => rows.Where(p => db.ProductVariants.Any(v => v.ProductId == p.Id)
                    ? !db.ProductVariants.Any(v => v.ProductId == p.Id && v.ArchivedAt == null && v.IsActive && v.Price > 0)
                    : !db.FarbicTypeProducts.Any(f => f.ProductId == p.Id && f.FarbicTypes.IsShow && f.FarbicTypes.PriceMain > 0)),
                _ => rows
            };
        }

        /// <summary>Two queries for the whole page, however many products it shows.</summary>
        private void FillPrices(List<ProductRow> items)
        {
            var ids = items.Select(p => p.Id).ToList();
            var offers = ProductOffers.All(db, drafts: true).Where(o => ids.Contains(o.ProductId))
                .Select(o => new { o.ProductId, o.Price, o.Stock }).ToLookup(o => o.ProductId);
            var variants = db.ProductVariants.AsNoTracking().Where(v => ids.Contains(v.ProductId) && v.ArchivedAt == null)
                .Select(v => new { v.ProductId, v.Price, v.IsActive }).ToLookup(v => v.ProductId);
            foreach (var item in items)
            {
                var onSale = offers[item.Id].ToList();
                // Sold out: the price is still worth showing.
                var prices = onSale.Count > 0 ? onSale.Select(o => o.Price).ToList()
                    : variants[item.Id].Where(v => v.IsActive && v.Price > 0).Select(v => v.Price).ToList();
                item.VariantCount = variants[item.Id].Count();
                item.Buyable = onSale.Count > 0;
                item.MinPrice = prices.DefaultIfEmpty().Min();
                item.MaxPrice = prices.DefaultIfEmpty().Max();
                item.Unlimited = onSale.Any(o => o.Stock == null);
                item.Stock = onSale.Sum(o => o.Stock ?? 0);
            }
        }

        /// <summary>One product for the quick edit window.</summary>
        public ActionResult Quick(int id)
        {
            var product = db.Products.AsNoTracking().FirstOrDefault(p => p.Id == id);
            if (product == null) return Answer(SaveResult.Fail("این محصول دیگر وجود ندارد."));
            var colors = db.Colors.ToDictionary(c => c.Id, c => c.color);
            return CamelJson(new
            {
                Product = new QuickForm { Id = id, Name = product.Name, Code = product.CodeKala, GroupId = product.GroupId, Publish = product.IsShow },
                Archived = product.ArchivedAt != null,
                Variants = Editor.Variants(id).Select(v => new
                {
                    Row = v,
                    Title = ProductOffers.Describe(v.Type, v.Size, v.Fabric, v.ColorId is { } color ? colors.GetValueOrDefault(color) : null)
                })
            });
        }

        [HttpPost]
        public ActionResult QuickSave([FromBody] QuickForm form)
        {
            var product = form == null ? null : db.Products.Find(form.Id);
            if (product == null) return Answer(SaveResult.Fail("این محصول دیگر وجود ندارد."));
            string name = ProductEditor.Clean(form.Name), code = ProductEditor.Clean(form.Code);
            if (name == null || name.Length > 100 || code?.Length > 100) return Answer(SaveResult.Fail("نام لازم است؛ نام و کد حداکثر ۱۰۰ نویسه‌اند."));
            if (code != null && code != product.CodeKala?.Trim() && db.Products.Any(p => p.Id != product.Id && p.CodeKala.Trim() == code))
                return Answer(SaveResult.Fail("این کد برای محصول دیگری ثبت شده است."));
            if (!db.groupProducts.Any(g => g.Id == form.GroupId)) return Answer(SaveResult.Fail("دستهٔ محصول را انتخاب کنید."));

            var editor = Editor;
            if (editor.SetPrices(product.Id, form.Variants ?? new()) is { } error) return Answer(error);
            product.Name = name;
            product.CodeKala = code;
            product.GroupId = form.GroupId;
            product.UpdatedAt = DateTime.Now;
            var publish = form.Publish && !product.IsShow;
            if (!form.Publish) product.IsShow = false;

            using var transaction = db.Database.BeginTransaction();
            try { db.SaveChanges(); }
            catch (DbUpdateConcurrencyException) { return Answer(SaveResult.Fail(ProductEditor.ChangedElsewhere)); }
            // Checked after the prices are written, so a price given in this window counts.
            if (publish)
            {
                if (product.ArchivedAt != null) return Answer(SaveResult.Fail("این محصول بایگانی شده است. اول آن را از بایگانی بیرون بیاورید."));
                if (editor.Missing(new[] { product.Id }).TryGetValue(product.Id, out var missing)) return Answer(SaveResult.Fail($"برای انتشار این‌ها کم است: {missing}."));
                product.IsShow = true;
                db.SaveChanges();
            }
            transaction.Commit();
            return Answer(new SaveResult(true, $"«{name}» ذخیره شد.", product.Id));
        }

        [HttpPost]
        public ActionResult Bulk(int[] ids, string job, decimal? value)
        {
            ids ??= Array.Empty<int>();
            var products = db.Products.Where(p => ids.Contains(p.Id)).ToList();
            if (products.Count == 0) return Answer(SaveResult.Fail("هیچ محصولی انتخاب نشده است."));
            int target = value is > 0 and < int.MaxValue ? (int)value : 0, changed = products.Count;
            var note = "";

            switch (job)
            {
                case "publish":
                    var missing = Editor.Missing(ids);
                    var ready = products.Where(p => p.ArchivedAt == null && !missing.ContainsKey(p.Id)).ToList();
                    ready.ForEach(p => p.IsShow = true);
                    changed = ready.Count;
                    if (changed < products.Count) note = $" {products.Count - changed:N0} محصول منتشر نشد، چون بایگانی است یا عکس یا قیمت ندارد.";
                    break;
                case "hide":
                    products.ForEach(p => p.IsShow = false);
                    break;
                case "archive":
                    products.ForEach(ProductEditor.Archive);
                    break;
                case "restore":
                    products.ForEach(p => p.ArchivedAt = null);
                    note = " محصول‌ها پیش‌نویس‌اند تا دوباره منتشرشان کنید.";
                    break;
                case "group":
                    if (!db.groupProducts.Any(g => g.Id == target)) return Answer(SaveResult.Fail("دسته را انتخاب کنید."));
                    products.ForEach(p => p.GroupId = target);
                    break;
                case "occasion":
                    if (!db.Monasebats.Any(m => m.Id == target)) return Answer(SaveResult.Fail("مناسبت را انتخاب کنید."));
                    var linked = db.MonasebatProducts.Where(m => m.MonasebatId == target).Select(m => m.ProductId).ToHashSet();
                    foreach (var product in products.Where(p => !linked.Contains(p.Id)))
                        db.MonasebatProducts.Add(new MonasebatProducts { MonasebatId = target, ProductId = product.Id });
                    break;
                case "unoccasion":
                    if (target == 0) return Answer(SaveResult.Fail("مناسبت را انتخاب کنید."));
                    db.MonasebatProducts.RemoveRange(db.MonasebatProducts.Where(m => m.MonasebatId == target && ids.Contains(m.ProductId)));
                    break;
                case "percent":
                    if (value is null or 0 or < -90 or > 300) return Answer(SaveResult.Fail("درصد را بین ‎-۹۰ تا ۳۰۰ وارد کنید."));
                    var variants = db.ProductVariants.Where(v => ids.Contains(v.ProductId) && v.ArchivedAt == null && v.Price > 0).ToList();
                    if (variants.Any(v => ChangePrice(v.Price, value.Value) > int.MaxValue)) return Answer(SaveResult.Fail("با این درصد، قیمت یک تنوع بیش از اندازه بزرگ می‌شود."));
                    foreach (var variant in variants)
                    {
                        variant.Price = ChangePrice(variant.Price, value.Value);
                        if (variant.DiscountPrice > 0) variant.DiscountPrice = ChangePrice(variant.DiscountPrice.Value, value.Value);
                        if (variant.DiscountPrice >= variant.Price) variant.DiscountPrice = null;
                        variant.UpdatedAt = DateTime.Now;
                    }
                    changed = variants.Select(v => v.ProductId).Distinct().Count();
                    if (changed < products.Count) note = $" {products.Count - changed:N0} محصول تنوع قیمت‌دار ندارد و عوض نشد.";
                    break;
                default:
                    return Answer(SaveResult.Fail("یک کار را انتخاب کنید."));
            }
            products.ForEach(p => p.UpdatedAt = DateTime.Now);
            try { db.SaveChanges(); }
            catch (DbUpdateConcurrencyException) { return Answer(SaveResult.Fail(ProductEditor.ChangedElsewhere)); }
            return Answer(new SaveResult(true, $"{changed:N0} محصول تغییر کرد.{note}"));
        }

        /// <summary>Rounded to a thousand toman, like every price of the shop.</summary>
        private static long ChangePrice(long price, decimal percent) =>
            Math.Max(1000, (long)Math.Round(price * (100 + percent) / 100 / 1000, MidpointRounding.AwayFromZero) * 1000);

        // ---------- Editor ----------

        public ActionResult Create() => Page(new ProductForm());

        public ActionResult Edit(int? id)
        {
            var form = id == null ? null : Editor.Load(id.Value);
            return form == null ? HttpNotFound() : Page(form);
        }

        public ActionResult Details(int? id) => RedirectToAction(nameof(Edit), new { id });

        private ActionResult Page(ProductForm form)
        {
            var variants = db.ProductVariants.AsNoTracking().Where(v => v.ArchivedAt == null);
            return View("Editor", new EditorPage
            {
                Product = form,
                Proposed = form.Variants.Count > 0 && form.Variants.All(v => v.Id == 0),
                Groups = db.groupProducts.AsNoTracking().OrderBy(g => g.SortOrder).ThenBy(g => g.GroupTitle).ToList(),
                Occasions = db.Monasebats.AsNoTracking().OrderBy(m => m.MonasebatTitle).ToList(),
                Colors = db.Colors.AsNoTracking().OrderBy(c => c.SortOrder).ThenBy(c => c.color).AsEnumerable()
                    .Select(c => new ColorChoice(c.Id, c.color, c.HexCode ?? ColorSwatch.Guess(c.color))).ToList(),
                Fabrics = db.FarbicTypes.AsNoTracking().OrderBy(f => f.SortOrder).ThenBy(f => f.tiltle)
                    .Select(f => new FabricChoice(f.Id, f.tiltle, f.PriceMain, f.IsShow)).ToList(),
                Types = Known(variants.Select(v => v.ProductType), "شال", "روسری"),
                Sizes = Known(variants.Select(v => v.SizeLabel), "70×190", "70×70", "90×90", "100×100", "135×135"),
                Collections = Known(db.Products.Select(p => p.CollectionName))
            });
        }

        private static List<string> Known(IQueryable<string> used, params string[] usual) =>
            usual.Concat(used.Where(x => x != null && x != "").Distinct().OrderBy(x => x).ToList()).Distinct().ToList();

        [HttpPost]
        [RequestSizeLimit(60 * 1024 * 1024)]
        public ActionResult Save(string data, List<IFormFile> files)
        {
            ProductForm form;
            try { form = JsonSerializer.Deserialize<ProductForm>(data ?? "", JsonSerializerOptions.Web); }
            catch (JsonException) { form = null; }
            if (form == null) return Answer(SaveResult.Fail("اطلاعات صفحه کامل نرسید. دوباره امتحان کنید."));
            form.Images ??= new(); form.Variants ??= new(); form.Occasions ??= new();
            return Answer(Editor.Save(form, files ?? new()));
        }

        /// <summary>The variants of another product, to start a new one from the same choices.</summary>
        public ActionResult Template(string code)
        {
            code = ProductEditor.Clean(code);
            var product = db.Products.AsNoTracking().Where(p => code != null && p.CodeKala.Trim() == code).Select(p => new { p.Id, p.Name }).FirstOrDefault();
            if (product == null) return Answer(SaveResult.Fail("محصولی با این کد پیدا نشد."));
            return CamelJson(new { Ok = true, product.Name, Variants = Editor.Variants(product.Id) });
        }

        [HttpPost]
        public ActionResult Copy(int id) => Answer(new ProductCopy(db, Editor).Make(id));

        [HttpPost]
        public ActionResult Delete(int id) => Answer(Editor.Delete(id));

        private ActionResult Answer(SaveResult result)
        {
            if (!result.Ok) Response.StatusCode = StatusCodes.Status400BadRequest;
            return CamelJson(result);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) db.Dispose();
            base.Dispose(disposing);
        }
    }
}
