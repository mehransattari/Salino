using System.Collections.Generic;
using System.Linq;
using Satino.DataLayer;
using Satino.Models;

namespace Satino.Areas.Admin.Models
{
    /// <summary>Lookups shared by the invoice pages, so _OrderInvoice never queries.</summary>
    public static class OrderViewData
    {
        public static Dictionary<int, string> ProductCodes(SatinoContext db, IEnumerable<FactorDetail> lines)
        {
            var ids = lines.Select(d => d.ProductId).Distinct().ToList();
            return db.Products.AsNoTracking().Where(p => ids.Contains(p.Id))
                .Select(p => new { p.Id, p.CodeKala }).ToDictionary(p => p.Id, p => p.CodeKala);
        }

        public static Setting Store(SatinoContext db) => db.Settings.AsNoTracking().FirstOrDefault();
    }
}
