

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

        private IQueryable<FactorMain> PaidOrders(string from, string to, StatusAllTypeFactorsEnum status, string search)
        {
            var orders = db.FactorMains.Where(f => f.Paymentstatus == "100");
            if (!string.IsNullOrWhiteSpace(from))
            {
                var start = from.Trim().ConvertToNumberEnglish();
                orders = orders.Where(f => string.Compare(f.DateCreate, start) >= 0);
            }
            if (!string.IsNullOrWhiteSpace(to))
            {
                var end = to.Trim().ConvertToNumberEnglish();
                orders = orders.Where(f => string.Compare(f.DateCreate, end) <= 0);
            }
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
            return orders.OrderByDescending(f => f.DateCreateDatetime).ThenByDescending(f => f.Id);
        }

        private ActionResult ReportPage(IQueryable<FactorMain> orders, string from, string to,
            StatusAllTypeFactorsEnum status, string search, int page)
        {
            ViewBag.AsDate = from;
            ViewBag.ToDate = to;
            ViewBag.Search = search;
            if (status != 0) ViewBag.statusAllTypeFactorsEnum = status;
            var count = orders.Count();
            page = Math.Clamp(page, 1, Math.Max(1, (int)Math.Ceiling(count / 12d)));
            ViewBag.counter = (page - 1) * 12 + 1;
            ViewBag.countFactorsToAsDate = count;
            ViewBag.sumAllPricesFactorsToAsDate = orders.Sum(f => (long)f.SumAllPrice);
            if (count == 0) ViewBag.mesasgeSearch = "سفارشی یافت نشد.";
            return View(orders.ToPagedList(page, 12));
        }

        [HttpGet]
        public ActionResult ReportsDays(string strSrch, string AsDate, StatusAllTypeFactorsEnum statusAllTypeFactorsEnum = 0, int page = 1)
            => ReportPage(PaidOrders(AsDate, AsDate, statusAllTypeFactorsEnum, strSrch), AsDate, null, statusAllTypeFactorsEnum, strSrch, page);

        [HttpPost]
        public ActionResult ReportsDays(string AsDate, string srch, StatusAllTypeFactorsEnum statusAllTypeFactorsEnum = 0,
            StatusAllTypeFactorsEnum change_statusAllTypeFactorsEnum = 0, int page = 1)
        {
            var orders = PaidOrders(AsDate, AsDate, statusAllTypeFactorsEnum, srch);
            if (!string.IsNullOrWhiteSpace(AsDate) && Enum.IsDefined(statusAllTypeFactorsEnum) && Enum.IsDefined(change_statusAllTypeFactorsEnum))
            {
                foreach (var order in orders.ToList()) order.StatusAll = change_statusAllTypeFactorsEnum;
                db.SaveChanges();
            }
            return ReportPage(orders, AsDate, null, statusAllTypeFactorsEnum, srch, page);
        }

        public ActionResult ReportsDaysPrint(string AsDate, string srch, StatusAllTypeFactorsEnum statusAllTypeFactorsEnum = 0)
            => View(PaidOrders(AsDate, AsDate, statusAllTypeFactorsEnum, srch).Include(f => f.FactorDetails).ToList());

        public ActionResult ReportMonth(string AsDate, string ToDate, string srch, StatusAllTypeFactorsEnum statusAllTypeFactorsEnum = 0, int page = 1)
            => ReportPage(PaidOrders(AsDate, ToDate, statusAllTypeFactorsEnum, srch), AsDate, ToDate, statusAllTypeFactorsEnum, srch, page);

        public ActionResult ReportMonthPrint(string AsDate, string ToDate, string srch, StatusAllTypeFactorsEnum statusAllTypeFactorsEnum = 0)
            => View(PaidOrders(AsDate, ToDate, statusAllTypeFactorsEnum, srch).Include(f => f.FactorDetails).ToList());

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
    }
}
