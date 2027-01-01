using System.Security.Cryptography;
using System.Text.Json;
using Satino.Areas.Admin.Models;
using Satino.DataLayer;
using Satino.Models;

namespace Satino.SatinoUtilities
{
    /// <summary>
    /// The catalog as a CSV file with one row per variant, and the import of the same file. A product is found by its code, a
    /// variant by its SKU or else by type, fabric, size and colour. Nothing is ever deleted, a new product is always a draft,
    /// and every product is checked and saved by ProductEditor in its own transaction.
    /// </summary>
    public sealed class ProductTransfer(SatinoContext db, ServerUtility server, string user, ILogger log)
    {
        public const int MaxBytes = 5 * 1024 * 1024;
        public const int MaxRows = 5000;

        private const string Code = "کد محصول", Name = "نام محصول", Group = "دسته", Collection = "کالکشن", Published = "منتشرشده", Archived = "بایگانی",
            Summary = "توضیح کوتاه", SeoTitle = "عنوان سئو", SeoDescription = "توضیح سئو", Occasions = "مناسبت‌ها", WholesaleMin = "حداقل عمده", Pack = "تعداد در بسته",
            Type = "نوع", Fabric = "جنس", Size = "سایز", Color = "رنگ", Price = "قیمت", Sale = "قیمت حراج", Quantity = "موجودی", Sku = "SKU", Active = "فعال";

        private static readonly string[] ProductColumns = { Code, Name, Group, Collection, Published, Archived, Summary, SeoTitle, SeoDescription, Occasions, WholesaleMin, Pack };
        private static readonly string[] Identity = { Type, Fabric, Size, Color };
        private static readonly string[] VariantColumns = { Type, Fabric, Size, Color, Price, Sale, Quantity, Sku, Active };
        public static readonly string[] Columns = ProductColumns.Concat(VariantColumns).ToArray();

        // Two imports at the same moment could both create the same code.
        private static readonly Lock Gate = new();

        private readonly ProductEditor editor = new(db, server, user);
        private readonly Titles groups = new(db.groupProducts.OrderBy(g => g.Id).Select(g => new KeyValuePair<int, string>(g.Id, g.GroupTitle)));
        private readonly Titles fabrics = new(db.FarbicTypes.OrderBy(f => f.Id).Select(f => new KeyValuePair<int, string>(f.Id, f.tiltle)));
        private readonly Titles colors = new(db.Colors.OrderBy(c => c.Id).Select(c => new KeyValuePair<int, string>(c.Id, c.color)));
        private readonly Titles occasions = new(db.Monasebats.OrderBy(m => m.Id).Select(m => new KeyValuePair<int, string>(m.Id, m.MonasebatTitle)));

        // ---------- Export ----------

        public byte[] Export() => Csv.Write(Catalog().SelectMany(Rows).Prepend(Columns));

        private IEnumerable<string[]> Rows(ProductForm p)
        {
            var product = new[]
            {
                p.Code, p.Name, groups[p.GroupId], p.Collection, YesNo(p.Publish), YesNo(p.Archived), p.Summary, p.SeoTitle, p.SeoDescription,
                OccasionText(p.Occasions), $"{p.WholesaleMinQty}", $"{p.PackQty}"
            };
            return p.Variants.Count == 0
                ? new[] { product.Concat(VariantColumns.Select(_ => "")).ToArray() }
                : p.Variants.Select(v => product.Concat(new[]
                {
                    v.Type, v.Fabric, v.Size, colors[v.ColorId], $"{v.Price}", $"{v.Discount}", $"{v.Stock}", v.Sku, YesNo(v.Active)
                }).ToArray());
        }

        /// <summary>Every product with its variants, in three queries. Photos and the long description stay out.</summary>
        private List<ProductForm> Catalog()
        {
            var variants = db.ProductVariants.AsNoTracking().Where(v => v.ArchivedAt == null).OrderBy(v => v.SortOrder).ThenBy(v => v.Id)
                .AsEnumerable().ToLookup(v => v.ProductId, ProductEditor.ToForm);
            var links = db.MonasebatProducts.Select(m => new { m.ProductId, m.MonasebatId }).Distinct().AsEnumerable().ToLookup(m => m.ProductId, m => m.MonasebatId);
            var products = db.Products.OrderBy(p => p.Id).Select(p => new ProductForm
            {
                Id = p.Id, Code = p.CodeKala, Name = p.Name, GroupId = p.GroupId, Collection = p.CollectionName, Publish = p.IsShow, Archived = p.ArchivedAt != null,
                Summary = p.ShortDescription, SeoTitle = p.SeoTitle, SeoDescription = p.SeoDescription, WholesaleMinQty = p.WholesaleMinQty, PackQty = p.PackQty
            }).ToList();
            foreach (var product in products)
            {
                product.Variants = variants[product.Id].ToList();
                product.Occasions = links[product.Id].ToList();
            }
            return products;
        }

