using Satino.DataLayer;
using System;
using System.Collections.Generic;
using System.Linq;
using Satino.Models;
using Satino.ViewModels;
using System.Net;
using System.IO;

using Satino.Security;
using Satino.Convertor;
using System.Threading;

namespace Satino.Controllers
{
    public class ProductController : SatinoController
    {
        SatinoContext db = new SatinoContext();

        #region ShowProducts
        [HttpGet]
        public ActionResult LiveSearch(string q)
        {
            q = (q ?? "").Trim();
            if (q.Length < 1)
                return Json(new { items = Array.Empty<object>(), total = 0 });

            var latin = q.ConvertToNumberEnglish();
            var persian = q.ConvertToNumberPersioan();

            var matches = db.Products.AsNoTracking()
                .Where(p => p.IsShow && (
                    p.Name.Contains(q) ||
                    p.CodeKala.Contains(latin) ||
                    p.CodeKala.Contains(persian) ||
                    p.GroupProduct.GroupTitle.Contains(q) ||
                    p.Color.color.Contains(q)));

            var total = matches.Count();
            var rows = matches
                .OrderByDescending(p => p.Id)
                .Take(6)
                .Select(p => new
                {
                    p.Id,
                    p.Name,
                    p.CodeKala,
                    GroupTitle = p.GroupProduct != null ? p.GroupProduct.GroupTitle : "",
                    p.ImgMain,
                    p.Imgdetail,
                    MinPrice = db.FarbicTypeProducts
                        .Where(f => f.ProductId == p.Id)
                        .Join(db.FarbicTypes.Where(ft => ft.IsShow), f => f.FarbicTypeId, ft => ft.Id, (f, ft) => (long?)ft.PriceMain)
                        .Min()
                })
                .ToList();

            var items = rows.Select(p => new
            {
                id = p.Id,
                name = string.IsNullOrWhiteSpace(p.Name) ? p.CodeKala : p.Name,
                code = p.CodeKala ?? "",
                group = p.GroupTitle ?? "",
                img = !string.IsNullOrWhiteSpace(p.ImgMain) ? p.ImgMain : (p.Imgdetail ?? ""),
                price = p.MinPrice ?? 0,
                url = Url.Action("DetailProduct", "Product", new { id = p.Id })
            }).ToList();

            return Json(new { items, total });
        }

        [HttpPost]
        public ActionResult Search(string search) =>
            RedirectToAction(nameof(ListProducts), new { query = search });

        [HttpPost]
        public ActionResult SearchByCodeKala(string search, int? groupId) =>
            RedirectToAction(nameof(ListProducts), new { id = groupId, code = search });

        [HttpPost]
        public ActionResult SearchByColorKala(int? ColorId, int? groupId) =>
            RedirectToAction(nameof(ListProducts), new { id = groupId, colorId = ColorId });

        [HttpPost]
        public ActionResult SearchByMonasebat(string search, int? groupId) =>
            RedirectToAction(nameof(ListProducts), new { id = groupId, occasion = search });

        [HttpGet]
        public ActionResult GetVariants(int productId)
        {
            var variants = db.ProductVariants.AsNoTracking()
                .Where(v => v.ProductId == productId && v.IsActive)
                .OrderBy(v => v.SortOrder).ThenBy(v => v.Id)
                .Select(v => new
                {
                    id = v.Id,
                    sku = v.Sku ?? "",
                    productType = v.ProductType ?? "",
                    fabricName = v.FabricName ?? "",
                    farbicTypeId = v.FarbicTypeId,
                    compositeLabel = v.CompositeLabel ?? "",
                    sizeLabel = v.SizeLabel ?? "",
                    sizeUnit = v.SizeUnit ?? "سانتی‌متر",
                    colorId = v.ColorId,
                    colorName = v.Color != null ? v.Color.color : "",
                    price = v.Price,
                    discountPrice = v.DiscountPrice,
                    effectivePrice = (v.DiscountPrice.HasValue && v.DiscountPrice.Value > 0 && v.DiscountPrice.Value < v.Price) ? v.DiscountPrice.Value : v.Price,
                    hasDiscount = v.DiscountPrice.HasValue && v.DiscountPrice.Value > 0 && v.DiscountPrice.Value < v.Price,
                    stockQty = v.StockQty,
                    inStock = v.InStock && (!v.StockQty.HasValue || v.StockQty.Value > 0),
                    imagePath = v.ImagePath ?? ""
                })
                .ToList();
            return Json(new { ok = true, items = variants });
        }

        [HttpPost]
        public ActionResult ToggleWishlist(int productId)
        {
            if (!User.Identity.IsAuthenticated)
                return Json(new { ok = false, requiresLogin = true, message = "برای افزودن به علاقه‌مندی‌ها وارد حساب شوید." });

            var mobile = User.Identity.Name;
            var existing = db.WishlistItems.FirstOrDefault(w => w.UserMobile == mobile && w.ProductId == productId);
            bool saved;
            if (existing != null)
            {
                db.WishlistItems.Remove(existing);
                saved = false;
            }
            else
            {
                db.WishlistItems.Add(new WishlistItem { UserMobile = mobile, ProductId = productId, CreatedAt = DateTime.Now });
                saved = true;
            }
            db.SaveChanges();
            int count = db.WishlistItems.Count(w => w.UserMobile == mobile);
            return Json(new { ok = true, saved, count });
        }

