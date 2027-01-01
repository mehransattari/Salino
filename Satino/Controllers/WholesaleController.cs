using Satino.DataLayer;
using Satino.Models;
using Satino.SatinoUtilities;
using Satino.ViewModels;

namespace Satino.Controllers
{
    /// <summary>The wholesale and partner cart. Prices come from <see cref="Wholesale"/>, never from the browser.</summary>
    [Authorize(Roles = "User2,User3")]
    [AutoValidateAntiforgeryToken]
    public class WholesaleController : SatinoController
    {
        private const int MaxResults = 8;
        private readonly SatinoContext db = new();

        private List<ShopCartItem> Cart => (Session["shopcartMajor"] as List<ShopCartItem>)?.Select(line => line.Copy()).ToList() ?? new();

        [HttpGet]
        [Route("/Product/Majorshopping")]
        public ActionResult Index(string search)
        {
            var wholesale = Wholesale.For(db, User.Identity.Name);
            var cart = Cart;
            if (wholesale != null && wholesale.Refresh(cart) is { } message) TempData["MajorMessage"] = message;
            Store(cart);

            search = search?.Trim();
            var found = new List<Product>();
            if (wholesale != null && !string.IsNullOrEmpty(search))
            {
                found = ProductController.FindProducts(db, db.Products.AsNoTracking().Where(p => p.IsShow && ProductOffers.All(db).Any(o => o.ProductId == p.Id)), search)
                    .OrderBy(p => p.Name).ThenBy(p => p.Id).Take(MaxResults).ToList();
            }
            return View("~/Views/Product/Majorshopping.cshtml", new WholesalePage
            {
                Wholesale = wholesale, Cart = cart, Search = search, Found = found,
                Offers = cart.Count == 0 ? new() : ProductOffers.All(db).Where(o => cart.Select(l => l.ProductID).Contains(o.ProductId)).ToList(),
                Products = db.Products.AsNoTracking().Where(p => cart.Select(l => l.ProductID).Contains(p.Id)).ToDictionary(p => p.Id),
                Shipping = db.SendForMajors.AsNoTracking().Where(m => m.PriceHaml != "0").ToList()
            });
        }

        [HttpPost]
        public ActionResult Add(int productId, List<WholesaleLine> lines, string back)
        {
            var target = back == "product"
                ? Url.Action("DetailProduct", "Product", new { id = productId }) + "#wholesale"
                : Url.Action(nameof(Index), new { search = back });
            var wholesale = Wholesale.For(db, User.Identity.Name);
            var product = db.Products.AsNoTracking().FirstOrDefault(p => p.Id == productId && p.IsShow);
            if (wholesale == null || product == null) return Say("خرید عمده برای این محصول ممکن نیست.", target);
            // A refused form comes back with the numbers the customer typed.
            TempData["WholesaleCounts"] = string.Join(',', (lines ?? new()).Where(l => l.Count > 0).Select(l => $"{l.VariantId ?? l.LinkId}:{l.Count}"));
            if (!ModelState.IsValid) return Say("تعداد را فقط با عدد بنویسید.", target);

            var cart = Cart;
            var offers = ProductOffers.All(db).Where(o => o.ProductId == productId).ToList();
            var colors = db.ColorsProducts.Where(c => c.ProductId == productId).Select(c => c.ColorId).ToHashSet();
            var added = new List<(ShopCartItem Line, int Count)>();
            foreach (var input in (lines ?? new()).Where(l => l.Count > 0))
            {
                var offer = offers.FirstOrDefault(o => input.VariantId != null ? o.VariantId == input.VariantId : o.VariantId == null && o.FabricLinkId == input.LinkId);
                if (offer == null) return Say("یکی از انتخاب‌ها دیگر موجود نیست. صفحه را دوباره بررسی کنید.", target);
                int color = offer.VariantId != null ? offer.ColorId : input.ColorId;
                if (offer.VariantId == null && colors.Count > 0 && !colors.Contains(color)) return Say("رنگ را انتخاب کنید.", target);

                int lineId = offer.VariantId ?? offer.FabricLinkId.Value;
                var line = cart.FirstOrDefault(l => l.VariantId == offer.VariantId && l.FarbicTypeProductId == lineId && l.colorId == color);
                long count = (line?.Count ?? 0) + (long)input.Count.Value;
                if (count > MaxCount) return Say(TooMany, target);
                if (wholesale.Refuse(offer, (int)count) is { } reason) return Say(reason, target);
                if (line == null)
                    cart.Add(line = new ShopCartItem
                    {
                        ProductID = productId, GroupId = product.GroupId, CodeKala = product.CodeKala, FarbictypeId = offer.FabricId, FarbicTypeProductId = lineId,
                        colorId = color, VariantId = offer.VariantId, Imgpath = string.IsNullOrWhiteSpace(offer.Image) ? product.ImgMain : offer.Image
                    });
                line.Count = (int)count;
                added.Add((line, input.Count.Value));
            }
            if (added.Count == 0) return Say("تعداد دست‌کم یکی از انتخاب‌ها را وارد کنید.", target);
            if (Save(wholesale, cart) is { } refused) return refused;
            TempData.Remove("WholesaleCounts");
            Session[ShopEvents.AddedKey] = ShopEvents.Added(added.ConvertAll(a =>
                new ShopEventItem(productId, product.Name, a.Line.VariantSummary, a.Line.Farbictypeprice, a.Count)));
            return Say($"{added.Sum(a => a.Count):N0} عدد به سبد عمده اضافه شد.", target, true);
        }

        [HttpPost]
        public ActionResult Update(WholesaleLine input, bool remove)
        {
            var target = Url.Action(nameof(Index));
            var wholesale = Wholesale.For(db, User.Identity.Name);
            var cart = Cart;
            var line = cart.FirstOrDefault(l => l.VariantId == input.VariantId && l.FarbicTypeProductId == input.LinkId && l.colorId == input.ColorId);
            if (wholesale == null || line == null) return Redirect(target);
            if (remove) cart.Remove(line);
            else
            {
                if (input.Count is null or < 1 or > MaxCount) return Say(TooMany, target);
                var offer = Wholesale.OfferOf(ProductOffers.All(db).Where(o => o.ProductId == line.ProductID), line);
                if (offer != null && wholesale.Refuse(offer, input.Count.Value) is { } reason) return Say(reason, target);
                line.Count = input.Count.Value;
            }
            return Save(wholesale, cart) ?? Redirect(target);
        }

        private const int MaxCount = 100_000;
        private const string TooMany = "تعداد واردشده درست نیست.";

        /// <summary>Null when the cart was saved. Order amounts are whole numbers up to about two billion toman.</summary>
        private ActionResult Save(Wholesale wholesale, List<ShopCartItem> cart)
        {
            wholesale.Refresh(cart);
            if (cart.Sum(l => (long)l.Farbictypeprice * l.Count) > int.MaxValue)
                return Say("مبلغ سبد بیش از حد مجاز است. تعداد کمتری وارد کنید.", Url.Action(nameof(Index)));
            Store(cart);
            return null;
        }

        private void Store(List<ShopCartItem> cart)
        {
            if (cart.Count == 0) Session.Remove("shopcartMajor");
            else Session["shopcartMajor"] = cart;
        }

        private ActionResult Say(string message, string target, bool done = false)
        {
            TempData[done ? "MajorDone" : "MajorMessage"] = message;
            return Redirect(target);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) db.Dispose();
            base.Dispose(disposing);
        }
    }
}
