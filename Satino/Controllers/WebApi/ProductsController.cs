using Satino.DataLayer;
using Satino.Models;

namespace Satino.Controllers.WebApi
{
    /// <summary>
    /// Port of the Web API 2 ProductsController. Only the GET endpoints used by the front end
    /// (Majorshopping, PagedIndex, Search) are kept; the scaffolded PUT/POST/DELETE endpoints
    /// were unauthenticated and unused.
    /// </summary>
    [Route("api/Products")]
    public class ProductsController : ControllerBase
    {
        

        // GET: api/Products            -> all published products
        // GET: api/Products?GroupId=5  -> products of a group (the old GetProduct(int GroupId))
        [HttpGet("{id?}")]
        public IActionResult GetProducts(int? id, [FromQuery] int? GroupId)
        {
            using var db = new SatinoContext();
            var query = db.Products.Where(p => p.IsShow && p.ArchivedAt == null);
            if (GroupId.HasValue)
            {
                if (GroupId.Value == 0) return BadRequest();
                query = query.Where(x => x.GroupId == GroupId.Value);
            }

            // Scalar columns only: serialising lazy-loading proxies would pull in the whole object graph.
            var result = query.Select(p => new
            {
                p.Id, p.CodeKala, p.GroupId, p.Name, p.Imgdetail, p.ImgdetailMob, p.ImgMain, p.ImgMainMob,
                p.Description, p.Seen, p.CreateDate, p.CreateTime, p.IsShow, p.ColorId, p.CreateDateEnglish,
            }).ToList();
            return Ok(result);
        }
    }
}
