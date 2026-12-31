using Satino.Convertor;
using Satino.DataLayer;
using Satino.Models;
using Satino.ToShamsi;
using Satino.Utilities;
using Satino.ViewModels;
using Satino.ParsianSale;
using Satino.SatinoUtilities;

using System;
using System.Collections.Generic;
using System.Linq;


namespace Satino.Controllers
{
    public class PaymentController : SatinoController
    {
        SatinoContext db = new SatinoContext();

        #region Payment

        private sealed class ServerOrderSummary
        {
            public bool IsWholesale { get; set; }
            public int ItemCount { get; set; }
            public int Subtotal { get; set; }
            public int ShippingCost { get; set; }
            public string ShippingName { get; set; }
            public int SendTypeId { get; set; }
            public int GiftDiscount { get; set; }
            public int FirstShopDiscount { get; set; }
            public int LoyalDiscount { get; set; }
            public int TotalDiscount => GiftDiscount + FirstShopDiscount + LoyalDiscount;
            public int FinalTotal => Math.Max(0, Subtotal + ShippingCost - TotalDiscount);
            public string GiftCardCode { get; set; }
        }

        private ServerOrderSummary CalculateServerOrderSummary(int sendTypeId, string giftCode, string userMobile)
        {
            var wholesale = Session["shopcartMajor"] as List<ShopCartItem>;
            var retail = Session["shopcart"] as List<ShopCartItem>;
            bool isWholesale = wholesale != null && wholesale.Any();
            var items = isWholesale ? wholesale : retail;

            var summary = new ServerOrderSummary
            {
                IsWholesale = isWholesale,
                SendTypeId = sendTypeId,
                ShippingName = "ارسال رایگان",
                ShippingCost = 0
            };

            if (items != null && items.Any())
            {
                int subtotal = 0;
                int count = 0;
                foreach (var item in items)
                {
                    int safeCount = Math.Max(0, item.Count);
                    if (safeCount == 0) continue;
                    int unitPrice = 0;
                    if (!isWholesale)
                    {
                        if (item.VariantId.HasValue && item.VariantId.Value > 0)
                        {
                            var pv = db.ProductVariants.AsNoTracking()
                                .FirstOrDefault(v => v.Id == item.VariantId.Value && v.ProductId == item.ProductID && v.IsActive && v.InStock);
                            if (pv == null || (pv.StockQty.HasValue && pv.StockQty.Value < safeCount))
                                continue; // Reject invalid / mismatched / out-of-stock variant on server
                            unitPrice = (int)pv.EffectivePrice;
                        }
                        else
                        {
                            var fabric = db.FarbicTypes.Find(item.FarbictypeId);
                            if (fabric == null || !fabric.IsShow) continue;
                            unitPrice = Convert.ToInt32(fabric.PriceMain);
                        }
                    }
                    else
                    {
                        unitPrice = safeCount > 0 ? (item.sumproduct / safeCount) : 0;
                    }
                    subtotal += unitPrice * safeCount;
                    count += safeCount;
                }
                summary.Subtotal = subtotal;
                summary.ItemCount = count;
            }
            else if (Session["SumAllPrices"] != null)
            {
                int.TryParse(Session["SumAllPrices"].ToString(), out int sessionSub);
                summary.Subtotal = Math.Max(0, sessionSub);
            }

            if (sendTypeId > 0)
            {
                if (isWholesale)
                {
                    var sm = db.SendForMajors.FirstOrDefault(x => x.Id == sendTypeId);
                    if (sm != null && int.TryParse(sm.PriceHaml, out int smCost))
                    {
                        summary.ShippingCost = Math.Max(0, smCost);
                        summary.ShippingName = sm.NameHaml;
                    }
                }
                else
                {
                    var sp = db.TypeSendPosts.FirstOrDefault(x => x.Id == sendTypeId);
                    if (sp != null && int.TryParse(sp.PriceHaml, out int spCost))
                    {
                        summary.ShippingCost = Math.Max(0, spCost);
                        summary.ShippingName = sp.NameHaml;
                    }
                }
            }

            if (!string.IsNullOrWhiteSpace(giftCode) && giftCode != "0")
            {
                var gc = db.giftcards.FirstOrDefault(x => x.Code == giftCode);
                if (gc != null && gc.Amount > 0)
                {
                    summary.GiftCardCode = giftCode;
                    summary.GiftDiscount = gc.Amount;
                }
            }

            if (!isWholesale && !string.IsNullOrWhiteSpace(userMobile))
            {
                int factorCount = db.FactorMains.Count(x => x.UserMobile == userMobile);
                if (factorCount == 0 && db.OfferFirstShops.Any(x => x.PriceDiscount > 0))
                {
                    var firstOffer = db.OfferFirstShops.Where(x => x.PriceDiscount > 0).OrderByDescending(x => x.Id).FirstOrDefault();
                    if (firstOffer != null)
                    {
                        summary.FirstShopDiscount = firstOffer.PriceDiscount;
                    }
                }

                if (factorCount > 0 && db.OfferNumberShops.Any(x => x.PriceDiscount > 0 && x.ToNumber > 0))
                {
                    var loyalOffer = db.OfferNumberShops.Where(x => x.PriceDiscount > 0 && x.ToNumber > 0).OrderByDescending(x => x.Id).FirstOrDefault();
                    if (loyalOffer != null && factorCount % loyalOffer.ToNumber == 0)
                    {
                        summary.LoyalDiscount = loyalOffer.PriceDiscount;
                    }
                }
            }

            return summary;
        }

