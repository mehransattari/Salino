using Satino.Models;
using Satino.SatinoUtilities;
using Satino.ViewModels;

namespace Satino.Areas.Admin.Controllers
{
    [Area("Admin")]
    [Authorize(Roles = "Admin1")]
    public class ThemeSettingsController(ThemeStore themes) : Controller
    {
        private const string InputFields = "SitePreset,SiteAccent,AdminPreset,AdminAccent,DefaultMode";
        private const string StorageMessage = "تغییری ذخیره نشد؛ دیتابیس در دسترس نیست یا جدول ظاهر ساخته نشده است.";

        [HttpGet]
        public IActionResult Index()
        {
            // Read the database again, so a table created a moment ago is seen at once.
            var theme = themes.Get(refresh: true);
            return View(new ThemeSettingsViewModel
            {
                SitePreset = theme.SitePreset,
                SiteAccent = theme.SiteAccent,
                AdminPreset = theme.AdminPreset,
                AdminAccent = theme.AdminAccent,
                DefaultMode = theme.DefaultMode,
                StorageReady = theme.StorageReady,
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Preview([Bind(InputFields)] ThemeSettingsViewModel input)
        {
            var error = FindError(input);
            if (error != null) return BadRequest(new { ok = false, message = error });

            var siteSeed = ThemePalette.Seed(input.SitePreset, input.SiteAccent);
            var adminSeed = ThemePalette.Seed(input.AdminPreset, input.AdminAccent);
            var site = ThemePalette.Site(siteSeed);
            var admin = ThemePalette.Admin(adminSeed);
            return Json(new
            {
                ok = true,
                site = new { light = site.Light, dark = site.Dark },
                admin = new { light = admin.Light, dark = admin.Dark },
                adjusted = ThemePalette.IsAdjusted(siteSeed) || ThemePalette.IsAdjusted(adminSeed),
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Save([Bind(InputFields)] ThemeSettingsViewModel input)
        {
            var error = FindError(input);
            if (error != null)
            {
                ModelState.AddModelError("", error);
                input.StorageReady = themes.Get().StorageReady;
                Response.StatusCode = StatusCodes.Status400BadRequest;
                return View("Index", input);
            }

            return Store(new ThemeSetting
            {
                SitePreset = input.SitePreset,
                SiteAccent = input.SiteAccent,
                AdminPreset = input.AdminPreset,
                AdminAccent = input.AdminAccent,
                DefaultMode = input.DefaultMode,
            }, "ظاهر و رنگ ذخیره شد.");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Reset() => Store(new ThemeSetting(), "رنگ‌های پیش‌فرض برگشت.");

        private IActionResult Store(ThemeSetting setting, string success)
        {
            if (themes.Save(setting)) TempData["SuccessMsg"] = success;
            else TempData["ErrorMsg"] = StorageMessage;
            return RedirectToAction(nameof(Index));
        }

        private static string FindError(ThemeSettingsViewModel input)
        {
            if (!ThemePalette.IsPreset(input.SitePreset) || !ThemePalette.IsPreset(input.AdminPreset))
                return "تم انتخاب‌شده در فهرست نیست.";
            if (!ThemePalette.IsMode(input.DefaultMode))
                return "حالت پیش‌فرض باید روشن، تیره یا هماهنگ با دستگاه باشد.";
            if (!IsAccentValid(input.SitePreset, input.SiteAccent) || !IsAccentValid(input.AdminPreset, input.AdminAccent))
                return "رنگ اصلی باید مانند #1f7a5c با شش رقم نوشته شود.";
            return null;
        }

        /// <summary>A custom theme needs a colour; a ready-made one may send none, but never a malformed one.</summary>
        private static bool IsAccentValid(string preset, string accent) =>
            string.IsNullOrEmpty(accent)
                ? preset != ThemePalette.CustomPreset
                : ThemePalette.NormalizeAccent(accent) != null;
    }
}
