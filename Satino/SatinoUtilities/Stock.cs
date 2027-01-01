using Microsoft.EntityFrameworkCore;
using Satino.DataLayer;
using Satino.Models;

namespace Satino.SatinoUtilities
{
    /// <summary>
    /// Keeps the stock of the variants in step with the orders. An order holds its goods when it is paid, or when the admin
    /// prepares or sends it without payment; a returned order gives them back. StockMovements remembers what every order line
    /// took, so repeating a call changes nothing.
    /// </summary>
    public sealed class Stock(SatinoContext db)
    {
        /// <summary>A variant with this many pieces or fewer is "running out" when it has no limit of its own.</summary>
        public const int Low = 3;

        private static readonly TimeSpan PaymentTime = TimeSpan.FromMinutes(15);

        public static bool HoldsGoods(FactorMain order) =>
            order.StatusAll != StatusAllTypeFactorsEnum.Returns &&
            (OrderPayments.IsPaid(order) || order.StatusAll is StatusAllTypeFactorsEnum.Preparing or StatusAllTypeFactorsEnum.Sending or StatusAllTypeFactorsEnum.CompleteSubmission);

        /// <summary>Call after the order and its lines are saved, in the transaction that holds OrderPayments.Lock.</summary>
        public void Sync(FactorMain order, string by = null)
        {
            var holds = HoldsGoods(order);
            var lines = db.FactorDetails.AsNoTracking().Where(l => l.FactorMainId == order.Id).Select(l => new { l.Id, l.VariantId, l.DetailCount }).ToList();
            var history = History(lines.Select(l => l.Id).ToList());
            foreach (var line in lines)
            {
                // An edited line may have moved from one variant to another.
                var variants = history[line.Id].Select(m => m.VariantId).ToList();
                if (line.VariantId is { } current) variants.Add(current);
                foreach (var variant in variants.Distinct())
                    Settle(line.Id, variant, holds && variant == line.VariantId ? line.DetailCount : 0, history[line.Id].Where(m => m.VariantId == variant).ToList(), by);
            }
            db.SaveChanges();
        }

        /// <summary>Gives back what one line took, before the line is deleted.</summary>
        public void Release(int lineId, string by)
        {
            foreach (var moves in History(new List<int> { lineId })[lineId].GroupBy(m => m.VariantId))
                Settle(lineId, moves.Key, 0, moves.ToList(), by);
        }

        private ILookup<int, StockMovement> History(List<int> lineIds) =>
            db.StockMovements.AsNoTracking().Where(m => m.FactorDetailId != null && lineIds.Contains(m.FactorDetailId.Value))
                .OrderBy(m => m.Id).ToList().ToLookup(m => m.FactorDetailId.Value);

        private void Settle(int lineId, int variantId, int wanted, List<StockMovement> moves, string by)
        {
            var delta = -wanted - moves.Sum(m => m.Delta);
            if (delta == 0) return;
            // The row stays locked until the transaction ends, so two orders cannot take the same piece.
            var found = db.Database.SqlQuery<int?>($"SELECT StockQty AS Value FROM dbo.ProductVariants WITH (UPDLOCK) WHERE Id = {variantId}").ToList();
            if (found.Count == 0) return;

            var move = new StockMovement
            {
                VariantId = variantId, FactorDetailId = lineId, Delta = delta, CreatedBy = by,
                Reason = moves.Count == 0 ? StockMovement.Sale : wanted == 0 ? StockMovement.Return : StockMovement.Change
            };
            // Goods taken while the stock was not counted do not raise a number that was entered later.
            var counted = delta < 0 || moves.Count == 0 || moves[^1].QtyAfter != null;
            if (found[0] is { } stock)
            {
                var after = counted ? stock + delta : stock;
                if (after < 0)
                {
                    // The customer has paid, so the order stands and the admin is told. The number stays below zero:
                    // a later return then gives back only what was really there.
                    if (delta < 0) move.Note = $"کسری {Math.Min(-after, -delta):N0} عدد";
                }
                move.QtyAfter = after;
                db.ProductVariants.Where(v => v.Id == variantId).ExecuteUpdate(s => s
                    .SetProperty(v => v.StockQty, after).SetProperty(v => v.InStock, after > 0).SetProperty(v => v.UpdatedAt, DateTime.Now));
            }
            db.StockMovements.Add(move);
        }

        /// <summary>The admin's own number; null means unlimited. Saved with the next SaveChanges.</summary>
        public void Set(ProductVariant variant, int? quantity, string by, string note = null)
        {
            var old = Shown(variant);
            // Shown as zero; saving the page unchanged must not forget the pieces that are owed.
            if (variant.StockQty < 0 && quantity == 0) return;
            variant.StockQty = quantity;
            variant.InStock = quantity != 0;
            if (variant.Id == 0 || old == quantity) return;
            db.StockMovements.Add(new StockMovement
            {
                VariantId = variant.Id, Delta = (quantity ?? 0) - (old ?? 0), QtyAfter = quantity, Reason = StockMovement.Edit, CreatedBy = by,
                Note = note ?? (quantity == null ? "نامحدود شد" : old == null ? "پیش از این نامحدود بود" : null)
            });
        }

        /// <summary>"Not in stock" and zero pieces are the same thing for the admin.</summary>
        public static int? Shown(ProductVariant variant) => variant.InStock ? variant.StockQty : 0;

        /// <summary>
        /// Pieces that other customers may be paying for right now. Call it while holding OrderPayments.Lock and save the
        /// new order in the same transaction, so the last piece goes to the bank once.
        /// </summary>
        public Dictionary<int, int> BeingPaid(IReadOnlyCollection<int> variantIds, int exceptUserId)
        {
            var since = DateTime.Now - PaymentTime;
            return db.FactorDetails.Where(l => l.VariantId != null && variantIds.Contains(l.VariantId.Value) && l.FactorMain.UserId != exceptUserId &&
                    !l.FactorMain.IsPay && l.FactorMain.Paymentstatus == null && l.FactorMain.DateCreateDatetime > since &&
                    l.FactorMain.StatusAll == StatusAllTypeFactorsEnum.Pending)
                .GroupBy(l => l.VariantId.Value).Select(g => new { g.Key, Count = g.Sum(l => l.DetailCount) }).ToDictionary(g => g.Key, g => g.Count);
        }
    }
}
