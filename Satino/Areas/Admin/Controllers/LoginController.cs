using Microsoft.AspNetCore.RateLimiting;
using Satino.Convertor;
using Satino.DataLayer;
using Satino.SatinoUtilities;

namespace Satino.Areas.Admin.Controllers;

[Area("Admin")]
[AllowAnonymous]
[Route("Admin/Login")]
public class LoginController(SatinoContext db) : Controller
{
    [HttpGet]
    public IActionResult Index() => User.IsInRole("Admin1")
        ? RedirectToAction("Index", "Default", new { area = "Admin" })
        : View();

    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("admin-login")]
    public IActionResult Index(string username, string password)
    {
        ViewBag.Username = username;
        if (!string.IsNullOrWhiteSpace(username) && !string.IsNullOrEmpty(password))
        {
            var name = username.Trim();
            var mobile = name.ConvertToNumberEnglish();
            var hash = password.ToHashPassword();
            var account = db.users.Where(u => u.IsActive && u.Roles.RoleName == "Admin1" &&
                (u.Mobile == mobile || u.UserName == name) && u.UserPassword == hash)
                .Select(u => u.Mobile).FirstOrDefault();
            if (account != null)
            {
                this.SetAuthCookie(account, false);
                return RedirectToAction("Index", "Default", new { area = "Admin" });
            }
        }
        ModelState.AddModelError("", "نام کاربری یا رمز عبور مدیریت درست نیست.");
        return View();
    }
}