        [HttpGet]
        public ActionResult Wishlist()
        {
            if (!User.Identity.IsAuthenticated)
                return Redirect("/User/login");

            var mobile = User.Identity.Name;
            var items = db.WishlistItems.AsNoTracking()
                .Where(w => w.UserMobile == mobile)
                .OrderByDescending(w => w.CreatedAt)
                .Select(w => w.Product)
                .Include(p => p.GroupProduct)
                .ToList();

            var ids = items.Select(p => p.Id).ToList();
            ViewBag.Prices = db.FarbicTypeProducts.AsNoTracking()
                .Where(v => ids.Contains(v.ProductId) && v.FarbicTypes.IsShow && v.FarbicTypes.PriceMain > 0)
                .GroupBy(v => v.ProductId).Select(g => new { Id = g.Key, Price = g.Min(v => v.FarbicTypes.PriceMain) })
                .ToDictionary(v => v.Id, v => v.Price);

            return View(items);
        }

        #region ListProduct With Scroll Page
        public ActionResult ListProducts(int? id, int page = 1, string code = null, string query = null,
            int? colorId = null, int? occasion = null, string search_CodeKala = null, string sort = null,
            bool available = false, string collection = null, long? minPrice = null, long? maxPrice = null,
            bool onSale = false, string jens = null)
        {
            code = (code ?? search_CodeKala)?.Trim();
            query = query?.Trim();
            collection = collection?.Trim();
            jens = jens?.Trim();

            var products = db.Products.AsNoTracking().Include(p => p.GroupProduct).Where(p => p.IsShow);
            if (id.HasValue && id != 0)
                products = products.Where(p => p.GroupId == id);
            if (!string.IsNullOrEmpty(code))
            {
                var latin = code.ConvertToNumberEnglish();
                var persian = code.ConvertToNumberPersioan();
                products = products.Where(p => p.CodeKala.Contains(latin) || p.CodeKala.Contains(persian));
            }
            if (!string.IsNullOrEmpty(query))
            {
                var latin = query.ConvertToNumberEnglish();
                var persian = query.ConvertToNumberPersioan();
                products = products.Where(p => p.Name.Contains(query) || p.Description.Contains(query) ||
                    p.GroupProduct.GroupTitle.Contains(query) || p.Color.color.Contains(query) ||
                    p.CollectionName.Contains(query) ||
                    p.CodeKala.Contains(latin) || p.CodeKala.Contains(persian));
            }
            if (!string.IsNullOrEmpty(collection))
                products = products.Where(p => p.CollectionName == collection);
            if (colorId > 0)
                products = products.Where(p => p.ColorId == colorId || db.ColorsProducts.Any(c => c.ProductId == p.Id && c.ColorId == colorId) || db.ProductVariants.Any(v => v.ProductId == p.Id && v.IsActive && v.ColorId == colorId));
            if (occasion > 0)
                products = products.Where(p => db.MonasebatProducts.Any(m => m.ProductId == p.Id && m.MonasebatId == occasion));
            if (!string.IsNullOrEmpty(jens))
            {
                var norm = CompositeAttributeParser.ToLatinDigits(jens);
                products = products.Where(p => db.ProductVariants.Any(v => v.ProductId == p.Id && v.IsActive &&
                    (v.CompositeLabel.Contains(jens) || v.CompositeLabel.Contains(norm) || (v.SizeLabel + " " + v.FabricName).Contains(norm))));
            }
            if (onSale)
                products = products.Where(p => db.ProductVariants.Any(v => v.ProductId == p.Id && v.IsActive && v.DiscountPrice != null && v.DiscountPrice > 0 && v.DiscountPrice < v.Price));
            if (minPrice.HasValue && minPrice.Value > 0)
                products = products.Where(p =>
                    db.ProductVariants.Any(v => v.ProductId == p.Id && v.IsActive && (v.DiscountPrice ?? v.Price) >= minPrice.Value) ||
                    db.FarbicTypeProducts.Any(v => v.ProductId == p.Id && v.FarbicTypes.IsShow && v.FarbicTypes.PriceMain >= minPrice.Value));
            if (maxPrice.HasValue && maxPrice.Value > 0)
                products = products.Where(p =>
                    db.ProductVariants.Any(v => v.ProductId == p.Id && v.IsActive && (v.DiscountPrice ?? v.Price) <= maxPrice.Value) ||
                    db.FarbicTypeProducts.Any(v => v.ProductId == p.Id && v.FarbicTypes.IsShow && v.FarbicTypes.PriceMain <= maxPrice.Value));
            if (available)
                products = products.Where(p =>
                    db.ProductVariants.Any(v => v.ProductId == p.Id && v.IsActive && v.InStock && (v.StockQty == null || v.StockQty > 0)) ||
                    db.FarbicTypeProducts.Any(v => v.ProductId == p.Id && v.FarbicTypes.IsShow && v.FarbicTypes.PriceMain > 0));

            var total = products.Count();
            page = Math.Clamp(page, 1, Math.Max(1, (int)Math.Ceiling(total / 18d)));
            IOrderedQueryable<Satino.Models.Product> ordered = sort switch
            {
                "popular" => products.OrderByDescending(p => p.Seen).ThenByDescending(p => p.Id),
                "price_asc" => products.OrderBy(p =>
                    db.ProductVariants.Where(v => v.ProductId == p.Id && v.IsActive && v.Price > 0)
                        .Select(v => (long?)(v.DiscountPrice ?? v.Price)).Min()
                    ?? db.FarbicTypeProducts.Where(v => v.ProductId == p.Id && v.FarbicTypes.IsShow && v.FarbicTypes.PriceMain > 0)
                        .Select(v => (long?)v.FarbicTypes.PriceMain).Min()
                    ?? long.MaxValue).ThenByDescending(p => p.Id),
                "price_desc" => products.OrderByDescending(p =>
                    db.ProductVariants.Where(v => v.ProductId == p.Id && v.IsActive && v.Price > 0)
                        .Select(v => (long?)(v.DiscountPrice ?? v.Price)).Min()
                    ?? db.FarbicTypeProducts.Where(v => v.ProductId == p.Id && v.FarbicTypes.IsShow && v.FarbicTypes.PriceMain > 0)
                        .Select(v => (long?)v.FarbicTypes.PriceMain).Min()
                    ?? -1L).ThenByDescending(p => p.Id),
                _ => products.OrderByDescending(p => p.CreateDateEnglish).ThenByDescending(p => p.Id)
            };
            var items = ordered.Skip((page - 1) * 18).Take(18).ToList();
            var ids = items.Select(p => p.Id).ToList();

            var legacyPrices = db.FarbicTypeProducts.AsNoTracking().Where(v => ids.Contains(v.ProductId) && v.FarbicTypes.IsShow && v.FarbicTypes.PriceMain > 0)
                .GroupBy(v => v.ProductId).Select(g => new { Id = g.Key, Price = g.Min(v => v.FarbicTypes.PriceMain) })
                .ToDictionary(v => v.Id, v => v.Price);
            var variantPrices = db.ProductVariants.AsNoTracking().Where(v => ids.Contains(v.ProductId) && v.IsActive && v.Price > 0)
                .GroupBy(v => v.ProductId).Select(g => new { Id = g.Key, Price = g.Min(v => v.DiscountPrice.HasValue && v.DiscountPrice > 0 && v.DiscountPrice < v.Price ? v.DiscountPrice.Value : v.Price) })
                .ToDictionary(v => v.Id, v => v.Price);
            foreach (var kv in variantPrices) legacyPrices[kv.Key] = kv.Value;

            ViewBag.Prices = legacyPrices;
            ViewBag.ProductColors = ids.Count == 0
                ? new Dictionary<int, List<string>>()
                : db.ColorsProducts.AsNoTracking().Where(c => ids.Contains(c.ProductId))
                    .Select(c => new { c.ProductId, Name = c.color.color }).ToList()
                    .GroupBy(c => c.ProductId)
                    .ToDictionary(g => g.Key, g => g.Select(x => x.Name).Distinct().Take(4).ToList());
            ViewBag.WishlistIds = User.Identity.IsAuthenticated
                ? db.WishlistItems.AsNoTracking().Where(w => w.UserMobile == User.Identity.Name).Select(w => w.ProductId).ToHashSet()
                : new HashSet<int>();
            ViewBag.Collections = db.Products.AsNoTracking().Where(p => p.IsShow && !string.IsNullOrEmpty(p.CollectionName))
                .Select(p => p.CollectionName).Distinct().OrderBy(x => x).ToList();
            ViewBag.JensOptions = new[] { "70×190 نخی", "100×100 ابریشم", "135×135 نخی", "70×70 نخی", "90×90 نخی", "70×70 ابریشم" };
            ViewBag.Groups = db.groupProducts.AsNoTracking().OrderBy(g => g.Id).ToList();
            ViewBag.Colors = new SelectList(db.Colors.OrderBy(c => c.color), "Id", "color", colorId);
            ViewBag.Occasions = new SelectList(db.Monasebats.OrderBy(m => m.MonasebatTitle), "Id", "MonasebatTitle", occasion);
            ViewBag.GroupTitle = db.groupProducts.Where(g => g.Id == id).Select(g => g.GroupTitle).FirstOrDefault();
            ViewBag.GroupId = id;
            ViewBag.Code = code;
            ViewBag.Query = query;
            ViewBag.Color = colorId;
            ViewBag.Occasion = occasion;
            ViewBag.Sort = sort;
            ViewBag.Available = available;
            ViewBag.Collection = collection;
            ViewBag.MinPrice = minPrice;
            ViewBag.MaxPrice = maxPrice;
            ViewBag.OnSale = onSale;
            ViewBag.Jens = jens;
            ViewBag.Total = total;
            ViewBag.Page = page;
            return View(items);
        }
        [HttpPost]
        [AjaxOnly]
        public virtual ActionResult PagedIndex(int? page)
        {
            int groupId = Convert.ToInt32(Session["GroupId"]);
            var pageNumber = page ?? 0;
            if (Session["ProductForSearchText"]!=null)
            {
                var Products = Session["ProductForSearchText"] as List<Product>;
                var list1 = GetData(Products, groupId, pageNumber);
                if (list1 == null || !list1.Any())
                    return Content("no-more-info"); //این شرط ما است برای نمایش عدم یافتن رکوردها

                return PartialView(list1);
            }
 
            var list = GetData(null, groupId, pageNumber);
            if (list == null || !list.Any())
                return Content("no-more-info"); //این شرط ما است برای نمایش عدم یافتن رکوردها

            return PartialView(list);


        }
        [HttpGet]    
        public ActionResult Post(int? id)
        {
            if (id == null)
                return Redirect("/");

            //todo: show the content here
            return Content("Post " + id.Value);
        }

