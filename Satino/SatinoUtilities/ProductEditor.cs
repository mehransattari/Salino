using Microsoft.EntityFrameworkCore;
using Satino.Areas.Admin.Models;
using Satino.DataLayer;
using Satino.Models;

namespace Satino.SatinoUtilities
{
    /// <summary>
    /// Reads and saves a whole product of the admin panel: texts, photos, variants, occasions and status in one transaction.
    /// Something that was sold is never deleted: it is archived, so the old orders keep their record.
    /// </summary>
    public sealed class ProductEditor(SatinoContext db, ServerUtility server, string user)
    {
        public const int MaxVariants = 300;

        /// <summary>The eight ways most products of salinotbz.ir are sold in.</summary>
        public static readonly TemplateRow[] SalinoTemplate =
        {
            new("شال", "70×190", "نخی"), new("شال", "", "موهر"),
            new("روسری", "70×70", "نخی"), new("روسری", "90×90", "نخی"), new("روسری", "135×135", "نخی"),
            new("روسری", "70×70", "ابریشم"), new("روسری", "100×100", "ابریشم"), new("روسری", "100×100", "کشمیر چهارفصل"),
        };

        // ---------- Reading ----------

        public ProductForm Load(int id)
        {
            var product = db.Products.AsNoTracking().FirstOrDefault(p => p.Id == id);
            if (product == null) return null;

            var form = new ProductForm
            {
                Id = id, Stamp = Stamp(id), Name = product.Name, Code = product.CodeKala, GroupId = product.GroupId, Collection = product.CollectionName,
                Summary = product.ShortDescription, Description = product.Description, SeoTitle = product.SeoTitle,
                SeoDescription = product.SeoDescription, Publish = product.IsShow, Archived = product.ArchivedAt != null,
                WholesaleMinQty = product.WholesaleMinQty, PackQty = product.PackQty,
                Occasions = db.MonasebatProducts.Where(m => m.ProductId == id).Select(m => m.MonasebatId).Distinct().ToList(),
                Images = Images(product),
                Variants = Variants(id)
            };
            // An older product without variants is still sold by fabric: offer the same choices as variants.
            if (form.Variants.Count == 0) form.Variants = FromFabrics(id);
            return form;
        }

        private List<ImageForm> Images(Product product)
        {
            var images = db.Galleries.AsNoTracking().Where(g => g.ProductId == product.Id && g.ImgPath != null && g.ImgPath != "")
                .OrderBy(g => g.SortOrder).ThenBy(g => g.Id).ToList();
            var form = images.OrderBy(g => g.ImgPath != product.Imgdetail)
                .Select(g => new ImageForm { Id = g.Id, Url = Url(CatalogImages.GalleryFolder, g.ImgPath), Alt = g.AltText, ColorId = g.ColorId }).ToList();
            if (OldMain(product) is { } main && images.All(g => g.ImgPath != main))
                form.Insert(0, new ImageForm { OldMain = true, Url = Url(CatalogImages.ProductFolder, main) });
            return form;
        }

        private static string Url(string folder, string name) => $"/Content/{folder}/{Uri.EscapeDataString(name)}";

        private string OldMain(Product product) => new[] { product.Imgdetail, product.ImgMain, product.ImgdetailMob, product.ImgMainMob }
            .FirstOrDefault(name => new CatalogImages(db, server).Exists(CatalogImages.ProductFolder, name));

        public List<VariantForm> Variants(int productId) =>
            db.ProductVariants.AsNoTracking().Where(v => v.ProductId == productId && v.ArchivedAt == null)
                .OrderBy(v => v.SortOrder).ThenBy(v => v.Id).AsEnumerable().Select(ToForm).ToList();

        public static VariantForm ToForm(ProductVariant v) => new()
        {
            Id = v.Id, Type = v.ProductType, FabricId = v.FarbicTypeId,
            Fabric = string.IsNullOrEmpty(v.FabricName) && string.IsNullOrEmpty(v.SizeLabel) ? v.CompositeLabel : v.FabricName,
            Size = v.SizeLabel, ColorId = v.ColorId, Price = v.Price, Discount = v.DiscountPrice,
            Stock = Stock.Shown(v),
            Sku = v.Sku, Active = v.IsActive, Version = Convert.ToBase64String(v.RowVersion)
        };

