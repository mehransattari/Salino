using Satino.DataLayer;
using Satino.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using Satino.Utilities;
using System.Net;
using Newtonsoft.Json;
using Satino.ViewModels;
using Satino.Convertor;
using Satino.SatinoUtilities;
using System.Threading.Tasks;

namespace Satino.Controllers
{
    public class UserController : SatinoController
    {
        SatinoContext db = new SatinoContext();
        //______________________________________________________________________________
        #region register

        public ActionResult Register()
        {

            return View();
        }
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult Register(User user)
        {
            //recatpcha domain site key :6LdCOcgUAAAAAJKXe57k7qno7pI_CO08yVeqzC7-  ,secret key:6LdCOcgUAAAAAKzQBizSMCHemIjZWv_CFrEVFVue
            //recatpcha localhost site key :6LdnOcgUAAAAAGm0Q4kf3noZI8Wjck4Fc-AvWJ05,secret key:6LdnOcgUAAAAAPNYWyaeRoh_-fisNL68nXUx4oan
        

            if (this.IsCaptchaValid("لطفا کد امنیتی راوارد کنید!"))
            {
                if (string.IsNullOrWhiteSpace(user.UserName)) ModelState.AddModelError("UserName", "نام کامل را وارد کنید.");
                if (string.IsNullOrWhiteSpace(user.Mobile)) ModelState.AddModelError("Mobile", "شماره همراه را وارد کنید.");
                if (string.IsNullOrWhiteSpace(user.UserPassword)) ModelState.AddModelError("UserPassword", "رمز عبور را وارد کنید.");
                if (ModelState.IsValid)
                {
                    string Mobile = user.Mobile.ConvertToNumberEnglish();
                    var username = db.users.Where(x => x.Mobile == Mobile).FirstOrDefault();
                    if (username == null)
                    {
                        if (user.ostanname != "0" && user.ostanname != null && user.cityname != "0" && user.cityname != null)
                        {
                            if (user.RoleId is 3 or 4 or 5)
                            {

                                // A fresh record: whatever else the browser sent, such as a role object, is left out.
                                user = new User
                                {
                                    RoleId = user.RoleId, UserName = user.UserName, Mobile = Mobile, UserPassword = user.UserPassword.ToHashPassword(),
                                    ostanname = user.ostanname, OstanId = int.Parse(user.ostanname), cityname = user.cityname,
                                    StreetAddress = user.StreetAddress, PostalCode = user.PostalCode,
                                    CodeActivate = RandomNumber.RandomMake().ToString(), IsActive = false
                                };
                                db.users.Add(user);
                                db.SaveChanges();

                                int result = SmsService.SendSms(user.Id);
                                if (result == 1)
                                {
                                    return RedirectToAction(nameof(Activate), new { userid = user.Id });
                                }
                                else
                                {
                                    ViewBag.msg = " .درارسال کدفعالسازی خطا رخ داده است ";
                                    return View();
                                }



                            }
                            else
                            {
                                ViewBag.msg = "  نقش خود را  وارد نمائید.";
                                return View();
                            }

                        }
                        else
                        {
                            ViewBag.msg = "لطفا استان وشهر خود را  وارد نمائید.";
                            return View();
                        }

                    }
                    else
                    {
                        ViewBag.msg = "شماره همراه  قبلا ثبت شده است.";
                        return View();
                    }

                }
                return View();
            }
            else
            {
                ViewBag.msgCaptcha = "لطفا کد امنیتی راتایید کنید!";
                return View();
            }






        }



        [HttpGet]
        public ActionResult RegisterDisposable(string returnUrl)
        {
            RememberReturn(returnUrl);
            return View();
        }
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult RegisterDisposable(ViewModels.RegisterDisposableViewModel user)
        {
          
            if (!ModelState.IsValid) return View(user);
            string mobile = user.RegisterDtoDisposable_Mobile.ConvertToNumberEnglish();
            var account = db.users.FirstOrDefault(u => u.Mobile == mobile);
            if (account == null)
            {
                account = new User { Mobile = mobile, RoleId = 3, OstanId = db.Ostans.OrderBy(o => o.Id).Select(o => o.Id).First() };
                db.users.Add(account);
            }
            account.CodeActivate = RandomNumber.RandomMake().ToString();
            db.SaveChanges();
            Session.Remove("OtpUserId");
            if (SmsService.SendSms(account.Id) == 1)
            {
                Session["OtpUserId"] = account.Id;
                Session["OtpUntil"] = DateTime.UtcNow.AddMinutes(5);
                return RedirectToAction(nameof(loginDisposable), new { userid = account.Id });
            }
            ViewBag.msg = "ارسال کد امکان‌پذیر نشد. دوباره تلاش کنید.";
            return View(user);
        }
        #endregion
        //______________________________________________________________________________
        #region login