        public IList<Product> GetData(IList<Product> products,int? Id,int pageNumber, int recordsPerPage = 12)
        {
            var skipRecords = pageNumber * recordsPerPage;
            if(products!=null)
            {
                if (Id != null&&Id!=0)
                {
                    var Product = products.Where(x => x.IsShow == true).OrderByDescending(x => x.CreateDateEnglish).Skip(skipRecords).Take(recordsPerPage).ToList();
                    Session["GroupId"] = Id;
                    ViewBag.Grouptitle = db.groupProducts.Where(x => x.Id == Id && x.GroupNotShow == true).FirstOrDefault().GroupTitle;
                    return Product;
                }
                else
                {
                    var Product = products.Where(x => x.IsShow == true).OrderByDescending(x => x.CreateDateEnglish).Skip(skipRecords).Take(recordsPerPage).ToList();
                    return Product;
                }
            }
            else
            {
                if (Id != null)
                {

                    var Product = db.Products.Where(x => x.GroupId == Id&&x.IsShow==true).OrderByDescending(x => x.CreateDateEnglish).Skip(skipRecords).Take(recordsPerPage).ToList();

                    Session["GroupId"] = Id;
                    ViewBag.Grouptitle = db.groupProducts.Where(x => x.Id == Id && x.GroupNotShow == true ).FirstOrDefault().GroupTitle;
                    return Product;
                }
                else
                {
                    var Product = db.Products.Where(x => x.IsShow == true ).OrderByDescending(x => x.CreateDateEnglish).Skip(skipRecords).Take(recordsPerPage).ToList();
                    return Product;
                }
            }
        
          
        }
    
