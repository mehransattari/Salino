using Satino.Models;
using Satino.SatinoUtilities;

namespace Satino.ViewModels
{
    public class WholesalePage
    {
        /// <summary>Null when the customer's group is closed.</summary>
        public Wholesale Wholesale { get; set; }
        public List<ShopCartItem> Cart { get; set; }
        public List<ProductOffer> Offers { get; set; }
        public Dictionary<int, Product> Products { get; set; }
        public List<SendForMajor> Shipping { get; set; }
        public string Search { get; set; }
        public List<Product> Found { get; set; }
    }

    /// <summary>One row the customer ordered: a variant, or a fabric (with a colour) of a product without variants.</summary>
    public class WholesaleLine
    {
        public int? VariantId { get; set; }
        public int LinkId { get; set; }
        public int ColorId { get; set; }
        public int? Count { get; set; }
    }

    /// <summary>The order table of one product.</summary>
    public sealed record WholesaleTable(Product Product, Wholesale Wholesale, string Back);
}
