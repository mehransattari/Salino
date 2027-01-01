using System.Text.Json;

namespace Satino.SatinoUtilities
{
    /// <summary>Absolute addresses for search engines.</summary>
    public static class SiteLinks
    {
        /// <summary>Always https, except on the developer's own machine.</summary>
        public static string Root(HttpRequest request) =>
            $"{(request.Host.Host is "localhost" or "127.0.0.1" ? request.Scheme : "https")}://{request.Host}";

        /// <summary>BreadcrumbList structured data; the serializer escapes the names for use inside a script tag.</summary>
        public static string Breadcrumb(HttpRequest request, params (string Name, string Path)[] steps) =>
            JsonSerializer.Serialize(new Dictionary<string, object>
            {
                ["@context"] = "https://schema.org",
                ["@type"] = "BreadcrumbList",
                ["itemListElement"] = steps.Select((step, i) => new Dictionary<string, object>
                {
                    ["@type"] = "ListItem",
                    ["position"] = i + 1,
                    ["name"] = step.Name,
                    ["item"] = Root(request) + step.Path
                })
            });
    }
}
