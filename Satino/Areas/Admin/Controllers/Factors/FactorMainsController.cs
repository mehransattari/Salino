using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using System.Net;
using Satino.DataLayer;
using Satino.Models;
using Satino.Convertor;
using Satino.ViewModels;
using Satino.Areas.Admin.Models;
using Satino.SatinoUtilities;

namespace Satino.Areas.Admin.Controllers
{

    [Area("Admin")]
    [Authorize(Roles = "Admin1")]
    public class FactorMainsController : SatinoController
    {
        private SatinoContext db = new SatinoContext();

 
        [Authorize(Roles = "Admin1")]
        public ActionResult Index(string strSrch, int? Pending, int? preparing, int? sending, int? sent, int? sentCustom,
            int ShowOkpayment = 1, int page = 1, StatusAllTypeFactorsEnum? status = null, int? error = null, int? returns = null,
            string asDate = null, string toDate = null)
        {
            status ??= Pending == 1 ? StatusAllTypeFactorsEnum.Pending : preparing == 2 ? StatusAllTypeFactorsEnum.Preparing :
                sending == 3 ? StatusAllTypeFactorsEnum.Sending : sent == 4 ? StatusAllTypeFactorsEnum.CompleteSubmission :
                error.HasValue ? StatusAllTypeFactorsEnum.error : returns.HasValue ? StatusAllTypeFactorsEnum.Returns : null;
            ViewBag.Status = status;
            ViewBag.ShowOkpayment = ShowOkpayment;
            var rows = db.FactorMains.AsNoTracking().AsQueryable();
            if (ShowOkpayment == 1) rows = rows.Where(x => x.Paymentstatus == "100");
            if (ShowOkpayment == 2) rows = rows.Where(x => x.Paymentstatus != "100");
            if (status.HasValue) rows = rows.Where(x => x.StatusAll == status);
            if (sentCustom.HasValue) rows = rows.Where(x => x.RoleId == sentCustom);
            var range = new OrderDateRange(asDate, toDate);
            ViewBag.DateError = range.Error;
            rows = range.Apply(rows);
            if (!string.IsNullOrWhiteSpace(strSrch))
            {
                var term = strSrch.Trim().ConvertToNumberEnglish();
                bool numeric = long.TryParse(term, out long invoice);
                rows = rows.Where(x => x.Username.Contains(strSrch) || x.AddressUser.Contains(strSrch) ||
                    x.UserMobile.Contains(term) || x.PaymentNumber.Contains(term) || x.SaleReferenceId.Contains(term) ||
                    x.RRN.Contains(term) || (numeric && x.FactorNumber == invoice));
            }

            // Server-side KPIs for the filtered result set
            var sums = rows.GroupBy(x => 1).Select(g => new
            {
                Orders = g.Count(),
                Paid = g.Count(x => x.Paymentstatus == "100"),
                Open = g.Count(x => x.StatusAll == StatusAllTypeFactorsEnum.Pending || x.StatusAll == StatusAllTypeFactorsEnum.Preparing),
                Total = g.Sum(x => (long)x.SumAllPrice),
                PaidTotal = g.Sum(x => x.Paymentstatus == "100" ? (long)x.SumAllPrice : 0L),
                Returned = g.Sum(x => x.Paymentstatus == "100" && x.StatusAll == StatusAllTypeFactorsEnum.Returns ? (long)x.SumAllPrice : 0L)
            }).FirstOrDefault();
            int totalOrders = sums?.Orders ?? 0;
            ViewBag.TotalOrders = totalOrders;
            ViewBag.PaidCount = sums?.Paid ?? 0;
            ViewBag.PendingCount = sums?.Open ?? 0;
            ViewBag.TotalRevenue = sums?.Total ?? 0L;
            ViewBag.PaidRevenue = sums == null ? 0L : sums.PaidTotal - sums.Returned;
            ViewBag.ReturnedAmount = sums?.Returned ?? 0L;
            ViewBag.UnpaidAmount = sums == null ? 0L : sums.Total - sums.PaidTotal;

            var number = Math.Clamp(page, 1, Math.Max(1, (int)Math.Ceiling(totalOrders / 12d)));
            ViewBag.counter = (number - 1) * 12 + 1;
            var paged = rows.OrderByDescending(x => x.DateCreateDatetime).ThenByDescending(x => x.Id).ToPagedList(number, 12);

            var pageIds = paged.Select(x => x.Id).ToList();
            ViewBag.ItemCounts = pageIds.Count == 0
                ? new Dictionary<int, int>()
                : db.FactorDetails.AsNoTracking()
                    .Where(d => pageIds.Contains(d.FactorMainId))
                    .Select(d => new { d.FactorMainId, d.DetailCount })
                    .ToList()
                    .GroupBy(d => d.FactorMainId)
                    .ToDictionary(g => g.Key, g => g.Sum(d => d.DetailCount));

            return View(paged);
        }

