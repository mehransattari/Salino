using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Satino.DataLayer;
using Satino.Models;

namespace Satino.Areas.Admin.Controllers
{
    [Area("Admin")]
    [Authorize(Roles = "Admin1")]
    public class TryOnSettingsController : SatinoController
    {
        private static readonly string[] SupportedProviders = { "Gemini", "OpenAI", "Custom" };
        private readonly SatinoContext db = new SatinoContext();
        private readonly IHttpClientFactory _httpFactory;

        public TryOnSettingsController(IHttpClientFactory httpFactory)
        {
            _httpFactory = httpFactory;
        }

        public ActionResult Index(string activeTab = null)
        {
            EnsureProviderRows();
            var rows = db.TryOnSettings.OrderBy(x => x.Id).ToList();
            var hasKeyMap = rows.ToDictionary(r => r.Provider, r => !string.IsNullOrWhiteSpace(r.ApiKey), StringComparer.OrdinalIgnoreCase);

            // Never send real API keys into HTML
            foreach (var r in rows) r.ApiKey = "";

            ViewBag.HasKeyMap = hasKeyMap;
            ViewBag.ActiveTab = !string.IsNullOrWhiteSpace(activeTab)
                ? activeTab
                : (rows.FirstOrDefault(r => r.IsActiveProvider)?.Provider ?? "Gemini");

            return View(rows);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public ActionResult SaveProvider(TryOnSetting input, bool setAsActive = false, bool clearApiKey = false)
        {
            var provider = SupportedProviders.FirstOrDefault(p => p.Equals(input.Provider, StringComparison.OrdinalIgnoreCase)) ?? "Gemini";
            EnsureProviderRows();

            var row = db.TryOnSettings.FirstOrDefault(x => x.Provider == provider);
            if (row == null)
            {
                row = new TryOnSetting { Provider = provider };
                db.TryOnSettings.Add(row);
            }

            row.Enabled = input.Enabled;
            row.Model = (input.Model ?? "").Trim();
            row.CustomEndpoint = (input.CustomEndpoint ?? "").Trim();
            row.PromptTemplate = string.IsNullOrWhiteSpace(input.PromptTemplate)
                ? new TryOnSetting().PromptTemplate
                : input.PromptTemplate.Trim();

            if (clearApiKey)
                row.ApiKey = "";
            else if (!string.IsNullOrWhiteSpace(input.ApiKey))
                row.ApiKey = input.ApiKey.Trim();

            if (setAsActive)
            {
                foreach (var other in db.TryOnSettings.ToList())
                    other.IsActiveProvider = other.Provider.Equals(provider, StringComparison.OrdinalIgnoreCase);
            }

            row.UpdatedAt = DateTime.Now;
            db.SaveChanges();

            TempData["SuccessMsg"] = $"تنظیمات {provider} با موفقیت در دیتابیس ذخیره شد" + (setAsActive ? " و به‌عنوان سرویس پیش‌فرض فروشگاه فعال گردید." : ".");
            return RedirectToAction("Index", new { activeTab = provider });
        }

        [HttpPost]
        public async Task<IActionResult> FetchModels([FromBody] FetchModelsRequest request)
        {
            var provider = (request?.Provider ?? "Gemini").Trim();
            var apiKey = (request?.ApiKey ?? "").Trim();

            // If user left the key box empty, use the saved key from DB for this provider
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                var saved = db.TryOnSettings.FirstOrDefault(x => x.Provider == provider);
                apiKey = saved?.ApiKey?.Trim() ?? "";
            }

            if (provider.Equals("Custom", StringComparison.OrdinalIgnoreCase))
                return Ok(new { models = Array.Empty<string>(), note = "برای سرویس دلخواه می‌توانید نام مدل را به‌صورت دستی وارد کنید." });

            if (string.IsNullOrWhiteSpace(apiKey))
                return BadRequest(new { error = "ابتدا کلید API را وارد کنید یا کلید ذخیره‌شده‌ای برای این سرویس وجود داشته باشد." });

            try
            {
                var client = _httpFactory.CreateClient("TryOn");
                var list = new List<ModelItemDto>();

                if (provider.Equals("Gemini", StringComparison.OrdinalIgnoreCase))
                {
                    var url = $"https://generativelanguage.googleapis.com/v1beta/models?key={Uri.EscapeDataString(apiKey)}";
                    using var res = await client.GetAsync(url);
                    var body = await res.Content.ReadAsStringAsync();
                    if (!res.IsSuccessStatusCode)
                        return StatusCode((int)res.StatusCode, new { error = $"خطا در ارتباط با Gemini: HTTP {(int)res.StatusCode}" });

                    using var doc = JsonDocument.Parse(body);
                    if (doc.RootElement.TryGetProperty("models", out var modelsEl))
                    {
                        foreach (var m in modelsEl.EnumerateArray())
                        {
                            var rawName = m.TryGetProperty("name", out var n) ? n.GetString() : null;
                            if (string.IsNullOrWhiteSpace(rawName)) continue;
                            var id = rawName.StartsWith("models/") ? rawName.Substring(7) : rawName;
                            var display = m.TryGetProperty("displayName", out var d) ? d.GetString() : id;
                            var supportsImage = id.Contains("image", StringComparison.OrdinalIgnoreCase)
                                || id.Contains("imagen", StringComparison.OrdinalIgnoreCase)
                                || id.Contains("nano-banana", StringComparison.OrdinalIgnoreCase);
                            list.Add(new ModelItemDto { Id = id, Label = display ?? id, IsImageModel = supportsImage });
                        }
                    }
                    list = list.OrderByDescending(x => x.IsImageModel).ThenBy(x => x.Id).ToList();
                }
                else if (provider.Equals("OpenAI", StringComparison.OrdinalIgnoreCase))
                {
                    using var req = new HttpRequestMessage(HttpMethod.Get, "https://api.openai.com/v1/models");
                    req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
                    using var res = await client.SendAsync(req);
                    var body = await res.Content.ReadAsStringAsync();
                    if (!res.IsSuccessStatusCode)
                        return StatusCode((int)res.StatusCode, new { error = $"خطا در ارتباط با OpenAI: HTTP {(int)res.StatusCode}" });

                    using var doc = JsonDocument.Parse(body);
                    if (doc.RootElement.TryGetProperty("data", out var dataEl))
                    {
                        foreach (var m in dataEl.EnumerateArray())
                        {
                            var id = m.TryGetProperty("id", out var i) ? i.GetString() : null;
                            if (string.IsNullOrWhiteSpace(id)) continue;
                            var isImg = id.Contains("image", StringComparison.OrdinalIgnoreCase) || id.Contains("dall-e", StringComparison.OrdinalIgnoreCase);
                            list.Add(new ModelItemDto { Id = id, Label = id, IsImageModel = isImg });
                        }
                    }
                    list = list.OrderByDescending(x => x.IsImageModel).ThenBy(x => x.Id).ToList();
                }

                return Ok(new
                {
                    provider,
                    count = list.Count,
                    models = list
                });
            }
            catch (Exception ex)
            {
                return StatusCode(502, new { error = $"خطا در دریافت لیست مدل‌ها: {ex.Message}" });
            }
        }

        private void EnsureProviderRows()
        {
            var existing = db.TryOnSettings.ToList();
            var changed = false;
            foreach (var p in SupportedProviders)
            {
                if (!existing.Any(x => x.Provider.Equals(p, StringComparison.OrdinalIgnoreCase)))
                {
                    db.TryOnSettings.Add(new TryOnSetting
                    {
                        Provider = p,
                        Enabled = true,
                        IsActiveProvider = !existing.Any(x => x.IsActiveProvider) && p == "Gemini"
                    });
                    changed = true;
                }
            }
            if (changed) db.SaveChanges();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) db.Dispose();
            base.Dispose(disposing);
        }
    }

    public class FetchModelsRequest
    {
        public string Provider { get; set; }
        public string ApiKey { get; set; }
    }

    public class ModelItemDto
    {
        public string Id { get; set; }
        public string Label { get; set; }
        public bool IsImageModel { get; set; }
    }
}