        [HttpGet]
        public ActionResult login(string returnUrl)
        {
            RememberReturn(returnUrl);
            return View();
        }
  
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult login(User user)
        {


            if (this.IsCaptchaValid("لطفا کد امنیتی راوارد کنید!"))
            {
                if (user.Mobile != null && user.UserPassword != null)
                {
                    string pass = user.UserPassword.ToHashPassword();
                    string Mobile = user.Mobile.ConvertToNumberEnglish();
                    var IsUser = db.users.Where(x => x.Mobile == Mobile && x.UserPassword == pass).FirstOrDefault();

                    if (IsUser != null)
                    {

                        IsUser.CodeActivate = RandomNumber.RandomMake().ToString();
                        db.Entry(IsUser).State = EntityState.Modified;
                        db.SaveChanges();

                        if (IsUser.IsActive == true)
                        {
                            this.SetAuthCookie(IsUser.Mobile, true);
                            ViewBag.msgSuccess = "true";
                            if (IsUser.Roles.RoleName == "Admin1")
                            {
                                return RedirectToAction("Index", "Default", new { area = "Admin" });
                            }
                            return AfterLogin();



                        }
                        else
                        {


                            int result = SmsService.SendSms(IsUser.Id);
                            if (result == 1)
                            {
                                return RedirectToAction(nameof(Activate), new { userid = IsUser.Id });
                            }
                            else
                            {
                                ViewBag.msg = " .درارسال کدفعالسازی خطا رخ داده است ";
                                return View();
                            }





                        }
                    }

                    else
                    {
                        ViewBag.MsgPassLogin = "شماره همراه یا رمزعبور شمااشتباه است .";
                        return View("login");
                    }

                }
                return View();
            }
            else
            {
                ViewBag.msgCaptcha = "لطفا کد امنیتی راتایید کنید!";
                return View("login");
            }

        }