        #endregion

        public ActionResult DetailProduct(int id)
        {
            if (id != 0)
            {

                if (Session["AllShopCart"] != null)
                {
                    List<AllShopCart> AllShopCart = Session["AllShopCart"] as List<AllShopCart>;
                    ViewBag.CountAll = AllShopCart.FirstOrDefault().CountAllShopCart;
                }

                ViewBag.FarbicId = new SelectList(db.FarbicTypes.Where(x => x.IsShow == true), "Id", "tiltle");
                if (db.OfferPrices.Count() != 0)
                {
                    ViewBag.offerprice = "NotNull";
                }
                var product = db.Products.Where(x => x.Id == id && x.IsShow == true).Include(x=>x.GroupProduct).FirstOrDefault();
                if (product == null) return MissingProduct();
                product.Seen += 1;
                db.SaveChanges();
                return View("DetailProductFormModel", product);

            }

            return MissingProduct();
        }

     


        private ActionResult MissingProduct()
        {
            Response.StatusCode = 404;
            return View("StoreEmpty", "این محصول در دسترس نیست");
        }

        #endregion

        #region Major
        [Authorize(Roles = "User2,User3")]
        [HttpGet]
        public ActionResult Majorshopping(int? groupId, int? productId)
        {
            var products = db.Products.Where(p => p.IsShow && p.GroupId == groupId);
            ViewBag.Groups = new SelectList(db.groupProducts.OrderBy(g => g.GroupTitle), "Id", "GroupTitle", groupId);
            ViewBag.Products = new SelectList(products.OrderBy(p => p.CodeKala), "Id", "CodeKala", productId);
            var product = products.FirstOrDefault(p => p.Id == productId);
            ViewBag.Group = groupId;
            ViewBag.Product = product?.Id;
            ViewBag.Fabrics = new SelectList(db.FarbicTypeProducts.Where(v => v.ProductId == productId && v.FarbicTypes.IsShow)
                .Select(v => v.FarbicTypes).Distinct(), "Id", "tiltle");
            ViewBag.Colors = new SelectList(db.Colors.Where(c => c.Id == (product == null ? null : product.ColorId) ||
                db.ColorsProducts.Any(cp => cp.ProductId == productId && cp.ColorId == c.Id)), "Id", "color");
            ViewBag.Minimum = db.MajorShops.OrderByDescending(r => r.Createdate).ThenByDescending(r => r.Id)
                .Select(r => (int?)r.Count).FirstOrDefault();
            ViewBag.Shipping = db.SendForMajors.Where(m => m.PriceHaml != "0").ToList();
            return View(Session["shopcartMajor"] as List<ShopCartItem> ?? new List<ShopCartItem>());
        }

        [Authorize(Roles = "User2,User3")]
        [HttpPost]
        public ActionResult Majorshopping(int? groupId, int? productId, int? FarbicId, int? countcart, int? colorId, string colorName)
        {
            var variant = db.FarbicTypeProducts.FirstOrDefault(v => v.ProductId == productId && v.Products.GroupId == groupId &&
                v.Products.IsShow && v.FarbicTypeId == FarbicId && v.FarbicTypes.IsShow);
            if (colorId == null && !string.IsNullOrEmpty(colorName))
                colorId = db.Colors.Where(c => c.color == colorName).Select(c => (int?)c.Id).FirstOrDefault();
            var minimum = db.MajorShops.OrderByDescending(r => r.Createdate).ThenByDescending(r => r.Id).Select(r => (int?)r.Count).FirstOrDefault();
            if (variant == null || minimum == null || countcart.GetValueOrDefault() < Math.Max(1, minimum.Value) ||
                !colorId.HasValue || !(variant.Products.ColorId == colorId || db.ColorsProducts.Any(c => c.ProductId == productId && c.ColorId == colorId)))
            {
                TempData["MajorMessage"] = "رنگ، پارچه و تعداد سفارش را بررسی کنید.";
                return RedirectToAction(nameof(Majorshopping), new { groupId, productId });
            }
            var cart = CopyMajorCart();
            var line = cart.FirstOrDefault(l => l.FarbicTypeProductId == variant.Id && l.colorId == colorId);
            if (line == null)
            {
                line = new ShopCartItem { ProductID = variant.ProductId, FarbicTypeProductId = variant.Id,
                    FarbictypeId = variant.FarbicTypeId, GroupId = variant.Products.GroupId, Imgpath = variant.Products.ImgMain,
                    CodeKala = variant.Products.CodeKala, colorId = colorId.Value };
                cart.Add(line);
            }
            if ((long)line.Count + countcart.Value > int.MaxValue)
                TempData["MajorMessage"] = "تعداد واردشده بیش از حد مجاز است.";
            else
            {
                line.Count += countcart.Value;
                SaveMajorCart(cart);
            }
            return RedirectToAction(nameof(Majorshopping), new { groupId, productId });
        }

        private List<ShopCartItem> CopyMajorCart() =>
            (Session["shopcartMajor"] as List<ShopCartItem>)?.Select(line => line.Copy()).ToList() ?? new List<ShopCartItem>();

