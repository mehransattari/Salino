using Microsoft.AspNetCore.Mvc.Razor;

namespace Satino.Compat
{
    /// <summary>Razor base page that restores the WebViewPage.Session property used by the views.</summary>
    public abstract class SatinoRazorPage<TModel> : RazorPage<TModel>
    {
        public SessionStore Session => SessionStore.For(Context);
    }
}
