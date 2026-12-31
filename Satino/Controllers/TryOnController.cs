using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Satino.DataLayer;
using Satino.Models;

namespace Satino.Controllers
{
    [Route("api/tryon")]
    [ApiController]
    public class TryOnController : ControllerBase
    {
        private const int MaxUploadBytes = 6 * 1024 * 1024;
        private readonly IHttpClientFactory _httpFactory;
        private readonly IWebHostEnvironment _env;

        public TryOnController(IHttpClientFactory httpFactory, IWebHostEnvironment env)
        {
            _httpFactory = httpFactory;
            _env = env;
        }

        private static TryOnSetting LoadSettingsFromDb()
        {
            using var db = new SatinoContext();
            return db.TryOnSettings.AsNoTracking()
                .OrderByDescending(x => x.IsActiveProvider)
                .ThenBy(x => x.Id)
                .FirstOrDefault() ?? new TryOnSetting();
        }

        [HttpGet("status")]
        public IActionResult Status()
        {
            var s = LoadSettingsFromDb();
            var provider = (s.Provider ?? "Gemini").Trim();
            var configured = provider.Equals("Custom", StringComparison.OrdinalIgnoreCase)
                ? !string.IsNullOrWhiteSpace(s.CustomEndpoint)
                : !string.IsNullOrWhiteSpace(s.ApiKey);

            return Ok(new
            {
                enabled = s.Enabled,
                provider,
                configured,
                model = GetEffectiveModel(s, provider)
            });
        }

        [HttpPost("generate")]
        public async Task<IActionResult> Generate([FromBody] TryOnGenerateRequest request, CancellationToken ct)
        {
            var s = LoadSettingsFromDb();
            if (!s.Enabled)
                return StatusCode(503, new { error = "قابلیت پرو مجازی با هوش مصنوعی در پنل مدیریت غیرفعال است." });

            if (request == null || string.IsNullOrWhiteSpace(request.UserImageDataUrl))
                return BadRequest(new { error = "تصویر کاربر ارسال نشده است." });

            var provider = (s.Provider ?? "Gemini").Trim();
            if (provider.Equals("Custom", StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrWhiteSpace(s.CustomEndpoint))
                    return StatusCode(503, new { error = "آدرس Custom Endpoint در پنل مدیریت (بخش پرو مجازی AI) وارد نشده است." });
            }
            else if (string.IsNullOrWhiteSpace(s.ApiKey))
            {
                return StatusCode(503, new
                {
                    error = $"کلید API برای {provider} در پنل مدیریت (بخش پرو مجازی AI) ثبت نشده است."
                });
            }

            if (!TryParseDataUrl(request.UserImageDataUrl, out var userBytes, out var userMime))
                return BadRequest(new { error = "فرمت تصویر کاربر نامعتبر است. لطفاً JPG یا PNG انتخاب کنید." });

            if (userBytes.Length > MaxUploadBytes)
                return BadRequest(new { error = "حجم تصویر کاربر بیش از حد مجاز است." });

            var (productBytes, productMime) = LoadLocalProductImage(request.ProductImageUrl);
            if (productBytes == null)
                return BadRequest(new { error = "تصویر محصول یافت نشد." });

            var colorPart = string.IsNullOrWhiteSpace(request.ColorName) || request.ColorName == "رنگ اصلی"
                ? ""
                : $", color tone: {request.ColorName}";
            var prompt = (s.PromptTemplate ?? new TryOnSetting().PromptTemplate)
                .Replace("{productName}", request.ProductName ?? "scarf")
                .Replace("{colorPart}", colorPart)
                .Replace("{colorName}", request.ColorName ?? "");

            try
            {
                var (imageBase64, imageMime) = provider.ToLowerInvariant() switch
                {
                    "openai" => await CallOpenAiAsync(s, userBytes, userMime, productBytes, productMime, prompt, ct),
                    "custom" => await CallCustomAsync(s, userBytes, userMime, productBytes, productMime, prompt, request, ct),
                    _ => await CallGeminiAsync(s, userBytes, userMime, productBytes, productMime, prompt, ct)
                };

                if (string.IsNullOrWhiteSpace(imageBase64))
                    return StatusCode(502, new { error = "مدل هوش مصنوعی تصویری برنگرداند. لطفاً مدل یا پرامپت را در پنل مدیریت بررسی کنید." });

                return Ok(new
                {
                    provider,
                    model = GetEffectiveModel(s, provider),
                    imageDataUrl = $"data:{imageMime};base64,{imageBase64}"
                });
            }
            catch (HttpRequestException ex)
            {
                return StatusCode(502, new { error = $"خطا در ارتباط با سرویس {provider}: {ex.Message}" });
            }
            catch (TaskCanceledException)
            {
                return StatusCode(504, new { error = "زمان پاسخ‌گویی سرویس هوش مصنوعی به پایان رسید." });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { error = $"خطای داخلی در تولید تصویر: {ex.Message}" });
            }
        }

