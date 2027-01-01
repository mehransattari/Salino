using Satino.Areas.Admin.Models;
using Satino.DataLayer;
using Satino.Models;
using Satino.SatinoUtilities;

namespace Satino.Areas.Admin.Controllers
{
    /// <summary>
    /// The short lists products are described with. Two menu entries share this page: "ویژگی‌ها" (fabric, colour, size, type)
    /// and "دسته‌ها و مناسبت‌ها" (group, occasion). Every row is edited in place.
    /// </summary>
    [Area("Admin")]
    [Authorize(Roles = "Admin1")]
    [AutoValidateAntiforgeryToken]
    public class CatalogListsController : SatinoController
    {
        private readonly SatinoContext db = new();

        public ActionResult Attributes(string tab) => tab switch
        {
            "color" => Page("color", db.Colors.OrderBy(c => c.SortOrder).ThenBy(c => c.color).Select(c => new ListRow
            {
                Id = c.Id, Title = c.color, Hex = c.HexCode,
                Used = db.Products.Count(p => p.ColorId == c.Id || db.ColorsProducts.Any(x => x.ColorId == c.Id && x.ProductId == p.Id) || db.ProductVariants.Any(v => v.ColorId == c.Id && v.ProductId == p.Id))
            })),
            "size" => Page("size", Texts(db.ProductVariants.Select(v => new TextUse { Text = v.SizeLabel, ProductId = v.ProductId }))),
            "type" => Page("type", Texts(db.ProductVariants.Select(v => new TextUse { Text = v.ProductType, ProductId = v.ProductId }))),
            _ => Page("fabric", db.FarbicTypes.OrderBy(f => f.SortOrder).ThenBy(f => f.tiltle).Select(f => new ListRow
            {
                Id = f.Id, Title = f.tiltle, Price = f.PriceMain, IsShow = f.IsShow,
                Used = db.Products.Count(p => db.FarbicTypeProducts.Any(x => x.FarbicTypeId == f.Id && x.ProductId == p.Id) || db.ProductVariants.Any(v => v.FarbicTypeId == f.Id && v.ProductId == p.Id))
            }))
        };

        public ActionResult Categories(string tab) => tab == "occasion"
            ? Page("occasion", db.Monasebats.OrderBy(m => m.MonasebatTitle).Select(m => new ListRow
            {
                Id = m.Id, Title = m.MonasebatTitle, Used = db.MonasebatProducts.Where(x => x.MonasebatId == m.Id).Select(x => x.ProductId).Distinct().Count()
            }))
            : Page("group", db.groupProducts.OrderBy(g => g.SortOrder).ThenBy(g => g.GroupTitle).Select(g => new ListRow
            {
                Id = g.Id, Title = g.GroupTitle, Image = g.imagepath, Used = db.Products.Count(p => p.GroupId == g.Id)
            }));

        private sealed class TextUse
        {
            public string Text { get; set; }
            public int ProductId { get; set; }
        }

        private static IQueryable<ListRow> Texts(IQueryable<TextUse> uses) =>
            uses.Where(x => x.Text != null && x.Text != "").GroupBy(x => x.Text)
                .Select(g => new ListRow { Title = g.Key, Used = g.Select(x => x.ProductId).Distinct().Count() }).OrderBy(r => r.Title);

        private ActionResult Page(string tab, IQueryable<ListRow> rows)
        {
            ViewBag.Tab = tab;
            return View("Index", rows.AsNoTracking().ToList());
        }

        [HttpPost]
        public ActionResult SaveFabric(int id, string title, long price, bool isShow)
        {
            title = ProductEditor.Clean(title);
            if (CheckTitle(title, 100) is { } error) return Answer(error);
            if (price is < 0 or > int.MaxValue) return Answer(SaveResult.Fail("قیمت پایه درست نیست."));
            if (db.FarbicTypes.Any(f => f.Id != id && f.tiltle.Trim() == title)) return Answer(SaveResult.Fail("پارچه‌ای با این نام وجود دارد."));
            var row = id > 0 ? db.FarbicTypes.Find(id) : db.FarbicTypes.Add(new FarbicType { SortOrder = db.FarbicTypes.Count() + 1 }).Entity;
            if (row == null) return Answer(Gone);

            // Variants carry the name for the cart and the invoice, so a new name reaches them too. Old orders keep theirs.
            if (id > 0 && row.tiltle != title)
                foreach (var variant in db.ProductVariants.Where(v => v.FarbicTypeId == id))
                {
                    variant.FabricName = title;
                    variant.CompositeLabel = $"{variant.SizeLabel} {title}".Trim();
                }
            (row.tiltle, row.PriceMain, row.IsShow) = (title, price, isShow);
            return Saved();
        }