        private List<VariantForm> FromFabrics(int productId)
        {
            var colors = db.ColorsProducts.Where(c => c.ProductId == productId).OrderBy(c => c.Id).Select(c => (int?)c.ColorId).ToList()
                .Distinct().DefaultIfEmpty().ToList();
            return db.FarbicTypeProducts.Where(f => f.ProductId == productId).OrderBy(f => f.Id)
                .Select(f => new { f.FarbicTypeId, f.FarbicTypes.tiltle, f.FarbicTypes.PriceMain }).AsEnumerable().DistinctBy(f => f.FarbicTypeId)
                .SelectMany(f => colors.Select(color => new VariantForm { FabricId = f.FarbicTypeId, Fabric = f.tiltle, ColorId = color, Price = f.PriceMain }))
                .ToList();
        }

        /// <summary>What each product still needs before customers may see it; a complete product is not in the answer.</summary>
        public Dictionary<int, string> Missing(IReadOnlyCollection<int> ids)
        {
            var rows = db.Products.Where(p => ids.Contains(p.Id)).Select(p => new
            {
                p.Id,
                Image = (p.Imgdetail ?? "") != "" || (p.ImgMain ?? "") != "",
                Price = db.ProductVariants.Any(v => v.ProductId == p.Id)
                    ? db.ProductVariants.Any(v => v.ProductId == p.Id && v.ArchivedAt == null && v.IsActive && v.Price > 0)
                    : db.FarbicTypeProducts.Any(f => f.ProductId == p.Id && f.FarbicTypes.IsShow && f.FarbicTypes.PriceMain > 0)
            }).ToList();
            return rows.Where(r => !r.Image || !r.Price)
                .ToDictionary(r => r.Id, r => MissingText(r.Image, r.Price));
        }

        private static string MissingText(bool image, bool price) =>
            string.Join(" و ", new[] { image ? null : "عکس", price ? null : "یک تنوع فعال با قیمت" }.Where(x => x != null));

        // ---------- Saving ----------

        /// <summary>The error Save would answer with, or null. Nothing is stored.</summary>
        public SaveResult Check(ProductForm form, Action<Product> more = null)
        {
            var error = Fill(form, Array.Empty<IFormFile>(), more, out _);
            db.ChangeTracker.Clear();
            return error;
        }

        /// <param name="more">Sets what the form has no field for, before the checks of publishing.</param>
        private SaveResult Fill(ProductForm form, IReadOnlyList<IFormFile> files, Action<Product> more, out Product product)
        {
            product = form.Id > 0 ? db.Products.Find(form.Id) : new Product { IsShow = false, ArchivedAt = null };
            if (product == null) return SaveResult.Fail("این محصول دیگر وجود ندارد.");
            var before = product.IsShow;

            if (SetTexts(product, form) is { } textError) return textError;
            more?.Invoke(product);
            for (var i = 0; i < files.Count; i++)
                if (CatalogImages.Check(files[i]) is { } imageError) return SaveResult.Fail($"تصویر «{files[i].FileName}»: {imageError}", "images");

            var stored = form.Id > 0 ? db.ProductVariants.Where(v => v.ProductId == form.Id).ToList() : new List<ProductVariant>();
            if (SetVariants(product, form.Variants, stored) is { } variantError) return variantError;

            if (form.Publish && !before)
            {
                if (product.ArchivedAt != null) return SaveResult.Fail("این محصول بایگانی شده است. اول آن را از بایگانی بیرون بیاورید.", "publish");
                var missing = MissingText(form.Images.Count > 0, form.Variants.Any(v => v.Active && v.Price > 0));
                if (missing != "") return SaveResult.Fail($"برای انتشار این‌ها کم است: {missing}. می‌توانید فعلاً به‌صورت پیش‌نویس ذخیره کنید.", "publish");
            }
            product.IsShow = form.Publish && product.ArchivedAt == null;
            product.UpdatedAt = DateTime.Now;
            return null;
        }

