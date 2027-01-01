using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using Satino.DataLayer;
using Satino.ViewModels;
using Satino.Areas.Admin.Models;
using Satino.Models;
using Satino.SatinoUtilities;

namespace Satino.Areas.Admin.Controllers
{
    [Authorize(Roles = "Admin1")]
    [Area("Admin")]
    [Authorize(Roles = "Admin1")]
    public class FactorDetailsController : SatinoController
    {
        private SatinoContext db = new SatinoContext();

        // GET: Admin/FactorDetails
        public ActionResult Index(int? Id)
        {
            if (!Id.HasValue) return RedirectToAction("Index", "FactorMains");
            var order = db.FactorMains.Find(Id);
            if (order == null) return OrderNotFound();
            ViewBag.Order = order;
            var lines = db.FactorDetails.Where(row => row.FactorMainId == Id).OrderBy(row => row.Id).ToList();
            ViewBag.ProductCodes = OrderViewData.ProductCodes(db, lines);
            return View(lines);
        }

        // GET: Admin/FactorDetails/Details/5
        public ActionResult Details(int? id)
        {
            FactorDetail factorDetail = db.FactorDetails.Find(id);
            if (factorDetail == null)
            {
                return OrderNotFound();
            }
            return View(factorDetail);
        }

        // GET: Admin/FactorDetails/Create
        public ActionResult Create(int? factorMainId)
        {
            if (!factorMainId.HasValue || !db.FactorMains.Any(x => x.Id == factorMainId)) return RedirectToAction("Index", "FactorMains");
            LoadLineForm(factorMainId.Value);
            return View(new FactorDetail { FactorMainId = factorMainId.Value, DetailCount = 1 });
        }

        // Order and product list of the line form.
        private void LoadLineForm(int orderId)
        {
            ViewBag.Order = db.FactorMains.AsNoTracking().FirstOrDefault(x => x.Id == orderId);
            var fabrics = db.FarbicTypeProducts.AsNoTracking()
                .Select(x => new { x.ProductId, x.FarbicTypeId, x.FarbicTypes.tiltle, x.FarbicTypes.PriceMain })
                .ToList().ToLookup(x => x.ProductId);
            var variants = db.ProductVariants.AsNoTracking().Include(x => x.Color).Where(x => x.IsActive)
                .OrderBy(x => x.SortOrder).ToList().ToLookup(x => x.ProductId);
            ViewBag.LineProducts = db.Products.AsNoTracking().OrderBy(x => x.Name)
                .Select(x => new { x.Id, x.CodeKala, x.Name }).ToList()
                .Select(p => new OrderLineProduct
                {
                    Id = p.Id,
                    Code = p.CodeKala,
                    Name = p.Name,
                    Types = variants[p.Id].Any()
                        ? variants[p.Id].Select(v => new OrderLineType
                        {
                            VariantId = v.Id,
                            FarbicTypeId = v.FarbicTypeId ?? 0,
                            FabricName = v.FabricName,
                            Summary = VariantText(v),
                            Price = v.EffectivePrice
                        }).ToList()
                        : fabrics[p.Id].Select(f => new OrderLineType { FarbicTypeId = f.FarbicTypeId, FabricName = f.tiltle, Price = f.PriceMain }).ToList()
                }).ToList();
        }

        // Same text the storefront cart stores in VariantSummary.
        private static string VariantText(ProductVariant v) => ProductOffers.Describe(v.ProductType, v.SizeLabel,
            string.IsNullOrEmpty(v.FabricName) && string.IsNullOrEmpty(v.SizeLabel) ? v.CompositeLabel : v.FabricName, v.Color?.color);

        private ActionResult OrderNotFound()
        {
            Response.StatusCode = 404;
            return View("OrderNotFound");
        }

        private ActionResult Locked(FactorMain order)
        {
            TempData["StatusMessage"] = OrderPayments.IsPaid(order)
                ? "این سفارش پرداخت شده است و اقلام آن قابل تغییر نیست."
                : "مشتری شاید همین حالا در درگاه بانک باشد. اقلام این سفارش تا ۳۰ دقیقه پس از ثبت قابل تغییر نیست.";
            TempData["StatusTone"] = "danger";
            return RedirectToAction("Index", new { id = order.Id });
        }

        /// <summary>
        /// Fills name, fabric, variant text and sum of a posted line from the database. A line that keeps its product and
        /// type keeps the saved texts, even when the product was changed or removed since. False when the line is not valid.
        /// </summary>
        private bool FillLine(FactorDetail line, FactorDetail saved = null)
        {
            if (line.DetailCount is < 1 or > 10000) ModelState.AddModelError("DetailCount", "تعداد باید بین ۱ و ۱۰٬۰۰۰ باشد.");
            long sum = (long)line.DetailCount * line.DetailPrice;
            if (line.DetailPrice < 0 || sum > int.MaxValue) ModelState.AddModelError("DetailPrice", "قیمت معتبر نیست.");
            else line.SumPrice = (int)Math.Max(0, sum);

            if (saved != null && line.ProductId == saved.ProductId && line.VariantId == saved.VariantId && line.FarbicTypeId == saved.FarbicTypeId)
            {
                line.ProductName = saved.ProductName;
                line.FarbicTypeName = saved.FarbicTypeName;
                line.VariantSummary = saved.VariantSummary;
                return ModelState.IsValid;
            }

            line.ProductName = db.Products.Where(x => x.Id == line.ProductId).Select(x => x.Name).FirstOrDefault();
            var variants = db.ProductVariants.AsNoTracking().Include(x => x.Color).Where(x => x.IsActive && x.ProductId == line.ProductId).ToList();
            if (variants.Count > 0)
            {
                var variant = variants.FirstOrDefault(x => x.Id == line.VariantId);
                line.FarbicTypeId = variant?.FarbicTypeId ?? 0;
                line.FarbicTypeName = variant?.FabricName;
                line.VariantSummary = variant == null ? null : VariantText(variant);
                if (variant == null) ModelState.AddModelError("VariantId", "جنس، اندازه و رنگ کالا را انتخاب کنید.");
            }
            else
            {
                line.VariantId = null;
                line.FarbicTypeName = db.FarbicTypeProducts.Where(x => x.ProductId == line.ProductId && x.FarbicTypeId == line.FarbicTypeId)
                    .Select(x => x.FarbicTypes.tiltle).FirstOrDefault();
                if (line.FarbicTypeName == null) ModelState.AddModelError("FarbicTypeId", "کالا و جنس آن را انتخاب کنید.");
            }
            return ModelState.IsValid;
        }