        private static string GetEffectiveModel(TryOnSetting s, string provider)
        {
            if (!string.IsNullOrWhiteSpace(s.Model)) return s.Model.Trim();
            return provider.ToLowerInvariant() switch
            {
                "openai" => "gpt-image-1",
                "custom" => "custom",
                _ => "gemini-2.5-flash-image"
            };
        }

        private async Task<(string Base64, string Mime)> CallGeminiAsync(
            TryOnSetting s, byte[] userBytes, string userMime, byte[] productBytes, string productMime, string prompt, CancellationToken ct)
        {
            var model = GetEffectiveModel(s, "Gemini");
            var url = $"https://generativelanguage.googleapis.com/v1beta/models/{Uri.EscapeDataString(model)}:generateContent?key={Uri.EscapeDataString(s.ApiKey)}";

            var payload = new
            {
                contents = new[]
                {
                    new
                    {
                        parts = new object[]
                        {
                            new { text = prompt },
                            new { inline_data = new { mime_type = userMime, data = Convert.ToBase64String(userBytes) } },
                            new { inline_data = new { mime_type = productMime, data = Convert.ToBase64String(productBytes) } }
                        }
                    }
                },
                generationConfig = new { responseModalities = new[] { "IMAGE", "TEXT" } }
            };

            var client = _httpFactory.CreateClient("TryOn");
            using var res = await client.PostAsync(url, new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json"), ct);
            var body = await res.Content.ReadAsStringAsync(ct);
            if (!res.IsSuccessStatusCode)
                throw new HttpRequestException($"HTTP {(int)res.StatusCode}: {Truncate(body, 280)}");

            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("candidates", out var candidates))
            {
                foreach (var cand in candidates.EnumerateArray())
                {
                    if (!cand.TryGetProperty("content", out var content) || !content.TryGetProperty("parts", out var parts))
                        continue;
                    foreach (var part in parts.EnumerateArray())
                    {
                        if (part.TryGetProperty("inlineData", out var inlineData) || part.TryGetProperty("inline_data", out inlineData))
                        {
                            var mime = inlineData.TryGetProperty("mimeType", out var m) ? m.GetString()
                                : (inlineData.TryGetProperty("mime_type", out var m2) ? m2.GetString() : "image/png");
                            var data = inlineData.GetProperty("data").GetString();
                            if (!string.IsNullOrWhiteSpace(data))
                                return (data, string.IsNullOrWhiteSpace(mime) ? "image/png" : mime);
                        }
                    }
                }
            }
            return (null, "image/png");
        }

