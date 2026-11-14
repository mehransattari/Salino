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

        #region Searches
        [HttpPost]
        public ActionResult Search(string search)
        {
            ViewBag.MonasebatId = new SelectList(db.Monasebats, "Id", "MonasebatTitle");
            ViewBag.ColorId = new SelectList(db.Colors, "Id", "color");
            if (!String.IsNullOrWhiteSpace(search))
            {
                ViewBag.TextSearch = "متن جستجو: " + search;
                var searchConvert = search.ConvertToNumberPersioan();
                var Product = db.Products.Where(x => x.GroupProduct.GroupTitle.Contains(search) || x.CodeKala.Contains(searchConvert) || x.Color.color.Contains(search) || x.Description.Contains(search) || x.Name.Contains(search)).ToList();
                if (Product.Count() != 0)
                {
                    Session["ProductForSearchText"] = Product;
                    var list = GetData(Product,null, pageNumber: 0);
                    return View(list);
                   
                }
                else
                {
                    ViewBag.TextSearch = "متن جستجو: " + "خالی";
                    var result = db.Products.Where(x => x.IsShow == true).ToList();
                    Session["ProductForSearchText"] = result;
                    var list = GetData(result, null, pageNumber: 0);
                    return View(list);
                  
                }

            }

            else
            {
                ViewBag.TextSearch = "متن جستجو: " + "خالی";
                var result = db.Products.Where(x => x.IsShow == true).ToList();
                Session["ProductForSearchText"] = result;
                var list = GetData(result, null, pageNumber: 0);
                return View(list);
            }

        }
        [HttpPost]
        public ActionResult SearchByCodeKala(string search)
        {
            ViewBag.MonasebatId = new SelectList(db.Monasebats, "Id", "MonasebatTitle");
            ViewBag.ColorId = new SelectList(db.Colors, "Id", "color");
            if (!String.IsNullOrWhiteSpace(search))
            {
                ViewBag.TextSearch = "کدکالا: " + search;
                var searchConvert = search.ConvertToNumberPersioan();
                var Product = db.Products.Where(x => x.CodeKala.Contains(search) ).ToList();
                if (Product.Count() != 0)
                {
                    Session["ProductForSearchText"] = Product;
                    var list = GetData(Product, null, pageNumber: 0);
                    return View(nameof(Search),list);
                }
                else
                {
                    ViewBag.TextSearch = "کدکالا: " + "تائید نشده";
                    Session["ProductForSearchText"] = Product;
                    var list = GetData(Product, null, pageNumber: 0);
                    return View(nameof(Search),list);
              
                }

            }
            else
            {
                ViewBag.TextSearch = "متن جستجو: " + "خالی";
                var Product = db.Products.Where(x => x.IsShow == true).ToList();
                Session["ProductForSearchText"] = Product;
                var list = GetData(Product, null, pageNumber: 0);
                return View(nameof(Search), list);
            }

        }
        [HttpPost]
        public ActionResult SearchByColorKala(int? ColorId)
        {
            ViewBag.MonasebatId = new SelectList(db.Monasebats, "Id", "MonasebatTitle");
            ViewBag.ColorId = new SelectList(db.Colors, "Id", "color");
            if (ColorId != 0 && ColorId != null)
            {
                string colorname = db.Colors.Find(ColorId).color;
                ViewBag.TextSearch = "رنگ کالا: " + colorname;
                var Product = db.Products.Where(x => x.Color.color.Contains(colorname) && x.IsShow == true).ToList();
                if (Product.Count() != 0)
                {
                    Session["ProductForSearchText"] = Product;
                    var list = GetData(Product, null, pageNumber: 0);
                    return View(nameof(Search), list);
                }
                else
                {
                    //ViewBag.TextSearch = "رنگ کالا: " + "تائید نشده";
                    Session["ProductForSearchText"] = Product;
                    var list = GetData(Product, null, pageNumber: 0);
                    return View(nameof(Search), list);
                }

            }
            else
            {
                ViewBag.TextSearch = "متن جستجو: " + "خالی";
                var Product = db.Products.Where(x => x.IsShow == true).ToList();
                Session["ProductForSearchText"] = Product;
                var list = GetData(Product, null, pageNumber: 0);
                return View(nameof(Search), list);
            }

        }
        [HttpPost]
        public ActionResult SearchByMonasebat(string search)
        {
            ViewBag.MonasebatId = new SelectList(db.Monasebats, "Id", "MonasebatTitle");
            ViewBag.ColorId = new SelectList(db.Colors, "Id", "color");
            if (!String.IsNullOrWhiteSpace(search))
            {

                int mId = Convert.ToInt32(search);
                var monasebatId = mId;
                string monasebatTitle = db.Monasebats.Where(x => x.Id == mId).FirstOrDefault().MonasebatTitle;
                ViewBag.TextSearch = "مناسبت: " + monasebatTitle;
                var Product = db.MonasebatProducts.Where(x => x.MonasebatId == monasebatId).ToList();
                List<Product> products = new List<Satino.Models.Product>();
                foreach (var item in Product)
                {
                    Product productItem = db.Products.Where(x => x.Id == item.ProductId && x.IsShow == true).FirstOrDefault();
                    if(productItem!=null)
                    {
                        Session["ProductForSearchText"] = productItem;
                        products.Add(productItem);
                    }
                 
                }

                if (products.Count() != 0)
                {
                  
                    var list = GetData(products, null, pageNumber: 0);
                    Session["ProductForSearchText"] = products;
                    return View(nameof(Search), list);
                }
                else
                {
                    ViewBag.TextSearch = "مناسبت: " + "تائید نشده";
              
                    var list = GetData(db.Products.Where(x => x.IsShow == true).ToList(), null, pageNumber: 0);
                    Session["ProductForSearchText"] = db.Products.Where(x => x.IsShow == true).ToList();
                    return View(nameof(Search), list);
                }

            }
            else
            {
                ViewBag.TextSearch = "متن جستجو: " + "خالی";
                var Product = db.Products.Where(x => x.IsShow == true).ToList();
                Session["ProductForSearchText"] = Product;
                var list = GetData(Product, null, pageNumber: 0);
                return View(nameof(Search), list);
            }

        }
        #endregion

        #region ShowProducts


        #region ListProduct With Scroll Page


        public ActionResult ListProducts(int? Id,int page=1)
        {
            ViewBag.MonasebatId = new SelectList(db.Monasebats, "Id", "MonasebatTitle");
            ViewBag.ColorId = new SelectList(db.Colors, "Id", "color");
         
            if (Id != 0)
            {             
                Session["GroupId"] = Id;            
            }          
            //آغاز کار با صفحه صفر است
           // var list = GetData(null,Id, pageNumber: 0);
            var Product = db.Products.Where(x => x.GroupId == Id && x.IsShow == true).OrderByDescending(x => x.CreateDateEnglish).ToList();
            ViewBag.CountProducts = Product.Count();
            ViewBag.pagecurrent = page;
            ViewBag.groupId = Id;
            return View(Product.ToPagedList(page,18)); //نمایش ابتدایی صفحه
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
        public ActionResult Majorshopping()
        {



            List<ShopCartItem> ShopCartItem = Session["shopcartMajor"] as List<ShopCartItem>;
            return View(ShopCartItem);


        }
        [Authorize(Roles = "User2,User3")]
        [HttpPost]
        public ActionResult Majorshopping(int? GroupId, int? ProductId, int? FarbicId, int? countcart, string selectedColor,string colorName)
        {
            #region Header Search

            ViewBag.GroupId = new SelectList(db.groupProducts, "Id", "GroupTitle");

            long sumproduct = 0;
            int farbicId = 0;
            Int64 farbicPrice = 0;

            if (GroupId == null)
            {
                ViewBag.showproduct = false;
                ViewBag.showfarbic = false;
                ViewBag.showCount = false;
            }
            else if (GroupId != null && ProductId == null)
            {
                ViewBag.GroupId = new SelectList(db.groupProducts, "Id", "GroupTitle");
                ViewBag.ProductId = new SelectList(db.Products.Where(x => x.GroupId == GroupId && x.IsShow == true).ToList(), "Id", "CodeKala");
                ViewBag.showproduct = true;
                ViewBag.showfarbic = false;
                ViewBag.showCount = false;
            }
            else if (GroupId != null && ProductId != null && FarbicId == null)
            {
                #region Find FarbicType

                List<FarbicTypeProducts> ftypeProductList = new List<FarbicTypeProducts>();
                var ftp = db.FarbicTypeProducts.Where(x => x.ProductId == ProductId).ToList();
                foreach (var item in ftp)
                {
                    ftypeProductList.Add(item);

                }
                List<FarbicType> FarbicTypetList = new List<FarbicType>();
                foreach (var item in ftypeProductList)
                {
                    FarbicTypetList.Add(db.FarbicTypes.Where(x => x.Id == item.FarbicTypeId).FirstOrDefault());

                }

                #endregion


                ViewBag.GroupId = new SelectList(db.groupProducts, "Id", "GroupTitle");
                ViewBag.ProductId = new SelectList(db.Products.Where(x => x.GroupId == GroupId && x.IsShow == true).ToList(), "Id", "CodeKala");
                ViewBag.FarbicId = new SelectList(FarbicTypetList, "Id", "tiltle");
                ViewBag.showCount = false;
                ViewBag.showproduct = true;
                ViewBag.showfarbic = true;
            }
            else
            {
                #region Find FarbicType

                List<FarbicTypeProducts> ftypeProductList = new List<FarbicTypeProducts>();
                var ftp = db.FarbicTypeProducts.Where(x => x.ProductId == ProductId).ToList();
                foreach (var item in ftp)
                {
                    ftypeProductList.Add(item);

                }
                List<FarbicType> FarbicTypetList = new List<FarbicType>();
                foreach (var item in ftypeProductList)
                {
                    FarbicTypetList.Add(db.FarbicTypes.Where(x => x.Id == item.FarbicTypeId && x.IsShow == true).FirstOrDefault());

                }

                #endregion

                ViewBag.GroupId = new SelectList(db.groupProducts, "Id", "GroupTitle");
                ViewBag.ProductId = new SelectList(db.Products.Where(x => x.GroupId == GroupId && x.IsShow == true).ToList(), "Id", "CodeKala");
                ViewBag.FarbicId = new SelectList(FarbicTypetList, "Id", "tiltle");
                ViewBag.showproduct = true;
                ViewBag.showfarbic = true;
                ViewBag.showCount = true;
                farbicId = Convert.ToInt32(FarbicId);
                farbicPrice = db.FarbicTypes.Where(x => x.Id == farbicId).FirstOrDefault().PriceMain;
                sumproduct = farbicPrice * Convert.ToInt32(countcart);
            }

            #endregion

            #region Add to shopcart


            if (GroupId != null && ProductId != null && FarbicId != null && countcart != null)
            {
                List<ShopCartItem> ShopCartItemViewModel = new List<ShopCartItem>();
                List<AllShopCart> AllShopCart = new List<AllShopCart>();

                if (Session["shopcartMajor"] != null)
                {
                    ShopCartItemViewModel = Session["shopcartMajor"] as List<ShopCartItem>;
                }

                int FarbicTypeId = Convert.ToInt32(FarbicId);
                int productId = Convert.ToInt32(ProductId);
                string codeKala = db.Products.Where(x => x.Id == productId && x.IsShow == true).FirstOrDefault().CodeKala;
                int FarbicTypeProductId = db.FarbicTypeProducts.Where(x => x.FarbicTypeId == FarbicTypeId && x.ProductId == productId).FirstOrDefault().Id;
                var shopcart = ShopCartItemViewModel.Where(x => x.FarbictypeId == FarbicTypeId && x.GroupId == Convert.ToInt32(GroupId) && x.ProductID == Convert.ToInt32(productId) && x.FarbicTypeProductId == FarbicTypeProductId).FirstOrDefault();
                if (ShopCartItemViewModel.Any(p => p.FarbictypeId == FarbicTypeId) && ShopCartItemViewModel.Any(p => p.GroupId == Convert.ToInt32(GroupId)) && ShopCartItemViewModel.Any(p => p.CodeKala == codeKala) && ShopCartItemViewModel.Any(p => p.FarbicTypeProductId == FarbicTypeProductId))
                {


                    #region Cheked success Input
                    var major1 = db.MajorShops.OrderByDescending(x => x.Createdate).FirstOrDefault();
                    if (major1.Count <= countcart)
                    {
                        shopcart.Count = Convert.ToInt32(countcart);
                    }
                    else
                    {
                        shopcart.Count = major1.Count;
                    }

                    #endregion
                    shopcart.Count += Convert.ToInt32(countcart);
                    shopcart.sumproduct += Convert.ToInt32(sumproduct);
                }
                else
                {
                    #region Cheked success Input
                    var major1 = db.MajorShops.OrderByDescending(x => x.Createdate).FirstOrDefault();
                    int Count = 0;
                    if (major1.Count <= countcart)
                    {
                        Count = Convert.ToInt32(countcart);
                    }
                    else
                    {
                        Count = major1.Count;
                    }

                    #endregion
                    int colorId = db.Colors.Where(x => x.color == colorName).FirstOrDefault().Id;
                    ShopCartItemViewModel.Add(new ShopCartItem()
                    {
                        ProductID = productId,
                        Count = Count,
                        sumproduct = Convert.ToInt32(sumproduct),
                        Farbictypeprice = Convert.ToInt32(farbicPrice),
                        FarbictypeId = FarbicTypeId,
                        Imgpath = db.Products.Where(x => x.Id == productId && x.IsShow == true).FirstOrDefault().ImgMain,
                        GroupId = Convert.ToInt32(GroupId),
                        CodeKala = codeKala,
                        FarbicTypeProductId = FarbicTypeProductId,
                        colorId = colorId
                    });
                }

                Session["shopcartMajor"] = ShopCartItemViewModel;

                #region Update all ShopCart in Session["shopcart"]


                if (Session["shopcartMajor"] != null)
                {
                    var major = db.MajorShops.OrderByDescending(x => x.Createdate).ToList();
                    List<ShopCartItem> shopcartList1 = Session["shopcartMajor"] as List<ShopCartItem>;
                    foreach (var itemmajor in major)
                    {

                        int MinSelectedProduct = (itemmajor.MinSelectedProduct);
                        if (shopcartList1.Count() >= MinSelectedProduct)
                        {
                            foreach (var itemshop in shopcartList1.ToList())
                            {
                                if (itemmajor.FarbicId == itemshop.FarbictypeId)
                                {
                                    int majorPrice = itemmajor.PriceMajor;

                                    itemshop.Farbictypeprice = majorPrice;
                                    itemshop.sumproduct = majorPrice * itemshop.Count;
                                }
                                //int currentPrice = Convert.ToInt32(db.FarbicTypes.Where(x => x.Id == itemshop.FarbictypeId).FirstOrDefault().PriceMain);


                            }
                            Session["shopcartMajor"] = shopcartList1;
                        }
                    }

                }

                #endregion


                return RedirectToAction(nameof(Majorshopping));
            }

            #endregion

            List<ShopCartItem> ShopCartItem = Session["shopcartMajor"] as List<ShopCartItem>;

            return RedirectToAction(nameof(Majorshopping));
        }

        [Authorize(Roles = "User2,User3")]
        public ActionResult RefreshMajor(string Farbictypeprice, string Count, string sumproduct, string CodeKala, string FarbictypeId, string FarbicTypeProductId, string GroupId, string productId, string ImagPath)
        {

            List<ShopCartItem> shopcartList = Session["shopcartMajor"] as List<ShopCartItem>;
            var _shopcart = shopcartList.Where(x => x.FarbicTypeProductId == Convert.ToInt32(FarbicTypeProductId)).FirstOrDefault();
            int firstCount = _shopcart.Count;
            int nextCount = int.Parse(Count);
            int endCount = Math.Abs(nextCount - firstCount);
            var major = db.MajorShops.OrderByDescending(x => x.Createdate).FirstOrDefault();
            int farbicid = Convert.ToInt32(_shopcart.FarbictypeId);
            int currentFarbictypeprice = Convert.ToInt32(db.FarbicTypes.Where(x => x.Id == farbicid).FirstOrDefault().PriceMain);

            #region  Update count in Session["shopcart"]
            foreach (var item in shopcartList)
            {
                if (item.FarbicTypeProductId == int.Parse(FarbicTypeProductId))
                {
                    #region Cheked success Input

                    if (major.Count <= int.Parse(Count))
                    {
                        item.Count = int.Parse(Count);
                    }
                    else
                    {
                        item.Count = major.Count;
                    }

                    #endregion
                    item.Count = int.Parse(Count);
                }
                Session["shopcartMajor"] = shopcartList;
            }
            #endregion


            #region Update all ShopCart in Session["shopcart"]


            if (Session["shopcartMajor"] != null)
            {
                var major1 = db.MajorShops.OrderByDescending(x => x.Createdate).ToList();
                List<ShopCartItem> shopcartList1 = Session["shopcartMajor"] as List<ShopCartItem>;
                foreach (var itemmajor in major1)
                {

                    int MinSelectedProduct = (itemmajor.MinSelectedProduct);
                    if (shopcartList1.Count() >= MinSelectedProduct)
                    {
                        foreach (var itemshop in shopcartList1.ToList())
                        {
                            if (itemmajor.FarbicId == itemshop.FarbictypeId)
                            {
                                int majorPrice = itemmajor.PriceMajor;

                                itemshop.Farbictypeprice = majorPrice;
                                itemshop.sumproduct = majorPrice * itemshop.Count;
                            }

                        }
                        Session["shopcartMajor"] = shopcartList1;
                    }
                    else
                    {
                        foreach (var itemshop in shopcartList1.ToList())
                        {
                            if (itemmajor.FarbicId == itemshop.FarbictypeId)
                            {
                                int CurrentPrice = Convert.ToInt32(db.FarbicTypes.Find(itemshop.FarbictypeId).PriceMain);

                                itemshop.Farbictypeprice = CurrentPrice;
                                itemshop.sumproduct = CurrentPrice * itemshop.Count;
                            }

                        }
                        Session["shopcartMajor"] = shopcartList1;
                    }
                }

            }

            #endregion

            return RedirectToAction("Majorshopping");

        }
        [Authorize(Roles = "User2,User3")]
        public ActionResult DeleteFromMajor(int id)
        {
            #region Delete From ShopCartItem

            List<ShopCartItem> shopcartList = Session["shopcartMajor"] as List<ShopCartItem>;
            int ProductId = shopcartList.Where(x => x.FarbicTypeProductId == id).FirstOrDefault().ProductID;
            var _shopcart = shopcartList.Where(x => x.FarbicTypeProductId == id).FirstOrDefault();




            var offerdetail = db.OfferPrices.OrderByDescending(x => x.Createdate).FirstOrDefault();
            int farbicid = Convert.ToInt32(_shopcart.FarbictypeId);
            int currentFarbictypeprice = Convert.ToInt32(db.FarbicTypes.Where(x => x.Id == farbicid).FirstOrDefault().PriceMain);
            int index = shopcartList.FindIndex(p => p.FarbicTypeProductId == id);
            shopcartList.RemoveAt(index);
            Session["shopcartMajor"] = shopcartList;


            #endregion
            if (shopcartList.Count() == 0)
            {
                Session.Remove("shopcartMajor");
            }
            else
            {
                #region Update all ShopCart in Session["shopcart"]


                if (Session["shopcartMajor"] != null)
                {
                    var major = db.MajorShops.OrderByDescending(x => x.Createdate).ToList();
                    List<ShopCartItem> shopcartList1 = Session["shopcartMajor"] as List<ShopCartItem>;
                    foreach (var itemmajor in major)
                    {

                        int MinSelectedProduct = (itemmajor.MinSelectedProduct);
                        if (shopcartList1.Count() >= MinSelectedProduct)
                        {
                            foreach (var itemshop in shopcartList1.ToList())
                            {
                                if (itemmajor.FarbicId == itemshop.FarbictypeId)
                                {
                                    int majorPrice = itemmajor.PriceMajor;

                                    itemshop.Farbictypeprice = majorPrice;
                                    itemshop.sumproduct = majorPrice * itemshop.Count;
                                }

                            }
                            Session["shopcartMajor"] = shopcartList1;
                        }
                        else
                        {
                            foreach (var itemshop in shopcartList1.ToList())
                            {
                                if (itemmajor.FarbicId == itemshop.FarbictypeId)
                                {
                                    int CurrentPrice = Convert.ToInt32(db.FarbicTypes.Find(itemshop.FarbictypeId).PriceMain);

                                    itemshop.Farbictypeprice = CurrentPrice;
                                    itemshop.sumproduct = CurrentPrice * itemshop.Count;
                                }

                            }
                            Session["shopcartMajor"] = shopcartList1;
                        }
                    }

                }

                #endregion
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
        public ActionResult Comment(Comments comment)
        {
          

            if (ModelState.IsValid)
            {

                comment.ProductId = Convert.ToInt32(Session["ProductId"]);
                comment.Createdate = comment.Createdate + "_" + DateTime.Now.ToString("HH:mm:dd");
                db.Comments.Add(comment);
                db.SaveChanges();
                TempData["successmsgComment"] = "نظر شما با موفقیت ثبت گردید.";
                ViewBag.success = "نظر شما با موفقیت ثبت گردید.";
                return RedirectToAction(nameof(DetailProduct), new { id = Convert.ToInt32(Session["ProductId"]) });
            }
            TempData["errormsgComment"] = "لطفا موارد مورد نیاز را وارد کنید.";
            ViewBag.error = "لطفا موارد مورد نیاز را وارد کنید.";
            return RedirectToAction(nameof(DetailProduct), new { id = Convert.ToInt32(Session["ProductId"]) });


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
        public ActionResult AddShopCart(int id, int proid, int FarbictypeId, int countproduct, int selectedColor = 0)
        {
            var variant = db.FarbicTypeProducts.Include(v => v.Products).Include(v => v.FarbicTypes)
                .FirstOrDefault(v => v.ProductId == id && v.FarbicTypeId == FarbictypeId && v.Products.IsShow && v.FarbicTypes.IsShow);
            if (variant == null || countproduct <= 0) return RedirectToAction(nameof(DetailProduct), new { id });
            if (selectedColor != 0 && !db.ColorsProducts.Any(c => c.ProductId == id && c.ColorId == selectedColor))
                return BadRequest();
            var cart = Session["shopcart"] as List<ShopCartItem> ?? new List<ShopCartItem>();
            var line = cart.FirstOrDefault(i => i.FarbicTypeProductId == variant.Id && i.colorId == selectedColor);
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

        private void RemoveCartLine(int id, int? colorId)
        {
            var cart = Session["shopcart"] as List<ShopCartItem>;
            var line = cart?.FirstOrDefault(i => i.FarbicTypeProductId == id && (colorId == null || i.colorId == colorId));
            if (line != null) cart.Remove(line);
            UpdateShopCart();
        }

        public ActionResult DeleteFromShopCart(int id, int? colorId)
        {
            RemoveCartLine(id, colorId);
            return RedirectToAction(nameof(ShopCart));
        }

        public ActionResult DeleteFromMenuShopCart(int id, int? colorId)
        {
            RemoveCartLine(id, colorId);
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
            var ids = cart.Select(i => i.FarbictypeId).Distinct().ToList();
            var prices = db.FarbicTypes.Where(f => ids.Contains(f.Id)).ToDictionary(f => f.Id, f => (int)f.PriceMain);
            cart.RemoveAll(i => !prices.ContainsKey(i.FarbictypeId));
            foreach (var line in cart)
            {
                int price = prices[line.FarbictypeId];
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
            var products = db.Products.Where(p => p.IsShow && ids.Contains(p.Id)).ToDictionary(p => p.Id);
            var comparison = ids.Where(products.ContainsKey)
                .Select(id => new Compare { Product = products[id] }).ToList();
            return comparison.Count == 0
                ? View("StoreEmpty", "هنوز محصولی برای مقایسه انتخاب نکرده‌اید")
                : View(comparison);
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


}