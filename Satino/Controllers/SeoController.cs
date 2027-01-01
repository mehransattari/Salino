using System.Xml.Linq;
using Satino.DataLayer;
using Satino.SatinoUtilities;

namespace Satino.Controllers
{
    /// <summary>The two files search engines ask for.</summary>
    public class SeoController : Controller
    {
        private static readonly string[] TextPages = ["About", "Contact", "Qustion", "Gavanin", "Mojavez", "Wholesale"];

        [HttpGet("/robots.txt")]
        public ContentResult Robots() => Content($"""
            User-agent: *
            Disallow: /Admin
            Disallow: /admin
            Disallow: /Payment
            Disallow: /PanelUser
            Disallow: /Product/ShopCart

            Sitemap: {SiteLinks.Root(Request)}/sitemap.xml

            """, "text/plain; charset=utf-8");

        [HttpGet("/sitemap.xml")]
        public ContentResult Sitemap()
        {
            using var db = new SatinoContext();
            var published = db.Products.AsNoTracking().Where(p => p.IsShow && p.ArchivedAt == null);
            var groups = db.groupProducts.Where(g => published.Any(p => p.GroupId == g.Id))
                .OrderBy(g => g.SortOrder).ThenBy(g => g.Id).Select(g => g.Id).ToList();
            // One sitemap file may hold 50,000 addresses.
            var products = published.OrderByDescending(p => p.Id).Take(49000)
                .Select(p => new { p.Id, Changed = p.UpdatedAt ?? p.CreateDateEnglish }).ToList();

            XNamespace ns = "http://www.sitemaps.org/schemas/sitemap/0.9";
            var root = SiteLinks.Root(Request);
            XElement Page(string path, DateTime? changed = null) => new(ns + "url", new XElement(ns + "loc", root + path),
                changed == null ? null : new XElement(ns + "lastmod", changed.Value.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)));

            var map = new XElement(ns + "urlset", Page("/"), Page(Url.Action("ListProducts", "Product")),
                groups.Select(id => Page(Url.Action("ListProducts", "Product", new { id }))),
                products.Select(p => Page(Url.Action("DetailProduct", "Product", new { id = p.Id }), p.Changed)),
                TextPages.Select(name => Page(Url.Action(name, "Home"))));
            return Content("<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" + map, "application/xml; charset=utf-8");
        }
    }
}
