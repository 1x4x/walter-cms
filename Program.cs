using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.DataProtection;
using WalterCms;
using WalterCms.Components;

var builder = WebApplication.CreateBuilder(args);
builder.Logging.ClearProviders();
builder.Logging.AddConsole();
builder.Services.AddRazorComponents();
if (builder.Configuration["Cms:KeysDirectory"] is { Length: > 0 } keysDirectory)
{
    builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(
        Path.GetFullPath(keysDirectory, builder.Environment.ContentRootPath)));
}
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>
{
    options.LoginPath = "/walter/login";
    options.Cookie.Name = "Walter.Admin";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.ExpireTimeSpan = TimeSpan.FromHours(4);
});
builder.Services.AddAuthorization();
builder.Services.AddSingleton<CmsStore>();
builder.Services.AddSingleton<SiteTemplates>();

var app = builder.Build();
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapPost("/walter/login", async ([FromForm] string user, [FromForm] string password, HttpContext context) =>
{
    var expectedUser = app.Configuration["Admin:Username"] ?? "walter";
    var expectedPassword = app.Configuration["Admin:Password"] ?? "walter";
    if (!string.Equals(user, expectedUser, StringComparison.Ordinal) ||
        !CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(password)),
            SHA256.HashData(Encoding.UTF8.GetBytes(expectedPassword))))
        return Results.Redirect("/walter/login?error=1");

    var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, expectedUser)],
        CookieAuthenticationDefaults.AuthenticationScheme);
    await context.SignInAsync(new ClaimsPrincipal(identity));
    return Results.Redirect("/walter");
});

app.MapPost("/walter/logout", async ([FromForm] IFormCollection form, HttpContext context) =>
{
    await context.SignOutAsync();
    return Results.Redirect("/walter/login");
}).RequireAuthorization();

app.MapPost("/walter/save", async ([FromForm] IFormCollection form, CmsStore store, SiteTemplates templates,
    ILogger<Program> logger) =>
{
    Guid.TryParse(form["page"], out var pageId);
    var editor = pageId == Guid.Empty ? "/walter" : $"/walter/{pageId}";
    try
    {
        var result = await store.ApplyAsync(form, pageId, templates);
        editor = result == Guid.Empty ? "/walter" : $"/walter/{result}";
        return Results.Redirect($"{editor}?saved=1");
    }
    catch (CmsException ex)
    {
        return Results.Redirect($"{editor}?error={Uri.EscapeDataString(ex.Message)}");
    }
    catch (IOException ex)
    {
        logger.LogError(ex, "Unable to update the CMS data file");
        return Results.Redirect($"{editor}?error=The%20data%20file%20could%20not%20be%20saved.");
    }
}).RequireAuthorization();

app.MapRazorComponents<App>();
app.MapGet("/", (CmsStore store, SiteTemplates templates) => RenderPage("home", store, templates));
app.MapFallback("/{slug:nonfile}", (string slug, CmsStore store, SiteTemplates templates) =>
    RenderPage(slug, store, templates));
app.Run();

static async Task<IResult> RenderPage(string slug, CmsStore store, SiteTemplates templates)
{
    var pages = await store.ReadAsync();
    var page = pages.FirstOrDefault(page => page.Published && page.Slug == slug);
    return page is null ? Results.NotFound("Page not found.") :
        Results.Content(templates.Render(page, pages), "text/html; charset=utf-8");
}


