using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Net;
using Satino.DataLayer;
using Satino.Models;

namespace Satino.Areas.Admin.Controllers
{
    [Area("Admin")]
    [Authorize(Roles = "Admin1")]
    public class TicketsController : SatinoController
    {
        private SatinoContext db = new SatinoContext();

        // GET: Admin/Tickets
        public ActionResult Index(string search, int page = 1, bool? answered = null)
        {
            var rows = db.Ticket.Include(x => x.User).Where(x => x.ParentId == null).AsQueryable();
            if (answered.HasValue) rows = rows.Where(x => x.OkAnswer == answered);
            if (!string.IsNullOrWhiteSpace(search))
                rows = rows.Where(x => x.User.UserName.Contains(search) || x.User.Mobile.Contains(search) || x.TitleTicket.Contains(search) || x.TextTicket.Contains(search));
            var number = Math.Clamp(page, 1, Math.Max(1, (int)Math.Ceiling(rows.Count() / 14d)));
            ViewBag.counter = (number - 1) * 14 + 1;
            return View(rows.OrderByDescending(x => x.Id).ToPagedList(number, 14));
        }

        // GET: Admin/Tickets/Details/5
        public ActionResult Details(int? id)
        {
            if (id == null)
            {
                return new HttpStatusCodeResult(HttpStatusCode.BadRequest);
            }
            Ticket ticket = db.Ticket.Find(id);
            int currentPage = Convert.ToInt32(Session["pagecurrent"]);
            ViewBag.currentPage = currentPage;
            if (ticket == null)
            {
                return HttpNotFound();
            }
            return View(ticket);
        }

        public ActionResult answer(int? id)
        {
            if (id == null)
            {
                return new HttpStatusCodeResult(HttpStatusCode.BadRequest);
            }
            Ticket ticket = db.Ticket.Find(id);
            var AnswerTicket = db.Ticket.Where(x => x.ParentId == ticket.Id).FirstOrDefault();
    
            ViewBag.username = ticket.User.UserName;
            ViewBag.TextTicket= ticket.TextTicket;
            if(AnswerTicket!=null)
            {
              ticket.TextTicket = AnswerTicket.TextTicket;
            }
            else
            {
                ticket.TextTicket = " ";
            }
       
         
            if (ticket == null)
            {
                return HttpNotFound();
            }
            if (AnswerTicket != null)
            {
                AnswerTicket.OkAnswer = true;
                return View(AnswerTicket);
            }
            else
            {
              return View(ticket);
            }
            
        }


        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult answer(Ticket ticket)
        {
            if (ModelState.IsValid)
            {
                var Isanswerticket = db.Ticket.Where(x => x.ParentId == ticket.Id).FirstOrDefault();
                if (Isanswerticket != null)
                {
                    Isanswerticket.TextTicket = ticket.TextTicket;
                    Isanswerticket.Createdate = Isanswerticket.Createdate + "_" + DateTime.Now.ToString("HH:mm:ss");
                    db.Entry(Isanswerticket).State = EntityState.Modified;
                    db.SaveChanges();
                }
                else
                {

                    Ticket model = new Ticket()
                    {
                        Id = ticket.Id + 1,
                        UserId = ticket.UserId,
                        TextTicket = ticket.TextTicket,
                        ParentId = ticket.Id,
                        TitleTicket = ticket.TitleTicket

                    };
                    model.Createdate = model.Createdate + "_" + DateTime.Now.ToString("HH:mm:ss");
                    db.Ticket.Add(model);
                    db.SaveChanges();

                    var model2 = db.Ticket.Where(x => x.Id == model.ParentId).FirstOrDefault();
                    model2.OkAnswer = true;
                    db.SaveChanges();
                }
                int currentPage = Convert.ToInt32(Session["pagecurrent"]);
                return RedirectToAction("Index", new { page = currentPage });
            }
        
            return View(ticket);
        }
        public ActionResult Edit(int? id)
        {
            if (id == null)
            {
                return new HttpStatusCodeResult(HttpStatusCode.BadRequest);
            }
            Ticket ticket = db.Ticket.Find(id);
            if (ticket == null)
            {
                ViewBag.UserName = ticket.User.UserName;
                return HttpNotFound();
            }
            ViewBag.ParentId = new SelectList(db.Ticket, "Id", "TitleTicket", ticket.ParentId);
            ViewBag.UserId = new SelectList(db.users, "Id", "UserName", ticket.UserId);
            return View(ticket);
        }

        // POST: Admin/Tickets/Edit/5
        // To protect from overposting attacks, please enable the specific properties you want to bind to, for 
        // more details see http://go.microsoft.com/fwlink/?LinkId=317598.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult Edit( Ticket ticket)
        {
            if (ModelState.IsValid)
            {
                db.Entry(ticket).State = EntityState.Modified;
                db.SaveChanges();
                return RedirectToAction("Index");
            }
            ViewBag.ParentId = new SelectList(db.Ticket, "Id", "TitleTicket", ticket.ParentId);
            ViewBag.UserId = new SelectList(db.users, "Id", "UserName", ticket.UserId);
            int currentPage = Convert.ToInt32(Session["pagecurrent"]);
            return RedirectToAction("Index", new { page = currentPage });
        }

        // GET: Admin/Tickets/Delete/5
        public ActionResult Delete(int? id)
        {
            if (id == null)
            {
                return new HttpStatusCodeResult(HttpStatusCode.BadRequest);
            }
            Ticket ticket = db.Ticket.Find(id);
            if (ticket == null)
            {
                return HttpNotFound();
            }
            return View(ticket);
        }

        // POST: Admin/Tickets/Delete/5
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public ActionResult DeleteConfirmed(int id)
        {
            Ticket ticket = db.Ticket.Find(id);
            db.Ticket.Remove(ticket);
            db.SaveChanges();
            int currentPage = Convert.ToInt32(Session["pagecurrent"]);
            return RedirectToAction("Index", new { page = currentPage });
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