        [HttpGet]
        [Authorize(Roles = "Admin1")]
        public ActionResult GetOrderModalData(int id)
        {
            var fm = db.FactorMains.AsNoTracking().FirstOrDefault(x => x.Id == id);
            if (fm == null) return NotFound(new { ok = false, message = "سفارش یافت نشد." });

            var user = db.users.AsNoTracking().FirstOrDefault(u => u.Id == fm.UserId);
            var roleTitle = db.roles.AsNoTracking().Where(r => r.Id == fm.RoleId).Select(r => r.RoleTitle).FirstOrDefault() ?? "عادی";
            string ostan = fm.UserOstan;
            if (string.IsNullOrWhiteSpace(ostan) && user != null)
            {
                ostan = db.Ostans.AsNoTracking().Where(o => o.Id == user.OstanId).Select(o => o.ostanname).FirstOrDefault();
            }

            var rawDetails = new List<(int Id, int ProductId, string ProductName, string FarbicTypeName, string VariantSummary, int DetailCount, int DetailPrice, int SumPrice)>();
            try
            {
                rawDetails = db.FactorDetails.AsNoTracking()
                    .Where(d => d.FactorMainId == fm.Id)
                    .Select(d => new { d.Id, d.ProductId, d.ProductName, d.FarbicTypeName, d.VariantSummary, d.DetailCount, d.DetailPrice, d.SumPrice })
                    .ToList()
                    .Select(d => (d.Id, d.ProductId, d.ProductName, d.FarbicTypeName, d.VariantSummary ?? "", d.DetailCount, d.DetailPrice, d.SumPrice))
                    .ToList();
            }
            catch
            {
                // Fallback when 20261231_AddVariantsWishlistGallerySort_Up.sql has not been applied yet
                rawDetails = db.FactorDetails.AsNoTracking()
                    .Where(d => d.FactorMainId == fm.Id)
                    .Select(d => new { d.Id, d.ProductId, d.ProductName, d.FarbicTypeName, d.DetailCount, d.DetailPrice, d.SumPrice })
                    .ToList()
                    .Select(d => (d.Id, d.ProductId, d.ProductName, d.FarbicTypeName, "", d.DetailCount, d.DetailPrice, d.SumPrice))
                    .ToList();
            }

            var prodIds = rawDetails.Select(d => d.ProductId).Distinct().ToList();
            var prods = prodIds.Count == 0
                ? new Dictionary<int, (string CodeKala, string Name, string GroupTitle)>()
                : db.Products.AsNoTracking()
                    .Where(p => prodIds.Contains(p.Id))
                    .Select(p => new { p.Id, p.CodeKala, p.Name, GroupTitle = p.GroupProduct != null ? p.GroupProduct.GroupTitle : "—" })
                    .ToList()
                    .ToDictionary(p => p.Id, p => (p.CodeKala, p.Name, p.GroupTitle));

            var details = rawDetails.Select((d, idx) =>
            {
                prods.TryGetValue(d.ProductId, out var pr);
                return new
                {
                    index = idx + 1,
                    id = d.Id,
                    productId = d.ProductId,
                    codeKala = !string.IsNullOrWhiteSpace(pr.CodeKala) ? pr.CodeKala : "—",
                    groupTitle = !string.IsNullOrWhiteSpace(pr.GroupTitle) ? pr.GroupTitle : "—",
                    productName = !string.IsNullOrWhiteSpace(d.ProductName) ? d.ProductName : (!string.IsNullOrWhiteSpace(pr.Name) ? pr.Name : "محصول"),
                    farbicTypeName = d.FarbicTypeName ?? "—",
                    variantSummary = d.VariantSummary ?? "",
                    detailCount = d.DetailCount,
                    detailPrice = d.DetailPrice,
                    sumPrice = d.SumPrice
                };
            }).ToList();

            var setting = db.Settings.AsNoTracking().FirstOrDefault();

            return Json(new
            {
                ok = true,
                order = new
                {
                    id = fm.Id,
                    factorNumber = fm.FactorNumber,
                    codeGenerator = fm.CodeGenerator > 0 ? fm.CodeGenerator.ToString() : "—",
                    paymentNumber = fm.PaymentNumber ?? "—",
                    rrn = fm.RRN ?? "—",
                    saleReferenceId = fm.SaleReferenceId ?? "—",
                    isPaid = fm.Paymentstatus == "100",
                    paymentLabel = fm.Paymentstatus == "100" ? "پرداخت شده" : "تأیید نشده",
                    statusValue = (int)fm.StatusAll,
                    statusName = fm.StatusAll.ToString(),
                    statusDisplay = OrderStatusUi.Label(fm.StatusAll),
                    username = !string.IsNullOrWhiteSpace(fm.Username) ? fm.Username : (user?.UserName ?? "—"),
                    userMobile = fm.UserMobile ?? user?.Mobile ?? "—",
                    roleTitle,
                    ostan = ostan ?? "—",
                    city = !string.IsNullOrWhiteSpace(fm.UserCity) ? fm.UserCity : (user?.cityname ?? "—"),
                    postalCode = !string.IsNullOrWhiteSpace(fm.UserCodePosti) ? fm.UserCodePosti : (user?.PostalCode ?? "—"),
                    address = !string.IsNullOrWhiteSpace(fm.AddressUser) ? fm.AddressUser : (user?.StreetAddress ?? "—"),
                    typeSendPostName = fm.TypeSendPostName ?? "—",
                    postNumber = fm.PostNumber ?? "",
                    shippingCost = new OrderTotals(fm).Shipping,
                    amount = fm.Amount,
                    discount = fm.Discount,
                    sumAllPrice = fm.SumAllPrice,
                    dateCreate = fm.DateCreate ?? "—",
                    time = fm.Time ?? "",
                    deliveryTime = fm.Deliverytime ?? "—"
                },
                details,
                totals = new
                {
                    itemCount = details.Sum(x => x.detailCount),
                    itemsSum = details.Sum(x => (long)x.sumPrice)
                },
                store = new
                {
                    name = "فروشگاه ساتینو",
                    address = setting?.Address ?? "",
                    tell = setting?.Tell ?? "",
                    email = setting?.Email ?? ""
                }
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult ChangeOrderStatus(int id, int status, bool allowUnpaid = false)
        {
            if (!Enum.IsDefined(typeof(StatusAllTypeFactorsEnum), status))
                return BadRequest(new { ok = false, message = "وضعیت انتخاب‌شده معتبر نیست." });

            var fm = db.FactorMains.Find(id);
            if (fm == null)
                return NotFound(new { ok = false, message = "سفارش یافت نشد." });

            var nextStatus = (StatusAllTypeFactorsEnum)status;
            if (!allowUnpaid && !OrderPayments.IsPaid(fm))
                return Conflict(new { ok = false, needsConfirm = true, message = $"این سفارش پرداخت نشده است. وضعیت آن به «{OrderStatusUi.Label(nextStatus)}» تغییر کند؟" });

            ChangeStatus(new[] { fm }, nextStatus);

            return Json(new
            {
                ok = true,
                id = fm.Id,
                statusValue = (int)nextStatus,
                statusName = nextStatus.ToString(),
                statusDisplay = OrderStatusUi.Label(nextStatus)
            });
        }

        /// <summary>The stock follows the status: a returned order gives its goods back.</summary>
        private void ChangeStatus(IEnumerable<FactorMain> orders, StatusAllTypeFactorsEnum status)
        {
            using var transaction = db.Database.BeginTransaction();
            OrderPayments.Lock(db);
            var stock = new Stock(db);
            foreach (var order in orders)
            {
                // The customer may have paid since the order was read.
                db.Entry(order).Reload();
                order.StatusAll = status;
                db.SaveChanges();
                stock.Sync(order, User.Identity.Name);
            }
            transaction.Commit();
        }

        /// <summary>Bulk status change. Unpaid orders stay as they are unless the admin confirmed them; ok is false when nothing changed.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult ChangeStatuses(int[] ids, int status, bool allowUnpaid = false)
        {
            if (!Enum.IsDefined(typeof(StatusAllTypeFactorsEnum), status))
                return BadRequest(new { ok = false, changed = 0, skippedUnpaid = 0, message = "وضعیت انتخاب‌شده معتبر نیست." });
            if (ids == null || ids.Length == 0)
                return BadRequest(new { ok = false, changed = 0, skippedUnpaid = 0, message = "سفارشی انتخاب نشده است." });

            var nextStatus = (StatusAllTypeFactorsEnum)status;
            var orders = db.FactorMains.Where(x => ids.Contains(x.Id)).ToList();
            var waiting = orders.Where(x => x.StatusAll != nextStatus).ToList();
            var allowed = waiting.Where(x => allowUnpaid || OrderPayments.IsPaid(x)).ToList();
            ChangeStatus(allowed, nextStatus);

            int changed = allowed.Count, skippedUnpaid = waiting.Count - changed, same = orders.Count - waiting.Count;
            var message = changed > 0 ? $"وضعیت {changed:N0} سفارش به «{OrderStatusUi.Label(nextStatus)}» تغییر کرد." : "وضعیت هیچ سفارشی تغییر نکرد.";
            if (skippedUnpaid > 0) message += $" {skippedUnpaid:N0} سفارش پرداخت‌نشده تغییر نکرد.";
            if (same > 0) message += $" {same:N0} سفارش از قبل همین وضعیت را داشت.";
            return Json(new { ok = changed > 0, changed, skippedUnpaid, message });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult SetTrackingNumber(int id, string postNumber)
        {
            postNumber = string.IsNullOrWhiteSpace(postNumber) ? null : postNumber.Trim();
            if (postNumber?.Length > 150)
                return BadRequest(new { ok = false, message = "کد رهگیری نباید بیشتر از ۱۵۰ نویسه باشد." });

            var fm = db.FactorMains.Find(id);
            if (fm == null)
                return NotFound(new { ok = false, message = "سفارش یافت نشد." });

            fm.PostNumber = postNumber;
            db.SaveChanges();
            return Json(new { ok = true, postNumber = postNumber ?? "" });
        }

        [Authorize(Roles = "Admin1")]
        public ActionResult Details(int? id)
        {
            FactorMain factorMain = db.FactorMains.Find(id);
            return factorMain == null ? OrderNotFound() : View(factorMain);
        }

        private ActionResult OrderNotFound()
        {
            Response.StatusCode = 404;
            return View("OrderNotFound");
        }

        [Authorize(Roles = "Admin1")]
        public ActionResult Create()
        {
            LoadShippingMethods(false);
            return View();
        }

        /// <summary>
        /// Saves an unpaid order for a registered customer. Wholesale customers have their own shipping list; the form
        /// opens with the retail one, so it comes back with the right list when the customer turns out to be the other kind.
        /// </summary>
        [Authorize(Roles = "Admin1")]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult Create([Bind("UserMobile,Amount,TypeSendPostId")] FactorMain factorMain, bool wholesaleShipping = false)
        {
            var mobile = CompositeAttributeParser.ToLatinDigits(factorMain.UserMobile).Trim();
            var buyer = db.users.Include(u => u.Ostans).FirstOrDefault(u => u.Mobile == mobile && u.RoleId >= 3);
            bool wholesale = buyer == null ? wholesaleShipping : buyer.RoleId is 4 or 5;
            var shipping = LoadShippingMethods(wholesale).FirstOrDefault(x => x.Id == factorMain.TypeSendPostId);

            if (buyer == null)
                ModelState.AddModelError("UserMobile", "مشتری‌ای با این موبایل پیدا نشد.");
            else if (wholesale != wholesaleShipping)
            {
                // The same id means another method in the other list.
                ModelState.Remove("TypeSendPostId");
                factorMain.TypeSendPostId = 0;
                ModelState.AddModelError("TypeSendPostId", $"این مشتری {(wholesale ? "عمده" : "عادی")} است. یکی از روش‌های ارسال {(wholesale ? "عمده" : "عادی")} را انتخاب کنید.");
            }
            else if (shipping == null)
                ModelState.AddModelError("TypeSendPostId", "روش ارسال را انتخاب کنید.");
            if (factorMain.Amount < 0 || factorMain.Amount + (shipping?.Price ?? 0) > int.MaxValue)
                ModelState.AddModelError("Amount", "مبلغ معتبر نیست.");
            if (!ModelState.IsValid) return View(factorMain);

            var now = DateTime.Now;
            factorMain.UserMobile = buyer.Mobile;
            factorMain.TypeSendPostName = shipping.Name;
            factorMain.UserId = buyer.Id;
            factorMain.RoleId = buyer.RoleId;
            factorMain.Username = buyer.UserName;
            factorMain.AddressUser = buyer.StreetAddress;
            factorMain.UserCodePosti = buyer.PostalCode;
            factorMain.UserCity = buyer.cityname;
            factorMain.UserOstan = buyer.Ostans?.ostanname ?? buyer.ostanname;
            factorMain.SumAllPrice = (int)(factorMain.Amount + shipping.Price);
            factorMain.StatusAll = StatusAllTypeFactorsEnum.Pending;
            factorMain.DateCreateDatetime = now;
            factorMain.DateCreate = OrderDateRange.Format(now);
            factorMain.Time = now.ToShortTimeString();
            factorMain.Year = factorMain.DateCreate.ConvertIntYear();
            factorMain.Month = factorMain.DateCreate.ConvertIntMonth();
            factorMain.Day = factorMain.DateCreate.ConvertIntDay();

            using (var transaction = db.Database.BeginTransaction())
            {
                OrderPayments.Lock(db);
                factorMain.FactorNumber = OrderPayments.NextFactorNumber(db);
                db.FactorMains.Add(factorMain);
                db.SaveChanges();
                transaction.Commit();
            }
            TempData["StatusMessage"] = $"سفارش {factorMain.FactorNumber} ثبت شد. حالا کالاهای آن را اضافه کنید.";
            return RedirectToAction("Index", "FactorDetails", new { id = factorMain.Id });
        }

        private List<ShippingMethodOption> LoadShippingMethods(bool wholesale)
        {
            var rows = wholesale
                ? db.SendForMajors.AsNoTracking().OrderBy(x => x.Id).Select(x => new { x.Id, x.NameHaml, x.PriceHaml }).ToList()
                : db.TypeSendPosts.AsNoTracking().OrderBy(x => x.Id).Select(x => new { x.Id, x.NameHaml, x.PriceHaml }).ToList();
            var methods = rows.Select(x => new ShippingMethodOption { Id = x.Id, Name = x.NameHaml, Price = int.TryParse(x.PriceHaml, out var price) ? Math.Max(0, price) : 0 }).ToList();
            ViewBag.WholesaleShipping = wholesale;
            ViewBag.ShippingMethods = methods;
            return methods;
        }

        #region ReportFactors
        private FactorMain InvoiceOrder(int? id)
        {
            var order = db.FactorMains.AsNoTracking().Include(x => x.FactorDetails).FirstOrDefault(x => x.Id == id);
            if (order == null) return null;
            ViewBag.ProductCodes = OrderViewData.ProductCodes(db, order.FactorDetails);
            ViewBag.Store = OrderViewData.Store(db);
            return order;
        }

        public ActionResult ReportFactors(int? id)
        {
            var order = InvoiceOrder(id);
            return order == null ? OrderNotFound() : View(order);
        }

        //Print
        public ActionResult ReportFactorsPrint(int? id)
        {
            var order = InvoiceOrder(id);
            return order == null ? OrderNotFound() : View("OrdersPrint", new List<FactorMain> { order });
        }

        //Convert To ScreenShot
        //public ActionResult ReportFactorsScreenShot(int? id)
        //{
        //    var screenShotJob = ScreenshotJobBuilder.Create("ReportFactorsPrint", "FactorMains", new { id = id })
        //    .SetTransfertRequestCookies(true); // forward session cookies to the capturing browser

        //    return screenShotJob.Freeze();

        //}

       
        //Convert To Pdf   

        public ActionResult ReportFactorsToPdf(int id)
        {
            if (!db.FactorMains.Any(x => x.Id == id)) return OrderNotFound();
            var report = new ActionAsPdf("ReportFactorsPrint", new { id = id });
            return report;

            //return new ActionAsPdf("ReportFactorsPrint", new { id = id })
            //{ 
            //  RotativaOptions= new DriverOptions()
            //  {
            //    PageOrientation = Orientation.Landscape,
            //    PageSize = Size.A3,
            //    IsLowQuality = true,
            //    PageWidth=1020,
            //    MinimumFontSize=9,
                            
            //   }
            //};
         
        }
        #endregion
    


        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                db.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