        private void SaveMajorCart(List<ShopCartItem> cart)
        {
            if (cart.Count == 0)
            {
                Session.Remove("shopcartMajor");
                return;
            }
            var rules = db.MajorShops.OrderByDescending(r => r.Createdate).ThenByDescending(r => r.Id).ToList();
            int variantCount = cart.Select(l => l.FarbicTypeProductId).Distinct().Count();
            long subtotal = 0;
            foreach (var line in cart)
            {
                var rule = rules.FirstOrDefault(r => r.FarbicId == line.FarbictypeId && variantCount >= r.MinSelectedProduct);
                long price = rule?.PriceMajor ?? db.FarbicTypes.Find(line.FarbictypeId).PriceMain;
                if (price < 0 || price > int.MaxValue || price * line.Count > int.MaxValue - subtotal)
                {
                    TempData["MajorMessage"] = "مبلغ سبد بیش از حد مجاز است. تعداد کمتری وارد کنید.";
                    return;
                }
                line.Farbictypeprice = (int)price;
                line.sumproduct = (int)(price * line.Count);
                subtotal += line.sumproduct;
            }
            Session["shopcartMajor"] = cart;
        }

        [Authorize(Roles = "User2,User3")]
        public ActionResult RefreshMajor(int FarbicTypeProductId, int? colorId, int Count)
        {
            var cart = CopyMajorCart();
            var line = cart.FirstOrDefault(l => l.FarbicTypeProductId == FarbicTypeProductId && (!colorId.HasValue || l.colorId == colorId));
            if (line != null)
            {
                var minimum = db.MajorShops.OrderByDescending(r => r.Createdate).ThenByDescending(r => r.Id).Select(r => (int?)r.Count).FirstOrDefault();
                line.Count = Math.Max(Math.Max(1, minimum ?? 1), Count);
                SaveMajorCart(cart);
            }
            return RedirectToAction(nameof(Majorshopping));
        }

        [Authorize(Roles = "User2,User3")]
        public ActionResult DeleteFromMajor(int id, int? colorId)
        {
            var cart = CopyMajorCart();
            var line = cart.FirstOrDefault(l => l.FarbicTypeProductId == id && (!colorId.HasValue || l.colorId == colorId));
            if (line != null)
            {
                cart.Remove(line);
                SaveMajorCart(cart);
            }
            return RedirectToAction(nameof(Majorshopping));
        }
        #endregion

        #region Comment
        public ActionResult Comment(int Id)
        {
            Session["ProductId"] = Id;
            ViewBag.proid = Id;
            return PartialView();

        }
        [HttpPost]
        public ActionResult Comment([Bind("Name,TextComment,ProductId")] Comments comment)
        {
            int productId = comment.ProductId != 0 ? comment.ProductId : Convert.ToInt32(Session["ProductId"]);
            if (!db.Products.Any(p => p.Id == productId && p.IsShow)) return MissingProduct();
            if (ModelState.IsValid)
            {
                comment.ProductId = productId;
                comment.Createdate += "_" + DateTime.Now.ToString("HH:mm:ss");
                db.Comments.Add(comment);
                db.SaveChanges();
                TempData["successmsgComment"] = "نظر شما ثبت شد و پس از بررسی نمایش داده می‌شود.";
            }
            else
            {
                TempData["errormsgComment"] = "نام و متن نظر را بررسی کنید.";
            }
            return Redirect(Url.Action(nameof(DetailProduct), new { id = productId }) + "#product-comments");
        }
        #endregion

        #region ShopCart
        public void AddToShopCart(int id, string Farbictypeprice, string countproduct, string sumproduct, string ImagPath, string GroupId, string CodeKala,string selectedColor)
        {

            List<ShopCartItem> ShopCartItemViewModel = new List<ShopCartItem>();
            List<AllShopCart> AllShopCart = new List<AllShopCart>();
            if (Session["AllShopCart"] != null)
            {
                AllShopCart = Session["AllShopCart"] as List<AllShopCart>;
            }
            if (Session["shopcart"] != null)
            {
                ShopCartItemViewModel = Session["shopcart"] as List<ShopCartItem>;

            }
            int FarbictypePrice = Convert.ToInt32(Farbictypeprice);
            int FarbicTypeId = db.FarbicTypes.Where(x => x.PriceMain == FarbictypePrice).FirstOrDefault().Id;
            int FarbicTypeProductId = db.FarbicTypeProducts.Where(x => x.FarbicTypeId == FarbicTypeId && x.ProductId == id).FirstOrDefault().Id;
            if (
                ShopCartItemViewModel.Any(p => p.FarbictypeId == FarbicTypeId) && 
                ShopCartItemViewModel.Any(p => p.GroupId == Convert.ToInt32(GroupId)) && 
                ShopCartItemViewModel.Any(p => p.CodeKala == CodeKala) &&
                ShopCartItemViewModel.Any(p => p.FarbicTypeProductId == FarbicTypeProductId) &&
                ShopCartItemViewModel.Any(p => p.colorId == Convert.ToInt32(selectedColor))
                )
            {
                var shopcart = ShopCartItemViewModel.Where(x => x.FarbictypeId == FarbicTypeId && x.GroupId == Convert.ToInt32(GroupId) && x.ProductID == Convert.ToInt32(id) && x.FarbicTypeProductId == FarbicTypeProductId).FirstOrDefault();
                shopcart.Count += Convert.ToInt32(countproduct);
                shopcart.sumproduct += Convert.ToInt32(sumproduct);
            }
            else
            {
                ShopCartItemViewModel.Add(new ShopCartItem()
                {
                    ProductID = id,
                    Count = Convert.ToInt32(countproduct),
                    sumproduct = Convert.ToInt32(sumproduct),
                    Farbictypeprice = Convert.ToInt32(Farbictypeprice),
                    FarbictypeId = FarbicTypeId,
                    Imgpath = ImagPath,
                    GroupId = Convert.ToInt32(GroupId),
                    CodeKala = CodeKala,
                    FarbicTypeProductId = FarbicTypeProductId,
                    colorId=int.Parse(selectedColor)
                });

            }
            if (Session["AllShopCart"] == null)
            {
                AllShopCart.Add(new AllShopCart()
                {
                    sumAllPrices = Convert.ToInt32(sumproduct),
                    CountAllShopCart = Convert.ToInt32(countproduct)
                });
            }
            else
            {
                AllShopCart.FirstOrDefault().CountAllShopCart += Convert.ToInt32(countproduct);
                AllShopCart.FirstOrDefault().sumAllPrices += Convert.ToInt32(sumproduct);
            }


            Session["shopcart"] = ShopCartItemViewModel;
            Session["AllShopCart"] = AllShopCart;





        }
      