        public ActionResult Payment(string gifcart, string countProduct, string sumAllPrices, string sendtypeId)
        {
            var wholesale = Session["shopcartMajor"] as List<ShopCartItem>;
            var retail = Session["shopcart"] as List<ShopCartItem>;
            if ((wholesale == null || !wholesale.Any()) && (retail == null || !retail.Any()) && Session["SumAllPrices"] == null)
                return RedirectToAction("ShopCart", "Product");

            if (!User.Identity.IsAuthenticated)
            {
                return Redirect("/User/login");
            }

            var user = db.users.FirstOrDefault(x => x.Mobile == User.Identity.Name);
            if (user == null)
            {
                return Redirect("/User/login");
            }

            int parsedSendTypeId = 0;
            if (!string.IsNullOrEmpty(sendtypeId))
            {
                int.TryParse(sendtypeId, out parsedSendTypeId);
            }
            else if (TempData.Peek("sendtypeId") != null)
            {
                int.TryParse(TempData.Peek("sendtypeId").ToString(), out parsedSendTypeId);
            }

            string giftCode = (!string.IsNullOrWhiteSpace(gifcart) && gifcart != "0")
                ? gifcart.Trim()
                : (Session["gifcart"] != null && Session["gifcart"].ToString() != "0" ? Session["gifcart"].ToString() : null);

            var summary = CalculateServerOrderSummary(parsedSendTypeId, giftCode, User.Identity.Name);

            ViewBag.NotCompleteUser = (
                !String.IsNullOrEmpty(user.UserName) &&
                !String.IsNullOrEmpty(user.PostalCode) &&
                !String.IsNullOrEmpty(user.StreetAddress) &&
                !String.IsNullOrEmpty(user.cityname)
            ) ? 1 : 0;

            if (!string.IsNullOrEmpty(summary.GiftCardCode))
            {
                ViewBag.gifcart = summary.GiftCardCode;
                Session["gifcart"] = summary.GiftCardCode;
            }
            else
            {
                Session["gifcart"] = null;
            }

            if (summary.FirstShopDiscount > 0)
            {
                ViewBag.OfferFirstShopsPrice = summary.FirstShopDiscount;
                ViewBag.OfferFirstShop = "شما مشمول جشنواره خرید اولی با تخفیف " + summary.FirstShopDiscount.ToString("#,0 تومان") + " شدید.";
            }

            if (summary.LoyalDiscount > 0)
            {
                ViewBag.OfferNumberShopsPrice = summary.LoyalDiscount;
                ViewBag.OfferNumberShopsPriceText = "شما مشمول جشنواره مشتریان وفادار با تخفیف " + summary.LoyalDiscount.ToString("#,0 تومان") + " شدید.";
            }

            ViewBag.Subtotal = summary.Subtotal;
            ViewBag.ShippingCost = summary.ShippingCost;
            ViewBag.ShippingName = summary.ShippingName;
            ViewBag.GiftDiscount = summary.GiftDiscount;
            ViewBag.TotalDiscount = summary.TotalDiscount;
            ViewBag.FinalTotal = summary.FinalTotal;
            ViewBag.sumAllPrices = summary.FinalTotal.ToString();
            ViewBag.countProduct = summary.ItemCount;
            ViewBag.sendtypeId = summary.SendTypeId > 0 ? (int?)summary.SendTypeId : null;
            ViewBag.IsWholesale = summary.IsWholesale;

            Session["SumAllPrices"] = summary.Subtotal;
            Session["sumAll"] = summary.FinalTotal;
            TempData["sumAllPrices"] = summary.FinalTotal;
            TempData["countProduct"] = summary.ItemCount;
            TempData["sendtypeId"] = summary.SendTypeId;

            return View(user);
        }
        #endregion

        #region  ZarinPal  &  Parsian

