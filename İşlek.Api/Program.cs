using System.Text.Json.Serialization;
using Islek.Infrastructure;
using Islek.Api.Configuration;
using Islek.Api.Security;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;

// Explicit deployment helper: does not start the app or open its database.
if (args is ["--install-browser"])
    return Microsoft.Playwright.Program.Main(["install", "--with-deps", "chromium"]);

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddLocalDatabaseFallback(builder.Environment);
builder.Services.AddControllersWithViews(options =>
    {
        options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
        options.Filters.Add(new ResponseCacheAttribute { NoStore = true, Location = ResponseCacheLocation.None });
    })
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));
        options.JsonSerializerOptions.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow;
    });
builder.Services.AddScoped<Islek.Api.Sharing.SaleSummaryFiles>();
builder.Services.AddScoped<Islek.Infrastructure.Sharing.SaleShareTokens>();
builder.Services.AddScoped<Islek.Infrastructure.Sharing.PublicSaleShareReader>();
builder.Services.AddScoped<Islek.Api.Sharing.SaleShareUrls>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<DatabaseExceptionHandler>();
builder.Services.AddIslekSecurity(builder.Environment, builder.Configuration);
builder.Services.AddIslekHosting(builder.Configuration);
builder.Services.AddHealthChecks();
builder.Services.AddIslekPersistence(builder.Configuration);

var app = builder.Build();
app.UseExceptionHandler();
app.UseForwardedHeaders();
if (!app.Environment.IsDevelopment()) app.UseHsts();
if (app.Environment.IsDevelopment())
    app.MapOpenApi().AllowAnonymous();

app.UseHttpsRedirection();
app.Use(async (context, next) =>
{
    // The root application needs WASM. API and public customer documents do not.
    var documentOnly = context.Request.Path.StartsWithSegments("/api") || context.Request.Path.StartsWithSegments("/s") || context.Request.Path.StartsWithSegments("/health");
    var scriptSource = documentOnly ? "'self'" : "'self' 'wasm-unsafe-eval'";
    context.Response.Headers.ContentSecurityPolicy = $"default-src 'self'; script-src {scriptSource}; style-src 'self'; img-src 'self' data:; connect-src 'self'; font-src 'self'; object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'";
    context.Response.Headers.XContentTypeOptions = "nosniff";
    context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    await next(context);
});
app.UseDefaultFiles();
app.UseBlazorFrameworkFiles();
app.UseStaticFiles();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseMiddleware<TenantResolutionMiddleware>();
app.UseAuthorization();
app.MapControllers();
// Keep old bookmarks local and retain deep-link query strings.
app.MapGet("/ui/{**path}", (HttpContext context, string? path) =>
    Results.LocalRedirect("/" + (path ?? "").TrimStart('/', '\\') + context.Request.QueryString, preserveMethod: true)).AllowAnonymous();
// An unknown API/customer/health URL must never return the SPA shell.
app.MapFallback("/api/{**path}", () => Results.NotFound()).AllowAnonymous();
app.MapFallback("/s/{**path}", () => Results.NotFound()).AllowAnonymous();
app.MapFallback("/health/{**path}", () => Results.NotFound()).AllowAnonymous();
app.MapFallbackToFile("index.html").AllowAnonymous();
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") }).AllowAnonymous();
app.Run();
return 0;

public partial class Program;
