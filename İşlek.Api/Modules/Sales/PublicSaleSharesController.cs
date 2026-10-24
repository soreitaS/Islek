using Islek.Infrastructure.Sharing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Islek.Api.Modules.Sales;

[AllowAnonymous]
[EnableRateLimiting("public-shares")]
public sealed class PublicSaleSharesController(PublicSaleShareReader reader) : Controller
{
    [HttpGet("/s/{token}")]
    public async Task<IActionResult> Open(string token, CancellationToken ct)
    {
        Response.Headers["Referrer-Policy"] = "no-referrer";
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow, noarchive";
        var shared = await reader.ReadAsync(token, ct);
        if (shared is null) { Response.StatusCode = 404; return View("~/Views/Sales/ShareUnavailable.cshtml"); }
        ViewData["PublicShare"] = true;
        ViewData["ShareExpires"] = TimeZoneInfo.ConvertTime(shared.ExpiresAtUtc, TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul")).ToString("dd.MM.yyyy HH:mm");
        return View("~/Views/Sales/Summary.cshtml", shared.Summary);
    }
}