        public SaveResult Save(ProductForm form, IReadOnlyList<IFormFile> files, Action<Product> more = null)
        {
            if (Fill(form, files, more, out var product) is { } error) return error;

            var images = new CatalogImages(db, server);
            try
            {
                images.Commit(() =>
                {
                    using var transaction = db.Database.BeginTransaction();
                    if (form.Id == 0) db.Products.Add(product);
                    // Rows missing from the form are deleted, so an outdated page must not be saved.
                    else if (Stamp(form.Id, true) != form.Stamp) throw new DbUpdateConcurrencyException();
                    SaveWithSkus();
                    // The single colour of older products has no field here; it goes once the variants say otherwise.
                    if (form.Variants.Any(v => v.ColorId != null) && form.Variants.All(v => v.ColorId != product.ColorId)) product.ColorId = null;
                    SetImages(product, form.Images, files, images);
                    SetLinks(product.Id, form);
                    db.SaveChanges();
                    transaction.Commit();
                });
            }
            catch (DbUpdateConcurrencyException)
            {
                return SaveResult.Fail(ChangedElsewhere, "variants");
            }
            catch (DbUpdateException e) when (e.InnerException?.Message.Contains("UX_ProductVariants_Sku") == true)
            {
                return SaveResult.Fail("یک SKU تکراری است. SKU هر تنوع باید یکتا باشد.", "variants");
            }
            return new SaveResult(true, product.IsShow ? "محصول ذخیره شد و در فروشگاه دیده می‌شود." : "محصول ذخیره شد. هنوز در فروشگاه دیده نمی‌شود.", product.Id);
        }

        public const string ChangedElsewhere = "این محصول هم‌زمان جای دیگری عوض شده است. صفحه را تازه کنید و دوباره تغییر دهید.";

        /// <summary>Changes whenever the product, its list of variants or its list of photos does.</summary>
        private string Stamp(int id, bool hold = false)
        {
            // With hold, another save of the same product waits until this one is finished.
            if (hold) db.Database.ExecuteSql($"SELECT Id FROM dbo.Products WITH (UPDLOCK, HOLDLOCK) WHERE Id = {id}");
            var changed = db.Products.Where(p => p.Id == id).Select(p => p.UpdatedAt).FirstOrDefault();
            var variants = db.ProductVariants.Where(v => v.ProductId == id && v.ArchivedAt == null).OrderBy(v => v.Id).Select(v => v.Id).ToList();
            var photos = db.Galleries.Where(g => g.ProductId == id).OrderBy(g => g.Id).Select(g => g.Id).ToList();
            return $"{changed?.Ticks}|{string.Join(',', variants)}|{string.Join(',', photos)}";
        }

        /// <summary>Frees the old SKUs first, so a code can move to another variant without meeting the unique index.</summary>
        private void SaveWithSkus()
        {
            var changed = db.ChangeTracker.Entries<ProductVariant>()
                .Where(e => e.Entity.Sku != null && (e.State == EntityState.Added || e.Property(v => v.Sku).IsModified))
                .Select(e => (Variant: e.Entity, e.Entity.Sku)).ToList();
            foreach (var (variant, _) in changed) variant.Sku = null;
            db.SaveChanges();
            foreach (var (variant, sku) in changed) variant.Sku = sku;
            db.SaveChanges();
        }

        private SaveResult SetTexts(Product product, ProductForm form)
        {
            string name = Clean(form.Name), code = Clean(form.Code), collection = Clean(form.Collection), summary = Clean(form.Summary),
                seoTitle = Clean(form.SeoTitle), seoDescription = Clean(form.SeoDescription);
            if (name == null) return SaveResult.Fail("نام محصول را وارد کنید.", "name");
            foreach (var (value, max, label, field) in new[]
            {
                (name, 100, "نام محصول", "name"), (code, 100, "کد محصول", "code"), (collection, 120, "کالکشن", "collection"),
                (summary, 500, "توضیح کوتاه", "summary"), (seoTitle, 150, "عنوان سئو", "seoTitle"), (seoDescription, 300, "توضیح سئو", "seoDescription")
            })
                if (value?.Length > max) return SaveResult.Fail($"{label} حداکثر {max} نویسه است.", field);
            if (form.WholesaleMinQty is < 1 or > 100_000) return SaveResult.Fail("حداقل عمده باید عددی از ۱ به بالا باشد.", "wholesaleMinQty");
            if (form.PackQty is < 1 or > 100_000) return SaveResult.Fail("تعداد در بسته باید عددی از ۱ به بالا باشد.", "packQty");
            if (!db.groupProducts.Any(g => g.Id == form.GroupId)) return SaveResult.Fail("دستهٔ محصول را انتخاب کنید.", "groupId");
            if (CodeIsTaken(code, product)) return SaveResult.Fail("این کد برای محصول دیگری ثبت شده است.", "code");

            product.Name = name;
            product.CodeKala = code;
            product.GroupId = form.GroupId;
            product.CollectionName = collection;
            product.ShortDescription = summary;
            product.Description = form.Description;
            product.SeoTitle = seoTitle;
            product.SeoDescription = seoDescription;
            product.WholesaleMinQty = form.WholesaleMinQty;
            product.PackQty = form.PackQty;
            return null;
        }

