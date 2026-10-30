using System.ComponentModel.DataAnnotations;
using Islek.Api.Security;
using Islek.Domain.Tenancy;
using Islek.Infrastructure.Finance;
using Islek.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Islek.Api.Modules.Finance;

public sealed record CashCountRequest([Required] DateOnly? OperationDate, [Required] decimal? CountedAmount,
    [StringLength(500)] string? Reason, [Required, StringLength(64, MinimumLength = 64)] string MovementRevision, [Required, Range(0, int.MaxValue)] int? ExpectedCountRevision);

[ApiController]
[TenantAccess]
[Authorize(Policy = "TenantOwner")]
[Route("api/v1/tenants/{tenantId:guid}/financial-accounts/{accountId:guid}/cash-counts")]
public sealed class CashCountsController(IslekDbContext db, IUserContext user, TimeProvider clock) : ControllerBase
{
    [HttpGet("preview")]
    public async Task<IActionResult> Preview(Guid accountId, [FromQuery, Required] DateOnly? date, CancellationToken ct)
    {
        try {
            var result = await new CashCountService(db, clock).PreviewAsync(accountId, date!.Value, ct);
            return result is null ? NotFound() : Ok(result);
        } catch (ArgumentException ex) { return Problem(statusCode: 400, title: ex.Message); }
    }
    [HttpGet]
    public async Task<IActionResult> History(Guid accountId, [FromQuery, Range(0, int.MaxValue)] int offset = 0,
        [FromQuery, Range(1,100)] int limit = 25, CancellationToken ct = default)
    {
        try {
            var result = await new CashCountService(db, clock).HistoryAsync(accountId, offset, limit, ct);
            return result is null ? NotFound() : Ok(result);
        } catch (ArgumentException ex) { return Problem(statusCode: 400, title: ex.Message); }
    }
    [HttpPost]
    public async Task<IActionResult> Post(Guid accountId, CashCountRequest request, CancellationToken ct)
    {
        if (!Guid.TryParseExact(Request.Headers["Idempotency-Key"].ToString(), "D", out var key) || key == Guid.Empty)
            return Problem(statusCode: 400, title: "Idempotency-Key başlığında geçerli bir UUID gereklidir.");
        try {
            var result = await new CashCountService(db, clock).PostAsync(accountId, key, user.UserId!.Value,
                new(request.OperationDate!.Value, request.CountedAmount!.Value, request.Reason, request.MovementRevision, request.ExpectedCountRevision!.Value), ct);
            if (result is null) return NotFound();
            var body = CashCountService.Response(result.Value.Count);
            return result.Value.Replayed ? Ok(body) : StatusCode(201, body);
        }
        catch (CashCountChangedException) { return Problem(statusCode: 409, title: "Kasa hareketleri veya son sayım değişti. Güncel durumu yeniden yükleyip kontrol edin.", extensions: new Dictionary<string, object?> { ["code"] = "cash_count_changed" }); }
        catch (CashCountConflictException) { return Problem(statusCode: 409, title: "Bu işlem anahtarı farklı bir kasa sayımı için kullanılmış.", extensions: new Dictionary<string, object?> { ["code"] = "cash_count_conflict" }); }
        catch (ArgumentException ex) { return Problem(statusCode: 400, title: ex.Message); }
    }
}
