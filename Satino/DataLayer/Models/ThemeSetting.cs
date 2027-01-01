using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Satino.Models
{
    /// <summary>The single row (Id = 1) holding the storefront and admin colour themes.</summary>
    public class ThemeSetting
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.None)]
        public int Id { get; set; } = 1;

        /// <summary>A preset key from ThemePalette, or "custom" when the accent below is used.</summary>
        [Required, Column(TypeName = "varchar(20)")]
        public string SitePreset { get; set; } = "rose";

        [Column(TypeName = "char(7)")]
        public string SiteAccent { get; set; }

        [Required, Column(TypeName = "varchar(20)")]
        public string AdminPreset { get; set; } = "rose";

        [Column(TypeName = "char(7)")]
        public string AdminAccent { get; set; }

        /// <summary>"light", "dark" or "system"; used only when a visitor has not chosen one.</summary>
        [Required, Column(TypeName = "varchar(10)")]
        public string DefaultMode { get; set; } = "light";

        public DateTime UpdatedAt { get; set; } = DateTime.Now;
    }
}
