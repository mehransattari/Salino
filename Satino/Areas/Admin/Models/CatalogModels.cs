using Satino.Models;

namespace Satino.Areas.Admin.Models
{
    /// <summary>The filters of the product list, as they stand in its address.</summary>
    public class ProductFilter
    {
        public string Search { get; set; }
        public int? GroupId { get; set; }
        public int? OccasionId { get; set; }
        /// <summary>published, draft or archived. Empty means every product that is not archived.</summary>
        public string Status { get; set; }
        /// <summary>in, low or out.</summary>
        public string Stock { get; set; }
        /// <summary>image or price.</summary>
        public string Missing { get; set; }
        public int Page { get; set; } = 1;
    }

    public class ProductRow
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public string Code { get; set; }
        public string Group { get; set; }
        public string Image { get; set; }
        public bool IsShow { get; set; }
        public bool Archived { get; set; }
        public int VariantCount { get; set; }
        public long MinPrice { get; set; }
        public long MaxPrice { get; set; }
        public int Stock { get; set; }
        /// <summary>At least one variant on sale has no stock limit.</summary>
        public bool Unlimited { get; set; }
        public bool Buyable { get; set; }
    }

    /// <summary>Everything one save of the product editor sends, next to the uploaded files.</summary>
    public class ProductForm
    {
        public int Id { get; set; }
        /// <summary>The state of the product when the page was opened.</summary>
        public string Stamp { get; set; }
        public string Name { get; set; }
        public string Code { get; set; }
        public int GroupId { get; set; }
        public string Collection { get; set; }
        public string Summary { get; set; }
        public string Description { get; set; }
        public string SeoTitle { get; set; }
        public string SeoDescription { get; set; }
        public bool Publish { get; set; }
        public bool Archived { get; set; }
        /// <summary>Null means the minimum of the customer group.</summary>
        public int? WholesaleMinQty { get; set; }
        /// <summary>Wholesale is sold in packs of this many; null means single pieces.</summary>
        public int? PackQty { get; set; }
        public List<int> Occasions { get; set; } = new();
        public List<ImageForm> Images { get; set; } = new();
        public List<VariantForm> Variants { get; set; } = new();
    }

    /// <summary>One photo; the first of the list is the main one.</summary>
    public class ImageForm
    {
        public int Id { get; set; }
        /// <summary>The position of a new photo among the uploaded files.</summary>
        public int? File { get; set; }
        /// <summary>The present main photo of an older product, which has no gallery row yet.</summary>
        public bool OldMain { get; set; }
        /// <summary>A photo of another product, set only by the copy: both use one file.</summary>
        [System.Text.Json.Serialization.JsonIgnore]
        public string SharedFile { get; set; }
        public string Url { get; set; }
        public string Alt { get; set; }
        public int? ColorId { get; set; }
    }

    public class VariantForm
    {
        public int Id { get; set; }
        public string Type { get; set; }
        public int? FabricId { get; set; }
        public string Fabric { get; set; }
        public string Size { get; set; }
        public int? ColorId { get; set; }
        public long Price { get; set; }
        public long? Discount { get; set; }
        /// <summary>Null means unlimited.</summary>
        public int? Stock { get; set; }
        public string Sku { get; set; }
        public bool Active { get; set; } = true;
        public string Version { get; set; }
    }

    /// <summary>The quick edit window of the product list.</summary>
    public class QuickForm
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public string Code { get; set; }
        public int GroupId { get; set; }
        public bool Publish { get; set; }
        public List<VariantForm> Variants { get; set; } = new();
    }

    /// <summary>The answer of every save. Field names an input of the page, so it can show the message next to it.</summary>
    public sealed record SaveResult(bool Ok, string Message, int Id = 0, string Field = null)
    {
        public static SaveResult Fail(string message, string field = null) => new(false, message, 0, field);
    }

    public sealed record TemplateRow(string Type, string Size, string Fabric);

    public sealed record ColorChoice(int Id, string Name, string Hex);

    public sealed record FabricChoice(int Id, string Name, long Price, bool Visible);

    /// <summary>What the product editor shows and offers.</summary>
    public class EditorPage
    {
        public ProductForm Product { get; set; }
        /// <summary>The variants are only proposed from the old fabric prices and are not stored yet.</summary>
        public bool Proposed { get; set; }
        public List<GroupProduct> Groups { get; set; }
        public List<Monasebat> Occasions { get; set; }
        public List<ColorChoice> Colors { get; set; }
        public List<FabricChoice> Fabrics { get; set; }
        public List<string> Types { get; set; }
        public List<string> Sizes { get; set; }
        public List<string> Collections { get; set; }
    }

    /// <summary>One line of the fabric, colour, size, type, category or occasion list.</summary>
    public class ListRow
    {
        public int Id { get; set; }
        public string Title { get; set; }
        public long Price { get; set; }
        public bool IsShow { get; set; }
        public string Hex { get; set; }
        public string Image { get; set; }
        public int Used { get; set; }
    }

    /// <summary>The words that name one variant in a list.</summary>
    public abstract class VariantWords
    {
        public string Type { get; set; }
        public string Size { get; set; }
        public string Fabric { get; set; }
        public string Color { get; set; }
        public string Title => SatinoUtilities.ProductOffers.Describe(Type, Size, Fabric, Color);
    }

    public class StockRow : VariantWords
    {
        public int Id { get; set; }
        public int ProductId { get; set; }
        public string Product { get; set; }
        public string Code { get; set; }
        public string Sku { get; set; }
        public string Image { get; set; }
        public int? Quantity { get; set; }
        public int? Limit { get; set; }
        public byte[] RowVersion { get; set; }
    }

    public class StockMoveRow : VariantWords
    {
        public DateTime At { get; set; }
        public int VariantId { get; set; }
        public int ProductId { get; set; }
        public string Product { get; set; }
        public int Delta { get; set; }
        public int? After { get; set; }
        public string Reason { get; set; }
        public string Note { get; set; }
        public string By { get; set; }
        public int? OrderId { get; set; }
    }
}
