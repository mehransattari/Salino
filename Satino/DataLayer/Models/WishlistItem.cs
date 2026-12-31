using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Satino.Models
{
    public class WishlistItem
    {
        [Key]
        public int Id { get; set; }

        [Required]
        [MaxLength(64)]
        public string UserMobile { get; set; }

        public int ProductId { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.Now;

        [ForeignKey("ProductId")]
        public virtual Product Product { get; set; }
    }
}
