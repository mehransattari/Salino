using Satino.Areas.Admin.Models;
using Satino.DataLayer;
using Satino.Models;
using Satino.SatinoUtilities;

namespace Satino.Areas.Admin.Controllers
{
    /// <summary>Wholesale and partner prices: the groups, their price rules and the wholesale shipping methods.</summary>
    [Area("Admin")]
    [Authorize(Roles = "Admin1")]
    [AutoValidateAntiforgeryToken]
    public class WholesaleController : SatinoController
    {
        private readonly SatinoContext db = new();

        /// <summary>With a product, the page shows and adds only the rules of that product and its variants.</summary>
        public ActionResult Index(int? productId, string code)
        {
            code = ProductEditor.Clean(code);
            var product = productId != null ? db.Products.AsNoTracking().FirstOrDefault(p => p.Id == productId)
                : code != null ? db.Products.AsNoTracking().FirstOrDefault(p => p.CodeKala == code) : null;
            ViewBag.NotFound = product == null && (productId != null || code != null);
            var rules = db.PriceRules.AsNoTracking();
            if (product != null) rules = rules.Where(r => r.ProductId == product.Id || r.Variant.ProductId == product.Id);
            return View(new WholesalePrices
            {
                Product = product,
                Groups = db.CustomerGroups.AsNoTracking().OrderBy(g => g.Id).ToList(),
                Rules = rules.OrderBy(r => r.CustomerGroupId).ThenBy(r => r.VariantId == null).ThenBy(r => r.ProductId == null).ThenBy(r => r.FarbicTypeId == null)
                    .ThenBy(r => r.FarbicTypeId).ThenBy(r => r.GroupProductId).ThenBy(r => r.ProductId).ThenBy(r => r.MinQty).ThenBy(r => r.MinDistinctItems)
                    .Select(r => new RuleRow
                    {
                        Id = r.Id, Group = r.CustomerGroup.Title, MinQty = r.MinQty, MinDesigns = r.MinDistinctItems, Fixed = r.FixedPrice, Percent = r.PercentOff, IsActive = r.IsActive,
                        ProductId = r.ProductId ?? r.Variant.ProductId, ProductName = r.Product.Name ?? r.Variant.Product.Name,
                        FabricName = r.FarbicType.tiltle, CategoryName = r.GroupProduct.GroupTitle, IsVariant = r.VariantId != null,
                        Type = r.Variant.ProductType, Size = r.Variant.SizeLabel, Color = r.Variant.Color.color,
                        Fabric = (r.Variant.FabricName ?? "") == "" && (r.Variant.SizeLabel ?? "") == "" ? r.Variant.CompositeLabel : r.Variant.FabricName
                    }).ToList(),
                Fabrics = db.FarbicTypes.AsNoTracking().OrderBy(f => f.SortOrder).ThenBy(f => f.tiltle).ToList(),
                Categories = db.groupProducts.AsNoTracking().OrderBy(g => g.SortOrder).ThenBy(g => g.GroupTitle).ToList(),
                Variants = product == null ? new() : db.ProductVariants.AsNoTracking().Include(v => v.Color)
                    .Where(v => v.ProductId == product.Id && v.ArchivedAt == null).OrderBy(v => v.SortOrder).ThenBy(v => v.Id).ToList(),
                Shipping = db.SendForMajors.AsNoTracking().OrderBy(s => s.Id).ToList()
            });
        }

        [HttpPost]
        public ActionResult SaveGroup(int id, string title, decimal? percent, long? minOrder, int minLine, bool isActive)
        {
            var group = db.CustomerGroups.Find(id);
            if (group == null) return Answer(Gone);
            title = ProductEditor.Clean(title);
            if (title == null || title.Length > 100) return Answer(SaveResult.Fail("نام گروه را وارد کنید؛ حداکثر ۱۰۰ نویسه."));
            if (percent is < 0 or >= 100) return Answer(SaveResult.Fail("درصد باید از ۰ تا کمتر از ۱۰۰ باشد."));
            if (minLine is < 1 or > 100_000) return Answer(SaveResult.Fail("حداقل هر ردیف باید عددی از ۱ به بالا باشد."));
            if (minOrder is < 0 or > int.MaxValue) return Answer(SaveResult.Fail("حداقل مبلغ سفارش درست نیست."));
            group.Title = title;
            group.DefaultPercent = percent ?? 0;
            group.MinOrderAmount = minOrder > 0 ? minOrder : null;
            group.MinLineQty = minLine;
            group.IsActive = isActive;
            return Saved();
        }

