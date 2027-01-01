using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using System.Text.Encodings.Web;
using System.Text.Unicode;
using System.Threading.RateLimiting;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;
using Satino.DataLayer;
using Satino.SatinoUtilities;

var builder = WebApplication.CreateBuilder(args);

// Legacy code creates "new SatinoContext()" everywhere, so the connection string is static.
SatinoContext.ConnectionString = builder.Configuration.GetConnectionString("SatinoContext");
PaymentOptions.Current = builder.Configuration.GetSection("Payment").Get<PaymentOptions>() ?? new PaymentOptions();
SmsService.Options = builder.Configuration.GetSection("SmsIr").Get<SmsIrOptions>() ?? new SmsIrOptions();
builder.Services.AddHttpClient("TryOn", client => client.Timeout = TimeSpan.FromSeconds(90));

// Ensure the database-backed Virtual Try-On settings table exists (safe idempotent DDL).
try
{
    using var initDb = new SatinoContext();
    var conn = initDb.Database.GetDbConnection();
    conn.Open();
    using var cmd = conn.CreateCommand();
    cmd.CommandText = @"
IF OBJECT_ID(N'dbo.TryOnSettings', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.TryOnSettings (
        Id INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        Enabled BIT NOT NULL DEFAULT 1,
        IsActiveProvider BIT NOT NULL DEFAULT 0,
        Provider NVARCHAR(40) NOT NULL DEFAULT N'Gemini',
        ApiKey NVARCHAR(500) NOT NULL DEFAULT N'',
        Model NVARCHAR(160) NOT NULL DEFAULT N'',
        CustomEndpoint NVARCHAR(500) NOT NULL DEFAULT N'',
        PromptTemplate NVARCHAR(1500) NOT NULL DEFAULT N'Create a realistic studio fashion photograph showing the exact person from the first image wearing the scarf/shawl/product from the second image ({productName}{colorPart}). Preserve the person''s face, expression, skin tone, and lighting naturally. Wrap the fabric realistically around the head and shoulders. Do not add text, logos, or watermarks.',
        UpdatedAt DATETIME NOT NULL DEFAULT GETDATE()
    );
END
ELSE IF COL_LENGTH(N'dbo.TryOnSettings', N'IsActiveProvider') IS NULL
BEGIN
    ALTER TABLE dbo.TryOnSettings ADD IsActiveProvider BIT NOT NULL DEFAULT 0;
END";
    cmd.ExecuteNonQuery();

    using var cmd2 = conn.CreateCommand();
    cmd2.CommandText = @"
IF EXISTS (SELECT 1 FROM dbo.TryOnSettings) AND NOT EXISTS (SELECT 1 FROM dbo.TryOnSettings WHERE IsActiveProvider = 1)
BEGIN
    UPDATE TOP (1) dbo.TryOnSettings SET IsActiveProvider = 1;
END";
    cmd2.ExecuteNonQuery();
}
catch (Exception ex)
{
    Console.WriteLine($"[TryOnSettings init warning] {ex.Message}");
}

// "Database:AutoApplySchema": true updates the database when the site starts; back up first.
// Update-Database starts this file too, and only needs to know what an older database already has.
try
{
    if (builder.Configuration.GetValue<bool>("Database:AutoApplySchema")) DatabaseUpdate.Run();
    else if (EF.IsDesignTime)
    {
        using var db = new SatinoContext();
        DatabaseUpdate.MarkExisting(db);
    }
}
catch (Exception ex)
{
    Console.WriteLine($"[Database update failed] {ex.Message}");
}

// Local development only: "dotnet run -- --seed-demo" fills an empty database with demo data and exits.
if (args.Contains("--seed-demo"))
{
    Satino.DataLayer.DemoData.DemoDataSeeder.Run();
    return;
}

builder.Services.AddDbContext<SatinoContext>(o => o.UseSqlServer(SatinoContext.ConnectionString));

builder.Services
    .AddControllersWithViews()
    .AddNewtonsoftJson(o =>
    {
        // Same JSON shape as MVC5 / Web API 2: PascalCase property names, loops ignored.
        o.SerializerSettings.ContractResolver = new DefaultContractResolver();
        o.SerializerSettings.ReferenceLoopHandling = ReferenceLoopHandling.Ignore;
    });

// MVC5 emitted Persian text as-is; ASP.NET Core would entity-encode every non-Latin character.
builder.Services.AddWebEncoders(o => o.TextEncoderSettings = new TextEncoderSettings(UnicodeRanges.All));

builder.Services.AddMemoryCache();
builder.Services.AddSingleton<ThemeStore>();
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(o =>
{
    o.IdleTimeout = SessionStore.IdleTimeout;
    o.Cookie.HttpOnly = true;
    o.Cookie.IsEssential = true;
});

// Replaces <authentication mode="Forms"> + the custom RoleProvider.
builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.Cookie.Name = "myshop";
        o.Cookie.HttpOnly = true;
        o.LoginPath = "/User/login";
        o.AccessDeniedPath = "/User/login";
        o.ExpireTimeSpan = TimeSpan.FromMinutes(43200);
        o.SlidingExpiration = true;
        o.Events.OnRedirectToLogin = o.Events.OnRedirectToAccessDenied = context =>
        {
            context.Response.Redirect(context.Request.Path.StartsWithSegments("/Admin")
                ? context.Request.PathBase + "/Admin/Login"
                // A form post cannot be opened again after signing in.
                : HttpMethods.IsGet(context.Request.Method) ? context.RedirectUri : context.Request.PathBase + "/User/login");
            return Task.CompletedTask;
        };
    });
