using System.ComponentModel.DataAnnotations;
using Islek.Api.Security;
using Islek.Api.Sharing;
using Islek.Domain.Tenancy;
using Islek.Infrastructure.Persistence;
using Islek.Infrastructure.Sharing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Islek.Api.Modules.Sales;

public sealed record CreateSaleShareRequest([Required] int? Days);
[ApiController]
[Authorize(Policy = "TenantOwner")]
[TenantAccess]
[Route("api/v1/tenants/{tenantId:guid}/sales/{saleId:guid}/shares")]
public sealed class SaleSharesController(IslekDbContext db, IUserContext user, SaleShareTokens tokens, SaleShareUrls urls, TimeProvider clock) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(Guid saleId, [FromQuery, Range(0, int.MaxValue)] int offset = 0, [FromQuery, Range(1, 100)] int limit = 50, CancellationToken ct = default)
    {
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
        if (!await db.Sales.AnyAsync(x => x.Id == saleId, ct)) return NotFound();
        var query = db.SaleShareLinks.AsNoTracking().Where(x => x.SaleId == saleId);
        var count = await query.CountAsync(ct);
        var links = await query.OrderByDescending(x => x.CreatedAtUtc).ThenBy(x => x.Id).Skip(offset).Take(limit).ToListAsync(ct);
        await tx.CommitAsync(ct);
        return Ok(new { TotalCount = count, Offset = offset, Limit = limit, HasMore = (long)offset + links.Count < count, urls.PublicBaseConfigured, Entries = links.Select(urls.Response) });
    }
    [HttpPost]
    public async Task<IActionResult> Create(Guid saleId, CreateSaleShareRequest request, CancellationToken ct)
    {
        if (!Guid.TryParseExact(Request.Headers["Idempotency-Key"].ToString(), "D", out var key) || key == Guid.Empty) return Problem(statusCode: 400, title: "Geçerli bir Idempotency-Key gereklidir.");
        try {
            var (link, replayed) = await new SaleShareService(db, tokens, clock).CreateAsync(saleId, key, user.UserId!.Value, request.Days!.Value, ct);
            var response = new { urls.PublicBaseConfigured, Link = urls.Response(link) };
            return replayed ? Ok(response) : CreatedAtAction(nameof(List), new { tenantId = db.CurrentTenantId, saleId }, response);
        }
        catch (ShareSaleNotFoundException) { return NotFound(); }
        catch (SaleShareConflictException) { return Problem(statusCode: 409, title: "Bu işlem anahtarı farklı bir paylaşım için kullanılmış."); }
        catch (ArgumentException ex) { return Problem(statusCode: 400, title: ex.Message); }
    }
    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Revoke(Guid saleId, Guid id, CancellationToken ct) =>
        await new SaleShareService(db, tokens, clock).RevokeAsync(saleId, id, ct) ? NoContent() : NotFound();
}
