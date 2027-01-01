using Microsoft.EntityFrameworkCore;
using Satino.DataLayer;
using Satino.Models;
using Satino.ViewModels;

namespace Satino.SatinoUtilities
{
    /// <summary>One step of a group's price list: from this many pieces and designs, this price.</summary>
    public sealed record PriceStep(int Quantity, int Designs, long Price);

    /// <summary>
    /// The only place that decides what a wholesale or partner customer pays. The product page, the wholesale cart and
    /// the payment all read it. Order of the rules: variant, product, fabric, category, then the group's own percentage;
    /// inside one level the largest step that is reached wins. The result is never above the retail price of the moment.
    /// </summary>
    public class Wholesale
    {
        private readonly SatinoContext db;
        private readonly List<PriceRule> rules;
        private readonly Dictionary<int, Product> products = new();

        public CustomerGroup Group { get; }

        private Wholesale(SatinoContext db, CustomerGroup group)
        {
            this.db = db;
            Group = group;
            rules = db.PriceRules.AsNoTracking().Where(r => r.CustomerGroupId == group.Id && r.IsActive).ToList();
        }

        /// <summary>Null for guests, retail customers and closed groups. The role is read from the database, not from the login cookie.</summary>
        public static Wholesale For(SatinoContext db, string userName)
        {
            if (string.IsNullOrEmpty(userName)) return null;
            var group = db.CustomerGroups.AsNoTracking()
                .FirstOrDefault(g => g.IsActive && db.users.Any(u => u.Mobile == userName && u.IsActive && u.RoleId == g.RoleId));
            return group == null ? null : new Wholesale(db, group);
        }

        private Product ProductOf(int id)
        {
            if (!products.TryGetValue(id, out var product))
                products[id] = product = db.Products.AsNoTracking().First(p => p.Id == id);
            return product;
        }

        /// <summary>The fewest pieces of one choice, already a multiple of the pack.</summary>
        public int Minimum(int productId)
        {
            int pack = Pack(productId), least = Math.Max(1, ProductOf(productId).WholesaleMinQty ?? Group.MinLineQty);
            return (least + pack - 1) / pack * pack;
        }

        public int Pack(int productId) => Math.Max(1, ProductOf(productId).PackQty ?? 1);

        public long Price(ProductOffer offer, int quantity, int designs)
        {
            int category = ProductOf(offer.ProductId).GroupId;
            var levels = new Func<PriceRule, bool>[]
            {
                r => r.VariantId != null && r.VariantId == offer.VariantId,
                r => r.ProductId == offer.ProductId,
                r => r.FarbicTypeId != null && r.FarbicTypeId == offer.FabricId,
                r => r.GroupProductId == category
            };
            foreach (var level in levels)
            {
                var rule = rules.Where(level).Where(r => r.MinQty <= quantity && r.MinDistinctItems <= designs)
                    .OrderByDescending(r => r.MinQty).ThenByDescending(r => r.MinDistinctItems).ThenByDescending(r => r.Id).FirstOrDefault();
                if (rule != null) return Math.Min(offer.Price, rule.FixedPrice ?? Less(offer.Price, rule.PercentOff.Value));
            }
            return Less(offer.Price, Group.DefaultPercent);
        }

        private static long Less(long price, decimal percent) => Math.Max(1, (long)Math.Round(price * (100 - percent) / 100, MidpointRounding.AwayFromZero));

        /// <summary>The steps worth showing: each one is cheaper than those that ask for less.</summary>
        public List<PriceStep> Steps(ProductOffer offer)
        {
            int minimum = Minimum(offer.ProductId);
            var designs = rules.Select(r => r.MinDistinctItems).Append(1).Distinct().Order();
            var quantities = rules.Select(r => Math.Max(r.MinQty, minimum)).Append(minimum).Distinct().Order().ToList();
            var steps = new List<PriceStep>();
            foreach (var d in designs)
                foreach (var q in quantities)
                {
                    var price = Price(offer, q, d);
                    if (!steps.Any(s => s.Quantity <= q && s.Designs <= d && s.Price <= price)) steps.Add(new PriceStep(q, d, price));
                }
            return steps;
        }

        public static int Designs(IEnumerable<ShopCartItem> cart) => cart.Select(l => (l.ProductID, l.FarbictypeId)).Distinct().Count();

        /// <summary>Why this many pieces of the offer cannot be ordered; null when they can.</summary>
        public string Refuse(ProductOffer offer, int count)
        {
            int minimum = Minimum(offer.ProductId), pack = Pack(offer.ProductId);
            if (count < minimum) return $"حداقل سفارش عمده از «{NameOf(offer)}» {minimum} عدد است.";
            if (count % pack != 0) return $"«{NameOf(offer)}» در بسته‌های {pack} تایی فروخته می‌شود.";
            return count > offer.Stock ? $"از «{NameOf(offer)}» فقط {offer.Stock} عدد موجود است." : null;
        }

        private string NameOf(ProductOffer offer) => $"{ProductOf(offer.ProductId).Name}، {offer.Summary}";

        /// <summary>
        /// Prices every row from the database. Rows that can no longer be sold leave the cart; the result says why.
        /// </summary>
        public string Refresh(List<ShopCartItem> cart)
        {
            string message = null;
            var ids = cart.Select(l => l.ProductID).Distinct().ToList();
            var offers = ProductOffers.All(db).Where(o => ids.Contains(o.ProductId)).ToList();
            var found = new Dictionary<ShopCartItem, ProductOffer>();
            foreach (var line in cart.ToList())
            {
                var offer = OfferOf(offers, line);
                if (offer?.Stock < line.Count)
                {
                    int pack = Pack(offer.ProductId);
                    line.Count = offer.Stock.Value / pack * pack;
                    message = "تعداد یکی از کالاها به اندازهٔ موجودی کم شد.";
                }
                if (offer == null || line.Count < Minimum(offer.ProductId))
                {
                    cart.Remove(line);
                    message = "کالایی که دیگر برای خرید عمده موجودی کافی ندارد از سبد عمده برداشته شد.";
                }
                else found[line] = offer;
            }
            int designs = Designs(cart);
            foreach (var (line, offer) in found)
            {
                line.Farbictypeprice = (int)Price(offer, line.Count, designs);
                line.sumproduct = (int)Math.Min(int.MaxValue, (long)line.Farbictypeprice * line.Count);
                if (offer.VariantId != null) line.VariantSummary = offer.Summary;
            }
            return message;
        }

        public static ProductOffer OfferOf(IEnumerable<ProductOffer> offers, ShopCartItem line) =>
            offers.FirstOrDefault(o => o.ProductId == line.ProductID && o.VariantId == line.VariantId && (o.VariantId != null || o.FabricLinkId == line.FarbicTypeProductId));
    }
}
