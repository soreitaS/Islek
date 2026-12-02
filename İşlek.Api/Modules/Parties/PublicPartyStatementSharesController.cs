using System.Globalization;
using Islek.Api.Sharing;
using Islek.Infrastructure.Parties;
using Islek.Infrastructure.Sharing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Islek.Api.Modules.Parties;

public sealed record PartyStatementRecipientPage(PublicPartyStatement Statement, int Page);

[AllowAnonymous]
[EnableRateLimiting("public-statement-shares")]
public sealed class PublicPartyStatementSharesController(
    PublicPartyStatementShareReader reader,
    ILogger<PublicPartyStatementSharesController> logger) : Controller
{
    [HttpGet("/e/{token}")]
    public async Task<IActionResult> Open(string token, CancellationToken ct)
    {
        Response.Headers.Vary = "Accept";
        var accepted = Request.GetTypedHeaders().Accept;
        var wantsHtml = accepted.Any(x => x.MediaType.Equals("text/html", StringComparison.OrdinalIgnoreCase) && x.Quality is null or > 0);
        var clientIp = HttpContext.Connection.RemoteIpAddress?.ToString();
        var result = await reader.ResolveWithOutcomeAsync(token, clientIp, ct);
        var maskedPath = ShareTokenMasker.MaskPath(Request.Path.Value);
        if (result.Scope is not { } scope)
        {
            logger.LogInformation("Public share access {ShareKind} {Path} {Outcome} {StatusCode} {ClientIp}",
                "PartyStatement", maskedPath, result.Outcome, StatusCodes.Status404NotFound, clientIp ?? "unknown");
            Response.StatusCode = StatusCodes.Status404NotFound;
            return View("~/Views/Parties/StatementShareUnavailable.cshtml");
        }

        var page = 1;
        if (Request.Query.TryGetValue("page", out var values) && (values.Count != 1 ||
            !int.TryParse(values[0], NumberStyles.None, CultureInfo.InvariantCulture, out page) ||
            page is < 1 or > PublicStatementLimits.MaxPage))
            return PageError(400, $"Sayfa numarası 1–{PublicStatementLimits.MaxPage} arasında olmalıdır.", wantsHtml, pageLink: true);

        try
        {
            var statement = await reader.ReadStatementAsync(scope, page, ct);
            if (statement is null) return PageError(404, "Bu ekstre sayfası bulunamadı.", wantsHtml, pageLink: true);
            logger.LogInformation("Public share access {ShareKind} {Path} {Outcome} {StatusCode} {ClientIp}",
                "PartyStatement", maskedPath, result.Outcome, StatusCodes.Status200OK, clientIp ?? "unknown");
            return wantsHtml ? View("~/Views/Parties/StatementShare.cshtml", new PartyStatementRecipientPage(statement, page)) : Ok(statement);
        }
        catch (PublicStatementLimitException)
        {
            return PageError(422, "Ekstre paylaşım sınırını aşıyor. İşletmeden daha kısa dönemli bir bağlantı isteyin.", wantsHtml);
        }
    }

    private IActionResult PageError(int status, string message, bool wantsHtml, bool pageLink = false)
    {
        if (!wantsHtml) return status == 404 ? NotFound() : Problem(statusCode: status, title: message);
        Response.StatusCode = status;
        ViewData["Message"] = message;
        ViewData["PageLink"] = pageLink;
        return View("~/Views/Parties/StatementShareUnavailable.cshtml");
    }
}