        /// <summary>An old duplicate code does not block other edits of its product.</summary>
        private bool CodeIsTaken(string code, Product product) =>
            code != null && code != product.CodeKala?.Trim() && db.Products.Any(p => p.Id != product.Id && p.CodeKala.Trim() == code);

        private SaveResult SetVariants(Product product, List<VariantForm> rows, List<ProductVariant> stored)
        {
            if (rows.Count > MaxVariants) return SaveResult.Fail($"هر محصول حداکثر {MaxVariants} تنوع می‌تواند داشته باشد.", "variants");
            if (CheckPrices(rows) is { } priceError) return priceError;
            var fabrics = db.FarbicTypes.ToDictionary(f => f.Id, f => f.tiltle);
            var colors = db.Colors.Select(c => c.Id).ToHashSet();
            var keys = new HashSet<string>();
            var kept = new HashSet<ProductVariant>();

            for (var i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                if ((row.FabricId is { } f && !fabrics.ContainsKey(f)) || (row.ColorId is { } c && !colors.Contains(c)))
                    return SaveResult.Fail($"تنوع {i + 1}: پارچه یا رنگ انتخاب‌شده دیگر وجود ندارد.", "variants");

                string type = Clean(row.Type) ?? "", fabric = (row.FabricId is { } id ? Clean(fabrics[id]) : Clean(row.Fabric)) ?? "", size = SizeText(row.Size);
                if (type.Length > 80 || fabric.Length > 100 || size.Length > 80 || size.Length + fabric.Length + 1 > 150 || Clean(row.Sku)?.Length > 100)
                    return SaveResult.Fail($"تنوع {i + 1}: نام نوع، جنس، سایز یا SKU بیش از اندازه بلند است.", "variants");
                if (type == "" && fabric == "" && size == "" && row.ColorId == null)
                    return SaveResult.Fail($"تنوع {i + 1}: دست‌کم نوع، جنس، سایز یا رنگ را مشخص کنید.", "variants");
                if (!keys.Add(Key(type, fabric, size, row.ColorId)))
                    return SaveResult.Fail($"تنوع {i + 1} تکراری است: {ProductOffers.Describe(type, size, fabric, null)}", "variants");

                // A removed combination that was sold comes back as the same row, with its history.
                var variant = row.Id > 0
                    ? stored.Find(v => v.Id == row.Id)
                    : stored.Find(v => v.ArchivedAt != null && Key(v.ProductType, v.FabricName, v.SizeLabel, v.ColorId) == Key(type, fabric, size, row.ColorId));
                if (row.Id > 0 && variant == null) return SaveResult.Fail(ChangedElsewhere, "variants");
                if (variant == null) db.ProductVariants.Add(variant = new ProductVariant { Product = product });
                kept.Add(variant);

                var sizes = CompositeAttributeParser.Parse(size);
                if (type != (variant.ProductType ?? "")) variant.ProductType = type;
                variant.FarbicTypeId = row.FabricId;
                // Imported rows whose label could not be split keep it as it is.
                if (variant.Id == 0 || fabric != (variant.FabricName ?? "") || size != (variant.SizeLabel ?? ""))
                {
                    variant.FabricName = fabric;
                    variant.SizeLabel = size;
                    variant.CompositeLabel = $"{size} {fabric}".Trim();
                    (variant.SizeWidth, variant.SizeHeight) = (sizes.Width, sizes.Height);
                }
                variant.ColorId = row.ColorId;
                variant.SortOrder = i + 1;
                variant.ArchivedAt = null;
                SetPrice(variant, row);
            }
            if (CheckSkus(product.Id, kept) is { } skuError) return skuError;

            var gone = stored.Where(v => v.ArchivedAt == null && !kept.Contains(v)).ToList();
            var goneIds = gone.Select(v => v.Id).ToList();
            var sold = db.FactorDetails.Where(d => d.VariantId != null && goneIds.Contains(d.VariantId.Value)).Select(d => d.VariantId.Value).ToHashSet();
            foreach (var variant in gone)
            {
                if (!sold.Contains(variant.Id))
                {
                    db.ProductVariants.Remove(variant);
                    continue;
                }
                variant.ArchivedAt = DateTime.Now;
                variant.IsActive = false;
                variant.Sku = null;
            }
            return null;
        }

