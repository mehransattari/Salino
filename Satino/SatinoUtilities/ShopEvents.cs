using System.Text.Json;

namespace Satino.SatinoUtilities
{
    /// <summary>One item of an analytics event; the price is in toman.</summary>
    public record ShopEventItem(int ProductId, string Name, string Variant, long Price, int Quantity);

    /// <summary>
    /// Data for the Google tag (gtag) in _Layout. It holds products and amounts only, nothing about the customer.
    /// Amounts are sent in rial, because toman has no currency code.
    /// </summary>
    public static class ShopEvents
    {
        /// <summary>The layout sends this session value once, on the next page.</summary>
        public const string AddedKey = "AddedToCart";

        /// <summary>The serializer escapes the names for use inside a script tag.</summary>
        public static string Added(IReadOnlyCollection<ShopEventItem> items) =>
            JsonSerializer.Serialize(new { currency = "IRR", value = items.Sum(i => i.Price * i.Quantity) * 10, items = Rows(items) });

        public static string Purchase(string orderNumber, long amount, IEnumerable<ShopEventItem> items) =>
            JsonSerializer.Serialize(new { transaction_id = orderNumber, currency = "IRR", value = amount * 10, items = Rows(items) });

        private static object Rows(IEnumerable<ShopEventItem> items) => items.Select(i => new
        {
            item_id = i.ProductId.ToString(), item_name = i.Name, item_variant = i.Variant, price = i.Price * 10, quantity = i.Quantity
        });
    }
}