        public ActionResult loginDisposable(int userid)
        {
            var username = db.users.Where(x => x.Id == userid).FirstOrDefault();
            if (username == null) return RedirectToAction(nameof(RegisterDisposable));
            ViewBag.usermobile = username.Mobile;
         
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult loginDisposable(ViewModels.LoginDisposableViewModel user)
        {
            var account = Session["OtpUserId"] is int id ? db.users.Find(id) : null;
            ViewBag.usermobile = account?.Mobile;
            if (account == null || Session["OtpUntil"] is not DateTime until || until <= DateTime.UtcNow)
                return RedirectToAction(nameof(RegisterDisposable));
            Session.Remove("OtpUserId");
            Session.Remove("OtpUntil");
            if (!ModelState.IsValid || account.Mobile != user.LoginDtoDisposable_Mobile?.ConvertToNumberEnglish()
                || account.CodeActivate != user.LoginDtoDisposable_Password?.ConvertToNumberEnglish())
            {
                ModelState.AddModelError("", "کد واردشده صحیح نیست. دوباره کد بگیرید.");
                return View(user);
            }
            account.CodeActivate = RandomNumber.RandomMake().ToString();
            if (!account.IsActive && account.RoleId == 3) account.IsActive = true;
            db.SaveChanges();
            if (!account.IsActive) return RedirectToAction(nameof(Activate), new { userid = account.Id });
            this.SetAuthCookie(account.Mobile, true);
            if (account.Roles.RoleName == "Admin1") return RedirectToAction("Index", "Default", new { area = "Admin" });
            return AfterLogin();
        }

        /// <summary>Kept in the session, so it lasts through the code and activation pages. Only addresses of this site are accepted.</summary>
        private void RememberReturn(string returnUrl)
        {
            if (Url.IsLocalUrl(returnUrl)) Session["ReturnUrl"] = returnUrl;
        }

        private ActionResult AfterLogin()
        {
            var back = Session["ReturnUrl"] as string;
            Session.Remove("ReturnUrl");
            if (back != null) return LocalRedirect(back);
            return Session["shopcart"] != null ? RedirectToAction("ShopCart", "Product") : RedirectToAction("Index", "Home");
        }
        #endregion
        //______________________________________________________________________________
        #region Signout
        public ActionResult Signout()
        {
            Satino.Compat.FormsAuthentication.SignOut(this); // this.SignOut() is the built-in method and keeps the cookie
            Session.Remove("shopcart");
            RetailCart.Forget(HttpContext);
            Session.Remove("shopcartMajor");
            return RedirectToAction("login");
        }
        #endregion
        //______________________________________________________________________________
        #region ForgetPassword
        public ActionResult ForgetPassword()
        {
            return View();
        }
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult ForgetPassword(ForgetPasswordViewModel forgetPass)
        {
            if (ModelState.IsValid)
            {
                string mobile = forgetPass.Mobile.ConvertToNumberEnglish();
                var IsMobile = db.users.Where(x => x.Mobile == mobile).FirstOrDefault();
                if (IsMobile != null)
                {
                    IsMobile.CodeActivate = RandomNumber.RandomMake().ToString();
                    db.SaveChanges();
                    int result = SmsService.SendSms(IsMobile.Id);
                    if (result == 1)
                    {
                        Session["ResetUserId"] = IsMobile.Id;
                        Session["ResetUntil"] = DateTime.UtcNow.AddMinutes(5);
                        return RedirectToAction(nameof(NewPassword),new { userId= IsMobile .Id});
                    }
                    else
                    {
                        ViewBag.msg = " .درارسال کدفعالسازی خطا رخ داده است ";
                        return View();
                    }

                }
                else
                {
                    ViewBag.Error = " . شماره موبایل در سیستم موجود نیست ";
                    return View();
                }
             

            }
            return View(forgetPass);
        }
        #endregion
        //______________________________________________________________________________
        #region NewPassword
        public ActionResult NewPassword(int ? userId)
        {
            if (userId!=null)
            {
                var account = db.users.Find(userId);
                if (account == null) return RedirectToAction(nameof(ForgetPassword));
                ViewBag.mobile = account.Mobile;
            }
         
            return View();
        }
        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult NewPassword(NewPasswordViewModel newpass)
        {
            if (ModelState.IsValid)
            {
                string codeactive = (newpass.CodeActivate.ToString().ConvertToNumberEnglish());
                var IsMobile = Session["ResetUserId"] is int id && Session["ResetUntil"] is DateTime until && until > DateTime.UtcNow
                    ? db.users.FirstOrDefault(x => x.Id == id && x.CodeActivate == codeactive) : null;
                if (IsMobile != null)
                {
                    string pass = newpass.UserPassword.ToHashPassword();
                    Session.Remove("ResetUserId");
                    Session.Remove("ResetUntil");
                    IsMobile.UserPassword = pass;
                    IsMobile.CodeActivate = RandomNumber.RandomMake().ToString();
                    db.Entry(IsMobile).State = EntityState.Modified;
                    db.SaveChanges();
                    return RedirectToAction(nameof(login));

                }
                else
                {
                    ViewBag.Error = " . شماره موبایل در سیستم موجود نیست ";
                    return View();
                }

            }
            return View(newpass);
        }
        #endregion
        //______________________________________________________________________________
        #region Activate

        public ActionResult Activate(int? userid)
        {
         
            if (userid != null)
            {
                var user = db.users.Find(userid);
                if (user == null) return RedirectToAction(nameof(Register));
                Session["ActivationUserId"] = user.Id;
                var userMobile = user.Mobile;
                ViewBag.mobile = userMobile;
                if (db.roles.Find(user.RoleId).RoleName == "User2" ||db. roles.Find(user.RoleId).RoleName == "User3")
                {
                    ViewBag.MessageForUser23 = "مشتری عمده محترم بعداز بررسی های لازم برای فعال کردن حساب خود با شما تماس میگیریم .";
                    return View();
                }
                else
                {
                  
                    return View();
                }
              
            }
            else
            {
                return View();
            }
           
        }
        [HttpPost]

        [ValidateAntiForgeryToken]
        public ActionResult Activate(ActivateCodeViewModel activate)
        {
            if (ModelState.IsValid)
            {

                var userMe = Session["ActivationUserId"] is int id && !string.IsNullOrWhiteSpace(activate.UserCode)
                    ? db.users.FirstOrDefault(x => x.Id == id && x.CodeActivate == activate.UserCode) : null;
                if (userMe != null)
                {
                    if (db.roles.Find(userMe.RoleId).RoleName == "User2" || db.roles.Find(userMe.RoleId).RoleName == "User3")
                    {
                        return Redirect("/Home/Index");
                    }
                    else
                    {
                        Session.Remove("ActivationUserId");
                        userMe.CodeActivate = RandomNumber.RandomMake().ToString();
                        userMe.IsActive = true;
                        db.Entry(userMe).State = EntityState.Modified;
                        db.SaveChanges();
                        return RedirectToAction(nameof(login));
                    }
                  

                }
                else
                {
                    ModelState.AddModelError("UserCode", "کدتایید شما درست نیست.");
                }

            }
            return View();

        }

        #endregion
        //______________________________________________________________________________
        #region methodCaptcha

        //public static bool ValidateCaptcha(string response)
        //{
        //    //secret that was generated in key value pair  
        //    string secret = WebConfigurationManager.AppSettings["recaptchaPrivateKey"];

        //    var client = new WebClient();
        //    var reply = client.DownloadString(string.Format("https://www.google.com/recaptcha/api/siteverify?secret={0}&response={1}", secret, response));

        //    var captchaResponse = JsonConvert.DeserializeObject<CaptchaResponse>(reply);

        //    return Convert.ToBoolean(captchaResponse.Success);

        //}
        #endregion
        //______________________________________________________________________________
   
    }
}