        [HttpPost]
        public ActionResult AddShopCart(int id, int proid, int FarbictypeId, int countproduct, int selectedColor = 0, int? variantId = null)
        {
            if (countproduct <= 0) return RedirectToAction(nameof(DetailProduct), new { id });
            var cart = Session["shopcart"] as List<ShopCartItem> ?? new List<ShopCartItem>();

            // Variant path: strictly validate ProductVariant ownership, active state, stock & server-side EffectivePrice
            if (variantId.HasValue && variantId.Value > 0)
            {
                var pv = db.ProductVariants.Include(v => v.Product).Include(v => v.Color)
                    .FirstOrDefault(v => v.Id == variantId.Value && v.ProductId == id && v.IsActive && v.Product.IsShow);
                if (pv == null)
                    return BadRequest("تنوع انتخاب‌شده معتبر نیست یا به این محصول تعلق ندارد.");
                if (!pv.InStock)
                    return BadRequest("تنوع انتخاب‌شده در حال حاضر ناموجود است.");

                var varLine = cart.FirstOrDefault(i => i.ProductID == id && i.VariantId == pv.Id);
                long newQty = (long)(varLine?.Count ?? 0) + countproduct;
                if (newQty > int.MaxValue || (pv.StockQty.HasValue && newQty > pv.StockQty.Value))
                    return BadRequest("تعداد درخواستی بیش از موجودی این تنوع است.");

                int unitPrice = (int)pv.EffectivePrice;
                if ((long)cart.Sum(i => (long)i.Count * i.Farbictypeprice) + (long)countproduct * unitPrice > int.MaxValue)
                    return BadRequest();

                var summaryParts = new[]
                {
                    pv.ProductType,
                    !string.IsNullOrWhiteSpace(pv.CompositeLabel) ? pv.CompositeLabel : string.Join(" ", new[] { pv.SizeLabel, pv.FabricName }.Where(x => !string.IsNullOrWhiteSpace(x))),
                    pv.Color?.color
                }.Where(x => !string.IsNullOrWhiteSpace(x));
                var summary = string.Join(" · ", summaryParts);

                if (varLine == null)
                {
                    varLine = new ShopCartItem
                    {
                        ProductID = id,
                        GroupId = pv.Product.GroupId,
                        CodeKala = pv.Product.CodeKala,
                        Imgpath = !string.IsNullOrWhiteSpace(pv.ImagePath) ? pv.ImagePath : pv.Product.ImgMain,
                        FarbictypeId = pv.FarbicTypeId ?? 0,
                        FarbicTypeProductId = pv.Id, // distinct line key when VariantId is set
                        colorId = pv.ColorId ?? selectedColor,
                        VariantId = pv.Id,
                        VariantSummary = summary,
                        Farbictypeprice = unitPrice
                    };
                    cart.Add(varLine);
                }
                else
                {
                    varLine.Farbictypeprice = unitPrice;
                    varLine.VariantSummary = summary;
                }

                varLine.Count += countproduct;
                Session["shopcart"] = cart;
                UpdateShopCart();
                return RedirectToAction(nameof(DetailProduct), new { id });
            }

            // Legacy path (unchanged for products without ProductVariants)
            var variant = db.FarbicTypeProducts.Include(v => v.Products).Include(v => v.FarbicTypes)
                .FirstOrDefault(v => v.ProductId == id && v.FarbicTypeId == FarbictypeId && v.Products.IsShow && v.FarbicTypes.IsShow);
            if (variant == null) return RedirectToAction(nameof(DetailProduct), new { id });
            if (selectedColor != 0 && !db.ColorsProducts.Any(c => c.ProductId == id && c.ColorId == selectedColor))
                return BadRequest();
            var line = cart.FirstOrDefault(i => !i.VariantId.HasValue && i.FarbicTypeProductId == variant.Id && i.colorId == selectedColor);
            if (line == null)
            {
                line = new ShopCartItem { ProductID = id, GroupId = variant.Products.GroupId, CodeKala = variant.Products.CodeKala,
                    Imgpath = variant.Products.ImgMain, FarbictypeId = FarbictypeId, FarbicTypeProductId = variant.Id, colorId = selectedColor };
                cart.Add(line);
            }
            if ((long)line.Count + countproduct > int.MaxValue ||
                (long)cart.Sum(i => (long)i.Count * i.Farbictypeprice) + (long)countproduct * variant.FarbicTypes.PriceMain > int.MaxValue)
                return BadRequest();
            line.Count += countproduct;
            Session["shopcart"] = cart;
            UpdateShopCart();
            return RedirectToAction(nameof(DetailProduct), new { id });
        }