        /// <summary>Saves only the price and stock of existing variants; the list of variants itself stays.</summary>
        public SaveResult SetPrices(int productId, List<VariantForm> rows)
        {
            if (CheckPrices(rows) is { } error) return error;
            var ids = rows.Select(r => r.Id).ToList();
            var stored = db.ProductVariants.Where(v => v.ProductId == productId && v.ArchivedAt == null && ids.Contains(v.Id)).ToDictionary(v => v.Id);
            if (stored.Count != rows.Count) return SaveResult.Fail(ChangedElsewhere, "variants");
            foreach (var row in rows)
            {
                row.Sku = stored[row.Id].Sku;
                SetPrice(stored[row.Id], row);
            }
            return null;
        }

        private static SaveResult CheckPrices(List<VariantForm> rows)
        {
            for (var i = 0; i < rows.Count; i++)
                if (PriceError(rows[i]) is { } error) return SaveResult.Fail($"تنوع {i + 1}: {error}", "variants");
            return null;
        }

        // A switched-off variant may wait for its price.
        public static string PriceError(VariantForm row) =>
            row.Price < 0 || row.Price > int.MaxValue ? "قیمت درست نیست."
            : row.Price == 0 && row.Active ? "قیمت را وارد کنید یا تنوع را غیرفعال کنید."
            : row.Discount <= 0 || row.Discount >= row.Price ? "قیمت حراج باید بیشتر از صفر و کمتر از قیمت اصلی باشد."
            : row.Stock < 0 ? "موجودی نمی‌تواند منفی باشد." : null;

        private void SetPrice(ProductVariant variant, VariantForm row)
        {
            // The update is refused when this row changed after the page was opened.
            if (variant.Id > 0 && row.Id > 0)
                db.Entry(variant).Property(v => v.RowVersion).OriginalValue = Version(row.Version);
            variant.Price = row.Price;
            variant.DiscountPrice = row.Discount;
            new Stock(db).Set(variant, row.Stock, user);
            variant.IsActive = row.Active;
            variant.Sku = Clean(row.Sku);
            if (db.Entry(variant).State is EntityState.Modified or EntityState.Added) variant.UpdatedAt = DateTime.Now;
        }

        public static byte[] Version(string text)
        {
            var bytes = new byte[8];
            return Convert.TryFromBase64String(text ?? "", bytes, out var length) && length == 8 ? bytes : new byte[8];
        }

        private SaveResult CheckSkus(int productId, HashSet<ProductVariant> kept)
        {
            var skus = kept.Where(v => v.Sku != null).ToList();
            var twice = skus.GroupBy(v => v.Sku, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1)?.Key;
            if (twice == null)
            {
                var texts = skus.Select(v => v.Sku).ToList();
                twice = db.ProductVariants.Where(v => texts.Contains(v.Sku) && v.ProductId != productId).Select(v => v.Sku).FirstOrDefault();
            }
            return twice == null ? null : SaveResult.Fail($"SKU «{twice}» برای تنوع دیگری ثبت شده است.", "variants");
        }

        private void SetImages(Product product, List<ImageForm> rows, IReadOnlyList<IFormFile> files, CatalogImages images)
        {
            var stored = db.Galleries.Where(g => g.ProductId == product.Id).ToList();
            var colors = db.Colors.Select(c => c.Id).ToHashSet();
            var kept = new List<Gallery>();
            foreach (var row in rows)
            {
                var photo = stored.Find(g => g.Id == row.Id);
                if (photo == null)
                {
                    string name = null;
                    if (row.File is { } index && index >= 0 && index < files.Count)
                        name = images.Replace(files[index], null, CatalogImages.GalleryFolder, "Gallery");
                    else if (row.OldMain && OldMain(product) is { } main)
                        images.CopyMainToGallery(name = main);
                    else name = row.SharedFile;
                    if (name == null) continue; // removed meanwhile in another window
                    db.Galleries.Add(photo = new Gallery { ProductId = product.Id, ImgPath = name });
                }
                kept.Add(photo);
                photo.SortOrder = kept.Count;
                photo.AltText = Cut(Clean(row.Alt), 200);
                photo.ColorId = row.ColorId is { } color && colors.Contains(color) ? color : null;
            }
            foreach (var photo in stored.Except(kept))
            {
                images.Remove(CatalogImages.GalleryFolder, photo.ImgPath);
                db.Galleries.Remove(photo);
            }
            // A row whose file is lost cannot be the main photo.
            var first = kept.FirstOrDefault(g => images.Exists(CatalogImages.GalleryFolder, g.ImgPath))?.ImgPath;
            if (first != product.Imgdetail || (first != null && !images.Exists(CatalogImages.ProductFolder, first))) images.SetMain(product, first);
        }

