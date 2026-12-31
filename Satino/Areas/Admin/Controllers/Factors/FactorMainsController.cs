using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using Satino.ToShamsi;
using System.Net;
using Satino.DataLayer;
using Satino.Models;
using Satino.Convertor;

namespace Satino.Areas.Admin.Controllers
{

    [Area("Admin")]
    [Authorize(Roles = "Admin1")]
    public class FactorMainsController : SatinoController
    {
        private SatinoContext db = new SatinoContext();

 
            [Authorize(Roles = "Admin1")]
        public ActionResult Index(string strSrch, int? Pending, int? preparing, int? sending, int? sent, int? sentCustom,
            int ShowOkpayment = 1, int page = 1, StatusAllTypeFactorsEnum? status = null, int? error = null, int? returns = null)
        {
            status ??= Pending == 1 ? StatusAllTypeFactorsEnum.Pending : preparing == 2 ? StatusAllTypeFactorsEnum.Preparing :
                sending == 3 ? StatusAllTypeFactorsEnum.Sending : sent == 4 ? StatusAllTypeFactorsEnum.CompleteSubmission :
                error.HasValue ? StatusAllTypeFactorsEnum.error : returns.HasValue ? StatusAllTypeFactorsEnum.Returns : null;
            ViewBag.Status = status;
            ViewBag.ShowOkpayment = ShowOkpayment;
            var rows = db.FactorMains.AsQueryable();
            if (ShowOkpayment == 1) rows = rows.Where(x => x.Paymentstatus == "100");
            if (ShowOkpayment == 2) rows = rows.Where(x => x.Paymentstatus != "100");
            if (status.HasValue) rows = rows.Where(x => x.StatusAll == status);
            if (sentCustom.HasValue) rows = rows.Where(x => x.RoleId == sentCustom);
            if (!string.IsNullOrWhiteSpace(strSrch))
            {
                var term = strSrch.Trim().ConvertToNumberEnglish();
                bool numeric = long.TryParse(term, out long invoice);
                rows = rows.Where(x => x.Username.Contains(strSrch) || x.AddressUser.Contains(strSrch) ||
                    x.UserMobile.Contains(term) || x.PaymentNumber.Contains(term) || x.SaleReferenceId.Contains(term) ||
                    x.RRN.Contains(term) || (numeric && x.FactorNumber == invoice));
            }
            var number = Math.Clamp(page, 1, Math.Max(1, (int)Math.Ceiling(rows.Count() / 12d)));
            ViewBag.counter = (number - 1) * 12 + 1;
            return View(rows.OrderByDescending(x => x.DateCreateDatetime).ThenByDescending(x => x.Id).ToPagedList(number, 12));
        }

        [Authorize(Roles = "Admin1")]
        public ActionResult Details(int? id)
        {
            if (id == null)
            {
                return new HttpStatusCodeResult(HttpStatusCode.BadRequest);
            }
            FactorMain factorMain = db.FactorMains.Find(id);
            int currentPage = Convert.ToInt32(Session["pagecurrent"]);
            ViewBag.currentPage = currentPage;
            if (factorMain == null)
            {
                return HttpNotFound();
            }
            return View(factorMain);
        }

        [Authorize(Roles = "Admin1")]
        public ActionResult Create()
        {
            int currentPage = Convert.ToInt32(Session["pagecurrent"]);
            ViewBag.currentPage = currentPage;
            ViewBag.TypeSendPostId = new SelectList(db.TypeSendPosts, "Id", "NameHaml");
            return View();
        }