        private void RemoveCartLine(int id, int? colorId, int? variantId = null)
        {
            var cart = Session["shopcart"] as List<ShopCartItem>;
            var line = variantId.HasValue && variantId.Value > 0
                ? cart?.FirstOrDefault(i => i.VariantId == variantId.Value)
                : cart?.FirstOrDefault(i => !i.VariantId.HasValue && i.FarbicTypeProductId == id && (colorId == null || i.colorId == colorId));
            if (line != null) cart.Remove(line);
            UpdateShopCart();
        }

        public ActionResult DeleteFromShopCart(int id, int? colorId, int? variantId = null)
        {
            RemoveCartLine(id, colorId, variantId);
            return RedirectToAction(nameof(ShopCart));
        }

        public ActionResult DeleteFromMenuShopCart(int id, int? colorId, int? variantId = null)
        {
            RemoveCartLine(id, colorId, variantId);
            return RedirectToAction("Index", "Home");
        }

        public ActionResult ShopCart()
        {
            UpdateShopCart();
            if (Session["shopcart"] is not List<ShopCartItem> { Count: > 0 } cart)
                return View("StoreEmpty", "سبد خرید شما خالی است");
            ViewBag.typeSendpost = new SelectList(db.TypeSendPosts, "Id", "NameHaml");
            return View(cart);
        }

        public ActionResult RefreshShopCart(int FarbicTypeProductId, int? colorId, int Count)
        {
            var cart = Session["shopcart"] as List<ShopCartItem>;
            var line = cart?.FirstOrDefault(i => i.FarbicTypeProductId == FarbicTypeProductId && (colorId == null || i.colorId == colorId));
            if (line != null && Count > 0 && cart.Sum(i => (long)(i == line ? Count : i.Count) * i.Farbictypeprice) <= int.MaxValue)
                line.Count = Count;
            UpdateShopCart();
            return RedirectToAction(nameof(ShopCart));
        }

        [HttpPost]
        public IActionResult UpdateCartItemAjax([FromBody] CartUpdateRequest req)
        {
            var cart = Session["shopcart"] as List<ShopCartItem>;
            if (cart == null || cart.Count == 0)
                return Ok(new { empty = true, countAll = 0, subtotal = 0, shipping = 0, grandTotal = 0, freeShipping = false, lines = Array.Empty<object>() });

            if (req != null && req.FarbicTypeProductId > 0)
            {
                var line = cart.FirstOrDefault(i => i.FarbicTypeProductId == req.FarbicTypeProductId && (req.ColorId == null || i.colorId == req.ColorId));
                if (line != null)
                {
                    if (req.Count <= 0)
                        cart.Remove(line);
                    else if (req.Count <= 999 && cart.Sum(i => (long)(i == line ? req.Count : i.Count) * i.Farbictypeprice) <= int.MaxValue)
                        line.Count = req.Count;
                }
            }

            // Always recalculate every unit price & total strictly from SQL Server
            UpdateShopCart();
            cart = Session["shopcart"] as List<ShopCartItem> ?? new List<ShopCartItem>();
            if (cart.Count == 0)
                return Ok(new { empty = true, countAll = 0, subtotal = 0, shipping = 0, grandTotal = 0, freeShipping = false, lines = Array.Empty<object>() });

            int countAll = cart.Sum(i => i.Count);
            int subtotal = cart.Sum(i => i.sumproduct);
            var sendRule = db.SendPrices.AsNoTracking().OrderByDescending(s => s.Id).FirstOrDefault();
            bool freeShipping = sendRule != null && sendRule.AsNumber > 0 && countAll >= sendRule.AsNumber;

            int shipping = 0;
            if (!freeShipping && req?.SendTypeId > 0)
            {
                var costStr = db.TypeSendPosts.AsNoTracking().Where(t => t.Id == req.SendTypeId).Select(t => t.PriceHaml).FirstOrDefault();
                int.TryParse(costStr, out shipping);
            }

            return Ok(new
            {
                empty = false,
                countAll,
                subtotal,
                shipping,
                freeShipping,
                grandTotal = subtotal + shipping,
                lines = cart.Select(l => new
                {
                    farbicTypeProductId = l.FarbicTypeProductId,
                    colorId = l.colorId,
                    count = l.Count,
                    unitPrice = l.Farbictypeprice,
                    lineTotal = l.sumproduct
                }).ToList()
            });
        }

        public void UpdateShopCart()
        {
            var cart = Session["shopcart"] as List<ShopCartItem>;
            if (cart == null || cart.Count == 0)
            {
                Session.Remove("shopcart");
                Session.Remove("AllShopCart");
                Session.Remove("SumAllPrices");
                return;
            }
            var offer = db.OfferPrices.OrderByDescending(o => o.Createdate).FirstOrDefault();
            int regularUnits = offer?.AsNumber > 0 ? offer.AsNumber - 1 : int.MaxValue;

            var legacyIds = cart.Where(i => !i.VariantId.HasValue).Select(i => i.FarbictypeId).Distinct().ToList();
            var legacyPrices = legacyIds.Count > 0
                ? db.FarbicTypes.Where(f => legacyIds.Contains(f.Id)).ToDictionary(f => f.Id, f => (int)f.PriceMain)
                : new Dictionary<int, int>();

            var variantIds = cart.Where(i => i.VariantId.HasValue).Select(i => i.VariantId.Value).Distinct().ToList();
            var variants = variantIds.Count > 0
                ? db.ProductVariants.AsNoTracking().Include(v => v.Color)
                    .Where(v => variantIds.Contains(v.Id) && v.IsActive && v.InStock)
                    .ToDictionary(v => v.Id)
                : new Dictionary<int, ProductVariant>();

            cart.RemoveAll(i =>
                i.VariantId.HasValue
                    ? (!variants.TryGetValue(i.VariantId.Value, out var pv) || pv.ProductId != i.ProductID || (pv.StockQty.HasValue && pv.StockQty.Value <= 0))
                    : !legacyPrices.ContainsKey(i.FarbictypeId));

            foreach (var line in cart)
            {
                int price;
                if (line.VariantId.HasValue && variants.TryGetValue(line.VariantId.Value, out var pv))
                {
                    if (pv.StockQty.HasValue && line.Count > pv.StockQty.Value)
                        line.Count = pv.StockQty.Value;
                    price = (int)pv.EffectivePrice;
                }
                else
                {
                    price = legacyPrices[line.FarbictypeId];
                }
                int regular = Math.Min(regularUnits, line.Count);
                regularUnits -= regular;
                line.Farbictypeprice = price;
                line.sumproduct = regular * price + (line.Count - regular) * Math.Max(0, price - (offer?.Price ?? 0));
            }
            int total = cart.Sum(i => i.sumproduct);
            Session["SumAllPrices"] = total;
            Session["AllShopCart"] = new List<AllShopCart> { new AllShopCart { CountAllShopCart = cart.Sum(i => i.Count), sumAllPrices = total } };
        }
        #endregion

