using Islek.Api.Sharing;
using Islek.Infrastructure.Sharing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Islek.Api.Modules.Sales;

[AllowAnonymous]
[EnableRateLimiting("public-shares")]
public sealed class PublicSaleSharesController(
    PublicSaleShareReader reader,
    ILogger<PublicSaleSharesController> logger) : Controller
{
    [HttpGet("/s/{token}")]
    public async Task<IActionResult> Open(string token, CancellationToken ct)
    {
        var clientIp = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        var maskedPath = ShareTokenMasker.MaskPath(Request.Path.Value);
        var shared = await reader.ReadAsync(token, ct);
        if (shared is null)
        {
            logger.LogInformation("Public share access {ShareKind} {Path} {Outcome} {StatusCode} {ClientIp}",
                "SaleSummary", maskedPath, "Denied", StatusCodes.Status404NotFound, clientIp);
            Response.StatusCode = 404;
            return View("~/Views/Sales/ShareUnavailable.cshtml");
        }
        logger.LogInformation("Public share access {ShareKind} {Path} {Outcome} {StatusCode} {ClientIp}",
            "SaleSummary", maskedPath, "Granted", StatusCodes.Status200OK, clientIp);
        ViewData["PublicShare"] = true;
        ViewData["ShareExpires"] = TimeZoneInfo.ConvertTime(shared.ExpiresAtUtc, TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul")).ToString("dd.MM.yyyy HH:mm");
        return View("~/Views/Sales/Summary.cshtml", shared.Summary);
    }
}