        /// <summary>Gives the base price of a fabric to its variants. A sale price that no longer is lower is removed.</summary>
        [HttpPost]
        public ActionResult ApplyFabricPrice(int id)
        {
            var fabric = db.FarbicTypes.Find(id);
            if (fabric == null) return Answer(Gone);
            if (fabric.PriceMain <= 0) return Answer(SaveResult.Fail("اول قیمت پایهٔ پارچه را وارد و ذخیره کنید."));
            var variants = db.ProductVariants.Where(v => v.FarbicTypeId == id && v.ArchivedAt == null && v.Price != fabric.PriceMain).ToList();
            foreach (var variant in variants)
            {
                variant.Price = fabric.PriceMain;
                if (variant.DiscountPrice >= variant.Price) variant.DiscountPrice = null;
                variant.UpdatedAt = DateTime.Now;
            }
            return Saved($"قیمت {variants.Count:N0} تنوع برابر قیمت پایهٔ «{fabric.tiltle}» شد.");
        }

        [HttpPost]
        public ActionResult SaveColor(int id, string title, string hex)
        {
            title = ProductEditor.Clean(title);
            hex = ProductEditor.Clean(hex)?.ToLowerInvariant();
            if (CheckTitle(title, 100) is { } error) return Answer(error);
            if (hex != null && !System.Text.RegularExpressions.Regex.IsMatch(hex, "^#[0-9a-f]{6}$")) return Answer(SaveResult.Fail("کد رنگ درست نیست."));
            if (db.Colors.Any(c => c.Id != id && c.color.Trim() == title)) return Answer(SaveResult.Fail("رنگی با این نام وجود دارد."));
            var row = id > 0 ? db.Colors.Find(id) : db.Colors.Add(new Color { SortOrder = db.Colors.Count() + 1 }).Entity;
            if (row == null) return Answer(Gone);
            (row.color, row.HexCode) = (title, hex);
            return Saved();
        }

        /// <summary>Sizes and types are texts on the variants; a new name goes to every variant that has the old one.</summary>
        [HttpPost]
        public ActionResult RenameText(string kind, string old, string title)
        {
            title = kind == "size" ? ProductEditor.SizeText(title) : ProductEditor.Clean(title) ?? "";
            if (CheckTitle(title, 80) is { } error) return Answer(error);
            if (kind is not ("size" or "type") || string.IsNullOrEmpty(old)) return Answer(Gone);
            if (title == old) return Answer(new SaveResult(true, "ذخیره شد."));

            var rows = db.ProductVariants.Where(v => kind == "size" ? v.SizeLabel == old : v.ProductType == old).ToList();
            var products = rows.Select(v => v.ProductId).Distinct().ToList();
            var others = db.ProductVariants.Where(v => products.Contains(v.ProductId) && (kind == "size" ? v.SizeLabel == title : v.ProductType == title)).ToList();
            // "70*190" and "70×190" on one product would become the same choice twice.
            if (rows.Any(r => others.Any(o => o.Id != r.Id && o.ProductId == r.ProductId && o.FabricName == r.FabricName && o.ColorId == r.ColorId &&
                    (kind == "size" ? o.ProductType == r.ProductType : o.SizeLabel == r.SizeLabel))))
                return Answer(SaveResult.Fail($"در یک محصول، تنوعی با «{title}» از قبل هست و دو تنوع یکی می‌شوند. اول در صفحهٔ آن محصول یکی را حذف کنید."));

            var size = CompositeAttributeParser.Parse(title);
            foreach (var row in rows)
            {
                if (kind == "type") { row.ProductType = title; continue; }
                (row.SizeLabel, row.SizeWidth, row.SizeHeight) = (title, size.Width, size.Height);
                row.CompositeLabel = $"{title} {row.FabricName}".Trim();
            }
            return Saved($"نام {rows.Count:N0} تنوع عوض شد.");
        }

