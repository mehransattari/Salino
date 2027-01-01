using Satino.Areas.Admin.Models;
using Satino.DataLayer;

namespace Satino.SatinoUtilities
{
    /// <summary>
    /// Makes a draft from an existing product. Both use the same photo files; CatalogImages keeps a file while any row needs it.
    /// What must be unique (code, SKU, SEO texts) stays empty, and group prices are not copied.
    /// </summary>
    public sealed class ProductCopy(SatinoContext db, ProductEditor editor)
    {
        private const string Ending = " (کپی)";

        public SaveResult Make(int id)
        {
            var form = editor.Load(id);
            if (form == null) return SaveResult.Fail("این محصول دیگر وجود ندارد.");
            var source = db.Products.AsNoTracking().First(p => p.Id == id);
            var photos = db.Galleries.Where(g => g.ProductId == id).ToDictionary(g => g.Id, g => g.ImgPath);

            var name = form.Name ?? "";
            form.Id = 0;
            form.Name = name[..Math.Min(name.Length, 100 - Ending.Length)] + Ending;
            form.Code = form.SeoTitle = form.SeoDescription = null;
            form.Publish = false;
            foreach (var image in form.Images)
            {
                image.SharedFile = photos.GetValueOrDefault(image.Id);
                image.Id = 0;
            }
            foreach (var variant in form.Variants)
            {
                variant.Id = 0;
                variant.Sku = null;
                // Counted goods belong to the first product; "unlimited" stays unlimited.
                if (variant.Stock != null) variant.Stock = 0;
                if (variant.Price == 0) variant.Active = false;
            }
            var result = editor.Save(form, Array.Empty<IFormFile>(), product =>
                (product.Imgdetail, product.ImgdetailMob, product.ImgMain, product.ImgMainMob) =
                (source.Imgdetail, source.ImgdetailMob, source.ImgMain, source.ImgMainMob));
            return result.Ok ? result with { Message = "کپی ساخته شد و پیش‌نویس است. کد، SKU و موجودی را وارد کنید." } : result;
        }
    }
}
