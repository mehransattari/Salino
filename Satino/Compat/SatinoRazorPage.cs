using Microsoft.AspNetCore.Mvc.Razor;

namespace Satino.Compat
{
    /// <summary>Razor base page that restores the WebViewPage.Session property used by the views.</summary>
    public abstract class SatinoRazorPage<TModel> : RazorPage<TModel>
    {
        public string CurrentListUrl => $"{Context.Request.PathBase}/Admin/{ViewContext.RouteData.Values["controller"]}/Index" +
            (ViewContext.RouteData.Values["id"] is { } id ? $"/{id}" : "") + Context.Request.QueryString;

        public Microsoft.AspNetCore.Routing.RouteValueDictionary ListPage(int page)
        {
            var values = new Microsoft.AspNetCore.Routing.RouteValueDictionary();
            foreach (var filter in Context.Request.Query) values[filter.Key] = filter.Value.ToString();
            values["page"] = page;
            return values;
        }

        public SessionStore Session => SessionStore.For(Context);
    }
}
