using System.Net;
using Microsoft.AspNetCore.Hosting;

namespace Satino.Compat
{
    /// <summary>
    /// Base controller exposing the System.Web.Mvc members the ported code relies on.
    /// </summary>
    public abstract class SatinoController : Controller
    {
        private SessionStore _session;
        private ServerUtility _server;

        public SessionStore Session => _session ??= SessionStore.For(HttpContext);

        public ServerUtility Server => _server ??= new ServerUtility(HttpContext);

        public override void OnActionExecuting(Microsoft.AspNetCore.Mvc.Filters.ActionExecutingContext context)
        {
            base.OnActionExecuting(context);
            if (RouteData.Values["area"] == null) SatinoUtilities.RetailCart.Restore(HttpContext);
        }

        public override void OnActionExecuted(Microsoft.AspNetCore.Mvc.Filters.ActionExecutedContext context)
        {
            base.OnActionExecuted(context);
            if (RouteData.Values["area"]?.ToString() != "Admin" ||
                context.Result is not RedirectToActionResult { ActionName: "Index" }) return;

            var source = Request.Query["returnUrl"].ToString();
            if (Url.IsLocalUrl(source) && System.Text.RegularExpressions.Regex.IsMatch(source.Split('?')[0],
                @"^/Admin/[a-z0-9]+/Index(?:/\d+)?$", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                context.Result = LocalRedirect(source);
        }

        /// <summary>JSON with camelCase names, for pages whose script reads it; Json() keeps the C# names for the older ones.</summary>
        protected ContentResult CamelJson(object value) =>
            Content(System.Text.Json.JsonSerializer.Serialize(value, System.Text.Json.JsonSerializerOptions.Web), "application/json");

        protected NotFoundResult HttpNotFound() => NotFound();

        protected NotFoundObjectResult HttpNotFound(string statusDescription) => NotFound(statusDescription);
    }

    /// <summary>Replacement for System.Web.Mvc.HttpStatusCodeResult.</summary>
    public class HttpStatusCodeResult : StatusCodeResult
    {
        public HttpStatusCodeResult(HttpStatusCode statusCode) : base((int)statusCode) { }
        public HttpStatusCodeResult(int statusCode) : base(statusCode) { }
        public HttpStatusCodeResult(HttpStatusCode statusCode, string statusDescription) : base((int)statusCode) { }
    }

    /// <summary>Replacement for HttpServerUtility.MapPath; "~/" maps to wwwroot.</summary>
    public sealed class ServerUtility
    {
        private readonly HttpContext _context;

        public ServerUtility(HttpContext context) => _context = context;

        public string MapPath(string virtualPath) => MapWebPath(_context.RequestServices.GetRequiredService<IWebHostEnvironment>(), virtualPath);

        public static string MapWebPath(IWebHostEnvironment env, string virtualPath)
        {
            var relative = (virtualPath ?? string.Empty).TrimStart('~').TrimStart('/', '\\')
                .Replace('/', Path.DirectorySeparatorChar);
            var root = Path.GetFullPath(env.WebRootPath);
            var full = Path.GetFullPath(Path.Combine(root, relative));
            if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Path escapes the web root: " + virtualPath);
            return full;
        }
    }
}
