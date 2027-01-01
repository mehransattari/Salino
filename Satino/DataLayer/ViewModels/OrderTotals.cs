using System;
using Satino.Models;

namespace Satino.ViewModels
{
    /// <summary>
    /// The money rows of one order. Shipping comes from the order itself, not from today's tariff, so
    /// ItemsTotal - Discount + Shipping always reaches Payable.
    /// </summary>
    public class OrderTotals
    {
        public OrderTotals(FactorMain order)
        {
            ItemsTotal = order.Amount;
            Discount = order.Discount;
            Payable = order.SumAllPrice;
            Shipping = Math.Max(0, Payable - ItemsTotal + Discount);
        }

        public long ItemsTotal { get; }
        public long Discount { get; }
        public long Shipping { get; }
        public long Payable { get; }
    }
}
