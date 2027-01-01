using Microsoft.EntityFrameworkCore;
using Satino.DataLayer;

namespace Satino.SatinoUtilities
{
    /// <summary>One thing a retail customer can buy right now, with its price in toman.</summary>
    public class ProductOffer
    {
        public int ProductId { get; set; }
        /// <summary>Set when the product is sold by variant; otherwise <see cref="FabricLinkId"/> is set.</summary>
        public int? VariantId { get; set; }
        public int? FabricLinkId { get; set; }
        public int FabricId { get; set; }
        public string Fabric { get; set; }
        public string Size { get; set; }
        public string Type { get; set; }
        public string Color { get; set; }
        public int ColorId { get; set; }
        public long FullPrice { get; set; }
        public long Price { get; set; }
        /// <summary>Null means unlimited.</summary>
        public int? Stock { get; set; }
        public string Image { get; set; }

        /// <summary>What the cart and the invoice call this choice.</summary>
        public string Summary => ProductOffers.Describe(Type, Size, Fabric, Color);
    }

    /// <summary>What a product card shows: the cheapest choice, with the full price of that same choice.</summary>
    public record CardPrice(long Price, long FullPrice)
    {
        /// <summary>0 when there is no discount.</summary>
        public int Percent => Price < FullPrice ? Math.Clamp((int)Math.Round((FullPrice - Price) * 100m / FullPrice), 1, 99) : 0;
    }

    /// <summary>
    /// The only place that decides what is for sale and for how much. The product list, search, product page, compare,
    /// cart and payment all read it, so they cannot disagree. A product with variants is sold only by variant; the
    /// price of its fabrics is for products that have none. Hiding a fabric takes its variants off the shop too.
    /// </summary>
    public static class ProductOffers
    {
        /// <summary>The words for one choice; the admin's order lines use them too.</summary>
        public static string Describe(string type, string size, string fabric, string color) =>
            string.Join(" · ", new[] { type, $"{size} {fabric}".Trim(), color }.Where(part => !string.IsNullOrWhiteSpace(part)));

        /// <param name="drafts">True adds the products that are not published; only the admin panel asks for it.</param>
        public static IQueryable<ProductOffer> All(SatinoContext db, bool drafts = false)
        {
            var variants = db.ProductVariants.AsNoTracking()
                .Where(v => (drafts || v.Product.IsShow) && v.IsActive && v.ArchivedAt == null && (v.FarbicType == null || v.FarbicType.IsShow) && v.InStock && (v.StockQty == null || v.StockQty > 0)
                            && v.Price > 0 && v.Price <= int.MaxValue)
                .Select(v => new ProductOffer
                {
                    ProductId = v.ProductId,
                    VariantId = v.Id,
                    FabricLinkId = null,
                    FabricId = v.FarbicTypeId ?? 0,
                    // A label that could not be split into fabric and size is shown as it is.
                    Fabric = (v.FabricName ?? "") == "" && (v.SizeLabel ?? "") == "" ? v.CompositeLabel ?? "" : v.FabricName ?? "",
                    Size = v.SizeLabel ?? "",
                    Type = v.ProductType ?? "",
                    Color = v.Color.color ?? "",
                    ColorId = v.ColorId ?? 0,
                    FullPrice = v.Price,
                    Price = v.DiscountPrice > 0 && v.DiscountPrice < v.Price ? v.DiscountPrice.Value : v.Price,
                    Stock = v.StockQty,
                    Image = v.ImagePath
                });

            var fabrics = db.FarbicTypeProducts.AsNoTracking()
                .Where(f => (drafts || f.Products.IsShow) && f.FarbicTypes.IsShow && f.FarbicTypes.PriceMain > 0
                            && f.FarbicTypes.PriceMain <= int.MaxValue && !db.ProductVariants.Any(v => v.ProductId == f.ProductId))
                .Select(f => new ProductOffer
                {
                    ProductId = f.ProductId,
                    VariantId = null,
                    FabricLinkId = f.Id,
                    FabricId = f.FarbicTypeId,
                    Fabric = f.FarbicTypes.tiltle ?? "",
                    Size = "",
                    Type = "",
                    Color = "",
                    ColorId = 0,
                    FullPrice = f.FarbicTypes.PriceMain,
                    Price = f.FarbicTypes.PriceMain,
                    Stock = null,
                    Image = null
                });

            return variants.Concat(fabrics);
        }

        /// <summary>The lowest price of each product; a product that cannot be bought now is left out.</summary>
        public static Dictionary<int, CardPrice> LowestPrices(SatinoContext db, IEnumerable<int> productIds)
        {
            var ids = productIds.Distinct().ToList();
            return ids.Count == 0
                ? new Dictionary<int, CardPrice>()
                : All(db).Where(o => ids.Contains(o.ProductId)).Select(o => new { o.ProductId, o.Price, o.FullPrice }).AsEnumerable()
                    .GroupBy(o => o.ProductId)
                    .ToDictionary(g => g.Key, g => g.OrderBy(o => o.Price).ThenByDescending(o => o.FullPrice)
                        .Select(o => new CardPrice(o.Price, o.FullPrice)).First());
        }
    }
}
