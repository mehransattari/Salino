using Satino.DataLayer;
using Satino.Models;
using Satino.SatinoUtilities;

namespace Satino.ViewComponents
{
    public record RelatedProducts(List<Product> Items, Dictionary<int, CardPrice> Prices, Dictionary<int, List<string>> Colors,
        HashSet<int> Wished, Func<string, string> Swatch);

    /// <summary>Other products that can be bought now: same collection first, then same category, then same occasion.</summary>
    public class RelatedProductsViewComponent : ViewComponent
    {
        private const int MaxItems = 8;

        public IViewComponentResult Invoke(Product product)
        {
            using var db = new SatinoContext();
            var offers = ProductOffers.All(db);
            var occasions = db.MonasebatProducts.Where(m => m.ProductId == product.Id).Select(m => m.MonasebatId);
            var hasCollection = !string.IsNullOrWhiteSpace(product.CollectionName);

            var items = db.Products.AsNoTracking().Include(p => p.GroupProduct)
                .Where(p => p.IsShow && p.Id != product.Id && offers.Any(o => o.ProductId == p.Id))
                .Select(p => new
                {
                    Product = p,
                    Rank = hasCollection && p.CollectionName == product.CollectionName ? 0
                        : p.GroupId == product.GroupId ? 1
                        : db.MonasebatProducts.Any(m => m.ProductId == p.Id && occasions.Contains(m.MonasebatId)) ? 2 : 3
                })
                .Where(x => x.Rank < 3)
                .OrderBy(x => x.Rank).ThenByDescending(x => x.Product.CreateDateEnglish).ThenByDescending(x => x.Product.Id)
                .Take(MaxItems).Select(x => x.Product).ToList();
            if (items.Count == 0) return Content("");

            var ids = items.Select(p => p.Id).ToList();
            var colors = db.ColorsProducts.AsNoTracking().Where(c => ids.Contains(c.ProductId))
                .Select(c => new { c.ProductId, Name = c.color.color }).AsEnumerable()
                .GroupBy(c => c.ProductId).ToDictionary(g => g.Key, g => g.Select(c => c.Name).Distinct().Take(4).ToList());
            var wished = db.WishlistItems.Where(w => w.UserMobile == User.Identity.Name && ids.Contains(w.ProductId))
                .Select(w => w.ProductId).ToHashSet();

            return View("~/Views/Product/_RelatedProducts.cshtml",
                new RelatedProducts(items, ProductOffers.LowestPrices(db, ids), colors, wished, ColorSwatch.Read(db)));
        }
    }

    /// <param name="FreeFrom">Orders with this many items ship for free; 0 when there is no such rule.</param>
    public record DeliveryTerms(List<(string Name, int Cost)> Methods, int FreeFrom, bool ForWholesale);

    /// <summary>Shipping costs next to the buy button, read the same way as the retail cart does.</summary>
    public class DeliveryTermsViewComponent : ViewComponent
    {
        public IViewComponentResult Invoke(bool forWholesale)
        {
            using var db = new SatinoContext();
            var methods = db.TypeSendPosts.AsNoTracking().OrderBy(t => t.Id).AsEnumerable()
                .Select(t => (t.NameHaml, int.TryParse(t.PriceHaml, out var cost) ? cost : 0)).ToList();
            var freeFrom = db.SendPrices.AsNoTracking().OrderByDescending(s => s.Id).Select(s => s.AsNumber).FirstOrDefault();
            return View("~/Views/Product/_DeliveryTerms.cshtml", new DeliveryTerms(methods, freeFrom, forWholesale));
        }
    }
}
