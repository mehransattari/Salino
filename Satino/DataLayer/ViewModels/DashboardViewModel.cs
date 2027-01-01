using System.Collections.Generic;
using Satino.Models;

namespace Satino.ViewModels
{
    public class DashboardViewModel
    {
        /// <summary>Paid and not returned, today.</summary>
        public long TodayRevenue { get; set; }
        /// <summary>Paid and not returned, since the first day of this Persian month.</summary>
        public long MonthRevenue { get; set; }
        public int PaidOrders { get; set; }
        /// <summary>Paid orders still in Pending or Preparing.</summary>
        public int NeedsAction { get; set; }
        public int Products { get; set; }
        /// <summary>Variants that are running out, and those that have run out.</summary>
        public int LowStock { get; set; }
        public int OutOfStock { get; set; }
        public int Users { get; set; }
        public List<FactorMain> LatestOrders { get; set; } = new();
        public List<CustomerBreakdownRow> CustomerBreakdown { get; set; } = new();
        public List<DashboardProduct> LatestProducts { get; set; } = new();
    }

    /// <summary>Paid orders of one period, by customer type (RoleId 3 = retail, 4 and 5 = wholesale).</summary>
    public class CustomerBreakdownRow
    {
        public string Label { get; set; }
        public int Retail { get; set; }
        public int Wholesale { get; set; }
    }

    public class DashboardProduct
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public string CodeKala { get; set; }
        public string ImgMain { get; set; }
        public string GroupTitle { get; set; }
        public string CreateDate { get; set; }
        public int Seen { get; set; }
    }
}