        private async Task<(string Base64, string Mime)> CallOpenAiAsync(
            TryOnSetting s, byte[] userBytes, string userMime, byte[] productBytes, string productMime, string prompt, CancellationToken ct)
        {
            var model = GetEffectiveModel(s, "OpenAI");
            using var form = new MultipartFormDataContent();
            form.Add(new StringContent(model), "model");
            form.Add(new StringContent(prompt), "prompt");
            form.Add(new StringContent("1024x1024"), "size");

            var userContent = new ByteArrayContent(userBytes);
            userContent.Headers.ContentType = new MediaTypeHeaderValue(userMime);
            form.Add(userContent, "image[]", userMime.Contains("png") ? "person.png" : "person.jpg");

            var prodContent = new ByteArrayContent(productBytes);
            prodContent.Headers.ContentType = new MediaTypeHeaderValue(productMime);
            form.Add(prodContent, "image[]", productMime.Contains("png") ? "product.png" : "product.jpg");

            var client = _httpFactory.CreateClient("TryOn");
            using var req = new HttpRequestMessage(HttpMethod.Post, "https://api.openai.com/v1/images/edits") { Content = form };
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", s.ApiKey);

            using var res = await client.SendAsync(req, ct);
            var body = await res.Content.ReadAsStringAsync(ct);
            if (!res.IsSuccessStatusCode)
                throw new HttpRequestException($"HTTP {(int)res.StatusCode}: {Truncate(body, 280)}");

            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("data", out var dataArr) && dataArr.GetArrayLength() > 0)
            {
                var first = dataArr[0];
                if (first.TryGetProperty("b64_json", out var b64))
                    return (b64.GetString(), "image/png");
            }
            return (null, "image/png");
        }

        private async Task<(string Base64, string Mime)> CallCustomAsync(
            TryOnSetting s, byte[] userBytes, string userMime, byte[] productBytes, string productMime, string prompt, TryOnGenerateRequest request, CancellationToken ct)
        {
            var payload = new
            {
                model = s.Model,
                prompt,
                productName = request.ProductName,
                colorName = request.ColorName,
                userImage = $"data:{userMime};base64,{Convert.ToBase64String(userBytes)}",
                productImage = $"data:{productMime};base64,{Convert.ToBase64String(productBytes)}"
            };

            var client = _httpFactory.CreateClient("TryOn");
            using var req = new HttpRequestMessage(HttpMethod.Post, s.CustomEndpoint)
            {
                Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
            };
            if (!string.IsNullOrWhiteSpace(s.ApiKey))
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", s.ApiKey);

            using var res = await client.SendAsync(req, ct);
            var body = await res.Content.ReadAsStringAsync(ct);
            if (!res.IsSuccessStatusCode)
                throw new HttpRequestException($"HTTP {(int)res.StatusCode}: {Truncate(body, 280)}");

            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            if (root.TryGetProperty("imageDataUrl", out var dataUrlEl) && TryParseDataUrl(dataUrlEl.GetString(), out var b, out var m))
                return (Convert.ToBase64String(b), m);
            if (root.TryGetProperty("imageBase64", out var b64El))
                return (b64El.GetString(), root.TryGetProperty("mimeType", out var mt) ? mt.GetString() : "image/png");
            return (null, "image/png");
        }

        private (byte[] Bytes, string Mime) LoadLocalProductImage(string relativeUrl)
        {
            if (string.IsNullOrWhiteSpace(relativeUrl)) return (null, null);
            var clean = relativeUrl.Trim();
            if (clean.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || clean.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                if (Uri.TryCreate(clean, UriKind.Absolute, out var uri))
                    clean = uri.AbsolutePath;
            }
            if (!clean.StartsWith("/Content/", StringComparison.OrdinalIgnoreCase))
                return (null, null);

            var fullPath = Path.GetFullPath(Path.Combine(_env.WebRootPath, clean.TrimStart('/').Replace('/', Path.DirectorySeparatorChar)));
            var allowedRoot = Path.GetFullPath(Path.Combine(_env.WebRootPath, "Content"));
            if (!fullPath.StartsWith(allowedRoot, StringComparison.OrdinalIgnoreCase) || !System.IO.File.Exists(fullPath))
                return (null, null);

            var ext = Path.GetExtension(fullPath).ToLowerInvariant();
            var mime = ext switch
            {
                ".png" => "image/png",
                ".webp" => "image/webp",
                _ => "image/jpeg"
            };
            return (System.IO.File.ReadAllBytes(fullPath), mime);
        }

        private static bool TryParseDataUrl(string dataUrl, out byte[] bytes, out string mime)
        {
            bytes = null;
            mime = "image/jpeg";
            if (string.IsNullOrWhiteSpace(dataUrl) || !dataUrl.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase))
                return false;
            var comma = dataUrl.IndexOf(',');
            if (comma < 0) return false;
            var meta = dataUrl.Substring(5, comma - 5);
            var semi = meta.IndexOf(';');
            mime = semi > 0 ? meta.Substring(0, semi) : meta;
            try
            {
                bytes = Convert.FromBase64String(dataUrl.Substring(comma + 1));
                return bytes.Length > 0;
            }
            catch
            {
                return false;
            }
        }

        private static string Truncate(string s, int max) =>
            string.IsNullOrEmpty(s) || s.Length <= max ? s : s.Substring(0, max) + "...";
    }

    public class TryOnGenerateRequest
    {
        public string UserImageDataUrl { get; set; }
        public string ProductImageUrl { get; set; }
        public string ProductName { get; set; }
        public string ColorName { get; set; }
    }
}
