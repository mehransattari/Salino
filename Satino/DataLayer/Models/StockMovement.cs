using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Satino.Models
{
    /// <summary>One change of a variant's stock. Written by <see cref="SatinoUtilities.Stock"/> only.</summary>
    public class StockMovement
    {
        public const string Sale = "sale", Return = "return", Change = "change", Edit = "edit";

        [Key]
        public int Id { get; set; }
        public int VariantId { get; set; }
        public int Delta { get; set; }
        /// <summary>Null while the stock of the variant was not counted.</summary>
        public int? QtyAfter { get; set; }
        [MaxLength(20)]
        public string Reason { get; set; }
        public int? FactorDetailId { get; set; }
        [MaxLength(300)]
        public string Note { get; set; }
        [MaxLength(64)]
        public string CreatedBy { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.Now;

        [ForeignKey("VariantId")]
        public virtual ProductVariant Variant { get; set; }
    }
}
