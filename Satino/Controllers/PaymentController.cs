using Satino.Convertor;
using Satino.DataLayer;
using Satino.Models;
using Satino.ToShamsi;
using Satino.Utilities;
using Satino.ViewModels;
using Satino.ParsianSale;
using Satino.SatinoUtilities;
using Microsoft.Extensions.Caching.Memory;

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
            /// <summary>The customer group of a wholesale order; null for a retail one.</summary>
            public CustomerGroup Group { get; set; }
            public bool IsWholesale => Group != null;
            public bool BelowMinimum => Subtotal < Group?.MinOrderAmount;
            public bool CanCheckout => !ItemUnavailable && !ShippingMissing && !BelowMinimum;
            public int ItemCount { get; set; }
            public int Subtotal { get; set; }
            public int ShippingCost { get; set; }
            public string ShippingName { get; set; }
            public int SendTypeId { get; set; }
            public bool ShippingMissing { get; set; }
            /// <summary>Something in the cart can no longer be sold, so the total is not what the customer saw.</summary>
            public bool ItemUnavailable { get; set; }
            /// <summary>The last pieces of something in the cart are being paid for by another customer.</summary>
            public bool ItemHeld { get; set; }
            public int GiftDiscount { get; set; }
            public int FirstShopDiscount { get; set; }
            public int LoyalDiscount { get; set; }
            public int QuantityDiscount { get; set; }
            /// <summary>Discounts that belong to the customer or a gift code, not to the goods.</summary>
            public int PersonalDiscount => GiftDiscount + FirstShopDiscount + LoyalDiscount;
            public int TotalDiscount => QuantityDiscount + GiftDiscount + FirstShopDiscount + LoyalDiscount;
            public int FinalTotal => Math.Max(0, Subtotal + ShippingCost - TotalDiscount);
            public string GiftCardCode { get; set; }
            public List<FactorDetail> Lines { get; } = new();
        }

        /// <summary>One order line priced from the database; null when the item can no longer be sold.</summary>
        private FactorDetail BuildOrderLine(ShopCartItem item, Wholesale wholesale, int designs)
        {
            var product = item.Count > 0 ? db.Products.FirstOrDefault(x => x.Id == item.ProductID) : null;
            if (product == null) return null;

            var line = new FactorDetail
            {
                ProductId = product.Id,
                ProductName = product.Name,
                FarbicTypeId = item.FarbictypeId,
                DetailCount = item.Count
            };

            var offer = ProductOffers.All(db).FirstOrDefault(o => o.ProductId == item.ProductID && o.VariantId == item.VariantId
                                                                 && (o.VariantId != null || o.FabricId == item.FarbictypeId));
            if (offer == null || item.Count > offer.Stock || wholesale?.Refuse(offer, item.Count) != null) return null;
            line.DetailPrice = (int)(wholesale?.Price(offer, item.Count, designs) ?? offer.Price);
            line.FarbicTypeName = offer.Fabric;
            line.VariantId = offer.VariantId;
            if (offer.VariantId != null) line.VariantSummary = offer.Summary;
            string color = offer.VariantId == null && item.colorId > 0 ? db.Colors.Find(item.colorId)?.color : null;
            if (!string.IsNullOrWhiteSpace(color)) line.VariantSummary = $"{line.FarbicTypeName}، رنگ {color}";

            line.SumPrice = line.DetailPrice * line.DetailCount;
            return line;
        }

        /// <summary>
        /// The cart's own offer (ProductController.UpdateShopCart): from the Nth item on, each one costs less.
        /// Kept as a discount, so every order line stays unit price × count.
        /// </summary>
        private int QuantityDiscount(List<FactorDetail> lines)
        {
            var offer = db.OfferPrices.AsNoTracking().OrderByDescending(o => o.Createdate).FirstOrDefault();
            if (offer == null || offer.AsNumber <= 0 || offer.Price <= 0) return 0;
            int regular = offer.AsNumber - 1, discount = 0;
            foreach (var line in lines)
            {
                int full = Math.Min(regular, line.DetailCount);
                regular -= full;
                discount += (line.DetailCount - full) * Math.Min(offer.Price, line.DetailPrice);
            }
            return discount;
        }

        private ServerOrderSummary CalculateServerOrderSummary(int sendTypeId, string giftCode, string userMobile)
        {
            var (items, wholesale) = CheckoutCart();
            bool isWholesale = wholesale != null;

            var summary = new ServerOrderSummary
            {
                Group = wholesale?.Group,
                SendTypeId = sendTypeId,
                ShippingName = "ارسال رایگان",
                ShippingCost = 0
            };

            if (items.Count > 0)
            {
                int designs = Wholesale.Designs(items);
                foreach (var item in items)
                {
                    var line = BuildOrderLine(item, wholesale, designs);
                    if (line != null) summary.Lines.Add(line);
                    else summary.ItemUnavailable = true;
                }
                summary.Subtotal = summary.Lines.Sum(l => l.SumPrice);
                summary.ItemCount = summary.Lines.Sum(l => l.DetailCount);
                if (!isWholesale) summary.QuantityDiscount = QuantityDiscount(summary.Lines);
            }

            // The same rule as the cart: enough items in a retail order ship for free.
            var freeRule = isWholesale ? null : db.SendPrices.AsNoTracking().OrderByDescending(s => s.Id).FirstOrDefault();
            bool freeShipping = freeRule != null && freeRule.AsNumber > 0 && summary.ItemCount >= freeRule.AsNumber;
            summary.ShippingMissing = !freeShipping && (isWholesale ? db.SendForMajors.Any(m => m.PriceHaml != "0") : db.TypeSendPosts.Any());

            if (sendTypeId > 0 && !freeShipping)
            {
                if (isWholesale)
                {
                    var sm = db.SendForMajors.FirstOrDefault(x => x.Id == sendTypeId && x.PriceHaml != "0");
                    if (sm != null && int.TryParse(sm.PriceHaml, out int smCost))
                    {
                        summary.ShippingCost = Math.Max(0, smCost);
                        summary.ShippingName = sm.NameHaml;
                        summary.ShippingMissing = false;
                    }
                }
                else
                {
                    var sp = db.TypeSendPosts.FirstOrDefault(x => x.Id == sendTypeId);
                    if (sp != null && int.TryParse(sp.PriceHaml, out int spCost))
                    {
                        summary.ShippingCost = Math.Max(0, spCost);
                        summary.ShippingName = sp.NameHaml;
                        summary.ShippingMissing = false;
                    }
                }
            }

            if (!string.IsNullOrWhiteSpace(giftCode) && giftCode != "0")
            {
                var gc = db.giftcards.FirstOrDefault(x => x.Code == giftCode && x.NumberUse > 0);
                if (gc != null && gc.Amount > 0)
                {
                    summary.GiftCardCode = giftCode;
                    summary.GiftDiscount = gc.Amount;
                }
                else
                {
                    var dated = db.gifcardDates.FirstOrDefault(x => x.Code == giftCode && x.NumberUse > 0 && x.ExpirationDate >= DateTime.Now);
                    if (dated != null && dated.Amount > 0)
                    {
                        summary.GiftCardCode = giftCode;
                        summary.GiftDiscount = dated.Amount;
                    }
                }
            }

            if (!isWholesale && !string.IsNullOrWhiteSpace(userMobile))
            {
                // An order is saved before the bank, so unpaid ones must not use up the customer's discount.
                int factorCount = PaidOrders(userMobile);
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

        private int PaidOrders(string mobile) =>
            db.FactorMains.Count(x => x.UserMobile == mobile && (x.IsPay || x.Paymentstatus == OrderPayments.PaidStatus));

        private ActionResult BackToCart(ServerOrderSummary summary)
        {
            string message = summary.ItemHeld
                ? "مشتری دیگری همین حالا در حال پرداخت آخرین موجودی یکی از کالاهای سبد شماست. چند دقیقهٔ دیگر دوباره امتحان کنید."
                : summary.ItemUnavailable
                ? "موجودی یا قیمت سبد شما تغییر کرده است. سبد را دوباره بررسی کنید."
                : summary.BelowMinimum
                ? $"حداقل مبلغ سفارش {summary.Group.Title} {summary.Group.MinOrderAmount:N0} تومان است."
                : "برای ادامه، روش ارسال را انتخاب کنید.";
            if (!summary.IsWholesale)
            {
                TempData["CartMessage"] = message;
                return RedirectToAction("ShopCart", "Product");
            }
            TempData["MajorMessage"] = message;
            return RedirectToAction("Index", "Wholesale");
        }

        /// <summary>
        /// The cart the customer pressed "continue" on; the other one stays as it is. Wholesale is null for the retail cart.
        /// </summary>
        private (List<ShopCartItem> Items, Wholesale Wholesale) CheckoutCart()
        {
            var retail = Session["shopcart"] as List<ShopCartItem> ?? new();
            var major = Session["shopcartMajor"] as List<ShopCartItem> ?? new();
            if (major.Count > 0 && (retail.Count == 0 || Session["checkoutCart"] as string == "wholesale")
                && Wholesale.For(db, User.Identity.Name) is { } wholesale)
                return (major, wholesale);
            return (retail, null);
        }

        public ActionResult Payment(string gifcart, string sendtypeId, string cart)
        {
            if (cart is "wholesale" or "retail") Session["checkoutCart"] = cart;
            if (CheckoutCart().Items.Count == 0)
                return RedirectToAction("ShopCart", "Product");

            if (!User.Identity.IsAuthenticated)
            {
                return Redirect("/User/login?returnUrl=/Product/ShopCart");
            }

            var user = db.users.FirstOrDefault(x => x.Mobile == User.Identity.Name);
            if (user == null)
            {
                return Redirect("/User/login?returnUrl=/Product/ShopCart");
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
            if (!summary.CanCheckout) return BackToCart(summary);
            if (giftCode != null && summary.GiftCardCode == null)
                ViewBag.GiftMessage = "کد تخفیفی که وارد کردید اعمال نشد. درستی کد را بررسی کنید؛ شاید هم مهلت یا تعداد استفاده‌اش تمام شده باشد.";

            ViewBag.AddressComplete = AddressComplete(user);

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
            ViewBag.QuantityDiscount = summary.QuantityDiscount;
            ViewBag.TotalDiscount = summary.TotalDiscount;
            ViewBag.FinalTotal = summary.FinalTotal;
            ViewBag.sumAllPrices = summary.FinalTotal.ToString();
            ViewBag.countProduct = summary.ItemCount;
            ViewBag.sendtypeId = summary.SendTypeId > 0 ? (int?)summary.SendTypeId : null;
            ViewBag.IsWholesale = summary.IsWholesale;
            ViewBag.Lines = summary.Lines;

            Session["sumAll"] = summary.FinalTotal;
            TempData["sumAllPrices"] = summary.FinalTotal;
            TempData["countProduct"] = summary.ItemCount;
            TempData["sendtypeId"] = summary.SendTypeId;

            return View(user);
        }
        #endregion

        /// <summary>A new customer gets a placeholder province; the city is empty until they choose both.</summary>
        private static bool AddressComplete(User user) =>
            new[] { user.UserName, user.PostalCode, user.StreetAddress, user.cityname }.All(text => !string.IsNullOrWhiteSpace(text) && text != "0");

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize]
        public ActionResult Address(string name, int province, string city, string street, string postalCode)
        {
            var user = db.users.FirstOrDefault(x => x.Mobile == User.Identity.Name);
            if (user == null) return Redirect("/User/login?returnUrl=/Product/ShopCart");
            name = name?.Trim();
            city = city?.Trim();
            street = street?.Trim();
            postalCode = postalCode?.Trim().ConvertToNumberEnglish();
            string error = string.IsNullOrEmpty(name) || name.Length > 50 ? "نام گیرنده را وارد کنید؛ حداکثر ۵۰ نویسه."
                : !db.Ostans.Any(o => o.Id == province) ? "استان را انتخاب کنید."
                : string.IsNullOrEmpty(city) || city.Length > 50 ? "شهر را وارد کنید."
                : string.IsNullOrEmpty(street) || street.Length > 400 ? "نشانی دقیق را وارد کنید؛ حداکثر ۴۰۰ نویسه."
                : postalCode is not { Length: 10 } || !postalCode.All(char.IsAsciiDigit) ? "کد پستی باید ۱۰ رقم باشد."
                : null;
            if (error != null)
            {
                TempData["AddressError"] = error;
                TempData["AddressDraft"] = new[] { name, province.ToString(), city, street, postalCode };
            }
            else
            {
                user.UserName = name;
                user.OstanId = province;
                user.ostanname = province.ToString();
                user.cityname = city;
                user.StreetAddress = street;
                user.PostalCode = postalCode;
                db.SaveChanges();
            }
            return RedirectToAction(nameof(Payment));
        }

        #region  ZarinPal  &  Parsian

        #region اکشن اتصال به درگاه
        // GET: Home
        public ActionResult Index(string SumAllPrices = "")
        {
            if (!User.Identity.IsAuthenticated)
                return Redirect("/User/login?returnUrl=/Product/ShopCart");

            if (CheckoutCart().Items.Count == 0)
                return RedirectToAction("ShopCart", "Product");

            int senttypeId = 0;
            if (TempData.Peek("sendtypeId") != null)
                int.TryParse(TempData.Peek("sendtypeId").ToString(), out senttypeId);

            string giftCode = (Session["gifcart"] != null && Session["gifcart"].ToString() != "0")
                ? Session["gifcart"].ToString()
                : null;

            // Always calculate strictly on the server; ignore any query-string price
            var summary = CalculateServerOrderSummary(senttypeId, giftCode, User.Identity.Name);
            if (!summary.CanCheckout) return BackToCart(summary);

            ShowTotals(summary);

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
                return Redirect("/User/login?returnUrl=/Product/ShopCart");

            int senttypeId = 0;
            if (TempData.Peek("sendtypeId") != null)
                int.TryParse(TempData.Peek("sendtypeId").ToString(), out senttypeId);

            string giftCode = (Session["gifcart"] != null && Session["gifcart"].ToString() != "0")
                ? Session["gifcart"].ToString()
                : null;

            // Never trust client-posted price; recompute from DB + Session cart
            var summary = CalculateServerOrderSummary(senttypeId, giftCode, User.Identity.Name);
            if (summary.FinalTotal <= 0 || summary.Lines.Count == 0)
            {
                if (summary.Lines.Count > 0)
                    TempData[summary.IsWholesale ? "MajorMessage" : "CartMessage"] = "کد تخفیف همهٔ مبلغ را پوشش می‌دهد و چیزی برای پرداخت آنلاین نمی‌ماند. برای ثبت این سفارش با فروشگاه تماس بگیرید.";
                return summary.IsWholesale ? RedirectToAction("Index", "Wholesale") : RedirectToAction("ShopCart", "Product");
            }
            if (!summary.CanCheckout) return BackToCart(summary);

            ShowTotals(summary);

            var user = db.users.Include(x => x.Ostans).FirstOrDefault(x => x.Mobile == User.Identity.Name);
            if (user == null)
                return Redirect("/User/login?returnUrl=/Product/ShopCart");
            if (!AddressComplete(user)) return RedirectToAction(nameof(Payment));

            bool useParsian = typeBank == 1;
            if (useParsian && !PaymentOptions.Current.Parsian.Enabled)
            {
                ViewBag.Message = "درگاه پارسیان در حال حاضر فعال نیست. درگاه دیگری را انتخاب کنید.";
                return View();
            }

            var order = CreateOrder(user, summary);
            if (order == null) return BackToCart(summary);
            try
            {
                string payUrl = useParsian ? RequestParsian(order, user) : RequestZarinPal(order);
                if (payUrl != null) return Redirect(payUrl);
            }
            catch (Exception ex) when (ex is System.ServiceModel.CommunicationException or TimeoutException)
            {
                Logger.LogError(ex, "Payment gateway request failed for order {OrderId}", order.Id);
                ViewBag.Message = "ارتباط با درگاه برقرار نشد. مبلغی از شما کم نشده است؛ دوباره تلاش کنید.";
            }
            return View();
        }

        private void ShowTotals(ServerOrderSummary summary)
        {
            ViewBag.sum = summary.FinalTotal;
            ViewBag.Subtotal = summary.Subtotal;
            ViewBag.ShippingCost = summary.ShippingCost;
            ViewBag.TotalDiscount = summary.TotalDiscount;
            ViewBag.namehaml = summary.ShippingName;
            ViewBag.IsWholesale = summary.IsWholesale;
        }

        private ILogger Logger => HttpContext.RequestServices.GetRequiredService<ILogger<PaymentController>>();

        /// <summary>Saves the order and its lines together, before the customer leaves for the gateway. Null when the stock is not enough any more.</summary>
        private FactorMain CreateOrder(User user, ServerOrderSummary summary)
        {
            var now = DateTime.Now;
            var shamsi = now.ToShortDateString().ToShamsi();
            var order = new FactorMain
            {
                Amount = summary.Subtotal,
                Discount = summary.TotalDiscount,
                SumAllPrice = summary.FinalTotal,
                UserId = user.Id,
                RoleId = user.RoleId,
                CustomerGroupId = summary.Group?.Id,
                Username = user.UserName,
                UserMobile = user.Mobile,
                UserCodePosti = user.PostalCode,
                UserOstan = user.Ostans?.ostanname ?? "***",
                UserCity = user.cityname,
                AddressUser = user.StreetAddress,
                DateCreate = shamsi,
                DateCreateDatetime = now,
                Time = now.ToShortTimeString(),
                Year = shamsi.ConvertIntYear(),
                Month = shamsi.ConvertIntMonth(),
                Day = shamsi.ConvertIntDay(),
                StatusAll = StatusAllTypeFactorsEnum.Pending,
                TypeSendPostId = summary.SendTypeId,
                TypeSendPostName = summary.ShippingName ?? "بدون نام",
                FactorDetails = summary.Lines
            };
            using (var transaction = db.Database.BeginTransaction())
            {
                OrderPayments.Lock(db);
                if (!StockIsEnough(user, summary)) return null;
                db.FactorMains.Add(order);
                db.SaveChanges();
                transaction.Commit();
            }

            Session["checkoutOrderId"] = order.Id;
            // Kept outside Session: Parsian's cross-site POST arrives without the session cookie.
            if (!string.IsNullOrEmpty(summary.GiftCardCode))
                Cache.Set(GiftKey(order.Id), summary.GiftCardCode, TimeSpan.FromHours(24));
            if (summary.PersonalDiscount > 0)
                Cache.Set(PaidOrdersKey(order.Id), PaidOrders(user.Mobile), TimeSpan.FromHours(24));
            return order;
        }

        private bool StockIsEnough(User user, ServerOrderSummary summary)
        {
            var wanted = summary.Lines.Where(l => l.VariantId != null).GroupBy(l => l.VariantId.Value).ToDictionary(g => g.Key, g => g.Sum(l => l.DetailCount));
            var stock = db.ProductVariants.AsNoTracking().Where(v => wanted.Keys.Contains(v.Id) && v.StockQty != null).ToDictionary(v => v.Id, v => v.StockQty.Value);
            var held = new Stock(db).BeingPaid(stock.Keys, user.Id);
            summary.ItemUnavailable = stock.Any(s => wanted[s.Key] > s.Value);
            summary.ItemHeld = !summary.ItemUnavailable && stock.Any(s => wanted[s.Key] > s.Value - held.GetValueOrDefault(s.Key));
            return !summary.ItemUnavailable && !summary.ItemHeld;
        }

        private IMemoryCache Cache => HttpContext.RequestServices.GetRequiredService<IMemoryCache>();
        private static string GiftKey(int orderId) => "order-gift:" + orderId;
        private static string PaidOrdersKey(int orderId) => "order-paid-before:" + orderId;

        /// <summary>
        /// Orders opened side by side each carry the customer's one-time discount, so only the first one paid keeps it.
        /// The key is dropped once the bank may have taken the money: from then on its answer decides.
        /// </summary>
        private bool DiscountIsUsedUp(FactorMain order) =>
            Cache.Get<int?>(PaidOrdersKey(order.Id)) is { } before && PaidOrders(order.UserMobile) != before;

        /// <summary>Ties the order to this one gateway payment; the return action accepts no other reference.</summary>
        private void SaveReference(FactorMain order, string reference)
        {
            order.SaleReferenceId = reference;
            db.SaveChanges();
        }

        private string RequestZarinPal(FactorMain order)
        {
            var zarinPal = PaymentOptions.Current.ZarinPal;
            string callback = $"{Request.Scheme}://{Request.Host}/Payment/Return?saleOrderId={order.Id}";
            // ZarinPal expects toman here.
            int status = zarinPal.CreateClient().PaymentRequest(zarinPal.MerchantId, order.SumAllPrice,
                "خرید از سایت ساتینو", "", "", callback, out string authority);
            if (status == 100 && !string.IsNullOrEmpty(authority))
            {
                SaveReference(order, authority);
                return zarinPal.StartPayUrl + authority;
            }
            new OrderPayments(db).MarkFailed(order.Id, status.ToString());
            ViewBag.Message = ZarinpalResult.Status(status.ToString());
            return null;
        }

        private string RequestParsian(FactorMain order, User user)
        {
            var parsian = PaymentOptions.Current.Parsian;
            using var service = parsian.CreateClient();
            var response = service.SalePaymentRequest(new ClientSaleRequestData
            {
                LoginAccount = parsian.LoginAccount,
                CallBackUrl = parsian.CallbackBaseUrl.TrimEnd('/') + "/Payment/ReturnParsian/?factormainId=" + order.Id,
                Amount = order.SumAllPrice * 10L, // Rial
                AdditionalData = user.UserName + "" + user.Mobile + "" + user.StreetAddress,
                Originator = user.Mobile,
                OrderId = DateTime.Now.Ticks
            });
            if (response.Status == 0 && response.Token > 0)
            {
                SaveReference(order, response.Token.ToString());
                return parsian.StartPayUrl + response.Token;
            }
            new OrderPayments(db).MarkFailed(order.Id, response.Status.ToString());
            ViewBag.Message = response.Message ?? "درگاه پارسیان درخواست را نپذیرفت.";
            return null;
        }

        #endregion

        #region اکشن برگشت از درگاه
        private const string PaymentNotFound = "اطلاعات این پرداخت معتبر نیست.";
        private const string PaymentUnknown =
            "نتیجهٔ پرداخت از بانک دریافت نشد. چند لحظه بعد همین صفحه را تازه کنید و دوباره پرداخت نکنید. " +
            "اگر مبلغ از حسابتان کم شد و سفارش ثبت نشد، با فروشگاه تماس بگیرید.";

        private const string DiscountUsedUp =
            "تخفیف این سفارش در سفارش دیگری از شما استفاده شده است، پس این پرداخت تأیید نشد. اگر مبلغی کم شده باشد، بانک آن را برمی‌گرداند.";

        /// <summary>Parsian posts the result here; the browser is then sent to the GET version of the same page.</summary>
        [HttpPost]
        public ActionResult ReturnParsian(int factormainId)
        {
            string reference = Request.HasFormContentType ? Request.Form["Token"].FirstOrDefault()?.Trim() : null;
            var order = db.FactorMains.Find(factormainId);
            if (order == null || !OrderPayments.ReferenceMatches(order, reference) || !long.TryParse(reference, out long token))
                return PaymentResult(null, PaymentNotFound);

            if (!OrderPayments.IsPaid(order))
            {
                string status = Request.Form["Status"].FirstOrDefault()?.Trim();
                if (status != "0")
                {
                    new OrderPayments(db).MarkFailed(order.Id, short.TryParse(status, out short code) ? code.ToString() : "-1");
                    return PaymentResult(null, "پرداخت لغو شد یا به پایان نرسید.", order);
                }
                if (DiscountIsUsedUp(order))
                {
                    new OrderPayments(db).MarkFailed(order.Id, "-1");
                    return PaymentResult(null, DiscountUsedUp, order);
                }
                try
                {
                    // The token fixes the order and its amount at the bank, so no posted amount is trusted or needed.
                    var confirm = ParsianConfirm.Send(PaymentOptions.Current.Parsian, token);
                    if (!confirm.IsSuccess)
                    {
                        Logger.LogWarning("Parsian refused to confirm order {OrderId}: {Status}", order.Id, confirm.Status);
                        new OrderPayments(db).MarkFailed(order.Id, confirm.Status.ToString());
                        return PaymentResult(null, "بانک این پرداخت را تأیید نکرد.", order);
                    }
                    string rrn = confirm.Rrn > 0 ? confirm.Rrn.ToString() : reference;
                    CompleteOrder(order, reference, rrn, rrn, confirm.MaskedCard);
                }
                catch (Exception ex)
                {
                    Cache.Remove(PaidOrdersKey(order.Id));
                    Logger.LogError(ex, "Parsian confirm failed for order {OrderId}", order.Id);
                    return PaymentResult(null, PaymentUnknown);
                }
            }
            return RedirectToAction(nameof(ReturnParsian), new { factormainId, token = reference });
        }

        [HttpGet]
        public ActionResult ReturnParsian(int factormainId, string token)
        {
            var order = db.FactorMains.Find(factormainId);
            return order != null && OrderPayments.ReferenceMatches(order, token) && OrderPayments.IsPaid(order)
                ? PaymentResult(order, "پرداخت با موفقیت انجام شد.")
                : PaymentResult(null, PaymentNotFound);
        }

        public ActionResult Return(int saleOrderId, string Status, string Authority)
        {
            var order = db.FactorMains.Find(saleOrderId);
            if (order == null || !OrderPayments.ReferenceMatches(order, Authority))
                return PaymentResult(null, PaymentNotFound);

            if (!OrderPayments.IsPaid(order))
            {
                if (Status != "OK")
                {
                    // Frees the pieces this order was holding. A payment that did succeed is still accepted later.
                    new OrderPayments(db).MarkFailed(order.Id, "-1");
                    return PaymentResult(null, "پرداخت لغو شد یا به پایان نرسید.", order);
                }
                if (DiscountIsUsedUp(order))
                {
                    new OrderPayments(db).MarkFailed(order.Id, "-1");
                    return PaymentResult(null, DiscountUsedUp, order);
                }
                try
                {
                    var zarinPal = PaymentOptions.Current.ZarinPal;
                    int status = zarinPal.CreateClient()
                        .PaymentVerification(zarinPal.MerchantId, Authority, order.SumAllPrice, out long refId);
                    // 101: this same payment was already verified, for example by an earlier load of this page.
                    if (status is not (100 or 101))
                    {
                        new OrderPayments(db).MarkFailed(order.Id, status.ToString());
                        return PaymentResult(null, ZarinpalResult.Status(status.ToString()), order);
                    }
                    CompleteOrder(order, Authority, refId.ToString(), Authority, null);
                }
                catch (Exception ex)
                {
                    Cache.Remove(PaidOrdersKey(order.Id));
                    Logger.LogError(ex, "ZarinPal verification failed for order {OrderId}", order.Id);
                    return PaymentResult(null, PaymentUnknown);
                }
            }
            return PaymentResult(order, "پرداخت با موفقیت انجام شد.");
        }

        private void CompleteOrder(FactorMain order, string reference, string paymentNumber, string rrn, string maskedCard)
        {
            // The bank has the money from here on: keep its reference even if saving the order fails.
            Logger.LogWarning("Bank confirmed order {OrderId}: amount {Amount} toman, reference {Reference}, number {PaymentNumber}, RRN {Rrn}",
                order.Id, order.SumAllPrice, reference, paymentNumber, rrn);
            var outcome = new OrderPayments(db).MarkPaid(order.Id, reference, paymentNumber, rrn, maskedCard,
                Cache.Get<string>(GiftKey(order.Id)));
            if (outcome == PaymentOutcome.Rejected)
                throw new InvalidOperationException("The order no longer matches this payment.");
            Cache.Remove(GiftKey(order.Id));
            Cache.Remove(PaidOrdersKey(order.Id));
        }

        /// <summary>Shows the receipt; a paid order also empties the cart it came from.</summary>
        /// <param name="failed">The order the customer may try to pay again; left out while the bank's answer is unknown.</param>
        private ActionResult PaymentResult(FactorMain paidOrder, string message, FactorMain failed = null)
        {
            ViewBag.Message = message;
            if (failed != null) ViewBag.RetryUrl = failed.CustomerGroupId != null ? "/Product/Majorshopping" : "/Product/ShopCart";
            ViewBag.IsSuccess = paidOrder != null;
            if (paidOrder != null)
            {
                ViewBag.PaymentNumber = paidOrder.PaymentNumber;
                ViewBag.FactorNumber = paidOrder.FactorNumber;
                if (Session["checkoutOrderId"] is int orderId && orderId == paidOrder.Id)
                {
                    ViewBag.PurchaseOrder = paidOrder;
                    foreach (var key in paidOrder.CustomerGroupId != null
                                 ? new[] { "checkoutOrderId", "checkoutCart", "sumAll", "gifcart", "shopcartMajor" }
                                 : new[] { "checkoutOrderId", "checkoutCart", "sumAll", "gifcart", "shopcart", "AllShopCart", "SumAllPrices" })
                        Session.Remove(key);
                }
                if (Session["shopcart"] == null) RetailCart.Forget(HttpContext);
            }
            return View("Return");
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