        /// <summary>The colour and fabric links follow the variants: the shop filters and the wholesale page read them.</summary>
        private void SetLinks(int productId, ProductForm form)
        {
            var occasions = db.Monasebats.Select(m => m.Id).ToHashSet();
            var links = db.MonasebatProducts.Where(m => m.ProductId == productId).ToList();
            db.MonasebatProducts.RemoveRange(links.Where(m => !form.Occasions.Contains(m.MonasebatId)));
            foreach (var id in form.Occasions.Distinct().Where(id => occasions.Contains(id) && links.All(m => m.MonasebatId != id)))
                db.MonasebatProducts.Add(new MonasebatProducts { ProductId = productId, MonasebatId = id });

            var colorIds = form.Variants.Where(v => v.ColorId != null).Select(v => v.ColorId.Value).Distinct().ToList();
            var colors = db.ColorsProducts.Where(c => c.ProductId == productId).ToList();
            db.ColorsProducts.RemoveRange(colors.Where(c => !colorIds.Contains(c.ColorId)));
            foreach (var id in colorIds.Where(id => colors.All(c => c.ColorId != id)))
                db.ColorsProducts.Add(new ColorsProduct { ProductId = productId, ColorId = id });

            var fabricIds = form.Variants.Where(v => v.FabricId != null).Select(v => v.FabricId.Value).Distinct().ToList();
            var fabrics = db.FarbicTypeProducts.Where(f => f.ProductId == productId).ToList();
            db.FarbicTypeProducts.RemoveRange(fabrics.Where(f => !fabricIds.Contains(f.FarbicTypeId)));
            foreach (var id in fabricIds.Where(id => fabrics.All(f => f.FarbicTypeId != id)))
                db.FarbicTypeProducts.Add(new FarbicTypeProducts { ProductId = productId, FarbicTypeId = id });
        }

        // ---------- Removing ----------

        /// <summary>Deletes a product nobody ordered; one with orders is archived instead.</summary>
        public SaveResult Delete(int id)
        {
            var product = db.Products.Find(id);
            if (product == null) return SaveResult.Fail("این محصول دیگر وجود ندارد.");
            // FactorDetails.ProductId has no foreign key, so the database would not stop this.
            if (db.FactorDetails.Any(d => d.ProductId == id))
            {
                Archive(product);
                db.SaveChanges();
                return new SaveResult(true, "این محصول در سفارش‌ها ثبت شده است؛ به‌جای حذف، بایگانی شد.", id);
            }
            var images = new CatalogImages(db, server);
            foreach (var name in new[] { product.ImgMain, product.Imgdetail, product.ImgMainMob, product.ImgdetailMob })
                images.Remove(CatalogImages.ProductFolder, name);
            foreach (var name in db.Galleries.Where(g => g.ProductId == id).Select(g => g.ImgPath).ToList())
                images.Remove(CatalogImages.GalleryFolder, name);
            db.PriceRules.RemoveRange(db.PriceRules.Where(r => r.ProductId == id));
            // This link has no foreign key to the product, so the database would leave it behind.
            db.ColorsProducts.RemoveRange(db.ColorsProducts.Where(c => c.ProductId == id));
            db.Products.Remove(product);
            images.Commit();
            return new SaveResult(true, "محصول حذف شد.");
        }

        public static void Archive(Product product)
        {
            product.ArchivedAt ??= DateTime.Now;
            product.IsShow = false;
        }

        // ---------- Text ----------

        public static string Clean(string text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

        private static string Cut(string text, int max) => text?.Length > max ? text[..max] : text;

        /// <summary>"190*70" and "۷۰×۱۹۰" are the same size; other names, such as "فری‌سایز", stay as they are.</summary>
        public static string SizeText(string size)
        {
            var parsed = CompositeAttributeParser.Parse(size);
            return parsed.SizeLabel != "" && parsed.Fabric == "" ? parsed.SizeLabel : Clean(size) ?? "";
        }

        private static string Key(string type, string fabric, string size, int? colorId) => $"{type}|{fabric}|{size}|{colorId}";
    }
}
