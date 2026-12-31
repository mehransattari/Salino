using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Net;
using Satino.DataLayer;
using Satino.Models;

namespace Satino.Areas.Admin.Controllers
{
    //[Authorize(Roles = "Admin1")]
    [Area("Admin")]
    [Authorize(Roles = "Admin1")]
    public class UsersController : SatinoController
    {
        private SatinoContext db = new SatinoContext();
        public ActionResult Index(string search, int page = 1, int typeuser = 0)
        {
            var rows = db.users.Include(x => x.Roles).Include(x => x.Ostans).AsQueryable();
            if (typeuser is >= 1 and <= 3) rows = rows.Where(x => x.RoleId == typeuser + 2);
            if (!string.IsNullOrWhiteSpace(search))
                rows = rows.Where(x => x.UserName.Contains(search) || x.Mobile.Contains(search) || x.Roles.RoleName.Contains(search) || x.Roles.RoleTitle.Contains(search) || x.cityname.Contains(search) || x.ostanname.Contains(search) || x.PostalCode.Contains(search));
            var number = Math.Clamp(page, 1, Math.Max(1, (int)Math.Ceiling(rows.Count() / 16d)));
            ViewBag.counter = (number - 1) * 16 + 1;
            return View(rows.OrderByDescending(x => x.Id).ToPagedList(number, 16));
        }

        // GET: Admin/Users/Details/5
        public ActionResult Details(int? id)
        {
            if (id == null)
            {
                return new HttpStatusCodeResult(HttpStatusCode.BadRequest);
            }
            User user = db.users.Find(id);
            if (user == null)
            {
                return HttpNotFound();
            }
            return View(user);
        }

        // GET: Admin/Users/Create
        public ActionResult Create()
        {
            ViewBag.RoleId = new SelectList(db.roles, "Id", "RoleTitle");
            return View();
        }

        // POST: Admin/Users/Create
        // To protect from overposting attacks, please enable the specific properties you want to bind to, for 
        // more details see http://go.microsoft.com/fwlink/?LinkId=317598.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult Create( User user, string ostannameCurrent, string citynameCurrent)
        {
            if (ModelState.IsValid)
            {
                if (user.cityname == "0" || user.ostanname == "0")
                {
                    ViewBag.RoleId = new SelectList(db.roles, "Id", "RoleTitle", user.RoleId);
                    ViewBag.MessageCity_OStan = "لطفا شهر واستان را وارد کنید .";
                    return View(user);
                }
                var username = db.users.Where(x => x.Mobile == user.Mobile).FirstOrDefault();
                if (username == null)
                {
                    Random random = new Random();
                    int mycode = random.Next(10000, 900000);
                    string pashash = FormsAuthentication.HashPasswordForStoringInConfigFile(user.UserPassword, "MD5");
                    user.CodeActivate = mycode.ToString();
                    user.UserPassword = pashash;
                    user.RoleId = user.RoleId;
                    user.cityname = Session["city"] != null ? Session["city"].ToString() : user.cityname;
                    user.OstanId = int.Parse(Session["ostan"] != null? Session["ostan"].ToString():  user.ostanname);  ;
                 
                    db.users.Add(user);
                    db.SaveChanges();
                    return RedirectToAction("Index");
                }
                else
                {
                    Session["city"] = user.cityname;
                    Session["ostan"] = user.ostanname;
                    ViewBag.RoleId = new SelectList(db.roles, "Id", "RoleTitle", user.RoleId);
                    ViewBag.msg = "شماره همراه شما قبلا ثبت شده است.";
                    return View();
                }
            
            }

            ViewBag.RoleId = new SelectList(db.roles, "Id", "RoleTitle", user.RoleId);
            return View(user);
        }

        // GET: Admin/Users/Edit/5
        public ActionResult Edit(int? id)
        {
            if (id == null)
            {
                return new HttpStatusCodeResult(HttpStatusCode.BadRequest);
            }
            User user = db.users.Find(id);
         
            if (user == null)
            {
                return HttpNotFound();
            }
            ViewBag.RoleId = new SelectList(db.roles, "Id", "RoleTitle", user.RoleId);
            return View(user);
        }

        // POST: Admin/Users/Edit/5
        // To protect from overposting attacks, please enable the specific properties you want to bind to, for 
        // more details see http://go.microsoft.com/fwlink/?LinkId=317598.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult Edit(User user)
        {
            var userresult = db.users.Find(user.Id);
            if (userresult == null) return HttpNotFound();

            if (user.ostanname != "0" && int.TryParse(user.ostanname, out int provinceId))
            {
                var province = db.Ostans.Find(provinceId);
                if (province == null)
                {
                    ModelState.AddModelError("ostanname", "استان انتخاب‌شده یافت نشد.");
                    ViewBag.RoleId = new SelectList(db.roles, "Id", "RoleTitle", user.RoleId);
                    user.OstanId = userresult.OstanId;
                    return View(user);
                }
                userresult.OstanId = province.Id;
                userresult.ostanname = province.ostanname;
            }
            if (!string.IsNullOrWhiteSpace(user.cityname) && user.cityname != "0")
                userresult.cityname = user.cityname;
            userresult.StreetAddress = user.StreetAddress;
            userresult.IsActive = user.IsActive;
            userresult.RoleId = user.RoleId;
            userresult.Mobile = user.Mobile;
            userresult.PostalCode = user.PostalCode;
            userresult.UserName = user.UserName;

            db.SaveChanges();
            return RedirectToAction("Index");
        }

// GET: Admin/Users/Delete/5
        public ActionResult Delete(int? id)
        {
            if (id == null)
            {
                return new HttpStatusCodeResult(HttpStatusCode.BadRequest);
            }
            User user = db.users.Find(id);
            if (user == null)
            {
                return HttpNotFound();
            }
            return View(user);
        }

        // POST: Admin/Users/Delete/5
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public ActionResult DeleteConfirmed(int id)
        {
            User user = db.users.Find(id);
            db.users.Remove(user);
            db.SaveChanges();
            return RedirectToAction("Index");
        }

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
