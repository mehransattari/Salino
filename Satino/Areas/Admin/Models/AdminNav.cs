using System;
using System.Linq;

namespace Satino.Areas.Admin.Models
{
    public sealed record NavLink(string Text, string Controller, string Action, string Icon);

    public sealed record NavGroup(string Id, string Text, NavLink[] Links);

    /// <summary>
    /// The admin menu and where the current page sits in it. The sidebar, the header, the settings tabs and the
    /// browser title all read this, so they never disagree. Display only: it queries nothing.
    /// </summary>
    public sealed class AdminNav
    {
        public static readonly NavLink Dashboard = new("داشبورد", "Default", "Index", "dashboard");
        public static readonly NavLink Help = new("راهنمای مدیریت", "Default", "Help", "question-circle-o");
        public static readonly NavLink Password = new("تغییر رمز عبور", "Default", "ChangePassword", "key");

        public static readonly NavGroup[] Groups =
        {
            new("orders", "سفارش و فروش", new NavLink[]
            {
                new("سفارش‌ها", "FactorMains", "Index", "shopping-bag"),
                new("فروش روزانه", "Report", "ReportsDays", "calendar-o"),
                new("فروش ماهانه", "Report", "ReportMonth", "bar-chart"),
            }),
            new("goods", "کالاها", new NavLink[]
            {
                new("محصولات", "Products", "Index", "tags"),
                new("دسته‌ها و مناسبت‌ها", "CatalogLists", "Categories", "th-large"),
                new("جنس، رنگ و سایز", "CatalogLists", "Attributes", "tint"),
                new("موجودی", "Stock", "Index", "cubes"),
                new("قیمت عمده و همکاری", "Wholesale", "Index", "handshake-o"),
                new("ورود و خروج گروهی", "ProductTransfer", "Index", "exchange"),
            }),
            new("customers", "مشتریان", new NavLink[]
            {
                new("کاربران", "Users", "Index", "users"),
                new("تیکت‌ها", "Tickets", "Index", "life-ring"),
                new("نظرها", "Comments", "Index", "comments-o"),
                new("پیشنهادها و انتقادها", "Entegadats", "Index", "envelope-o"),
            }),
            // Named after what PaymentController and ProductController do with each table.
            new("discounts", "تخفیف‌ها", new NavLink[]
            {
                new("کد تخفیف تعدادی", "giftcards", "Index", "ticket"),
                new("کد تخفیف تاریخ‌دار", "gifcardDates", "Index", "hourglass-half"),
                new("تخفیف تعداد در سبد", "OfferPrices", "Index", "cart-plus"),
                new("تخفیف اولین سفارش", "OfferFirstShops", "Index", "gift"),
                new("تخفیف مشتری وفادار", "OfferNumberShops", "Index", "star-o"),
            }),
            new("shipping", "ارسال", new NavLink[]
            {
                new("روش‌های ارسال", "TypeSendPosts", "Index", "truck"),
                new("ارسال رایگان", "SendPrices", "Index", "paper-plane-o"),
            }),
            new("storefront", "ویترین", new NavLink[]
            {
                new("تصاویر اصلی", "ImageMains", "Index", "picture-o"),
                new("تصاویر تبلیغاتی", "ImageAdvers", "Index", "bullhorn"),
                new("تصویر تخفیف", "ImageOffers", "Index", "percent"),
                new("شبکه‌های اجتماعی", "Socials", "Index", "share-alt"),
                new("مجوزها", "Mojavezs", "Index", "certificate"),
            }),
            new("settings", "تنظیمات", new NavLink[]
            {
                new("مشخصات و متن‌ها", "Settings", "Index", "file-text-o"),
                new("ظاهر و رنگ", "ThemeSettings", "Index", "paint-brush"),
                new("پرو مجازی", "TryOnSettings", "Index", "magic"),
                new("ورود از سالینو", "SalinoImport", "Index", "cloud-download"),
            }),
        };

        public NavLink Current { get; }
        public NavGroup Group { get; }

        /// <summary>True on the page the link opens, false on the records and forms below it.</summary>
        public bool IsLanding { get; }

        public string UserName { get; init; }

        private readonly string action;

        public AdminNav(string controller, string action)
        {
            this.action = action ?? "";
            Current = Find((controller ?? "").ToLowerInvariant(), this.action.ToLowerInvariant());
            Group = Groups.FirstOrDefault(g => g.Links.Contains(Current));
            IsLanding = Current != null && Same(Current.Controller, controller) && Same(Current.Action, this.action);
        }

        private static NavLink Find(string controller, string action)
        {
            // Pages without a link of their own belong to the list they are opened from.
            var (c, a) = (controller, action) switch
            {
                ("default", "help" or "changepassword") => (controller, action),
                ("default", _) => (controller, "index"),
                ("report", _) => (controller, action.StartsWith("reportmonth") ? "reportmonth" : "reportsdays"),
                ("cataloglists", _) => (controller, action),
                ("factordetails", _) => ("factormains", "index"),
                _ => (controller, "index"),
            };
            return Groups.SelectMany(g => g.Links).Concat(new[] { Dashboard, Help, Password })
                .FirstOrDefault(l => Same(l.Controller, c) && Same(l.Action, a));
        }

        /// <summary>Uses the page's own title when it is written in Persian; old pages still say "Index" or "Edit".</summary>
        public string Title(string pageTitle)
        {
            if (!string.IsNullOrWhiteSpace(pageTitle) && pageTitle.Any(ch => ch is >= '\u0600' and <= '\u06FF')) return pageTitle;
            var section = Current?.Text ?? "پنل مدیریت";
            var verb = action.ToLowerInvariant() switch
            {
                "create" => "افزودن",
                "edit" => "ویرایش",
                "details" or "detailsproducts" => "جزئیات",
                "delete" => "حذف",
                "answer" => "پاسخ",
                _ => null,
            };
            return verb == null ? section : $"{verb} | {section}";
        }

        private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    }
}
