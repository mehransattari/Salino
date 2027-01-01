using Satino.DataLayer;
using Satino.Models;

namespace Satino.SatinoUtilities
{
    public enum PaymentOutcome { Paid, AlreadyPaid, Rejected }

    /// <summary>The only place that turns an order into a paid one, or records a failed attempt.</summary>
    public class OrderPayments(SatinoContext db)
    {
        public const string PaidStatus = "100";

        public static bool IsPaid(FactorMain order) => order.IsPay || order.Paymentstatus == PaidStatus;

        /// <summary>The reference is the gateway's own token, saved on the order when the payment was requested.</summary>
        public static bool ReferenceMatches(FactorMain order, string reference) =>
            !string.IsNullOrEmpty(reference) && string.Equals(order.SaleReferenceId, reference, StringComparison.Ordinal);

        /// <summary>The customer may be at the bank right now, so the order's total must stay as it is.</summary>
        public static bool MayBeAtGateway(FactorMain order) =>
            !string.IsNullOrEmpty(order.SaleReferenceId) && order.DateCreateDatetime > DateTime.Now.AddMinutes(-30);

        /// <summary>One order payment, numbering or line change at a time, until the current transaction ends.</summary>
        public static void Lock(SatinoContext db) => db.Database.ExecuteSqlRaw(@"DECLARE @r int;
EXEC @r = sp_getapplock @Resource = N'Satino.OrderPayment', @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 15000;
IF @r < 0 THROW 51000, 'Order payment lock timeout', 1;");

        /// <summary>Call it after Lock and save the order in the same transaction, or two orders can get one number.</summary>
        public static long NextFactorNumber(SatinoContext db) => (db.FactorMains.Max(o => (long?)o.FactorNumber) ?? 0) + 1;

        /// <summary>Call only after the gateway itself has confirmed the payment. Safe to repeat.</summary>
        public PaymentOutcome MarkPaid(int orderId, string reference, string paymentNumber, string rrn, string maskedCard, string giftCode)
        {
            using var transaction = db.Database.BeginTransaction();
            // One payment at a time: keeps invoice numbers unique and stops two returns from both completing an order.
            Lock(db);

            var order = db.FactorMains.Find(orderId);
            if (order == null) return PaymentOutcome.Rejected;
            db.Entry(order).Reload();
            if (!ReferenceMatches(order, reference)) return PaymentOutcome.Rejected;
            if (IsPaid(order)) return PaymentOutcome.AlreadyPaid;

            order.Paymentstatus = PaidStatus;
            order.IsPay = true;
            order.PaymentNumber = paymentNumber;
            order.RRN = rrn;
            order.CardNumberMasked = maskedCard;
            if (order.StatusAll == 0) order.StatusAll = StatusAllTypeFactorsEnum.Pending;
            if (order.FactorNumber == 0) order.FactorNumber = NextFactorNumber(db);
            db.SaveChanges();

            if (!string.IsNullOrEmpty(giftCode) &&
                db.giftcards.Where(c => c.Code == giftCode && c.NumberUse > 0)
                    .ExecuteUpdate(s => s.SetProperty(c => c.NumberUse, c => c.NumberUse - 1)) == 0)
                db.gifcardDates.Where(c => c.Code == giftCode && c.NumberUse > 0)
                    .ExecuteUpdate(s => s.SetProperty(c => c.NumberUse, c => c.NumberUse - 1));

            new Stock(db).Sync(order);
            transaction.Commit();
            return PaymentOutcome.Paid;
        }

        /// <summary>Records the gateway's failure code; never touches a paid order.</summary>
        public void MarkFailed(int orderId, string status)
        {
            // The code can come from the customer's browser, so it must never be the one that means "paid".
            if (status == PaidStatus) status = "-1";
            db.FactorMains.Where(o => o.Id == orderId && !o.IsPay && (o.Paymentstatus == null || o.Paymentstatus != PaidStatus))
                .ExecuteUpdate(s => s.SetProperty(o => o.Paymentstatus, status));
        }
    }
}
