using Satino.Convertor;
using Satino.DataLayer;
using Satino.Models;
using Satino.ViewModels;
using Satino.Areas.Admin.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using Satino.ToShamsi;
using System.Drawing;

namespace Satino.Areas.Admin.Controllers
{
    [Authorize(Roles = "Admin1")]
    [Area("Admin")]
    [Authorize(Roles = "Admin1")]
    public class DefaultController : SatinoController
    {


        private SatinoContext db = new SatinoContext();
        // GET: Admin/Default
        public ActionResult Index()
        {
            var now = DateTime.Now;
            var today = now.Date;
            var month = OrderDateRange.MonthStart(now);
            DateTime day1 = now.AddDays(-1), day7 = now.AddDays(-7), day30 = now.AddDays(-30);
            var paid = db.FactorMains.AsNoTracking().Where(f => f.Paymentstatus == "100");
            var sums = paid.GroupBy(f => 1).Select(g => new
            {
                Today = g.Sum(f => f.StatusAll != StatusAllTypeFactorsEnum.Returns && f.DateCreateDatetime >= today ? (long)f.SumAllPrice : 0L),
                Month = g.Sum(f => f.StatusAll != StatusAllTypeFactorsEnum.Returns && f.DateCreateDatetime >= month ? (long)f.SumAllPrice : 0L),
                Orders = g.Count(),
                NeedsAction = g.Count(f => f.StatusAll == StatusAllTypeFactorsEnum.Pending || f.StatusAll == StatusAllTypeFactorsEnum.Preparing),
                Retail1 = g.Count(f => f.RoleId == 3 && f.DateCreateDatetime >= day1),
                Retail7 = g.Count(f => f.RoleId == 3 && f.DateCreateDatetime >= day7),
                Retail30 = g.Count(f => f.RoleId == 3 && f.DateCreateDatetime >= day30),
                Wholesale1 = g.Count(f => (f.RoleId == 4 || f.RoleId == 5) && f.DateCreateDatetime >= day1),
                Wholesale7 = g.Count(f => (f.RoleId == 4 || f.RoleId == 5) && f.DateCreateDatetime >= day7),
                Wholesale30 = g.Count(f => (f.RoleId == 4 || f.RoleId == 5) && f.DateCreateDatetime >= day30)
            }).FirstOrDefault();

            return View(new DashboardViewModel
            {
                TodayRevenue = sums?.Today ?? 0,
                MonthRevenue = sums?.Month ?? 0,
                PaidOrders = sums?.Orders ?? 0,
                NeedsAction = sums?.NeedsAction ?? 0,
                Products = db.Products.Count(),
                LowStock = StockController.Low(StockController.Selling(db)).Count(),
                OutOfStock = StockController.Out(StockController.Selling(db)).Count(),
                Users = db.users.Count(),
                LatestOrders = paid.OrderByDescending(f => f.DateCreateDatetime).ThenByDescending(f => f.Id).Take(5).ToList(),
                CustomerBreakdown = new List<CustomerBreakdownRow>
                {
                    new() { Label = "۲۴ ساعت گذشته", Retail = sums?.Retail1 ?? 0, Wholesale = sums?.Wholesale1 ?? 0 },
                    new() { Label = "۷ روز گذشته", Retail = sums?.Retail7 ?? 0, Wholesale = sums?.Wholesale7 ?? 0 },
                    new() { Label = "۳۰ روز گذشته", Retail = sums?.Retail30 ?? 0, Wholesale = sums?.Wholesale30 ?? 0 }
                },
                LatestProducts = db.Products.OrderByDescending(p => p.CreateDateEnglish).ThenByDescending(p => p.Id).Take(4)
                    .Select(p => new DashboardProduct
                    {
                        Id = p.Id, Name = p.Name, CodeKala = p.CodeKala, ImgMain = p.ImgMain, Seen = p.Seen, CreateDate = p.CreateDate,
                        GroupTitle = p.GroupProduct != null ? p.GroupProduct.GroupTitle : ""
                    }).ToList()
            });
        }

        #region ChangePassword

        public ActionResult ChangePassword()
        {
            return View();
        }
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult ChangePassword(ChgangePasswordViewModel change)
        {
            if(!ModelState.IsValid)
            {
                return View();
            }
            string hashOldPassword = FormsAuthentication.HashPasswordForStoringInConfigFile(change.UserOldPassword, "MD5");
            string hashNewPassword = FormsAuthentication.HashPasswordForStoringInConfigFile(change.UserPassword, "MD5");
            var user = db.users.Where(x => x.Mobile == User.Identity.Name && x.UserPassword == hashOldPassword).FirstOrDefault();
            if (user != null)
            {
                user.UserPassword = hashNewPassword;
                db.SaveChanges();
                return RedirectToAction("index", "Users");
            }
            else
            {
                ModelState.AddModelError("UserPassword", "رمزعبورجاری شما صحیح نیست.");
            }
            return View();
        }

        #endregion

        #region Helper Site
        public ActionResult Help()
        {
            return View();
        }
        #endregion

        protected override void Dispose(bool disposing)
        {
            if (disposing) db.Dispose();
            base.Dispose(disposing);
        }
    }
}