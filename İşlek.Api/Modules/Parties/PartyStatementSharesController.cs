using System.ComponentModel.DataAnnotations;
using Islek.Api.Security;
using Islek.Api.Sharing;
using Islek.Domain.Parties;
using Islek.Domain.Tenancy;
using Islek.Infrastructure.Parties;
using Islek.Infrastructure.Persistence;
using Islek.Infrastructure.Sharing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Islek.Api.Modules.Parties;

public sealed record CreatePartyStatementShareRequest([Required] DateOnly? From, [Required] DateOnly? To, [Required] int? Days);

[ApiController]
[Authorize(Policy = "TenantOwner")]
[TenantAccess]
[Route("api/v1/tenants/{tenantId:guid}/parties/{partyId:guid}/statement-shares")]
public sealed class PartyStatementSharesController(IslekDbContext db, IUserContext user, PartyStatementShareService shares,
    TimeProvider clock, SaleShareUrls urls) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(Guid partyId, [FromQuery, Range(0, int.MaxValue)] int offset = 0,
        [FromQuery, Range(1, 100)] int limit = 50, CancellationToken ct = default)
    {
        if (!await shares.CanShareAsync(partyId, ct)) return NotFound();
        var links = await db.PartyStatementShareLinks.AsNoTracking().Where(x => x.PartyId == partyId)
            .OrderByDescending(x => x.CreatedAtUtc).ThenBy(x => x.Id).Skip(offset).Take(limit + 1).ToListAsync(ct);
        var now = clock.GetUtcNow();
        return Ok(new { Offset = offset, Limit = limit, HasMore = links.Count > limit, urls.PublicBaseConfigured,
            Entries = links.Take(limit).Select(x => Describe(x, now)) });
    }

    [HttpPost]
    public async Task<IActionResult> Create(Guid partyId, CreatePartyStatementShareRequest request, CancellationToken ct)
    {
        if (!Guid.TryParseExact(Request.Headers["Idempotency-Key"].ToString(), "D", out var key) || key == Guid.Empty)
            return Problem(statusCode: 400, title: "Geçerli bir Idempotency-Key gereklidir.");
        try
        {
            var created = await shares.CreateAsync(partyId, key, user.UserId!.Value, request.From!.Value, request.To!.Value, request.Days!.Value, ct);
            if (created is not { } result) return NotFound();
            var path = result.Token is { } token ? "/e/" + token : null;
            var url = path is not null && urls.PublicBase is { } origin ? origin.AbsoluteUri.TrimEnd('/') + path : null;
            var response = new { Link = Describe(result.Link, clock.GetUtcNow()), Path = path, Url = url };
            return result.Token is null ? Ok(response) : CreatedAtAction(nameof(List), new { tenantId = db.CurrentTenantId, partyId }, response);
        }
        catch (PartyStatementShareConflictException)
        {
            return Problem(statusCode: 409, title: "Bu işlem anahtarı farklı bir paylaşım için kullanılmış.");
        }
        catch (PublicStatementLimitException ex)
        {
            return Problem(statusCode: 422, title: ex.Message);
        }
        catch (ArgumentException ex)
        {
            return Problem(statusCode: 400, title: ex.Message);
        }
    }

    [HttpGet("{id:guid}/access-logs")]
    public async Task<IActionResult> AccessLogs(Guid partyId, Guid id, [FromQuery, Range(0, int.MaxValue)] int offset = 0,
        [FromQuery, Range(1, 100)] int limit = 50, CancellationToken ct = default)
    {
        if (!await db.PartyStatementShareLinks.AsNoTracking().AnyAsync(x => x.Id == id && x.PartyId == partyId, ct))
            return NotFound();
        var logs = await db.PartyStatementShareAccessLogs.AsNoTracking().Where(x => x.ShareLinkId == id)
            .OrderByDescending(x => x.AccessedAtUtc).ThenBy(x => x.Id).Skip(offset).Take(limit + 1).ToListAsync(ct);
        return Ok(new
        {
            Offset = offset,
            Limit = limit,
            HasMore = logs.Count > limit,
            Entries = logs.Take(limit).Select(x => new { x.Id, x.AccessedAtUtc, x.Outcome, x.ClientIp })
        });
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Revoke(Guid partyId, Guid id, CancellationToken ct) =>
        await shares.RevokeAsync(partyId, id, ct) ? NoContent() : NotFound();

    private static object Describe(PartyStatementShareLink link, DateTimeOffset now) => new
    {
        link.Id, link.From, link.To, link.ValidForDays, link.CreatedAtUtc, link.CreatedByUserId, link.ExpiresAtUtc, link.RevokedAtUtc,
        Status = link.RevokedAtUtc is not null ? "Revoked" : link.ExpiresAtUtc <= now ? "Expired" : "Active"
    };
}