builder.Services.AddScoped<IClaimsTransformation, DatabaseRoleClaimsTransformation>();
builder.Services.AddAuthorization();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("admin-login", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "local",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }));
});

var app = builder.Build();

WebImage.WebRootPath = app.Environment.WebRootPath;

if (app.Environment.IsDevelopment())
{
    app.UseDeveloperExceptionPage();
}
else
{
    app.UseExceptionHandler("/Home/Error");
}

app.UseStaticFiles();
// Only for pages people open: a missing image or an API call keeps its short answer.
app.UseWhen(context => context.Request.Headers.Accept.ToString().Contains("text/html") && !context.Request.Path.StartsWithSegments("/api"),
    pages => pages.UseStatusCodePagesWithReExecute("/Home/Status/{0}"));
app.UseRouting();
app.UseRateLimiter();
app.UseSession();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers(); // attribute-routed API controllers (api/...)
// The catalog pages before the product editor: old bookmarks open the page that took their place.
app.MapGet("/Admin/{old:regex(^(ProductVariants|Galleries|FarbicTypeProducts|FarbicTypes|Colors|GroupProducts|Monasebats|MonasebatProducts)$)}/{action?}/{id:int?}",
    (string old, string action, int? id, int? productId) =>
    {
        var name = old.ToLowerInvariant();
        var product = name == "productvariants" ? productId : name == "galleries" && string.Equals(action, "Index", StringComparison.OrdinalIgnoreCase) ? id : null;
        return Results.Redirect(product != null ? $"/Admin/Products/Edit/{product}#{(name == "galleries" ? "images" : "variants")}" : name switch
        {
            "farbictypes" => "/Admin/CatalogLists/Attributes",
            "colors" => "/Admin/CatalogLists/Attributes?tab=color",
            "groupproducts" => "/Admin/CatalogLists/Categories",
            "monasebats" or "monasebatproducts" => "/Admin/CatalogLists/Categories?tab=occasion",
            _ => "/Admin/Products/Index"
        });
    });
app.MapAreaControllerRoute(
    name: "Admin_default",
    areaName: "Admin",
    pattern: "Admin/{controller=Default}/{action=Index}/{id?}");
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();