        #region اکشن اتصال به درگاه
        // GET: Home
        public ActionResult Index(string SumAllPrices = "")
        {
            if (!User.Identity.IsAuthenticated)
                return Redirect("/User/login");

            var wholesale = Session["shopcartMajor"] as List<ShopCartItem>;
            var retail = Session["shopcart"] as List<ShopCartItem>;
            if ((wholesale == null || !wholesale.Any()) && (retail == null || !retail.Any()) && Session["SumAllPrices"] == null)
                return RedirectToAction("ShopCart", "Product");

            int senttypeId = 0;
            if (TempData.Peek("sendtypeId") != null)
                int.TryParse(TempData.Peek("sendtypeId").ToString(), out senttypeId);

            string giftCode = (Session["gifcart"] != null && Session["gifcart"].ToString() != "0")
                ? Session["gifcart"].ToString()
                : null;

            // Always calculate strictly on the server; ignore any query-string price
            var summary = CalculateServerOrderSummary(senttypeId, giftCode, User.Identity.Name);

            ViewBag.sum = summary.FinalTotal;
            ViewBag.Subtotal = summary.Subtotal;
            ViewBag.ShippingCost = summary.ShippingCost;
            ViewBag.TotalDiscount = summary.TotalDiscount;
            ViewBag.ItemCount = summary.ItemCount;
            ViewBag.namehaml = summary.ShippingName;
            ViewBag.pricesend = summary.ShippingCost;

            TempData["sum"] = summary.FinalTotal;
            TempData["TypeSendName"] = summary.ShippingName;
            TempData["TypeSendPrice"] = summary.ShippingCost;
            TempData["sendtypeId"] = summary.SendTypeId;
            Session["sumAll"] = summary.FinalTotal;

            return View();
        }
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult Index(int price = 0, int typeBank = 0)
        {
            if (!User.Identity.IsAuthenticated)
                return Redirect("/User/login");

            int senttypeId = 0;
            if (TempData.Peek("sendtypeId") != null)
                int.TryParse(TempData.Peek("sendtypeId").ToString(), out senttypeId);

            string giftCode = (Session["gifcart"] != null && Session["gifcart"].ToString() != "0")
                ? Session["gifcart"].ToString()
                : null;

            // Never trust client-posted price; recompute from DB + Session cart
            var summary = CalculateServerOrderSummary(senttypeId, giftCode, User.Identity.Name);
            if (summary.FinalTotal <= 0)
            {
                return RedirectToAction(summary.IsWholesale ? "Majorshopping" : "ShopCart", "Product");
            }

            ViewBag.sum = summary.FinalTotal;
            ViewBag.Subtotal = summary.Subtotal;
            ViewBag.ShippingCost = summary.ShippingCost;
            ViewBag.TotalDiscount = summary.TotalDiscount;
            ViewBag.ItemCount = summary.ItemCount;
            ViewBag.namehaml = summary.ShippingName;
            ViewBag.pricesend = summary.ShippingCost;

            //بانک پارسیان
            if (typeBank == 1)
            {
                var user = db.users.Where(x => x.Mobile == User.Identity.Name).Include(x=>x.Roles).Include(x=>x.Ostans).FirstOrDefault();
                if (user != null)
                {
                    int PriceHaml = summary.ShippingCost * 10; // Rial
                    int PriceAll = summary.FinalTotal * 10;   // Rial
                    #region Filling out part of FactorMain
                    FactorMain FactorMain = new FactorMain();

                    FactorMain.Amount = summary.Subtotal;
                    FactorMain.SumAllPrice = summary.FinalTotal;
                    FactorMain.UserId = user.Id;
                    FactorMain.RoleId = user.Roles != null ? user.Roles.Id : user.RoleId;
                    FactorMain.Username = user.UserName;
                    FactorMain.UserMobile = user.Mobile;
                    FactorMain.Discount = summary.TotalDiscount;
                    FactorMain.AddressUser = user.StreetAddress;
                    FactorMain.DateCreate = DateTime.Now.ToShortDateString().ToShamsi();
                    FactorMain.DateCreateDatetime = DateTime.Now;
                    FactorMain.Time = DateTime.Now.ToShortTimeString();
                    FactorMain.Year = FactorMain.DateCreate.ConvertIntYear();
                    FactorMain.Month = FactorMain.DateCreate.ConvertIntMonth();
                    FactorMain.Day = FactorMain.DateCreate.ConvertIntDay();
               
                    if (senttypeId != 0)
                    {
                        FactorMain.TypeSendPostId = senttypeId;
                        FactorMain.TypeSendPostName = summary.ShippingName;
                    }
                    else
                    {
                        FactorMain.TypeSendPostId = 1;
                        FactorMain.TypeSendPostName = "ارسال رایگان";
                    }

                
                    db.FactorMains.Add(FactorMain);
                    db.SaveChanges();
                    #endregion

                    // Persist FactorDetails for ZarinPal orders too (server-verified unitPrice + VariantId/VariantSummary)
                    if (Session["shopcart"] is List<ShopCartItem> zpCart && zpCart.Count > 0)
                    {
                        foreach (var item in zpCart)
                        {
                            var proname = db.Products.FirstOrDefault(x => x.Id == item.ProductID);
                            if (proname == null) continue;
                            int unitPrice;
                            string fabricName = "";
                            int? varId = null;
                            string varSummary = null;
                            if (item.VariantId.HasValue && item.VariantId.Value > 0)
                            {
                                var pv = db.ProductVariants.AsNoTracking()
                                    .FirstOrDefault(v => v.Id == item.VariantId.Value && v.ProductId == item.ProductID && v.IsActive && v.InStock);
                                if (pv == null || (pv.StockQty.HasValue && pv.StockQty.Value < item.Count)) continue;
                                unitPrice = (int)pv.EffectivePrice;
                                fabricName = pv.FabricName ?? "";
                                varId = pv.Id;
                                varSummary = item.VariantSummary;
                            }
                            else
                            {
                                var fabric = db.FarbicTypes.Find(item.FarbictypeId);
                                if (fabric == null || !fabric.IsShow) continue;
                                unitPrice = Convert.ToInt32(fabric.PriceMain);
                                fabricName = fabric.tiltle;
                            }
                            db.FactorDetails.Add(new FactorDetail
                            {
                                FactorMainId = FactorMain.Id,
                                DetailPrice = unitPrice,
                                DetailCount = item.Count,
                                ProductId = item.ProductID,
                                ProductName = proname.Name,
                                SumPrice = unitPrice * item.Count,
                                FarbicTypeId = item.FarbictypeId,
                                FarbicTypeName = fabricName,
                                VariantId = varId,
                                VariantSummary = varSummary
                            });
                        }
                        db.SaveChanges();
                    }
                    long token = 0;                   
                    ClientPaymentResponseDataBase responseData = null;           
                 
                    var parsian = PaymentOptions.Current.Parsian;
                    string redirectPage = parsian.CallbackBaseUrl.TrimEnd('/') + "/Payment/ReturnParsian/?factormainId=" + FactorMain.Id.ToString();
                    using (var service = parsian.CreateClient())
                    {
                        var saleRequest = new ClientSaleRequestData();
                        saleRequest.LoginAccount = parsian.LoginAccount;
                        saleRequest.CallBackUrl = redirectPage;
                        saleRequest.Amount = PriceAll;
                        saleRequest.AdditionalData = user.UserName + "" + user.Mobile + "" + user.StreetAddress;
                        saleRequest.Originator = user.Mobile;
                        saleRequest.OrderId = DateTime.Now.Ticks;
                        responseData = service.SalePaymentRequest(saleRequest);                      

                        if (responseData.Status == 0)
                        {
                            token = responseData.Token;
                            Session["Token"] = token;
                            Session["FactorMainId"] = FactorMain.Id;
                            var factor = db.FactorMains.Where(x => x.Id == FactorMain.Id).FirstOrDefault();
                            factor.Amount = summary.Subtotal;
                            factor.SumAllPrice = summary.FinalTotal;
                            factor.UserCodePosti = user.PostalCode;
                            factor.UserCity = user.cityname;
                            factor.UserOstan = user.Ostans != null ? user.Ostans.ostanname : "***";
                            db.Entry(factor).State = EntityState.Modified;
                            db.SaveChanges();

                            if (token > 0L)
                            {
                                return Redirect(parsian.StartPayUrl + token);
                            }
                            
                        }
                        else
                        {
                            ViewBag.Message = responseData.Message.ToString();
                        }

                    }


                }

                return View();
            }

            //زرین پال
            else
            {
                var user = db.users.Where(x => x.Mobile == User.Identity.Name).FirstOrDefault();
                if (user != null)
                {
                    #region Filling out part of FactorMain
                    FactorMain FactorMain = new FactorMain();

                    FactorMain.Amount = summary.Subtotal;
                    FactorMain.SumAllPrice = summary.FinalTotal;
                    FactorMain.UserId = user.Id;
                    FactorMain.Username = user.UserName;
                    FactorMain.UserMobile = user.Mobile;
                    FactorMain.UserCodePosti = user.PostalCode;
                    FactorMain.Discount = summary.TotalDiscount;
                    FactorMain.AddressUser = user.StreetAddress;
                    FactorMain.UserOstan = (db.Ostans.FirstOrDefault(x=>x.Id== user.OstanId)?.ostanname)??"***" ;
                    FactorMain.UserCity = user.cityname;
                    FactorMain.DateCreate = DateTime.Now.ToShortDateString().ToShamsi();
                    FactorMain.DateCreateDatetime = DateTime.Now;
                    FactorMain.Time = DateTime.Now.ToShortTimeString();
                    FactorMain.Year = FactorMain.DateCreate.ConvertIntYear();
                    FactorMain.Month = FactorMain.DateCreate.ConvertIntMonth();
                    FactorMain.Day = FactorMain.DateCreate.ConvertIntDay();
                    FactorMain.StatusAll = StatusAllTypeFactorsEnum.Pending;
                    FactorMain.TypeSendPostId = summary.SendTypeId;
                    FactorMain.TypeSendPostName = summary.ShippingName ?? "بدون نام";
                    FactorMain.RoleId = user.RoleId;
                    db.FactorMains.Add(FactorMain);
                    db.SaveChanges();
                    #endregion

                    // Persist FactorDetails for ZarinPal orders too (server-verified unitPrice + VariantId/VariantSummary)
                    if (Session["shopcart"] is List<ShopCartItem> zpCart && zpCart.Count > 0)
                    {
                        foreach (var item in zpCart)
                        {
                            var proname = db.Products.FirstOrDefault(x => x.Id == item.ProductID);
                            if (proname == null) continue;
                            int unitPrice;
                            string fabricName = "";
                            int? varId = null;
                            string varSummary = null;
                            if (item.VariantId.HasValue && item.VariantId.Value > 0)
                            {
                                var pv = db.ProductVariants.AsNoTracking()
                                    .FirstOrDefault(v => v.Id == item.VariantId.Value && v.ProductId == item.ProductID && v.IsActive && v.InStock);
                                if (pv == null || (pv.StockQty.HasValue && pv.StockQty.Value < item.Count)) continue;
                                unitPrice = (int)pv.EffectivePrice;
                                fabricName = pv.FabricName ?? "";
                                varId = pv.Id;
                                varSummary = item.VariantSummary;
                            }
                            else
                            {
                                var fabric = db.FarbicTypes.Find(item.FarbictypeId);
                                if (fabric == null || !fabric.IsShow) continue;
                                unitPrice = Convert.ToInt32(fabric.PriceMain);
                                fabricName = fabric.tiltle;
                            }
                            db.FactorDetails.Add(new FactorDetail
                            {
                                FactorMainId = FactorMain.Id,
                                DetailPrice = unitPrice,
                                DetailCount = item.Count,
                                ProductId = item.ProductID,
                                ProductName = proname.Name,
                                SumPrice = unitPrice * item.Count,
                                FarbicTypeId = item.FarbictypeId,
                                FarbicTypeName = fabricName,
                                VariantId = varId,
                                VariantSummary = varSummary
                            });
                        }
                        db.SaveChanges();
                    }
                    //_______________________________________________________________________________

                    #region Shared  Connect to port

                    int FactorMainId = FactorMain.Id;

                    var zarinPal = PaymentOptions.Current.ZarinPal;
                    var zp = zarinPal.CreateClient();
                    string authority;

                    string merchantCode = zarinPal.MerchantId;

                    // مبلغ به تومان (محاسبه‌شده در سرور)
                    int newPrice = summary.FinalTotal;
                    #endregion
                    //_______________________________________________________________________________
                    #region Connect to port LocalHost
                    string redirectPage = $"{Request.Scheme}://{Request.Host}/Payment/Return?saleOrderId=" + FactorMainId.ToString();

                    int status = zp.PaymentRequest(merchantCode, newPrice, "خرید از سایت ساتینو", "", "", redirectPage, out authority);

                    if (status == 100)
                    {
                        return Redirect(zarinPal.StartPayUrl + authority);
                    }
                    else
                    {
                        FactorMain editFactorMain = db.FactorMains.Find(FactorMainId);

                        if (editFactorMain != null)
                        {
                            editFactorMain.Paymentstatus = Convert.ToString(status);

                            db.Entry(editFactorMain).State = EntityState.Modified;
                            db.SaveChanges();

                        }
                        ViewBag.Message = ZarinpalResult.Status(status.ToString());
                    }

                    #endregion
                    //_______________________________________________________________________________
                    #region Connect to port SiteMain     


                    //// آدرس برگشت از درگاه
                    //string redirectPage = "http://salinotbz.ir/Payment/Return?saleOrderId=" + FactorMainId.ToString();

                    //// ارسال اطلاعات به درگاه             
                    //int status = zp.PaymentRequest(merchantCode, newPrice, "خرید از سایت salinotbz.ir", "", "", redirectPage, out authority);

                    //// بررسی وضعیت
                    //if (status == 100)
                    //{
                    //    // اتصال به درگاه   

                    //    Response.Redirect("https://www.zarinpal.com/pg/StartPay/" + authority);
                    //}
                    //else
                    //{
                    //    // ویرایش اطلاعات ارسالی از زرین پال در صورت عدم اتصال
                    //    FactorMain editFactorMain = db.FactorMains.Find(FactorMainId);

                    //    if (editFactorMain != null)
                    //    {
                    //        // ویرایش خطای عدم اتصال به درگاه
                    //        editFactorMain.Paymentstatus = Convert.ToString(status);

                    //        db.Entry(editFactorMain).State = EntityState.Modified;
                    //        db.SaveChanges();

                    //    }

                    //    // نمایش خطا به کاربر
                    //    ViewBag.Message = ZarinpalResult.Status(status.ToString());

                    //}

                    #endregion

                }

                return View();
            }

        }