        // ---------- Import ----------

        /// <summary>Reads the file and compares it with the catalog; nothing is stored. Throws FormatException when the file itself is wrong.</summary>
        public TransferResult Preview(byte[] file)
        {
            var rows = ReadRows(file);
            var catalog = Catalog();
            var known = catalog.ToLookup(p => Key(p.Code));
            var skuOwners = catalog.SelectMany(p => p.Variants.Where(v => !string.IsNullOrWhiteSpace(v.Sku)).Select(v => (v.Sku, p.Id)))
                .ToDictionary(x => x.Sku, x => x.Id, StringComparer.OrdinalIgnoreCase);
            var twice = rows.Where(r => r[Sku] != null).GroupBy(r => r[Sku], StringComparer.OrdinalIgnoreCase)
                .SelectMany(g => g.Skip(1).Select(r => (Row: r, First: g.First().Number))).ToDictionary(x => x.Row, x => x.First);

            var items = new List<TransferItem>();
            foreach (var group in rows.GroupBy(r => Key(r[Code])))
            {
                var lines = group.ToList();
                var item = new TransferItem { Row = lines[0].Number, Code = lines[0][Code], Name = lines[0][Name] };
                items.Add(item);

                if (group.Key == "") lines.ForEach(r => Problem(item, r, "کد محصول خالی است. محصول با کد پیدا می‌شود؛ اول در پنل برایش کد بگذارید."));
                else if (known[group.Key].Skip(1).Any()) Problem(item, lines[0], "این کد در پنل برای چند محصول ثبت شده است.");
                foreach (var row in lines)
                {
                    if (row.Error != null) Problem(item, row, row.Error);
                    if (twice.TryGetValue(row, out var first)) Problem(item, row, $"SKU «{row[Sku]}» در ردیف {first} هم آمده است.");
                    else if (row[Sku] != null && skuOwners.TryGetValue(row[Sku], out var owner) && known[group.Key].All(p => p.Id != owner))
                        Problem(item, row, $"SKU «{row[Sku]}» برای محصول دیگری ثبت شده است.");
                }
                if (item.Problems.Count == 0) Compare(item, lines, known[group.Key].FirstOrDefault());
                if (item.Problems.Count > 0) item.Kind = TransferItem.Error;
            }
            var stamp = SHA256.HashData(file.Concat(JsonSerializer.SerializeToUtf8Bytes(items)).ToArray());
            return new TransferResult(true, null, items, Convert.ToHexString(stamp));
        }

        private void Compare(TransferItem item, List<Row> rows, ProductForm stored)
        {
            var form = stored ?? new ProductForm { Code = CompositeAttributeParser.ToLatinDigits(rows[0][Code]) };
            item.Name ??= form.Name;
            Fill(item, form, rows);
            if (item.Problems.Count > 0 || (stored != null && item.Changes.Count == 0)) return;

            if (stored != null)
            {
                // The full product, with its photos and its present state, is what gets saved.
                item.Changes.Clear();
                form = editor.Load(stored.Id);
                if (form == null) { Problem(item, rows[0], ProductEditor.ChangedElsewhere); return; }
                var offered = form.Variants.Count(v => v.Id == 0);
                Fill(item, form, rows);
                if (offered > 0) item.Changes.Add(new(item.Row, null, "تنوع", "فروش با قیمت پارچه", $"{offered:N0} تنوع با همان قیمت"));
                if (item.Problems.Count > 0) return;
            }
            item.Form = form;
            item.Kind = stored == null ? TransferItem.New : TransferItem.Changed;
            if (editor.Check(form, SetArchive(form)) is { } error) Problem(item, rows[0], error.Message);
        }

        private static Action<Product> SetArchive(ProductForm form) => product =>
        {
            if (form.Archived) ProductEditor.Archive(product);
            else product.ArchivedAt = null;
        };