        [Authorize(Roles = "Admin1")]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult Create( FactorMain factorMain)
        {
            if (ModelState.IsValid)
            {

                var buyer = db.users.FirstOrDefault(u => u.Mobile == factorMain.UserMobile && u.RoleId >= 3);
                var shipping = db.TypeSendPosts.Find(factorMain.TypeSendPostId);
                if (buyer == null || shipping == null || factorMain.Amount < 0)
                {
                    ModelState.AddModelError("", "مشتری، مبلغ و روش ارسال را بررسی کنید.");
                    ViewBag.TypeSendPostId = new SelectList(db.TypeSendPosts, "Id", "NameHaml", factorMain.TypeSendPostId);
                    return View(factorMain);
                }
                factorMain.TypeSendPostName = shipping.NameHaml;
                factorMain.UserId = buyer.Id;
                factorMain.RoleId = buyer.RoleId;
                factorMain.Username = buyer.UserName;
                factorMain.AddressUser = buyer.StreetAddress;
                factorMain.UserCodePosti = buyer.PostalCode;
                factorMain.UserCity = buyer.cityname;
                factorMain.UserOstan = buyer.ostanname;
                factorMain.SumAllPrice = factorMain.Amount;
                var now = DateTime.Now;
                factorMain.DateCreateDatetime = now;
                factorMain.DateCreate = now.ToShortDateString().ToShamsi();

                db.FactorMains.Add(factorMain);
                db.SaveChanges();
                return RedirectToAction("Index");
            }

            ViewBag.TypeSendPostId = new SelectList(db.TypeSendPosts, "Id", "NameHaml", factorMain.TypeSendPostId);
            return View(factorMain);
        }



        #region StatusAll
        //درحال بررسی
        public int Pending(string[] checkedNames)
        {
            foreach (string item in checkedNames)
            {
                int FactorMainId = Convert.ToInt32(item);
                FactorMain factorMain = db.FactorMains.Find(FactorMainId);
                factorMain.StatusAll = StatusAllTypeFactorsEnum.Pending;
                db.Entry(factorMain).State = EntityState.Modified;
                db.SaveChanges();
               

            }
            return 1;
        }
      
        //درحال آماده سازی
        public int preparing(string[] checkedNames)
        {
            foreach (string item in checkedNames)
            {
                int FactorMainId = Convert.ToInt32(item);
                FactorMain factorMain = db.FactorMains.Find(FactorMainId);
                factorMain.StatusAll = StatusAllTypeFactorsEnum.Preparing;
                db.Entry(factorMain).State = EntityState.Modified;
                db.SaveChanges();
            

            }
            return 1;
        }
        //درحال ارسال
        public int sending(string[] checkedNames)
        {
            foreach (string item in checkedNames)
            {
                int FactorMainId = Convert.ToInt32(item);
                FactorMain factorMain = db.FactorMains.Find(FactorMainId);
                factorMain.StatusAll = StatusAllTypeFactorsEnum.Sending;
                db.Entry(factorMain).State = EntityState.Modified;
                db.SaveChanges();
          

            }
            return 1;
        }
        //ارسال شد
        public int Sent(string[] checkedNames)
        {
            foreach (string item in checkedNames)
            {
                int FactorMainId = Convert.ToInt32(item);
                FactorMain factorMain = db.FactorMains.Find(FactorMainId);
                factorMain.StatusAll = StatusAllTypeFactorsEnum.CompleteSubmission;
                db.Entry(factorMain).State = EntityState.Modified;
                db.SaveChanges();
    

            }
            return 1;
        }

        #endregion

        #region ReportFactors
        public ActionResult ReportFactors(int?id)
        {
            if(id!=null)
            {
                int typeSend =Convert.ToInt32( Request.Param("typesend"));
                int discount= Convert.ToInt32(Request.Param("Discount"));
                ViewBag.discount = discount;
                if (typeSend==2)
                {
                    ViewBag.IsAsReportDay = "Ok";
                }
                var result = db.FactorDetails.Where(x => x.FactorMainId == id.Value).ToList();
                ViewBag.FactorMain = db.FactorMains.Find(id);
                return View(result);
            }
   
            return View();
        }

        //Print
        public ActionResult ReportFactorsPrint(int? id)
        {
            if (id != null)
            {
                var result = db.FactorDetails.Where(x => x.FactorMainId == id.Value).ToList();
                ViewBag.FactorMain = db.FactorMains.Find(id);

                return View(result);
            }

            return View();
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
