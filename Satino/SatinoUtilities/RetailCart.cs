using Satino.Compat;
using Satino.DataLayer;
using Satino.Models;
using Satino.ViewModels;

namespace Satino.SatinoUtilities
{
    /// <summary>
    /// Keeps the retail cart in a cookie, so it survives a long pause or a restart of the site. The cookie holds only
    /// ids and quantities; everything else, the price above all, is read from the database when the cart comes back.
    /// </summary>
    public static class RetailCart
    {
        private const string CookieName = "satino_cart";
        private const int MaxLines = 50, MaxCount = 999;

        public static ShopCartItem Line(Product product, ProductOffer offer, int colorId, int count) => new()
        {
            ProductID = product.Id, GroupId = product.GroupId, CodeKala = product.CodeKala,
            Imgpath = string.IsNullOrWhiteSpace(offer.Image) ? product.ImgMain : offer.Image,
            FarbictypeId = offer.FabricId, FarbicTypeProductId = offer.VariantId ?? offer.FabricLinkId.Value, colorId = colorId,
            VariantId = offer.VariantId, VariantSummary = offer.VariantId != null ? offer.Summary : null,
            Count = count, Farbictypeprice = (int)offer.Price, sumproduct = (int)Math.Min(int.MaxValue, offer.Price * count)
        };

        public static void Remember(HttpContext context)
        {
            var cart = SessionStore.For(context)["shopcart"] as List<ShopCartItem>;
            if (cart is not { Count: > 0 }) { Forget(context); return; }
            context.Response.Cookies.Append(CookieName,
                string.Join('-', cart.Take(MaxLines).Select(l => $"{l.ProductID}.{l.VariantId ?? 0}.{l.FarbictypeId}.{l.colorId}.{l.Count}")),
                Options(context, TimeSpan.FromDays(30)));
        }

        public static void Forget(HttpContext context)
        {
            if (context.Request.Cookies.ContainsKey(CookieName)) context.Response.Cookies.Delete(CookieName, Options(context, null));
        }

        /// <summary>Fills an empty session from the cookie, once per session.</summary>
        public static void Restore(HttpContext context)
        {
            if (!context.Request.Cookies.TryGetValue(CookieName, out var text) || string.IsNullOrEmpty(text)) return;
            var session = SessionStore.For(context);
            if (session["shopcart"] != null || session["cartRestored"] != null) return;
            session["cartRestored"] = true;

            var rows = text.Split('-').Take(MaxLines).Select(Numbers).Where(n => n != null).ToList();
            var ids = rows.Select(n => n[0]).ToHashSet();
            if (ids.Count == 0) return;
            using var db = new SatinoContext();
            var products = db.Products.AsNoTracking().Where(p => ids.Contains(p.Id)).ToDictionary(p => p.Id);
            var offers = ProductOffers.All(db).Where(o => ids.Contains(o.ProductId)).ToList();
            var colors = db.ColorsProducts.Where(c => ids.Contains(c.ProductId)).Select(c => new { c.ProductId, c.ColorId }).ToList();
            var cart = new List<ShopCartItem>();
            foreach (var n in rows)
            {
                var offer = offers.FirstOrDefault(o => o.ProductId == n[0] && (n[1] > 0 ? o.VariantId == n[1] : o.VariantId == null && o.FabricId == n[2]));
                if (offer == null) continue;
                int color = offer.VariantId != null ? offer.ColorId : colors.Any(c => c.ProductId == n[0] && c.ColorId == n[3]) ? n[3] : 0;
                var line = Line(products[n[0]], offer, color, Math.Min(n[4], offer.Stock ?? MaxCount));
                if (!cart.Any(l => l.VariantId == line.VariantId && l.FarbicTypeProductId == line.FarbicTypeProductId && l.colorId == color)) cart.Add(line);
            }
            if (cart.Count > 0 && cart.Sum(l => (long)l.Farbictypeprice * l.Count) <= int.MaxValue) session["shopcart"] = cart;
        }

        /// <summary>Product, variant, fabric, colour and count; null when the text is not ours.</summary>
        private static int[] Numbers(string row)
        {
            var parts = row.Split('.');
            var numbers = new int[5];
            if (parts.Length != 5) return null;
            for (int i = 0; i < 5; i++)
                if (!int.TryParse(parts[i], System.Globalization.NumberStyles.None, null, out numbers[i])) return null;
            return numbers[4] is > 0 and <= MaxCount ? numbers : null;
        }

        private static CookieOptions Options(HttpContext context, TimeSpan? age) => new()
        {
            HttpOnly = true, IsEssential = true, SameSite = SameSiteMode.Lax, Secure = context.Request.IsHttps, MaxAge = age, Path = "/"
        };
    }
}
