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
    public class GalleriesController : SatinoController
    {
        private SatinoContext db = new SatinoContext();

        // GET: Admin/Galleries
        public ActionResult Index(int? id)
        {

            if (!id.HasValue) return RedirectToAction("Index", "Products");
            var product = db.Products.Find(id);
            if (product == null) return HttpNotFound();
            ViewBag.Product = product;
            return View(db.Galleries.Where(image => image.ProductId == id).OrderBy(image => image.SortOrder).ThenBy(image => image.Id).ToList());
        }

        [HttpPost]
        public ActionResult Reorder([FromBody] int[] orderedIds)
        {
            if (orderedIds == null || orderedIds.Length == 0)
                return BadRequest(new { ok = false, message = "لیست ترتیب خالی است." });

            for (int i = 0; i < orderedIds.Length; i++)
            {
                var g = db.Galleries.Find(orderedIds[i]);
                if (g != null) g.SortOrder = i + 1;
            }
            db.SaveChanges();
            return Json(new { ok = true, message = "ترتیب گالری ذخیره شد." });
        }

        // GET: Admin/Galleries/Create
        public ActionResult Create(int? productId)
        {
            var products = db.Products.AsQueryable();
            if (productId.HasValue) products = products.Where(p => p.Id == productId);
            ViewBag.ProductId = new SelectList(products.OrderBy(p => p.CodeKala), "Id", "CodeKala", productId);
            return View();
        }

      
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult Create([Bind("Id,ProductId,ImgPath")] Gallery gallery, HttpPostedFileBase file)
        {
            
            
            if (ModelState.IsValid)
            {
                if (file != null)
                {
                    Random random = new Random();
                    string imgcode = random.Next(100000, 999000).ToString();
                    string imgname = gallery.Id.ToString();
                    WebImage img = new WebImage(file.OpenReadStream());
                    string imgsrc3 = "Gallery" + "-" + imgname + "-" + imgcode.ToString() + "-" + file.FileName;

                    img.Save("~/Content/ImgGallery/" + imgsrc3);
                    gallery.ImgPath = imgsrc3;
                }

                db.Galleries.Add(gallery);
                db.SaveChanges();
                TempData["id"] = gallery.ProductId;

                return RedirectToAction("Index", new { @id = gallery.ProductId });
            }

            ViewBag.ProductId = new SelectList(db.Products, "Id", "CodeKala", gallery.ProductId);
            return View(gallery);
        }

        // GET: Admin/Galleries/Edit/5
        public ActionResult Edit(int? id)
        {
            if (id == null)
            {
                return new HttpStatusCodeResult(HttpStatusCode.BadRequest);
            }
            Gallery gallery = db.Galleries.Find(id);
            if (gallery == null)
            {
                return HttpNotFound();
            }
            ViewBag.ProductId = new SelectList(db.Products, "Id", "CodeKala", gallery.ProductId);
            return View(gallery);
        }

      
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult Edit([Bind("Id,ProductId,ImgPath")] Gallery gallery, HttpPostedFileBase file)
        {
            if (ModelState.IsValid)
            {
                if (file != null)
                {
                    if (System.IO.File.Exists(Server.MapPath("~/Content/ImgGallery/" + gallery.ImgPath)))
                    {
                        System.IO.File.Delete(Server.MapPath("~/Content/ImgGallery/" + gallery.ImgPath));
                    }
                    Random random = new Random();
                    string imgcode = random.Next(100000, 999000).ToString();
                    string imgname = gallery.Id.ToString();
                    WebImage img = new WebImage(file.OpenReadStream());
                    string imgsrc3 = "Gallery" + "-" + imgname + "-" + imgcode.ToString() + "-" + file.FileName;

                    img.Save("~/Content/ImgGallery/" + imgsrc3);
                    gallery.ImgPath = imgsrc3;
                }
                db.Entry(gallery).State = EntityState.Modified;
                db.SaveChanges();
                return RedirectToAction("Index", new { @id = gallery.ProductId });
            }
            ViewBag.ProductId = new SelectList(db.Products, "Id", "CodeKala", gallery.ProductId);
            return View(gallery);
        }

        // GET: Admin/Galleries/Delete/5
        public ActionResult Delete(int? id)
        {
            if (id == null)
            {
                return new HttpStatusCodeResult(HttpStatusCode.BadRequest);
            }
            Gallery gallery = db.Galleries.Find(id);
            if (gallery == null)
            {
                return HttpNotFound();
            }
            return View(gallery);
        }

        // POST: Admin/Galleries/Delete/5
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public ActionResult DeleteConfirmed(int id)
        {
          
            Gallery gallery = db.Galleries.Find(id);
            if (System.IO.File.Exists(Server.MapPath("~/Content/ImgGallery/" + gallery.ImgPath)))
            {
                System.IO.File.Delete(Server.MapPath("~/Content/ImgGallery/" + gallery.ImgPath));
            }
            db.Galleries.Remove(gallery);
            db.SaveChanges();
            return RedirectToAction("Index", new { @id = gallery.ProductId });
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
