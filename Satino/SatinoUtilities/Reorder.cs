using Satino.DataLayer;
using Satino.Models;
using Satino.ViewModels;

namespace Satino.SatinoUtilities
{
    /// <summary>
    /// Puts the lines of an earlier order back into a copy of the cart, with today's price and stock. The rules are those
    /// of ProductController.AddShopCart for a retail order and of <see cref="Wholesale"/> for a group order.
    /// </summary>
    public class Reorder
    {
        private readonly Wholesale wholesale;

        public List<ShopCartItem> Cart { get; }
        public List<ShopEventItem> Added { get; } = new();
        /// <summary>Why something was not added, or not in full; one sentence each.</summary>
        public List<string> Notes { get; } = new();

        /// <param name="wholesale">Null for a retail order.</param>
        public Reorder(SatinoContext db, FactorMain order, List<ShopCartItem> cart, Wholesale wholesale)
        {
            this.wholesale = wholesale;
            Cart = cart?.Select(line => line.Copy()).ToList() ?? new();

            var ids = order.FactorDetails.Select(d => d.ProductId).Distinct().ToList();
            var products = db.Products.AsNoTracking().Where(p => ids.Contains(p.Id)).ToDictionary(p => p.Id);
            var offers = ProductOffers.All(db).Where(o => ids.Contains(o.ProductId)).ToList();
            var colors = db.ColorsProducts.AsNoTracking().Where(c => ids.Contains(c.ProductId))
                .Select(c => new { c.ProductId, c.ColorId, Name = c.color.color }).ToLookup(c => c.ProductId);

            foreach (var line in order.FactorDetails.Where(d => d.DetailCount > 0).OrderBy(d => d.Id))
            {
                var name = string.IsNullOrWhiteSpace(line.VariantSummary) ? $"{line.ProductName}، {line.FarbicTypeName}" : $"{line.ProductName}، {line.VariantSummary}";
                var choices = offers.Where(o => o.ProductId == line.ProductId).ToList();
                var offer = choices.FirstOrDefault(o => o.VariantId == line.VariantId && (o.VariantId != null || o.FabricId == line.FarbicTypeId));
                if (offer == null)
                {
                    Notes.Add(choices.Count == 0 ? $"«{name}» موجود نیست." : $"«{name}» با این مشخصات موجود نیست؛ گزینه‌های دیگر را در صفحهٔ محصول ببینید.");
                    continue;
                }

                // A line sold by fabric keeps its colour only as text (PaymentController.BuildOrderLine).
                var color = offer.VariantId != null ? null : colors[line.ProductId].FirstOrDefault(c => line.VariantSummary?.EndsWith("، رنگ " + c.Name) == true);
                bool needsColor = wholesale != null ? colors[line.ProductId].Any() : line.VariantSummary?.Contains("، رنگ ") == true;
                if (offer.VariantId == null && color == null && needsColor)
                {
                    Notes.Add($"رنگ «{name}» مشخص نیست یا دیگر موجود نیست؛ از صفحهٔ محصول انتخاب کنید.");
                    continue;
                }
                Add(offer, products[line.ProductId], offer.VariantId != null ? offer.ColorId : color?.ColorId ?? 0, line.DetailCount, name);
            }
        }

        private void Add(ProductOffer offer, Product product, int colorId, int count, string name)
        {
            int lineId = offer.VariantId ?? offer.FabricLinkId.Value;
            var line = Cart.FirstOrDefault(l => l.VariantId == offer.VariantId && l.FarbicTypeProductId == lineId && l.colorId == colorId);
            int before = line?.Count ?? 0;

            if (wholesale != null)
            {
                if (wholesale.Refuse(offer, before + count) is { } reason)
                {
                    Notes.Add(reason);
                    return;
                }
            }
            else if (before + count > offer.Stock)
            {
                count = Math.Max(0, offer.Stock.Value - before);
                Notes.Add(count == 0 ? $"از «{name}» بیشتر از تعداد سبد شما موجود نیست." : $"از «{name}» فقط {count} عدد اضافه شد؛ موجودی کافی نیست.");
                if (count == 0) return;
            }

            long price = wholesale?.Price(offer, before + count, Wholesale.Designs(Cart)) ?? offer.Price;
            if (Cart.Where(l => l != line).Sum(l => (long)l.Farbictypeprice * l.Count) + price * (before + count) > int.MaxValue)
            {
                Notes.Add($"«{name}» اضافه نشد؛ مبلغ سبد بیش از حد مجاز می‌شود.");
                return;
            }
            if (line == null) Cart.Add(line = RetailCart.Line(product, offer, colorId, count));
            line.Count = before + count;
            line.Farbictypeprice = (int)price;
            Added.Add(new ShopEventItem(product.Id, product.Name, offer.Summary, price, count));
        }
    }
}
