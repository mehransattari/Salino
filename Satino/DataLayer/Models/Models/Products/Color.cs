using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;

namespace Satino.Models
{
    public class Color
    {
        [Key]
        public int Id { get; set; }

        //_________________________________________________________________________________
        [Display(Name = "رنگ محصول")]
        [MaxLength(100, ErrorMessage = "نباید بیش تر از {1} کاراکتر باشد")]
        public string color { get; set; }
        /// <summary>"#rrggbb", or null when the owner has not chosen one; the shop then guesses it from the name.</summary>
        [System.ComponentModel.DataAnnotations.Schema.Column(TypeName = "char(7)")]
        public string HexCode { get; set; }
        public int SortOrder { get; set; }
        //_________________________________________________________________________________
        public virtual ICollection<ColorsProduct> ColorsProduct { get; set; }
    }
}