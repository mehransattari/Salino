using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.RegularExpressions;

namespace Satino.Models
{
    /// <summary>
    /// Independent valid product variation (Type × Fabric × Size × Color) with SKU,
    /// regular/discount price, stock quantity/status, image, sort order, and active flag.
    /// Backward-compatible with legacy FarbicTypeProducts / FarbicTypes.
    /// </summary>
    public class ProductVariant
    {
        [Key]
        public int Id { get; set; }

        public int ProductId { get; set; }

        [Display(Name = "شناسه تنوع (SKU)")]
        [MaxLength(100)]
        public string Sku { get; set; }

        [Display(Name = "نوع (شال / روسری / ...)")]
        [MaxLength(80)]
        public string ProductType { get; set; }

        [Display(Name = "نوع پارچه (ارتباط با جدول پارچه)")]
        public int? FarbicTypeId { get; set; }

        [Display(Name = "نام جنس پارچه")]
        [MaxLength(100)]
        public string FabricName { get; set; }

        [Display(Name = "متن اصلی جنس و سایز")]
        [MaxLength(150)]
        public string CompositeLabel { get; set; }

        [Display(Name = "برچسب سایز")]
        [MaxLength(80)]
        public string SizeLabel { get; set; }

        [Display(Name = "عرض")]
        public int? SizeWidth { get; set; }

        [Display(Name = "طول")]
        public int? SizeHeight { get; set; }

        [Display(Name = "واحد سایز")]
        [MaxLength(20)]
        public string SizeUnit { get; set; } = "سانتی‌متر";

        [Display(Name = "رنگ")]
        public int? ColorId { get; set; }

        [Display(Name = "قیمت عادی (تومان)")]
        public long Price { get; set; }

        [Display(Name = "قیمت تخفیف‌خورده (تومان)")]
        public long? DiscountPrice { get; set; }

        [Display(Name = "تعداد موجودی")]
        public int? StockQty { get; set; }

        [Display(Name = "وضعیت موجودی")]
        public bool InStock { get; set; } = true;

        [Display(Name = "تصویر مرتبط")]
        [MaxLength(250)]
        public string ImagePath { get; set; }

        [Display(Name = "ترتیب نمایش")]
        public int SortOrder { get; set; }

        [Display(Name = "فعال")]
        public bool IsActive { get; set; } = true;

        [MaxLength(300)]
        public string SourceVariationKey { get; set; }

        public DateTime UpdatedAt { get; set; } = DateTime.Now;

        public int? LowStockThreshold { get; set; }

        /// <summary>Set when a sold variant was removed from its product; it stays for the old orders only.</summary>
        public DateTime? ArchivedAt { get; set; }

        [Timestamp]
        public byte[] RowVersion { get; set; }

        [ForeignKey("ProductId")]
        public virtual Product Product { get; set; }

        [ForeignKey("FarbicTypeId")]
        public virtual FarbicType FarbicType { get; set; }

        [ForeignKey("ColorId")]
        public virtual Color Color { get; set; }

        [NotMapped]
        public long EffectivePrice => (DiscountPrice.HasValue && DiscountPrice.Value > 0 && DiscountPrice.Value < Price)
            ? DiscountPrice.Value
            : Price;

        [NotMapped]
        public bool HasDiscount => DiscountPrice.HasValue && DiscountPrice.Value > 0 && DiscountPrice.Value < Price;

        [NotMapped]
        public bool IsAvailable => IsActive && InStock && (!StockQty.HasValue || StockQty.Value > 0);
    }

    /// <summary>
    /// Parses composite labels such as "سایز 190*70 نخی" or "۱۳۵×۱۳۵ نخی" into independent
    /// fabric name + width × height + unit while preserving the original label.
    /// </summary>
    public static class CompositeAttributeParser
    {
        private static readonly Regex SizeRegex = new(@"(\d{2,3})\s*[*×xX]\s*(\d{2,3})", RegexOptions.Compiled);

        public static string ToLatinDigits(string input)
        {
            if (string.IsNullOrEmpty(input)) return "";
            var chars = input.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                if (chars[i] is >= '۰' and <= '۹') chars[i] = (char)('0' + (chars[i] - '۰'));
                else if (chars[i] is >= '٠' and <= '٩') chars[i] = (char)('0' + (chars[i] - '٠'));
            }
            return new string(chars);
        }

        public static (string Original, int? Width, int? Height, string SizeLabel, string Unit, string Fabric) Parse(string composite)
        {
            var original = (composite ?? "").Trim();
            if (string.IsNullOrEmpty(original))
                return ("", null, null, "", "سانتی‌متر", "");

            var normalized = ToLatinDigits(original);
            int? w = null, h = null;
            string sizeLabel = "";
            string fabric = original;

            var match = SizeRegex.Match(normalized);
            if (match.Success && int.TryParse(match.Groups[1].Value, out int d1) && int.TryParse(match.Groups[2].Value, out int d2))
            {
                w = Math.Min(d1, d2);
                h = Math.Max(d1, d2);
                sizeLabel = $"{w}×{h}";
                fabric = Regex.Replace(normalized.Remove(match.Index, match.Length), @"\bسایز\b", "", RegexOptions.IgnoreCase).Trim();
                fabric = Regex.Replace(fabric, @"\s+", " ").Trim(' ', '-', '·', '/');
            }
            else
            {
                fabric = Regex.Replace(original, @"\bسایز\b", "", RegexOptions.IgnoreCase).Trim();
            }

            return (original, w, h, sizeLabel, "سانتی‌متر", fabric);
        }
    }
}
