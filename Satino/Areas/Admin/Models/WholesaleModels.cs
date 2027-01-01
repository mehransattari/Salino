using Satino.Models;

namespace Satino.Areas.Admin.Models
{
    public class WholesalePrices
    {
        public Product Product { get; set; }
        public List<CustomerGroup> Groups { get; set; }
        public List<RuleRow> Rules { get; set; }
        public List<FarbicType> Fabrics { get; set; }
        public List<GroupProduct> Categories { get; set; }
        public List<ProductVariant> Variants { get; set; }
        public List<SendForMajor> Shipping { get; set; }
    }

    public class RuleRow : VariantWords
    {
        public int Id { get; set; }
        public string Group { get; set; }
        public int MinQty { get; set; }
        public int MinDesigns { get; set; }
        public long? Fixed { get; set; }
        public decimal? Percent { get; set; }
        public bool IsActive { get; set; }
        public int? ProductId { get; set; }
        public string ProductName { get; set; }
        public string FabricName { get; set; }
        public string CategoryName { get; set; }
        public bool IsVariant { get; set; }
        public string Scope => FabricName != null ? $"جنس {FabricName}" : CategoryName != null ? $"دستهٔ {CategoryName}" : IsVariant ? $"{ProductName}: {Title}" : ProductName;
    }
}
