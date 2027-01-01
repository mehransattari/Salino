

using Satino.Convertor;
using Satino.DataLayer;
using Satino.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;

using System.Drawing.Imaging;
using System.Drawing;

using Satino.ToShamsi;
using Satino.Areas.Admin.Models;
using Satino.ViewModels;

namespace Satino.Areas.Admin.Controllers
{
    [Area("Admin")]
    [Authorize(Roles = "Admin1")]
    public class ReportController : SatinoController
    {
        private SatinoContext db = new SatinoContext();
     
        public ActionResult Index()
        {
            return View();
        }

        private IQueryable<FactorMain> PaidOrders(OrderDateRange range, StatusAllTypeFactorsEnum status, string search)
        {
            var orders = range.Apply(db.FactorMains.AsNoTracking().Where(f => f.Paymentstatus == "100"));
            if (status != 0)
                orders = orders.Where(f => f.StatusAll == status);
            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ConvertToNumberEnglish();
                bool numeric = long.TryParse(term, out long number);
                orders = orders.Where(f => f.Username.Contains(search) || f.AddressUser.Contains(search) ||
                    f.UserMobile.Contains(term) || f.PaymentNumber.Contains(term) || f.SaleReferenceId.Contains(term) ||
                    f.DateCreate.Contains(term) || f.Time.Contains(term) || f.TypeSendPostName.Contains(search) ||
                    (numeric && (f.FactorNumber == number || f.Amount == number || f.Discount == number)));
            }
            return orders;
        }

        private static IQueryable<FactorMain> Newest(IQueryable<FactorMain> orders) =>
            orders.OrderByDescending(f => f.DateCreateDatetime).ThenByDescending(f => f.Id);

        private ActionResult ReportPage(OrderDateRange range, StatusAllTypeFactorsEnum status, string search, int page)
        {
            var orders = PaidOrders(range, status, search);
            ViewBag.AsDate = range.From;
            ViewBag.ToDate = range.To;
            ViewBag.DateError = range.Error;
            ViewBag.Search = search;
            if (status != 0) ViewBag.statusAllTypeFactorsEnum = status;
            var sums = orders.GroupBy(f => 1).Select(g => new
            {
                Count = g.Count(),
                Total = g.Sum(f => (long)f.SumAllPrice),
                ReturnedCount = g.Count(f => f.StatusAll == StatusAllTypeFactorsEnum.Returns),
                Returned = g.Sum(f => f.StatusAll == StatusAllTypeFactorsEnum.Returns ? (long)f.SumAllPrice : 0L)
            }).FirstOrDefault();
            int count = sums?.Count ?? 0, returnedCount = sums?.ReturnedCount ?? 0;
            long total = sums?.Total ?? 0, returnedAmount = sums?.Returned ?? 0, paidRevenue = total - returnedAmount;
            page = Math.Clamp(page, 1, Math.Max(1, (int)Math.Ceiling(count / 12d)));
            ViewBag.counter = (page - 1) * 12 + 1;
            ViewBag.countFactorsToAsDate = count;
            ViewBag.sumAllPricesFactorsToAsDate = total;
            if (count == 0) ViewBag.mesasgeSearch = "سفارشی یافت نشد.";
            ViewBag.ReturnedCount = returnedCount;
            ViewBag.ReturnedAmount = returnedAmount;
            ViewBag.PaidRevenue = paidRevenue;
            ViewBag.AverageOrder = count > returnedCount ? paidRevenue / (count - returnedCount) : 0L;
            return View("SalesReport", Newest(orders).ToPagedList(page, 12));
        }

        private ActionResult PrintPage(IQueryable<FactorMain> query, string title)
        {
            var orders = Newest(query).Include(f => f.FactorDetails).ToList();
            ViewBag.ProductCodes = OrderViewData.ProductCodes(db, orders.SelectMany(f => f.FactorDetails));
            ViewBag.Store = OrderViewData.Store(db);
            ViewBag.PrintTitle = title;
            return View("OrdersPrint", orders);
        }

