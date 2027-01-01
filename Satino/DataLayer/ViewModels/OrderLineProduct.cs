using System.Collections.Generic;

namespace Satino.ViewModels
{
    /// <summary>One product in the picker of the order line form (ViewBag.LineProducts).</summary>
    public class OrderLineProduct
    {
        public int Id { get; set; }
        public string Code { get; set; }
        public string Name { get; set; }
        public List<OrderLineType> Types { get; set; } = new();
    }

    /// <summary>A sellable type of the product: a variant, or a fabric type when the product has no variants.</summary>
    public class OrderLineType
    {
        public int? VariantId { get; set; }
        public int FarbicTypeId { get; set; }
        public string FabricName { get; set; }
        /// <summary>Text shown to the admin and stored as VariantSummary; empty for plain fabric types.</summary>
        public string Summary { get; set; }
        public long Price { get; set; }
    }

    /// <summary>A shipping method with its current price (ViewBag.ShippingMethods).</summary>
    public class ShippingMethodOption
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public long Price { get; set; }
    }
}
