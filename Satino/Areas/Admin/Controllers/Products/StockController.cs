using Satino.Areas.Admin.Models;
using Satino.DataLayer;
using Satino.Models;
using Satino.SatinoUtilities;

namespace Satino.Areas.Admin.Controllers
{
    /// <summary>Stock of every variant, what is running out, and the history of each change.</summary>
    [Area("Admin")]
    [Authorize(Roles = "Admin1")]
    [AutoValidateAntiforgeryToken]
    public class StockController : SatinoController
    {
        private const int PageSize = 30;

        private readonly SatinoContext db = new();

        /// <summary>Variants a customer could buy if they were in stock; the dashboard counts the same ones.</summary>
        public static IQueryable<ProductVariant> Selling(SatinoContext db) =>
            db.ProductVariants.AsNoTracking().Where(v => v.ArchivedAt == null && v.IsActive && v.Product.ArchivedAt == null);

        public static IQueryable<ProductVariant> Out(IQueryable<ProductVariant> rows) => rows.Where(v => !v.InStock || v.StockQty <= 0);

        public static IQueryable<ProductVariant> Low(IQueryable<ProductVariant> rows) =>
            rows.Where(v => v.InStock && v.StockQty > 0 && v.StockQty <= (v.LowStockThreshold ?? Stock.Low));

        public ActionResult Index(string tab, string search, int page = 1)
        {
            var all = Selling(db);
            search = ProductEditor.Clean(search);
            ViewBag.Counts = new Dictionary<string, int> { ["low"] = Low(all).Count(), ["out"] = Out(all).Count(), ["all"] = all.Count() };
            tab = tab is "out" or "all" ? tab : "low";
            var rows = tab switch { "out" => Out(all), "all" => all, _ => Low(all) };
            if (search != null)
                rows = rows.Where(v => v.Product.Name.Contains(search) || v.Product.CodeKala.Contains(search) || v.Sku.Contains(search));
            ViewBag.Tab = tab;
            ViewBag.Search = search;
            var items = rows.OrderBy(v => v.Product.Name).ThenBy(v => v.ProductId).ThenBy(v => v.SortOrder).ThenBy(v => v.Id)
                .Select(v => new StockRow
                {
                    Id = v.Id, ProductId = v.ProductId, Product = v.Product.Name, Code = v.Product.CodeKala, Sku = v.Sku,
                    Image = v.Product.ImgMainMob ?? v.Product.ImgMain, Type = v.ProductType, Size = v.SizeLabel, Color = v.Color.color,
                    Fabric = (v.FabricName ?? "") == "" && (v.SizeLabel ?? "") == "" ? v.CompositeLabel : v.FabricName,
                    Quantity = v.InStock ? v.StockQty : 0, Limit = v.LowStockThreshold, RowVersion = v.RowVersion
                });
            return View(Page(items, page));
        }

        [HttpPost]
        public ActionResult Save(int id, int? quantity, int? limit, string version, string note)
        {
            if (quantity < 0 || limit < 0) return Answer(SaveResult.Fail("موجودی و حد هشدار نمی‌توانند منفی باشند."));
            var variant = db.ProductVariants.Find(id);
            if (variant == null) return Answer(SaveResult.Fail("این تنوع دیگر وجود ندارد."));
            note = ProductEditor.Clean(note);
            if (note?.Length > 300) return Answer(SaveResult.Fail("یادداشت حداکثر ۳۰۰ نویسه است."));
            db.Entry(variant).Property(v => v.RowVersion).OriginalValue = ProductEditor.Version(version);
            new Stock(db).Set(variant, quantity, User.Identity.Name, note);
            variant.LowStockThreshold = limit;
            variant.UpdatedAt = DateTime.Now;
            try { db.SaveChanges(); }
            catch (DbUpdateConcurrencyException) { return Answer(SaveResult.Fail("موجودی این تنوع همین حالا عوض شده است؛ شاید سفارشی ثبت شده باشد. صفحه را تازه کنید.")); }
            return CamelJson(new { Ok = true, Message = "ذخیره شد.", Version = Convert.ToBase64String(variant.RowVersion) });
        }

        public ActionResult History(int? variantId, int? productId, bool shortage = false, int page = 1)
        {
            var rows = db.StockMovements.AsNoTracking();
            if (variantId != null) rows = rows.Where(m => m.VariantId == variantId);
            if (productId != null) rows = rows.Where(m => m.Variant.ProductId == productId);
            if (shortage) rows = rows.Where(m => m.FactorDetailId != null && m.Note != null);
            var items = rows.OrderByDescending(m => m.Id).Select(m => new StockMoveRow
            {
                At = m.CreatedAt, VariantId = m.VariantId, ProductId = m.Variant.ProductId, Product = m.Variant.Product.Name, Type = m.Variant.ProductType,
                Size = m.Variant.SizeLabel, Color = m.Variant.Color.color,
                Fabric = (m.Variant.FabricName ?? "") == "" && (m.Variant.SizeLabel ?? "") == "" ? m.Variant.CompositeLabel : m.Variant.FabricName,
                Delta = m.Delta, After = m.QtyAfter, Reason = m.Reason, Note = m.Note, By = m.CreatedBy,
                OrderId = db.FactorDetails.Where(l => l.Id == m.FactorDetailId).Select(l => (int?)l.FactorMainId).FirstOrDefault()
            });
            ViewBag.Shortage = shortage;
            ViewBag.VariantId = variantId;
            ViewBag.ProductId = productId;
            return View(Page(items, page));
        }

        private static StaticPagedList<T> Page<T>(IQueryable<T> rows, int page)
        {
            var total = rows.Count();
            page = Math.Clamp(page, 1, Math.Max(1, (total + PageSize - 1) / PageSize));
            return new StaticPagedList<T>(rows.Skip((page - 1) * PageSize).Take(PageSize).ToList(), page, PageSize, total);
        }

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