        /// <summary>Saves a file that was previewed. When the file or the catalog is not what the admin saw, only a new preview comes back.</summary>
        public TransferResult Apply(byte[] file, string stamp)
        {
            lock (Gate)
            {
                var plan = Preview(file);
                if (plan.Stamp != stamp) return plan with { Message = "فایل یا محصول‌ها پس از پیش‌نمایش عوض شده‌اند. هنوز چیزی ذخیره نشده است؛ پیش‌نمایش تازه را ببینید و دوباره تأیید کنید." };

                foreach (var item in plan.Items.Where(i => i.Kind is TransferItem.New or TransferItem.Changed))
                {
                    if (SaveOne(item.Form) is not { } error) continue;
                    item.Kind = TransferItem.Error;
                    item.Changes.Clear();
                    item.Problems.Add(new(item.Row, error));
                }
                int Count(string kind) => plan.Items.Count(i => i.Kind == kind);
                return plan with
                {
                    Applied = true,
                    Message = $"{Count(TransferItem.New):N0} محصول پیش‌نویس ساخته شد، {Count(TransferItem.Changed):N0} محصول تغییر کرد، {Count(TransferItem.Same):N0} محصول بی‌تغییر بود و {Count(TransferItem.Error):N0} محصول به‌خاطر خطا ذخیره نشد."
                };
            }
        }

        private string SaveOne(ProductForm form)
        {
            try
            {
                var result = editor.Save(form, Array.Empty<IFormFile>(), SetArchive(form));
                return result.Ok ? null : result.Message;
            }
            catch (Exception e)
            {
                log.LogError(e, "Import of product {Code} failed", form.Code);
                return "ذخیره نشد. دوباره امتحان کنید.";
            }
            finally
            {
                db.ChangeTracker.Clear();
            }
        }

        // ---------- One product ----------