        /// <param name="scope">A kind and an id: "variant-5", "product-3", "fabric-1" or "group-2".</param>
        [HttpPost]
        public ActionResult AddRule(int[] groups, string scope, int minQty, int minDesigns, string kind, decimal value)
        {
            var parts = (scope ?? "").Split('-');
            if (parts.Length != 2 || !int.TryParse(parts[1], out int id)) return Answer(SaveResult.Fail("بگویید قیمت برای چه چیزی است."));
            if (groups is not { Length: > 0 }) return Answer(SaveResult.Fail("دست‌کم یک گروه را انتخاب کنید."));
            var exists = parts[0] switch
            {
                "variant" => db.ProductVariants.Any(v => v.Id == id),
                "product" => db.Products.Any(p => p.Id == id),
                "fabric" => db.FarbicTypes.Any(f => f.Id == id),
                "group" => db.groupProducts.Any(g => g.Id == id),
                _ => false
            };
            if (!exists || db.CustomerGroups.Count(g => groups.Contains(g.Id)) != groups.Distinct().Count()) return Answer(Gone);
            foreach (var group in groups.Distinct())
            {
                var rule = new PriceRule { CustomerGroupId = group };
                if (parts[0] == "variant") rule.VariantId = id;
                if (parts[0] == "product") rule.ProductId = id;
                if (parts[0] == "fabric") rule.FarbicTypeId = id;
                if (parts[0] == "group") rule.GroupProductId = id;
                if (Fill(rule, minQty, minDesigns, kind, value) is { } error) return Answer(error);
                db.PriceRules.Add(rule);
            }
            return Saved("قیمت تازه ثبت شد.");
        }

        [HttpPost]
        public ActionResult SaveRule(int id, int minQty, int minDesigns, string kind, decimal value, bool isActive)
        {
            var rule = db.PriceRules.Find(id);
            if (rule == null) return Answer(Gone);
            rule.IsActive = isActive;
            return Fill(rule, minQty, minDesigns, kind, value) is { } error ? Answer(error) : Saved();
        }

        private SaveResult Fill(PriceRule rule, int minQty, int minDesigns, string kind, decimal value)
        {
            if (minQty is < 1 or > 100_000 || minDesigns is < 1 or > 1000) return SaveResult.Fail("تعداد و طرح باید عددی از ۱ به بالا باشند.");
            if (kind == "percent" ? value is <= 0 or >= 100 : value is < 1 or > int.MaxValue || value != Math.Truncate(value))
                return SaveResult.Fail(kind == "percent" ? "درصد باید بین ۰ و ۱۰۰ باشد." : "قیمت را به تومان و با عدد کامل بنویسید.");
            var twin = db.PriceRules.Any(r => r.Id != rule.Id && r.CustomerGroupId == rule.CustomerGroupId && r.VariantId == rule.VariantId && r.ProductId == rule.ProductId
                && r.FarbicTypeId == rule.FarbicTypeId && r.GroupProductId == rule.GroupProductId && r.MinQty == minQty && r.MinDistinctItems == minDesigns);
            if (twin) return SaveResult.Fail("برای همین گروه و همین تعداد و طرح، قیمت دیگری ثبت شده است. همان را ویرایش کنید.");
            rule.MinQty = minQty;
            rule.MinDistinctItems = minDesigns;
            rule.FixedPrice = kind == "percent" ? null : (long)value;
            rule.PercentOff = kind == "percent" ? value : null;
            rule.UpdatedAt = DateTime.Now;
            return null;
        }

        [HttpPost]
        public ActionResult SaveShipping(int id, string title, long price)
        {
            title = ProductEditor.Clean(title);
            if (title == null || title.Length > 100) return Answer(SaveResult.Fail("نام روش ارسال را وارد کنید؛ حداکثر ۱۰۰ نویسه."));
            if (price is < 1 or > 1_000_000_000) return Answer(SaveResult.Fail("هزینهٔ ارسال درست نیست."));
            var row = id > 0 ? db.SendForMajors.Find(id) : db.SendForMajors.Add(new SendForMajor()).Entity;
            if (row == null) return Answer(Gone);
            row.NameHaml = title;
            row.PriceHaml = price.ToString();
            return Saved();
        }

        [HttpPost]
        public ActionResult Delete(string kind, int id)
        {
            object row = kind == "rule" ? db.PriceRules.Find(id) : kind == "shipping" ? db.SendForMajors.Find(id) : null;
            if (row == null) return Answer(Gone);
            db.Remove(row);
            return Saved("حذف شد.");
        }

        private static readonly SaveResult Gone = SaveResult.Fail("این ردیف دیگر وجود ندارد. صفحه را تازه کنید.");

        private ActionResult Saved(string message = "ذخیره شد.")
        {
            db.SaveChanges();
            return Answer(new SaveResult(true, message));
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
