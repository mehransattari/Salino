using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Satino.DataLayer;
using Satino.Models;

namespace Satino.Areas.Admin.Controllers.Products
{
    [Area("Admin")]
    [Authorize(Roles = "Admin1")]
    public class ProductVariantsController : Controller
    {
        private readonly SatinoContext db = new();

        public IActionResult Index(int? productId, string q = null)
        {
            var products = db.Products.AsNoTracking()
                .OrderByDescending(p => p.Id)
                .Select(p => new { p.Id, p.Name, p.CodeKala, GroupTitle = p.GroupProduct != null ? p.GroupProduct.GroupTitle : "" })
                .ToList();

            if (!string.IsNullOrWhiteSpace(q))
            {
                var term = q.Trim();
                products = products.Where(p =>
                    (p.Name ?? "").Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    (p.CodeKala ?? "").Contains(term, StringComparison.OrdinalIgnoreCase)).ToList();
            }

            ViewBag.Products = products;
            ViewBag.SelectedProductId = productId ?? products.FirstOrDefault()?.Id ?? 0;
            ViewBag.Query = q;
            ViewBag.Colors = db.Colors.AsNoTracking().OrderBy(c => c.color).ToList();
            ViewBag.Fabrics = db.FarbicTypes.AsNoTracking().OrderBy(f => f.tiltle).ToList();

            int pid = (int)ViewBag.SelectedProductId;
            var variants = pid > 0
                ? db.ProductVariants.AsNoTracking()
                    .Include(v => v.Color)
                    .Include(v => v.FarbicType)
                    .Where(v => v.ProductId == pid)
                    .OrderBy(v => v.SortOrder).ThenBy(v => v.Id)
                    .ToList()
                : new List<ProductVariant>();

            ViewBag.Product = pid > 0 ? db.Products.AsNoTracking().Include(p => p.GroupProduct).FirstOrDefault(p => p.Id == pid) : null;
            return View(variants);
        }

        [HttpGet]
        public IActionResult ByProduct(int productId)
        {
            var list = db.ProductVariants.AsNoTracking()
                .Where(v => v.ProductId == productId)
                .OrderBy(v => v.SortOrder).ThenBy(v => v.Id)
                .Select(v => new
                {
                    v.Id,
                    v.ProductId,
                    v.Sku,
                    v.ProductType,
                    v.FarbicTypeId,
                    v.FabricName,
                    v.CompositeLabel,
                    v.SizeLabel,
                    v.SizeWidth,
                    v.SizeHeight,
                    v.SizeUnit,
                    v.ColorId,
                    ColorName = v.Color != null ? v.Color.color : "",
                    v.Price,
                    v.DiscountPrice,
                    v.StockQty,
                    v.InStock,
                    v.ImagePath,
                    v.SortOrder,
                    v.IsActive
                })
                .ToList();
            return Json(new { ok = true, items = list });
        }