        [HttpGet]
        public ActionResult ReportsDays(string strSrch, string AsDate, StatusAllTypeFactorsEnum statusAllTypeFactorsEnum = 0, int page = 1)
            => ReportPage(OrderDateRange.Day(AsDate), statusAllTypeFactorsEnum, strSrch, page);

        /// <summary>Changes every order of one day and status. Nothing changes when their number is not the one the admin confirmed.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult ReportsDays(string AsDate, string srch, StatusAllTypeFactorsEnum statusAllTypeFactorsEnum = 0,
            StatusAllTypeFactorsEnum change_statusAllTypeFactorsEnum = 0, int expectedCount = 0)
        {
            var range = new OrderDateRange(AsDate, AsDate);
            var next = change_statusAllTypeFactorsEnum;
            string message;
            bool done = false;
            if (range.Error != null || range.From == null)
                message = range.Error ?? "تاریخ گزارش را انتخاب کنید. وضعیت هیچ سفارشی تغییر نکرد.";
            else if (!Enum.IsDefined(statusAllTypeFactorsEnum) || !Enum.IsDefined(next) || next == statusAllTypeFactorsEnum)
                message = "وضعیت فعلی و وضعیت جدید را درست انتخاب کنید. وضعیت هیچ سفارشی تغییر نکرد.";
            else
            {
                using var transaction = db.Database.BeginTransaction();
                int changed = PaidOrders(range, statusAllTypeFactorsEnum, srch).ExecuteUpdate(s => s.SetProperty(f => f.StatusAll, next));
                done = changed > 0 && changed == expectedCount;
                if (done) transaction.Commit();
                message = done
                    ? $"وضعیت {changed:N0} سفارش به «{OrderStatusUi.Label(next)}» تغییر کرد."
                    : $"تعداد سفارش‌های این گزارش از {expectedCount:N0} به {changed:N0} رسیده است. وضعیت هیچ سفارشی تغییر نکرد؛ گزارش را ببینید و دوباره امتحان کنید.";
            }

            TempData["StatusMessage"] = message;
            if (!done) TempData["StatusTone"] = "danger";
            return RedirectToAction("ReportsDays", new { AsDate = range.From, strSrch = srch, statusAllTypeFactorsEnum = done ? next : statusAllTypeFactorsEnum });
        }

        public ActionResult ReportsDaysPrint(string AsDate, string srch, StatusAllTypeFactorsEnum statusAllTypeFactorsEnum = 0)
        {
            var range = OrderDateRange.Day(AsDate);
            return PrintPage(PaidOrders(range, statusAllTypeFactorsEnum, srch), $"گزارش فروش روزانه {range.From}");
        }

        public ActionResult ReportMonth(string AsDate, string ToDate, string srch, StatusAllTypeFactorsEnum statusAllTypeFactorsEnum = 0, int page = 1)
            => ReportPage(OrderDateRange.Month(AsDate, ToDate), statusAllTypeFactorsEnum, srch, page);

        public ActionResult ReportMonthPrint(string AsDate, string ToDate, string srch, StatusAllTypeFactorsEnum statusAllTypeFactorsEnum = 0)
        {
            var range = OrderDateRange.Month(AsDate, ToDate);
            var title = string.Join(" ", new[] { "گزارش فروش", range.From == null ? null : "از " + range.From, range.To == null ? null : "تا " + range.To }.Where(x => x != null));
            return PrintPage(PaidOrders(range, statusAllTypeFactorsEnum, srch), title);
        }

        public ActionResult ReportsDaysDetails(int? id)
        {
            if (id == null)
            {
                return new HttpStatusCodeResult(HttpStatusCode.BadRequest);
            }
            FactorMain factorMain = db.FactorMains.Find(id);
            if (factorMain == null)
            {
                return HttpNotFound();
            }
            return View("~/Areas/Admin/Views/FactorMains/Details.cshtml", factorMain);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) db.Dispose();
            base.Dispose(disposing);
        }
    }
}