        [HttpPost]
        public ActionResult SaveGroup(int id, string title, IFormFile file)
        {
            title = ProductEditor.Clean(title);
            if (CheckTitle(title, 50) is { } error) return Answer(error);
            if (CatalogImages.Check(file) is { } fileError) return Answer(SaveResult.Fail(fileError));
            if (db.groupProducts.Any(g => g.Id != id && g.GroupTitle.Trim() == title)) return Answer(SaveResult.Fail("دسته‌ای با این نام وجود دارد."));
            var row = id > 0 ? db.groupProducts.Find(id) : db.groupProducts.Add(new GroupProduct { SortOrder = db.groupProducts.Count() + 1 }).Entity;
            if (row == null) return Answer(Gone);
            row.GroupTitle = title;
            var images = new CatalogImages(db, Server);
            row.imagepath = images.Replace(file, row.imagepath, CatalogImages.GroupFolder, "Group");
            images.Commit();
            return Answer(new SaveResult(true, "ذخیره شد."));
        }

        [HttpPost]
        public ActionResult SaveOccasion(int id, string title)
        {
            title = ProductEditor.Clean(title);
            if (CheckTitle(title, 50) is { } error) return Answer(error);
            if (db.Monasebats.Any(m => m.Id != id && m.MonasebatTitle.Trim() == title)) return Answer(SaveResult.Fail("مناسبتی با این نام وجود دارد."));
            var row = id > 0 ? db.Monasebats.Find(id) : db.Monasebats.Add(new Monasebat()).Entity;
            if (row == null) return Answer(Gone);
            row.MonasebatTitle = title;
            return Saved();
        }

        [HttpPost]
        public ActionResult Order(string kind, int[] ids)
        {
            ids ??= Array.Empty<int>();
            int Place(int id) => Array.IndexOf(ids, id) + 1;
            if (kind == "fabric") foreach (var row in db.FarbicTypes.Where(x => ids.Contains(x.Id))) row.SortOrder = Place(row.Id);
            if (kind == "color") foreach (var row in db.Colors.Where(x => ids.Contains(x.Id))) row.SortOrder = Place(row.Id);
            if (kind == "group") foreach (var row in db.groupProducts.Where(x => ids.Contains(x.Id))) row.SortOrder = Place(row.Id);
            return Saved("ترتیب تازه ذخیره شد.");
        }

        [HttpPost]
        public ActionResult Delete(string kind, int id)
        {
            // The database would delete products, links and wholesale rules together with some of these rows.
            var used = kind switch
            {
                "fabric" => db.FarbicTypeProducts.Any(x => x.FarbicTypeId == id) || db.ProductVariants.Any(x => x.FarbicTypeId == id) || db.MajorShops.Any(x => x.FarbicId == id) || db.PriceRules.Any(x => x.FarbicTypeId == id),
                "color" => db.ColorsProducts.Any(x => x.ColorId == id) || db.ProductVariants.Any(x => x.ColorId == id) || db.Products.Any(x => x.ColorId == id) || db.Galleries.Any(x => x.ColorId == id),
                "group" => db.Products.Any(x => x.GroupId == id) || db.PriceRules.Any(x => x.GroupProductId == id),
                _ => false
            };
            if (used) return Answer(SaveResult.Fail(kind switch
            {
                "fabric" => "این پارچه در محصول‌ها یا قیمت عمده استفاده شده و حذف نمی‌شود. می‌توانید آن را پنهان کنید.",
                "color" => "این رنگ در محصول‌ها استفاده شده و حذف نمی‌شود.",
                _ => "این دسته محصول یا قیمت عمده دارد و حذف نمی‌شود. اول محصول‌هایش را به دستهٔ دیگری ببرید و قیمت عمده‌اش را حذف کنید."
            }));

            var images = new CatalogImages(db, Server);
            object row = kind switch
            {
                "fabric" => db.FarbicTypes.Find(id),
                "color" => db.Colors.Find(id),
                "group" => db.groupProducts.Find(id),
                "occasion" => db.Monasebats.Find(id),
                _ => null
            };
            if (row == null) return Answer(Gone);
            if (row is GroupProduct group) images.Remove(CatalogImages.GroupFolder, group.imagepath);
            db.Remove(row);
            images.Commit();
            return Answer(new SaveResult(true, "حذف شد."));
        }

        private static readonly SaveResult Gone = SaveResult.Fail("این ردیف دیگر وجود ندارد. صفحه را تازه کنید.");

        private static SaveResult CheckTitle(string title, int max) =>
            string.IsNullOrEmpty(title) ? SaveResult.Fail("نام را وارد کنید.") : title.Length > max ? SaveResult.Fail($"نام حداکثر {max} نویسه است.") : null;

        private ActionResult Saved(string message = "ذخیره شد.")
        {
            try { db.SaveChanges(); }
            catch (DbUpdateConcurrencyException) { return Answer(SaveResult.Fail(ProductEditor.ChangedElsewhere)); }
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
