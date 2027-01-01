using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Satino.Models
{
    /// <summary>Customers of one role who buy at their own prices: wholesale and partner.</summary>
    public class CustomerGroup
    {
        public int Id { get; set; }
        [Required, MaxLength(100)]
        public string Title { get; set; }
        public int RoleId { get; set; }
        /// <summary>Taken off the retail price when no rule fits; zero means the retail price.</summary>
        [Column(TypeName = "decimal(5,2)")]
        public decimal DefaultPercent { get; set; }
        public long? MinOrderAmount { get; set; }
        /// <summary>The fewest pieces of one choice in an order.</summary>
        public int MinLineQty { get; set; } = 1;
        public bool IsActive { get; set; } = true;

        public virtual Role Role { get; set; }
    }

    /// <summary>
    /// The price of one group for exactly one of: a variant, a product, a fabric or a category.
    /// It holds a fixed price or a percentage, never both; the database checks both conditions.
    /// </summary>
    public class PriceRule
    {
        public int Id { get; set; }
        public int CustomerGroupId { get; set; }
        public int? VariantId { get; set; }
        public int? ProductId { get; set; }
        public int? FarbicTypeId { get; set; }
        public int? GroupProductId { get; set; }
        /// <summary>Pieces of the same cart row.</summary>
        public int MinQty { get; set; } = 1;
        /// <summary>Different designs (product and fabric) in the whole cart.</summary>
        public int MinDistinctItems { get; set; } = 1;
        public long? FixedPrice { get; set; }
        [Column(TypeName = "decimal(5,2)")]
        public decimal? PercentOff { get; set; }
        public bool IsActive { get; set; } = true;
        public DateTime UpdatedAt { get; set; } = DateTime.Now;

        public virtual CustomerGroup CustomerGroup { get; set; }
        public virtual ProductVariant Variant { get; set; }
        public virtual Product Product { get; set; }
        [ForeignKey(nameof(FarbicTypeId))]
        public virtual FarbicType FarbicType { get; set; }
        [ForeignKey(nameof(GroupProductId))]
        public virtual GroupProduct GroupProduct { get; set; }
    }
}
