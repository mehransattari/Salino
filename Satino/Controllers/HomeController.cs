using Satino.DataLayer;
using Satino.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using Satino.ViewModels;
namespace Satino.Controllers
{
    public class HomeController : SatinoController
    {
        SatinoContext db = new SatinoContext();
        public ActionResult Index()
        {
            return View();

        }
      
        public ActionResult About()
        {
          

            return View(db.Settings.FirstOrDefault());
        }

        public ActionResult Contact()
        {
           

            return View(db.Settings.FirstOrDefault());
        }
        public ActionResult Qustion()
        {


            return View(db.Settings.FirstOrDefault());
        }
        public ActionResult ImageAdvr()
        {
           return PartialView(db.imgadvr.FirstOrDefault());
        }
        public ActionResult ImageOffer()
        {
            return PartialView(db.ImageOffers.FirstOrDefault());
        }
        public ActionResult Social()
        {
            return PartialView(db.Socials.ToList());
        }
        public ActionResult Menu()
        {
            List<ShopCartItem> ShopCartItem = Session["shopcart"] as List<ShopCartItem>;
            
            return PartialView();

        }
        public ActionResult Gavanin()
        {

            return View();
        }
        public ActionResult Mojavez()
        {

            return View(db.Mojavezs.FirstOrDefault());
        }

        #region Wholesale
        private const string WholesaleRequest = "درخواست خرید عمده", PartnerRequest = "درخواست همکاری (نمایندگی)";
        private const int MaxRequestLength = 1000;

        /// <summary>Explains the two account types; a signed-in retail customer can also ask for one here.</summary>
        [HttpGet]
        public ActionResult Wholesale() => WholesalePage(null);

        /// <summary>Saves the request as a support ticket. Only an admin changes the account itself.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult Wholesale(string kind, string text)
        {
            var user = SignedInUser();
            if (user == null) return Redirect("/User/login?returnUrl=/Home/Wholesale");
            // The browser counts a line break as one character but sends two.
            text = text?.Replace("\r\n", "\n").Trim();
            var title = kind switch { "wholesale" => WholesaleRequest, "partner" => PartnerRequest, _ => null };
            if (user.RoleId != RetailRole || HasOpenRequest(user.Id)) return RedirectToAction(nameof(Wholesale));
            if (title == null) ViewBag.Error = "نوع همکاری را انتخاب کنید.";
            else if (string.IsNullOrEmpty(text)) ViewBag.Error = "توضیح درخواست را بنویسید.";
            else if (text.Length > MaxRequestLength) ViewBag.Error = $"توضیح باید حداکثر {MaxRequestLength:N0} حرف باشد.";
            if (ViewBag.Error != null)
            {
                ViewBag.Kind = kind;
                return WholesalePage(text);
            }

            var ticket = new Ticket { UserId = user.Id, TitleTicket = title, TextTicket = text };
            ticket.Createdate += "_" + DateTime.Now.ToString("HH:mm:ss");
            db.Ticket.Add(ticket);
            db.SaveChanges();
            return RedirectToAction(nameof(Wholesale));
        }

        private const int RetailRole = 3;

        private User SignedInUser() =>
            User.Identity.IsAuthenticated ? db.users.AsNoTracking().FirstOrDefault(u => u.Mobile == User.Identity.Name && u.IsActive) : null;

        private bool HasOpenRequest(int userId) => db.Ticket.Any(t => t.UserId == userId && t.ParentId == null
            && (t.TitleTicket == WholesaleRequest || t.TitleTicket == PartnerRequest) && !t.OkAnswer);

        private ActionResult WholesalePage(string text)
        {
            var user = SignedInUser();
            ViewBag.Guest = user == null;
            ViewBag.IsGroupMember = user?.RoleId is 4 or 5;
            ViewBag.CanAsk = user?.RoleId == RetailRole;
            ViewBag.HasRequest = user != null && HasOpenRequest(user.Id);
            ViewBag.Text = text;
            ViewBag.MaxLength = MaxRequestLength;
            return View(nameof(Wholesale));
        }
        #endregion

        public ActionResult AddEntegadat()
        {
            return View();


        }
        [HttpPost]
        public ActionResult AddEntegadat(string Name,string Email,string TextComment)
        {


            if (ModelState.IsValid)
            {


                db.Entegadats.Add(new Entegadat() {
                    Name=Name,Email=Email,TextComment=TextComment
                });
                db.SaveChanges();
                ViewBag.message = " نظر شما ثبت وپاسخ شما به " + Email + "فرستاده خواهد شد.";
                //return RedirectToAction("ShowMessageEntegad",new { @id = model.Id});
                return View();
            }

            else
            {
                ViewBag.errormsg = "ایمیل شما نادرست است .";
                return View();
            }


        }
        public ActionResult Error()
        {
            Response.StatusCode = 500;
            return View("~/Views/Shared/Error.cshtml");
        }

        public ActionResult TestVueJs()
        {
            return RedirectToAction(nameof(Index));
        }
    }
}