        /// <summary>
        /// Saves the pending line change and moves the order to the new sum of its lines; shipping and discount stay as
        /// they were. Returns an error, with nothing committed, when the new total is not possible.
        /// </summary>
        private string SaveOrder(FactorMain order, Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction transaction)
        {
            var shipping = new OrderTotals(order).Shipping;
            db.SaveChanges();
            long items = db.FactorDetails.Where(x => x.FactorMainId == order.Id).Sum(x => (long)x.SumPrice);
            long payable = items + shipping - order.Discount;
            if (payable < 0) return "با این تغییر، جمع سفارش از تخفیف آن کمتر می‌شود. اول کالای جایگزین را اضافه کنید.";
            if (items > int.MaxValue || payable > int.MaxValue) return "جمع سفارش از سقف مجاز بیشتر می‌شود.";
            order.Amount = (int)items;
            order.SumAllPrice = (int)payable;
            // A payment started with the old total must not complete this order.
            order.SaleReferenceId = null;
            db.SaveChanges();
            new Stock(db).Sync(order, User.Identity.Name);
            transaction.Commit();
            return null;
        }

        // POST: Admin/FactorDetails/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult Create([Bind("FactorMainId,ProductId,FarbicTypeId,VariantId,DetailCount,DetailPrice")] FactorDetail factorDetail)
        {
            // The lock is shared with payments, so an order cannot become paid while its lines change.
            using var transaction = db.Database.BeginTransaction();
            OrderPayments.Lock(db);
            var order = db.FactorMains.Find(factorDetail.FactorMainId);
            if (order == null) return OrderNotFound();
            if (OrderPayments.IsPaid(order) || OrderPayments.MayBeAtGateway(order)) return Locked(order);

            if (FillLine(factorDetail))
            {
                db.FactorDetails.Add(factorDetail);
                var error = SaveOrder(order, transaction);
                if (error == null)
                {
                    TempData["StatusMessage"] = "کالا به سفارش اضافه شد.";
                    return RedirectToAction("Index", new { id = order.Id });
                }
                ModelState.AddModelError("", error);
                factorDetail.Id = 0;
            }

            LoadLineForm(factorDetail.FactorMainId);
            return View(factorDetail);
        }

        // GET: Admin/FactorDetails/Edit/5
        public ActionResult Edit(int? id)
        {
            FactorDetail factorDetail = db.FactorDetails.Find(id);
            if (factorDetail == null)
            {
                return OrderNotFound();
            }
            LoadLineForm(factorDetail.FactorMainId);
            return View(factorDetail);
        }

        // POST: Admin/FactorDetails/Edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult Edit([Bind("Id,ProductId,FarbicTypeId,VariantId,DetailCount,DetailPrice")] FactorDetail factorDetail)
        {
            using var transaction = db.Database.BeginTransaction();
            OrderPayments.Lock(db);
            var saved = db.FactorDetails.Find(factorDetail.Id);
            if (saved == null) return OrderNotFound();
            var order = db.FactorMains.Find(saved.FactorMainId);
            if (OrderPayments.IsPaid(order) || OrderPayments.MayBeAtGateway(order)) return Locked(order);

            factorDetail.FactorMainId = saved.FactorMainId;
            if (FillLine(factorDetail, saved))
            {
                db.Entry(saved).CurrentValues.SetValues(factorDetail);
                var error = SaveOrder(order, transaction);
                if (error == null)
                {
                    TempData["StatusMessage"] = "تغییر کالا ذخیره شد.";
                    return RedirectToAction("Index", new { id = order.Id });
                }
                ModelState.AddModelError("", error);
            }

            LoadLineForm(factorDetail.FactorMainId);
            return View(factorDetail);
        }

        // GET: Admin/FactorDetails/Delete/5
        public ActionResult Delete(int? id)
        {
            FactorDetail factorDetail = db.FactorDetails.Find(id);
            if (factorDetail == null)
            {
                return OrderNotFound();
            }
            return View(factorDetail);
        }

        // POST: Admin/FactorDetails/Delete/5
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public ActionResult DeleteConfirmed(int id)
        {
            using var transaction = db.Database.BeginTransaction();
            OrderPayments.Lock(db);
            var line = db.FactorDetails.Find(id);
            if (line == null) return OrderNotFound();
            var order = db.FactorMains.Find(line.FactorMainId);
            if (OrderPayments.IsPaid(order) || OrderPayments.MayBeAtGateway(order)) return Locked(order);

            new Stock(db).Release(line.Id, User.Identity.Name);
            db.FactorDetails.Remove(line);
            var error = SaveOrder(order, transaction);
            TempData["StatusMessage"] = error ?? "کالا از سفارش حذف شد.";
            if (error != null) TempData["StatusTone"] = "danger";
            return RedirectToAction("Index", new { id = order.Id });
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