        #endregion

        #region اکشن برگشت از درگاه
        public ActionResult ReturnParsian(int factormainId)
        {

            if (!Request.HasFormContentType)
            {
                ViewBag.Message = "اطلاعات برگشت از درگاه دریافت نشد.";
                return View();
            }
            try
            {
                #region parameters
                int paymentId = Convert.ToInt32(factormainId);
                var token = Convert.ToInt64(Request.Form["Token"].FirstOrDefault());
                var orderId = Convert.ToInt64(Request.Form["OrderId"].FirstOrDefault());
                var terminalNumber = Convert.ToInt32(Request.Form["TerminalNo"].FirstOrDefault());
                var rrn = Convert.ToInt64(Request.Form["RRN"].FirstOrDefault());
                var status = Convert.ToInt16(Request.Form["Status"].FirstOrDefault());
                var amountAsString = Request.Form["Amount"].FirstOrDefault(); //amount is formatted as a currency string
                var DiscountAmount = Request.Form["SwAmount"].FirstOrDefault();
                var cardNumberHashed = Request.Form["HashCardNumber"].FirstOrDefault();
                var amount = Convert.ToInt32(amountAsString);
                #endregion



                ViewBag.paymentId = paymentId;
                ViewBag.token = token;
                ViewBag.orderId = orderId;
                ViewBag.terminalNumber = terminalNumber;               
                ViewBag.status = status;
                ViewBag.amountAsString = amountAsString;

      
                if (token != 0 && status == 0 && rrn != 0 && amount != 0 && terminalNumber != 0)
                {                  
                    if (status == 0)
                    { 
                        FactorMain FactorMain = db.FactorMains.Find(factormainId);
                        if (FactorMain != null)
                        {
                            #region Filling Continue FactorMains
                            FactorMain.Paymentstatus = "100";
                            FactorMain.IsPay = true;
                            FactorMain.StatusAll = StatusAllTypeFactorsEnum.Pending;
                            FactorMain.FactorNumber = FactorMain.FactorNumber + 1;
                            FactorMain.PaymentNumber = terminalNumber.ToString();
                            FactorMain.RRN = rrn.ToString();
                            FactorMain.CardNumberMasked = cardNumberHashed.ToString();

                            db.Entry(FactorMain).State = EntityState.Modified;
                            db.SaveChanges();

                            #endregion                       

                            #region FillFactorDetails
                            List<ShopCartItem> ShopCartItem = Session["shopcart"] as List<ShopCartItem>;
                            if (ShopCartItem != null)
                            {
                                foreach (var item in ShopCartItem)
                                {
                                    var proname = db.Products.Where(x => x.Id == item.ProductID).FirstOrDefault();
                                    FactorDetail Fdetail = new FactorDetail();
                                    Fdetail.FactorMainId = FactorMain.Id;
                                    Fdetail.DetailPrice = Convert.ToInt32(db.FarbicTypes.Find(item.FarbictypeId).PriceMain);
                                    Fdetail.DetailCount = item.Count;
                                    Fdetail.ProductId = item.ProductID;
                                    Fdetail.ProductName = proname.Name;
                                    Fdetail.SumPrice = (Fdetail.DetailPrice * item.Count);
                                    Fdetail.FactorMainId = FactorMain.Id;
                                    Fdetail.FarbicTypeId = item.FarbictypeId;
                                    Fdetail.FarbicTypeName = db.FarbicTypes.Find(item.FarbictypeId).tiltle;

                                    db.FactorDetails.Add(Fdetail);
                                }
                                db.SaveChanges();

                            }
                            #endregion

                            //شماره پرداخت  
                            ViewBag.SaleReferenceId = Request.Query["Authority"].FirstOrDefault();
                            //شماره پیگیری
                            ViewBag.PaymentNumber = terminalNumber.ToString();
                            ViewBag.Message = ZarinpalResult.Status(status.ToString());

                            ViewBag.RRN = rrn.ToString();

                            //درصورت وارد کردن کد تخفیف در اینجا ان را حذف میکنیم
                            if (Session["gifcart"] != null)
                            {
                                var codeGifCart = (Convert.ToInt32(Session["gifcart"])).ToString();
                                var gifcart = db.giftcards.Where(x => x.Code == codeGifCart).FirstOrDefault();


                                if (gifcart != null)
                                {
                                    int NumberUse = gifcart.NumberUse;
                                    for (int i = 1; i <= NumberUse; i++)
                                    {
                                        gifcart.NumberUse -= i;

                                    }
                                    db.Entry(gifcart).State = EntityState.Modified;
                                    if (gifcart.NumberUse == 0)
                                    {
                                        db.Entry(gifcart).State = EntityState.Deleted;
                                    }
                                    db.SaveChanges();
                                }

                                //end
                            }                         
                            ViewBag.Message = "موفق";
                        }
                        else
                        {
                            // در این قسمت می توانید اطلاعات دریافتی را در دیتابیس ذخیره کنید
                            FactorMain factorMain = db.FactorMains.Find(paymentId);

                            if (factorMain != null)
                            {
                                factorMain.PaymentNumber = "0";
                                factorMain.SaleReferenceId = Request.Query["Authority"].FirstOrDefault();
                                factorMain.Paymentstatus = Convert.ToString(status);
                                db.Entry(factorMain).State = EntityState.Modified;
                                db.SaveChanges();

                            }
                            //شماره پرداخت                                          
                            ViewBag.SaleReferenceId = "**************";
                            //شماره پیگیری
                            ViewBag.PaymentNumber = terminalNumber.ToString();
                            ViewBag.Message = ZarinpalResult.Status(status.ToString());
                            ViewBag.Message = "ناموفق";
                        }

                    }
                    else
                    {
                        // در این قسمت می توانید اطلاعات دریافتی را در دیتابیس ذخیره کنید
                        FactorMain factorMain = db.FactorMains.Find(paymentId);

                        if (factorMain != null)
                        {
                            factorMain.PaymentNumber = "0";
                            factorMain.SaleReferenceId = Request.Query["Authority"].FirstOrDefault();
                            factorMain.Paymentstatus = Convert.ToString(status);
                            db.Entry(factorMain).State = EntityState.Modified;
                            db.SaveChanges();

                        }
                        //شماره پرداخت                                          
                        ViewBag.SaleReferenceId = "**************";
                        //شماره پیگیری
                        ViewBag.PaymentNumber = terminalNumber.ToString();
                        ViewBag.Message = ZarinpalResult.Status(status.ToString());
                    }
                }

                else
                {
                    ViewBag.Message = "دسترسی امکانپذیر نیست";
                }

                return View();
            }
            catch (Exception)
            {
                ViewBag.Message = "بررسی نتیجهٔ پرداخت امکان‌پذیر نشد.";
                return  View();
            }
           
        }
        public ActionResult Return(int saleOrderId)
        {
            // بررسی برگشت از درگاه
            if (Request.Query["saleOrderId"].FirstOrDefault() != "" && Request.Query["Status"].FirstOrDefault() != "" && Request.Query["Status"].FirstOrDefault() != null && Request.Query["Authority"].FirstOrDefault() != "" && Request.Query["Authority"].FirstOrDefault() != null)
            {
                #region اطلاعات دریافتی از درگاه
                var _saleOrderId = Request.Query["saleOrderId"].FirstOrDefault();
                var _status = Request.Query["Status"].FirstOrDefault();
                var _authority = Request.Query["Authority"].FirstOrDefault();
           

                #endregion

                // بررسی وضعیت پرداخت
                if (_status=="OK")
                {
                    int paymentId = Convert.ToInt32(saleOrderId);

                    // پیدا کردن مبلغ پرداختی از دیتابیس 
                    int amount = FindAmountPayment(paymentId);

                    // شماره پیگیری
                    long refId = 0;


                    // ایجاد یک شی از وب سرویس اتصال به درگاه زرین پال 
                    var zarinPal = PaymentOptions.Current.ZarinPal;
                    var zp = zarinPal.CreateClient();

                    // کد پذیرنده
                    string merchantCode = zarinPal.MerchantId;

                    // وری فای کردن اطلاعات
                    // int status = zp.PaymentVerification("YOUR - ZARINPAL - MERCHANT - CODE", Request.Query["Authority"].FirstOrDefault(), amount, out refId);
                    int status = zp.PaymentVerification(merchantCode, _authority.ToString(), amount, out refId);

                    // بررسی وضعیت
                    if (status == 100)
                    {
                        // در این قسمت می توانید اطلاعات دریافتی را در دیتابیس ذخیره کنید
                        FactorMain FactorMain = db.FactorMains.Find(paymentId);

                        if (FactorMain != null)
                        {
                            #region Filling Continue FactorMains
                            FactorMain.PaymentNumber = refId.ToString();
                            FactorMain.SaleReferenceId = _authority.ToString();
                            FactorMain.Paymentstatus = Convert.ToString(status);
                            FactorMain.IsPay = true;
                            FactorMain.RRN = _authority.ToString(); 
                            FactorMain.FactorNumber = db.FactorMains.Max(x=>x.FactorNumber)+1; 
                            db.Entry(FactorMain).State = EntityState.Modified;
                            db.SaveChanges();

                            #endregion

                            //درصورت وارد کردن کد تخفیف در اینجا ان را حذف میکنیم
                            if (Session["gifcart"] != null)
                            {
                                var codeGifCart = (Convert.ToInt32(Session["gifcart"])).ToString();
                                var gifcart = db.giftcards.Where(x => x.Code == codeGifCart).FirstOrDefault();


                                if (gifcart != null)
                                {
                                    int NumberUse = gifcart.NumberUse;
                                    for (int i = 1; i <= NumberUse; i++)
                                    {
                                        gifcart.NumberUse -= i;

                                    }
                                    db.Entry(gifcart).State = EntityState.Modified;
                                    if (gifcart.NumberUse == 0)
                                    {
                                        db.Entry(gifcart).State = EntityState.Deleted;
                                    }
                                    db.SaveChanges();
                                }

                                //end
                            }



                            if (Session["shopcartMajor"] != null)
                            {
                                List<ShopCartItem> ShopCartItem = Session["shopcartMajor"] as List<ShopCartItem>;
                                if (ShopCartItem != null)
                                {
                                    foreach (var item in ShopCartItem)
                                    {
                                        var proname = db.Products.Where(x => x.Id == item.ProductID).FirstOrDefault();
                                        FactorDetail Fdetail = new FactorDetail();
                                        Fdetail.FactorMainId = FactorMain.Id;
                                        Fdetail.DetailPrice = Convert.ToInt32(db.FarbicTypes.Find(item.FarbictypeId).PriceMain);
                                        Fdetail.DetailCount = item.Count;
                                        Fdetail.ProductId = item.ProductID;
                                        Fdetail.ProductName = proname.Name;
                                        Fdetail.SumPrice = item.sumproduct;
                                        Fdetail.FactorMainId = FactorMain.Id;
                                        Fdetail.FarbicTypeId = item.FarbictypeId;
                                        Fdetail.FarbicTypeName = db.FarbicTypes.Find(item.FarbictypeId).tiltle;
                                        db.FactorDetails.Add(Fdetail);
                                    }
                                    db.SaveChanges();

                                }
                            }
                            else
                            {
                                List<ShopCartItem> ShopCartItem = Session["shopcart"] as List<ShopCartItem>;
                                if (ShopCartItem != null)
                                {
                                    foreach (var item in ShopCartItem)
                                    {
                                        var proname = db.Products.Where(x => x.Id == item.ProductID).FirstOrDefault();
                                        FactorDetail Fdetail = new FactorDetail();
                                        Fdetail.FactorMainId = FactorMain.Id;
                                        Fdetail.DetailPrice = Convert.ToInt32(db.FarbicTypes.Find(item.FarbictypeId).PriceMain);
                                        Fdetail.DetailCount = item.Count;
                                        Fdetail.ProductId = item.ProductID;
                                        Fdetail.ProductName = proname.Name;
                                        Fdetail.SumPrice = (Fdetail.DetailPrice * item.Count);
                                        Fdetail.FactorMainId = FactorMain.Id;
                                        Fdetail.FarbicTypeId = item.FarbictypeId;
                                        Fdetail.FarbicTypeName = db.FarbicTypes.Find(item.FarbictypeId).tiltle;
                                     
                                        db.FactorDetails.Add(Fdetail);
                                    }
                                    db.SaveChanges();

                                }
                            }

                            //شماره پرداخت  
                            ViewBag.SaleReferenceId = Request.Query["Authority"].FirstOrDefault();
                            //شماره پیگیری
                            ViewBag.PaymentNumber = refId.ToString();
                            ViewBag.Message = ZarinpalResult.Status(status.ToString());




                        }
                        else
                        {
                            // در این قسمت می توانید اطلاعات دریافتی را در دیتابیس ذخیره کنید
                            FactorMain factorMain = db.FactorMains.Find(paymentId);

                            if (factorMain != null)
                            {
                                factorMain.PaymentNumber = "0";
                                factorMain.SaleReferenceId = Request.Query["Authority"].FirstOrDefault();
                                factorMain.Paymentstatus = Convert.ToString(status);
                                db.Entry(factorMain).State = EntityState.Modified;
                                db.SaveChanges();

                            }
                            //شماره پرداخت                                          
                            ViewBag.SaleReferenceId = "**************";
                            //شماره پیگیری
                            ViewBag.PaymentNumber = refId.ToString();
                            ViewBag.Message = ZarinpalResult.Status(status.ToString());
                        }

                    }
                    else
                    {
                        int paymentId1 = Convert.ToInt32(saleOrderId);

                        // در این قسمت می توانید اطلاعات دریافتی را در دیتابیس ذخیره کنید
                        FactorMain FactorMain = db.FactorMains.Find(paymentId1);

                        if (FactorMain != null)
                        {
                            FactorMain.PaymentNumber = "0";
                            FactorMain.SaleReferenceId = Request.Query["Authority"].FirstOrDefault();
                            FactorMain.Paymentstatus = Request.Query["Status"].FirstOrDefault();

                            db.Entry(FactorMain).State = EntityState.Modified;
                            db.SaveChanges();

                        }
                        ViewBag.Message = "پرداخت لغو شد یا به پایان نرسید.";
                        ViewBag.SaleReferenceId = "**************";
                        ViewBag.Image = "~/Content/Images/notaccept.png";
                    }
                }

                else
                {
                    ViewBag.Message = "دسترسی امکانپذیر نیست";
                }
            }

            return View();
        }
        #endregion

        #region پیدا کردن مبلغ خرید
        private int FindAmountPayment(long paymentId)
        {
            //int amount = (from p in db.FactorMains
            //              where p.Id == paymentId
            //              select p.SumAllPrice).FirstOrDefault();
            return db.FactorMains.Find((int)paymentId).SumAllPrice;
        }
        #endregion

        #region دیس پوز کردن کانکشن
        /// <summary>
        /// متد اورراید دیسپوز که در صورتی که پارامتر ورودی دیسپوز نشده باشد آنرا دیسپوز میکند
        /// </summary>
        /// <param name="disposing"></param>
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                db.Dispose();
            }
            base.Dispose(disposing);
        }

        #endregion

        #endregion

    }
}