        #region AddCompare
        public int AddToCompare(int id)
        {
            List<AddCompare> AddToCompare = new List<AddCompare>();

            if (Session["Copmare"] != null)
            {
                AddToCompare = Session["Copmare"] as List<AddCompare>;

            }

            if (AddToCompare.Any(p => p.ProductID == id))
            {

            }
            else
            {
                AddToCompare.Add(new AddCompare()
                {
                    ProductID = id,

                });
            }

            Session["Copmare"] = AddToCompare;

            return AddToCompare.Count();

        }
        public ActionResult ShowCompare()
        {
            var selection = Session["Copmare"] as List<AddCompare> ?? new List<AddCompare>();
            var ids = selection.Select(item => item.ProductID).ToList();
            var products = db.Products.AsNoTracking().Include(p => p.GroupProduct)
                .Where(p => p.IsShow && ids.Contains(p.Id)).ToDictionary(p => p.Id);
            var comparison = ids.Where(products.ContainsKey)
                .Select(id => new Compare { Product = products[id] }).ToList();
            return comparison.Count == 0
                ? View("StoreEmpty", "هنوز محصولی برای مقایسه انتخاب نکرده‌اید")
                : View(comparison);
        }
        [HttpPost]
        public ActionResult RemoveFromCompare(int id)
        {
            var selection = Session["Copmare"] as List<AddCompare>;
            if (selection != null)
            {
                selection.RemoveAll(item => item.ProductID == id);
                Session["Copmare"] = selection;
            }
            return RedirectToAction("ShowCompare");
        }
        [HttpPost]
        public ActionResult ClearCompare()
        {
            Session.Remove("Copmare");
            return RedirectToAction("ListProducts");
        }
        #endregion

        #region GifCart

        public int GifCart(string gifcartinput, int SumAllPrices)
        {

            var resultNoDate = db.giftcards.Where(x => x.Code == gifcartinput).FirstOrDefault();
            var resultWithDate = db.gifcardDates.Where(x => x.Code == gifcartinput && x.ExpirationDate >= DateTime.Now).FirstOrDefault();

            if (resultNoDate != null || resultWithDate != null)
            {
                if (resultNoDate != null)
                {

                    int GifSumAll = Convert.ToInt32(SumAllPrices - resultNoDate.Amount);
                    ViewBag.ChekUsedAsGifCart = "YeswChekUsedAsGifCart";
                    return GifSumAll;
                }
                else if (resultWithDate != null && Convert.ToInt32(Session["flagCheckUseCode"]) == 0)
                {

                    int GifSumAll = Convert.ToInt32(SumAllPrices - resultWithDate.Amount);
                    return GifSumAll;
                }
                else
                {
                    return 0;
                }


            }
            else
            {
                return 0;
            }
        }
        #endregion

        #region SendType
        public int SendType(int sendTypeId, int SumAllPrices, int countProduct)
        {

            var result = db.TypeSendPosts.Where(x => x.Id == sendTypeId).FirstOrDefault();
            var sendpricefree = db.SendPrices.Where(x => x.AsNumber != 0).FirstOrDefault();
            if (result != null)
            {
                if (sendpricefree != null)
                {
                    if (sendpricefree.AsNumber <= countProduct)
                    {
                        int PriceHaml = 0;
                        int SumAll = Convert.ToInt32(SumAllPrices + PriceHaml);
                        return SumAll;

                    }
                }

                if (result != null)
                {
                    int PriceHaml = int.Parse(result.PriceHaml);
                    int SumAll = Convert.ToInt32(SumAllPrices + PriceHaml);
                    return SumAll;

                }
                else
                {
                    return 0;
                }
            }
            else
            {
                if (result != null)
                {
                    int PriceHaml = int.Parse(result.PriceHaml);
                    int SumAll = Convert.ToInt32(SumAllPrices + PriceHaml);
                    return SumAll;

                }
                else
                {
                    return 0;
                }
            }

        }
        public int SendTypeFoeMajor(int sendTypeId, int SumAllPrices, int countProduct)
        {

            var result = db.SendForMajors.Where(x => x.Id == sendTypeId).FirstOrDefault();

            if (result != null)
            {

                int PriceHaml =int.Parse( result.PriceHaml);
                int SumAll = Convert.ToInt32(SumAllPrices + PriceHaml);
                return SumAll;

            }
            else
            {
                return 0;

            }

        }
        #endregion



    }

    public class CartUpdateRequest
    {
        public int FarbicTypeProductId { get; set; }
        public int? ColorId { get; set; }
        public int Count { get; set; }
        public int? SendTypeId { get; set; }
    }
}