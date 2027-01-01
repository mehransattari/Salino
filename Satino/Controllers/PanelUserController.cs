
using Satino.Areas.Admin.Models;
using Satino.DataLayer;
using Satino.Models;
using Satino.ViewModels;
using Satino.SatinoUtilities;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Satino.Controllers
{
    [Authorize]
    public class PanelUserController : SatinoController
    {
        SatinoContext db = new SatinoContext();
        // GET: PanelUser
        public ActionResult Index()
        {
            return View();
        }





        #region Information

        public ActionResult PersonalInformation()
        {
            if (User.Identity.IsAuthenticated)
            {
                return View(db.users.Where(x => x.Mobile == User.Identity.Name).FirstOrDefault());
            }
            else
            {
                return View();
            }

        }
        public ActionResult EditPersonalInformation( int typePage = 0)
        {
            ViewBag.typePage = typePage;
            if (User.Identity.IsAuthenticated)
            {
                return View(db.users.Where(x => x.Mobile == User.Identity.Name).FirstOrDefault());
            }
            else
            {
                return View();
            }

        }
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult EditPersonalInformation(User user,int typePage=0)
        {
            if (user != null)
            {
                var account = db.users.FirstOrDefault(u => u.Mobile == User.Identity.Name);
                if (account == null) return NotFound();
                if (int.TryParse(user.ostanname, out var province) && db.Ostans.Any(o => o.Id == province))
                {
                    account.OstanId = province;
                    account.ostanname = user.ostanname;
                }
                if (!string.IsNullOrWhiteSpace(user.cityname) && user.cityname != "0")
                    account.cityname = user.cityname;
                account.StreetAddress = user.StreetAddress;
                account.PostalCode = user.PostalCode;
                account.UserName = user.UserName;
                db.SaveChanges();
                if(typePage==1)
                return Redirect("/Payment/Payment");
                return RedirectToAction("PersonalInformation");
            }
            return View();
        }


        public ActionResult ChangePassword()
        {
            return View();
        }
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult ChangePassword(ChgangePasswordViewModel change)
        {
            string passOld = change.UserOldPassword.ToHashPassword();
            var user = db.users.Where(x => x.Mobile == User.Identity.Name && x.UserPassword == passOld).FirstOrDefault();
            if (user != null)
            {
                string passNew = change.UserPassword.ToHashPassword();
                user.UserPassword = passNew;
                db.SaveChanges();
                return RedirectToAction("Index");
            }
            else
            {
                ModelState.AddModelError("UserPassword", "رمزعبورجاری شما صحیح نیست.");
            }
            return View();
        }
        #endregion


        #region Orders

        public ActionResult FactorMainShow(int? page = 1)
        {
            ViewBag.pagecurrent = page == 1 ? 1 : 1 + 4;
            ViewBag.page = page;

            var result = db.FactorMains.Where(x => x.UserMobile == User.Identity.Name&&x.IsPay==true)
                .OrderByDescending(x=>x.DateCreateDatetime).ToList();
     
            return View(result.ToPagedList((int)page, 4));
        }

        public ActionResult FactorDetailShow(int? id, int page = 1)
        {
            var order = db.FactorMains.AsNoTracking().FirstOrDefault(f => f.Id == id && f.UserMobile == User.Identity.Name);
            if (order == null) return NotFound();
            var lines = db.FactorDetails.AsNoTracking().Where(d => d.FactorMainId == id).OrderBy(d => d.Id).ToPagedList(Math.Max(1, page), 10);
            var ids = lines.Select(d => d.ProductId).ToList();
            ViewBag.Order = order;
            // A product deleted since then is simply not in this list.
            ViewBag.Products = db.Products.AsNoTracking().Include(p => p.GroupProduct).Where(p => ids.Contains(p.Id)).ToDictionary(p => p.Id);
            return View(lines);
        }

        /// <summary>Puts an earlier order back into the cart it came from, at today's prices.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult Reorder(int id)
        {
            var order = db.FactorMains.AsNoTracking().Include(f => f.FactorDetails).FirstOrDefault(f => f.Id == id && f.UserMobile == User.Identity.Name);
            if (order == null) return NotFound();

            bool isWholesale = order.CustomerGroupId != null;
            var wholesale = isWholesale ? Wholesale.For(db, User.Identity.Name) : null;
            if (isWholesale && wholesale == null)
                return BackToOrder(id, "خرید عمده برای حساب شما فعال نیست؛ این سفارش را نمی‌توان دوباره ثبت کرد.");

            var cartKey = isWholesale ? "shopcartMajor" : "shopcart";
            var reorder = new Reorder(db, order, Session[cartKey] as List<ShopCartItem>, wholesale);
            var notes = string.Join(" ", reorder.Notes);
            if (reorder.Added.Count == 0) return BackToOrder(id, "چیزی به سبد اضافه نشد. " + notes);

            Session[cartKey] = reorder.Cart;
            Session[ShopEvents.AddedKey] = ShopEvents.Added(reorder.Added);
            var message = $"{reorder.Added.Sum(i => i.Quantity):N0} عدد کالا با قیمت امروز به سبد اضافه شد. {notes}";
            if (isWholesale)
            {
                TempData[reorder.Notes.Count == 0 ? "MajorDone" : "MajorMessage"] = message;
                return RedirectToAction("Index", "Wholesale");
            }
            TempData["CartMessage"] = message;
            return RedirectToAction("ShopCart", "Product");
        }

        private ActionResult BackToOrder(int id, string message)
        {
            TempData["OrderMessage"] = message;
            return RedirectToAction(nameof(FactorDetailShow), new { id });
        }

        public ActionResult DetailFactorMain(int? id)
        {
            if (!db.FactorMains.Any(f => f.Id == id && f.UserMobile == User.Identity.Name)) return NotFound();
            if (id != null)
            {               
                var result = db.FactorMains.FirstOrDefault(x => x.Id == id);               
                return View(result);
            }
            else
            {
                return View();
            }
        }
        #endregion

        #region Tickets

        [Authorize(Roles = "User2,User3,User1")]
        public ActionResult TicketsIndex(int? page = 1)
        {
            ViewBag.pagecurrent = page == 1 ? 1 : 1 + 4;

            var userId = db.users.Where(x => x.Mobile == User.Identity.Name).FirstOrDefault().Id;
            var result = db.Ticket.Where(x => x.UserId == userId).ToList();
         
            return View(result.Where(x=>x.ParentId==null).OrderByDescending(x=>x.Id).ToPagedList((int)page, 2));

        }
        [Authorize(Roles = "User2,User3,User1")]
        public ActionResult TicketDetails(int? id)
        {
            var result = db.Ticket.FirstOrDefault(t => t.Id == id && t.User.Mobile == User.Identity.Name);
            return result == null ? NotFound() : View(result);
        }
        [Authorize(Roles = "User2,User3,User1")]
        [HttpGet]
        public ActionResult TicketsCreate()
        {
            return View();
        }
        [HttpPost]
        [Authorize(Roles = "User2,User3,User1")]
        [ValidateAntiForgeryToken]
        public ActionResult TicketsCreate([Bind("TitleTicket,TextTicket")] Ticket input)
        {
            if(ModelState.IsValid)
            {
                var userId = db.users.Where(x => x.Mobile == User.Identity.Name).FirstOrDefault().Id;
                // A fresh record: only the two texts come from the browser.
                var ticket = new Ticket { UserId = userId, TitleTicket = input.TitleTicket, TextTicket = input.TextTicket };
                ticket.Createdate = ticket.Createdate +"_"+ DateTime.Now.ToString("hh:mm:dd");
                db.Ticket.Add(ticket);
                db.SaveChanges();
                return RedirectToAction(nameof(TicketsIndex));
            }
            else
            {
                return View();

            }
     
        }
        [Authorize(Roles = "User2,User3,User1")]

        [HttpGet]
        public ActionResult TicketsEdit(int? id)
        {
            var result = db.Ticket.FirstOrDefault(t => t.Id == id && t.User.Mobile == User.Identity.Name);
            return result == null ? NotFound() : View(result);
        }
        [Authorize(Roles = "User2,User3,User1")]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult TicketsEdit(Ticket ticket)
        {
            if(ModelState.IsValid)
            {
                var stored = db.Ticket.FirstOrDefault(t => t.Id == ticket.Id && t.User.Mobile == User.Identity.Name);
                if (stored == null) return NotFound();
                stored.TitleTicket = ticket.TitleTicket;
                stored.TextTicket = ticket.TextTicket;
                db.SaveChanges();
                return RedirectToAction(nameof(TicketsIndex));
            }
            else
            {
                return View();
            }
         
        }

        #endregion

        #region Report
        public ActionResult ReportFactors(int? id)
        {
            var order = LoadInvoice(id);
            return order == null ? NotFound() : View(order);
        }

        /// <summary>The panel's own print page, for the customer's own order only.</summary>
        public ActionResult ReportFactorsPrint(int? id)
        {
            var order = LoadInvoice(id);
            return order == null ? NotFound() : View("~/Areas/Admin/Views/Shared/OrdersPrint.cshtml", new[] { order });
        }

        private FactorMain LoadInvoice(int? id)
        {
            var order = db.FactorMains.Include(f => f.FactorDetails).FirstOrDefault(f => f.Id == id && f.UserMobile == User.Identity.Name);
            if (order == null) return null;
            ViewBag.ProductCodes = OrderViewData.ProductCodes(db, order.FactorDetails);
            ViewBag.Store = OrderViewData.Store(db);
            return order;
        }
        #endregion

    }
}