        [HttpPost]
        public IActionResult Save([FromBody] VariantSaveDto dto)
        {
            if (dto == null || dto.ProductId <= 0)
                return BadRequest(new { ok = false, message = "محصول انتخاب نشده است." });

            if (!db.Products.Any(p => p.Id == dto.ProductId))
                return NotFound(new { ok = false, message = "محصول یافت نشد." });

            if (dto.Price < 0)
                return BadRequest(new { ok = false, message = "قیمت عادی نمی‌تواند منفی باشد." });

            if (dto.DiscountPrice.HasValue && (dto.DiscountPrice.Value < 0 || dto.DiscountPrice.Value >= dto.Price))
                return BadRequest(new { ok = false, message = "قیمت تخفیف‌خورده باید کمتر از قیمت عادی و غیرمنفی باشد." });

            if (dto.StockQty.HasValue && dto.StockQty.Value < 0)
                return BadRequest(new { ok = false, message = "تعداد موجودی نمی‌تواند منفی باشد." });

            // Parse composite label if supplied (preserving original!)
            var parsed = CompositeAttributeParser.Parse(dto.CompositeLabel);
            string fabricName = !string.IsNullOrWhiteSpace(dto.FabricName) ? dto.FabricName.Trim() : parsed.Fabric;
            string sizeLabel = !string.IsNullOrWhiteSpace(dto.SizeLabel) ? dto.SizeLabel.Trim() : parsed.SizeLabel;
            int? width = dto.SizeWidth ?? parsed.Width;
            int? height = dto.SizeHeight ?? parsed.Height;
            string unit = !string.IsNullOrWhiteSpace(dto.SizeUnit) ? dto.SizeUnit.Trim() : parsed.Unit;
            string productType = (dto.ProductType ?? "").Trim();
            string composite = !string.IsNullOrWhiteSpace(dto.CompositeLabel)
                ? dto.CompositeLabel.Trim()
                : string.Join(" ", new[] { sizeLabel, fabricName }.Where(x => !string.IsNullOrWhiteSpace(x)));

            if (string.IsNullOrWhiteSpace(productType) && string.IsNullOrWhiteSpace(fabricName) && string.IsNullOrWhiteSpace(sizeLabel) && !dto.ColorId.HasValue)
                return BadRequest(new { ok = false, message = "حداقل یکی از ویژگی‌های نوع، جنس، سایز یا رنگ را وارد کنید." });

            // Duplicate combination check
            bool isDup = db.ProductVariants.Any(v =>
                v.ProductId == dto.ProductId &&
                v.Id != dto.Id &&
                (v.ProductType ?? "") == productType &&
                (v.FabricName ?? "") == fabricName &&
                (v.SizeLabel ?? "") == sizeLabel &&
                v.ColorId == dto.ColorId);

            if (isDup)
                return Conflict(new { ok = false, message = "ترکیب تکراری است! تنوعی با همین نوع، جنس، سایز و رنگ برای این محصول ثبت شده است." });

            ProductVariant entity;
            if (dto.Id > 0)
            {
                entity = db.ProductVariants.FirstOrDefault(v => v.Id == dto.Id && v.ProductId == dto.ProductId);
                if (entity == null)
                    return NotFound(new { ok = false, message = "تنوع مورد نظر یافت نشد." });
            }
            else
            {
                entity = new ProductVariant { ProductId = dto.ProductId };
                db.ProductVariants.Add(entity);
            }

            entity.Sku = string.IsNullOrWhiteSpace(dto.Sku) ? null : dto.Sku.Trim();
            entity.ProductType = productType;
            entity.FarbicTypeId = dto.FarbicTypeId > 0 ? dto.FarbicTypeId : null;
            entity.FabricName = fabricName;
            entity.CompositeLabel = composite;
            entity.SizeLabel = sizeLabel;
            entity.SizeWidth = width;
            entity.SizeHeight = height;
            entity.SizeUnit = unit;
            entity.ColorId = dto.ColorId > 0 ? dto.ColorId : null;
            entity.Price = dto.Price;
            entity.DiscountPrice = (dto.DiscountPrice.HasValue && dto.DiscountPrice.Value > 0) ? dto.DiscountPrice : null;
            entity.StockQty = dto.StockQty;
            entity.InStock = dto.InStock;
            entity.ImagePath = string.IsNullOrWhiteSpace(dto.ImagePath) ? null : dto.ImagePath.Trim();
            entity.SortOrder = dto.SortOrder;
            entity.IsActive = dto.IsActive;
            entity.UpdatedAt = DateTime.Now;

            db.SaveChanges();
            return Json(new { ok = true, id = entity.Id, message = "تنوع محصول با موفقیت ذخیره شد." });
        }

        [HttpPost]
        public IActionResult Delete(int id)
        {
            var entity = db.ProductVariants.Find(id);
            if (entity == null)
                return NotFound(new { ok = false, message = "تنوع یافت نشد." });

            db.ProductVariants.Remove(entity);
            db.SaveChanges();
            return Json(new { ok = true, message = "تنوع حذف شد." });
        }

        [HttpPost]
        public IActionResult ToggleActive(int id)
        {
            var entity = db.ProductVariants.Find(id);
            if (entity == null)
                return NotFound(new { ok = false, message = "تنوع یافت نشد." });

            entity.IsActive = !entity.IsActive;
            entity.UpdatedAt = DateTime.Now;
            db.SaveChanges();
            return Json(new { ok = true, isActive = entity.IsActive });
        }
    }

    public class VariantSaveDto
    {
        public int Id { get; set; }
        public int ProductId { get; set; }
        public string Sku { get; set; }
        public string ProductType { get; set; }
        public int? FarbicTypeId { get; set; }
        public string FabricName { get; set; }
        public string CompositeLabel { get; set; }
        public string SizeLabel { get; set; }
        public int? SizeWidth { get; set; }
        public int? SizeHeight { get; set; }
        public string SizeUnit { get; set; }
        public int? ColorId { get; set; }
        public long Price { get; set; }
        public long? DiscountPrice { get; set; }
        public int? StockQty { get; set; }
        public bool InStock { get; set; } = true;
        public string ImagePath { get; set; }
        public int SortOrder { get; set; }
        public bool IsActive { get; set; } = true;
    }
}