        private void Fill(TransferItem item, ProductForm form, List<Row> rows)
        {
            var row = rows[0];
            foreach (var other in rows.Skip(1))
                foreach (var column in ProductColumns.Skip(1).Where(c => Plain(other[c]) != Plain(row[c])))
                    Problem(item, other, $"«{column}» با ردیف {row.Number} همین محصول فرق دارد.");

            void Text(string column, string old, Action<string> set)
            {
                if (row.Has(column) && Changed(item, row, null, column, old, row[column])) set(row[column]);
            }
            Text(Name, form.Name, x => form.Name = x);
            Text(Collection, form.Collection, x => form.Collection = x);
            Text(Summary, form.Summary, x => form.Summary = x);
            Text(SeoTitle, form.SeoTitle, x => form.SeoTitle = x);
            Text(SeoDescription, form.SeoDescription, x => form.SeoDescription = x);

            if (row[Group] is { } group && !Same(groups[form.GroupId], group))
            {
                if (groups.Find(group) is { } id && Changed(item, row, null, Group, groups[form.GroupId], groups[id])) form.GroupId = id;
                else Problem(item, row, $"دستهٔ «{group}» در پنل نیست.");
            }
            if (row.Has(Occasions))
            {
                var names = (row[Occasions] ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                foreach (var name in names.Where(n => occasions.Find(n) == null)) Problem(item, row, $"مناسبت «{name}» در پنل نیست.");
                var ids = names.Select(n => occasions.Find(n) ?? 0).Distinct().ToList();
                if (Changed(item, row, null, Occasions, OccasionText(form.Occasions), OccasionText(ids))) form.Occasions = ids;
            }
            if (row.Has(WholesaleMin)) form.WholesaleMinQty = Number(item, row, null, WholesaleMin, form.WholesaleMinQty);
            if (row.Has(Pack)) form.PackQty = Number(item, row, null, Pack, form.PackQty);
            if (form.Id > 0)
            {
                form.Archived = Flag(item, row, null, Archived, form.Archived);
                // An archived product is hidden, whatever the other column says.
                form.Publish = !form.Archived && Flag(item, row, null, Published, form.Publish);
            }
            FillVariants(item, form, rows.Where(r => VariantColumns.Any(c => c != Active && r[c] != null)).ToList());
        }

        private void FillVariants(TransferItem item, ProductForm form, List<Row> rows)
        {
            // All rows are matched before any variant changes, so a changed size cannot catch the next row.
            var found = new Dictionary<VariantForm, Row>();
            var pairs = new List<(Row Row, VariantForm Variant)>();
            foreach (var row in rows)
            {
                var identity = Identity.Where(row.Has).ToList();
                var matches = form.Variants.Where(v => row[Sku] != null && string.Equals(v.Sku, row[Sku], StringComparison.OrdinalIgnoreCase)).ToList();
                if (matches.Count == 0 && identity.All(c => row[c] == null))
                {
                    Problem(item, row, "نوع، جنس، سایز، رنگ یا SKU ثبت‌شده لازم است تا تنوع شناخته شود.");
                    continue;
                }
                if (matches.Count == 0) matches = form.Variants.Where(v => identity.All(c => Same(Word(v, c), row[c]))).ToList();

                if (matches.Count > 1) Problem(item, row, "این ردیف به بیش از یک تنوع می‌خورد. SKU یا همهٔ ستون‌های نوع، جنس، سایز و رنگ را بنویسید.");
                else if (matches.Count == 1 && !found.TryAdd(matches[0], row)) Problem(item, row, $"این تنوع در ردیف {found[matches[0]].Number} هم آمده است.");
                else pairs.Add((row, matches.FirstOrDefault()));
            }
            var filled = pairs.Select(p => (p.Row, Variant: FillVariant(item, form, p.Row, p.Variant))).ToList();
            if (item.Changes.Count == 0) return;

            var taken = form.Variants.GroupBy(v => (Key(v.Type), Key(v.Fabric), Key(ProductEditor.SizeText(v.Size)), v.ColorId)).Where(g => g.Count() > 1).SelectMany(g => g).ToHashSet();
            foreach (var (row, variant) in filled.Where(p => taken.Contains(p.Variant)))
                Problem(item, row, $"تنوع «{Title(variant)}» در این محصول تکراری می‌شود.");
        }

        private VariantForm FillVariant(TransferItem item, ProductForm form, Row row, VariantForm variant)
        {
            var isNew = variant == null;
            if (isNew) form.Variants.Add(variant = new VariantForm());
            var where = isNew ? null : Title(variant);
            var before = item.Changes.Count;

            if (row.Has(Type) && !Same(variant.Type, row[Type]) && Changed(item, row, where, Type, variant.Type, row[Type])) variant.Type = row[Type];
            if (row.Has(Size) && !Same(Word(variant, Size), row[Size]) && Changed(item, row, where, Size, variant.Size, ProductEditor.SizeText(row[Size]))) variant.Size = row[Size];
            if (row.Has(Fabric) && !Same(variant.Fabric, row[Fabric]))
            {
                var id = fabrics.Find(row[Fabric]);
                if (id == null && row[Fabric] != null) Problem(item, row, $"جنس «{row[Fabric]}» در پنل نیست.");
                else if (Changed(item, row, where, Fabric, variant.Fabric, fabrics[id])) (variant.FabricId, variant.Fabric) = (id, fabrics[id]);
            }
            if (row.Has(Color) && !Same(colors[variant.ColorId], row[Color]))
            {
                var id = colors.Find(row[Color]);
                if (id == null && row[Color] != null) Problem(item, row, $"رنگ «{row[Color]}» در پنل نیست.");
                else if (Changed(item, row, where, Color, colors[variant.ColorId], colors[id])) variant.ColorId = id;
            }
            if (row.Has(Price))
            {
                if (row[Price] == null) Problem(item, row, "قیمت خالی است.");
                variant.Price = Number(item, row, where, Price, (int)Math.Min(variant.Price, int.MaxValue)) ?? 0;
            }
            if (row.Has(Sale)) variant.Discount = Number(item, row, where, Sale, (int?)variant.Discount);
            if (row.Has(Quantity)) variant.Stock = Number(item, row, where, Quantity, variant.Stock, "نامحدود");
            if (row.Has(Sku) && Changed(item, row, where, Sku, variant.Sku, row[Sku])) variant.Sku = row[Sku];
            variant.Active = Flag(item, row, where, Active, variant.Active);

            if (item.Changes.Count > before && ProductEditor.PriceError(variant) is { } error) Problem(item, row, error);
            if (!isNew) return variant;
            item.Changes.RemoveRange(before, item.Changes.Count - before);
            item.Changes.Add(new(row.Number, Title(variant), "تنوع تازه", null,
                $"{variant.Price:N0} تومان، موجودی {(variant.Stock == null ? "نامحدود" : $"{variant.Stock:N0}")}{(variant.Active ? "" : "، غیرفعال")}"));
            return variant;
        }

        private string Title(VariantForm v) => ProductOffers.Describe(v.Type, v.Size, v.Fabric, colors[v.ColorId]);

        private string Word(VariantForm v, string column) => column switch { Type => v.Type, Fabric => v.Fabric, Size => v.Size, _ => colors[v.ColorId] };

        private string OccasionText(IEnumerable<int> ids) => string.Join(" | ", ids.Order().Select(id => occasions[id]));

        // ---------- Cells ----------

        private static void Problem(TransferItem item, Row row, string text) => item.Problems.Add(new(row.Number, text));

        private static bool Changed(TransferItem item, Row row, string where, string field, string old, string value)
        {
            if (Plain(old) == Plain(value)) return false;
            item.Changes.Add(new(row.Number, where, field, Plain(old), Plain(value)));
            return true;
        }

        /// <summary>The number of a cell; the old one stays when the cell is not a number. "empty" names what an empty cell means.</summary>
        private static int? Number(TransferItem item, Row row, string where, string column, int? old, string empty = null)
        {
            int? value = null;
            if (row[column] != null)
            {
                var digits = string.Concat(CompositeAttributeParser.ToLatinDigits(row[column]).Where(c => !char.IsWhiteSpace(c) && c is not (',' or '٬' or '،')));
                if (!digits.All(char.IsAsciiDigit) || !int.TryParse(digits, out var number))
                {
                    Problem(item, row, $"{column} «{row[column]}» عدد درستی نیست.");
                    return old;
                }
                value = number;
            }
            Changed(item, row, where, column, old?.ToString("N0") ?? empty, value?.ToString("N0") ?? empty);
            return value;
        }

        /// <summary>An empty cell or a missing column leaves the state as it is.</summary>
        private static bool Flag(TransferItem item, Row row, string where, string column, bool old)
        {
            var value = Key(row[column]) switch { "" => old, "بله" or "1" or "true" or "yes" => true, "خیر" or "0" or "false" or "no" => false, _ => (bool?)null };
            if (value == null) Problem(item, row, $"«{column}» باید بله یا خیر باشد.");
            else Changed(item, row, where, column, YesNo(old), YesNo(value.Value));
            return value ?? old;
        }

        private static string YesNo(bool value) => value ? "بله" : "خیر";

        /// <summary>Line ends are ignored, because Excel rewrites them.</summary>
        private static string Plain(string text) => ProductEditor.Clean(text)?.Replace("\r\n", "\n");

        /// <summary>One spelling of a code or a name: digits, Arabic letters, case, spaces and half-spaces do not matter.</summary>
        private static string Key(string text) =>
            string.Concat(CompositeAttributeParser.ToLatinDigits(text).Replace('ي', 'ی').Replace('ك', 'ک').Where(c => !char.IsWhiteSpace(c) && c != '\u200C')).ToLowerInvariant();

        public static bool Same(string a, string b) => Key(ProductEditor.SizeText(a)) == Key(ProductEditor.SizeText(b));

        // ---------- File ----------

        private static List<Row> ReadRows(byte[] file)
        {
            var lines = Csv.Read(file);
            var header = lines.Count == 0 ? Array.Empty<string>() : lines[0];
            var columns = new Dictionary<string, int>();
            for (var i = 0; i < header.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(header[i])) continue;
                var column = Columns.FirstOrDefault(c => Key(c) == Key(header[i])) ?? throw new FormatException($"ستون «{header[i]}» شناخته نشد. نام ستون‌ها را از فایل خروجی بردارید.");
                if (!columns.TryAdd(column, i)) throw new FormatException($"ستون «{column}» دو بار آمده است.");
            }
            if (!columns.ContainsKey(Code)) throw new FormatException($"ستون «{Code}» در ردیف اول فایل نیست.");

            var rows = lines.Select((cells, i) => new Row(i + 1, cells, columns, header.Length)).Skip(1).Where(r => !r.IsBlank).ToList();
            if (rows.Count == 0) throw new FormatException("فایل هیچ محصولی ندارد.");
            if (rows.Count > MaxRows) throw new FormatException($"فایل بیش از {MaxRows:N0} ردیف دارد. آن را چند تکه کنید.");
            return rows;
        }

        private sealed class Row(int number, string[] cells, Dictionary<string, int> columns, int width)
        {
            public int Number => number;
            public bool IsBlank => cells.All(string.IsNullOrWhiteSpace);
            public string Error => cells.Length < width || cells.Skip(width).Any(c => !string.IsNullOrWhiteSpace(c)) ? "تعداد خانه‌های این ردیف با ردیف اول یکی نیست." : null;
            public bool Has(string column) => columns.ContainsKey(column);
            public string this[string column] => columns.TryGetValue(column, out var i) && i < cells.Length ? ProductEditor.Clean(cells[i]) : null;
        }

        /// <summary>The titles of one short list, by number and by spelling.</summary>
        private sealed class Titles(IEnumerable<KeyValuePair<int, string>> rows)
        {
            private readonly Dictionary<int, string> byId = rows.ToDictionary();
            private Dictionary<string, int> byName;

            public string this[int? id] => id == null ? null : byId.GetValueOrDefault(id.Value);

            public int? Find(string title)
            {
                byName ??= byId.OrderBy(t => t.Key).DistinctBy(t => Key(t.Value)).ToDictionary(t => Key(t.Value), t => t.Key);
                return byName.TryGetValue(Key(title), out var id) ? id : null;
            }
        }
    }
}
