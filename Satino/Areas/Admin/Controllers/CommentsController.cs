using Satino.DataLayer;
using Satino.Models;
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Net;
namespace Satino.Areas.Admin.Controllers
{
    [Authorize(Roles = "Admin1")]
    [Area("Admin")]
    [Authorize(Roles = "Admin1")]
    public class CommentsController : SatinoController
    {
        private SatinoContext db = new SatinoContext();


        public ActionResult Index(string search, int page = 1)
        {
            var rows = db.Comments.Include(x => x.product).Where(x => x.ParentId == null).AsQueryable();
            if (!string.IsNullOrWhiteSpace(search))
                rows = rows.Where(x => x.Name.Contains(search) || x.TextComment.Contains(search) || x.product.Name.Contains(search));
            var number = Math.Clamp(page, 1, Math.Max(1, (int)Math.Ceiling(rows.Count() / 24d)));
            ViewBag.counter = (number - 1) * 24 + 1;
            return View(rows.OrderByDescending(x => x.Id).ToPagedList(number, 24));
        }

        public ActionResult Details(int? id)
        {
            if (id == null)
            {
                return new HttpStatusCodeResult(HttpStatusCode.BadRequest);
            }
            Comments comments = db.Comments.Find(id);
            if (comments == null)
            {
                return HttpNotFound();
            }
            return View(comments);
        }


        //public ActionResult Create()
        //{
        //    ViewBag.ProductId = new SelectList(db.Products, "Id", "Name");
        //    return View();
        //}


        //[HttpPost]
        //[ValidateAntiForgeryToken]
        //public ActionResult Create([Bind("Id,ProductId,Name,Email,TextComment,Date,IsShow")] Comments comments)
        //{
        //    if (ModelState.IsValid)
        //    {
        //        db.Comments.Add(comments);
        //        db.SaveChanges();
        //        return RedirectToAction("Index");
        //    }

        //    ViewBag.ProductId = new SelectList(db.Products, "Id", "Name", comments.ProductId);
        //    return View(comments);
        //}


        public ActionResult answer(int? id)
        {
            if (id != null)
            {
              
                Comments comment = db.Comments.Find(id.Value);
                var Answercomment = db.Comments.Where(x => x.ParentId == comment.Id).FirstOrDefault();

                ViewBag.ProductId = comment.Id;
                ViewBag.ProductId = comment.ProductId;
                ViewBag.ProductName = comment.product.Name;
                ViewBag.ParentId = comment.Id;
                ViewBag.ParentContent = comment.TextComment;

                ViewBag.Name = comment.Name;
                ViewBag.Date = comment.Createdate;
                if (Answercomment != null)
                {
                    comment.TextComment = Answercomment.TextComment;
                }
                else
                {
                    comment.TextComment = " ";
                }


                if (comment == null)
                {
                    return HttpNotFound();
                }
                if (Answercomment != null)
                {
                    Answercomment.OkAnswer = true;
                    return View(Answercomment);
                }
                else
                {
                    return View(comment);
                }
             
            }
          return new HttpStatusCodeResult(HttpStatusCode.BadRequest);
        }



        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult answer(Comments comments)
        {
          
            if (ModelState.IsValid)
            {
                var Isanswerticket = db.Comments.Where(x => x.ParentId == comments.Id).FirstOrDefault();
                if (Isanswerticket != null)
                {
                    Isanswerticket.IsShow = comments.IsShow;
                    Isanswerticket.TextComment = comments.TextComment;
                   
                    db.Entry(Isanswerticket).State = EntityState.Modified;
                    db.SaveChanges();
                }
                else
                {

                    Comments model = new Comments()
                    {

                        ProductId = comments.ProductId,
                        ParentId = comments.Id,
                        TextComment = comments.TextComment,
                        Name = "مدیر",

                        IsShow = comments.IsShow,
                      
                    };
                   
                    db.Comments.Add(model);
                    db.SaveChanges();

                    var model2 = db.Comments.Where(x => x.Id == model.ParentId).FirstOrDefault();
                    model2.OkAnswer = true;
                    model2.IsShow = true;
                    db.SaveChanges();
                }
                return RedirectToAction("Index");
            }

            ViewBag.ProductId = new SelectList(db.Products, "Id", "Name", comments.ProductId);
            return View(comments);
        }
        public ActionResult Edit(int? id)
        {
            if (id == null)
            {
                return new HttpStatusCodeResult(HttpStatusCode.BadRequest);
            }
            Comments comment = db.Comments.Find(id);
            if (comment.ParentId != null)
            {
                //ViewBag.ParentName = comment.Parent.Name;
                ViewBag.ProNmae = comment.product.Name;
            }
            ViewBag.ProNmae = comment.product.Name;
            if (comment == null)
            {
                return HttpNotFound();
            }
            return View(comment);
        }
        [HttpPost]
        public ActionResult Edit(Comments comment)
        {
            if (ModelState.IsValid)
            {
                db.Entry(comment).State = EntityState.Modified;
                db.SaveChanges();
                return RedirectToAction("Index");
            }
            return View(comment);
        }
        [HttpGet]
        public ActionResult Delete(int? id)
        {
            var comment = db.Comments.Find(id);
            return comment == null ? NotFound() : View(comment);
        }

        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public ActionResult DeleteConfirmed(int id)
        {
            var comments = db.Comments.Find(id);
            if (comments == null) return NotFound();
            db.Comments.RemoveRange(db.Comments.Where(c => c.ParentId == id));
            db.Comments.Remove(comments);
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
