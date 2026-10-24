using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Islek.Api.Security;
using Islek.Domain.Tenancy;
using Islek.Infrastructure.Persistence;
using Islek.Infrastructure.Sales;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Islek.Api.Modules.Sales;

public sealed record SaleDueDateRequest([property: JsonRequired] DateOnly? DueDate, [Required, Range(0, int.MaxValue)] int? ExpectedRevision,
    [Required, StringLength(500)] string Reason);

[ApiController]
[Authorize(Policy = "TenantOwner")]
[TenantAccess]
[Route("api/v1/tenants/{tenantId:guid}/sales/{saleId:guid}/due-date")]
public sealed class SaleDueDatesController(IslekDbContext db, IUserContext user) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(Guid saleId, CancellationToken ct) {
        var result = await new SaleDueDateService(db).ReadAsync(saleId, ct);
        return result is null ? NotFound() : Ok(result);
    }
    [HttpPost]
    public async Task<IActionResult> Post(Guid saleId, SaleDueDateRequest request, CancellationToken ct) {
        if (!Guid.TryParseExact(Request.Headers["Idempotency-Key"].ToString(), "D", out var key) || key == Guid.Empty)
            return Problem(statusCode: 400, title: "Idempotency-Key başlığında geçerli bir UUID gereklidir.");
        try {
            var (change, replayed) = await new SaleDueDateService(db).PostAsync(saleId, key, user.UserId!.Value,
                new(request.DueDate, request.ExpectedRevision!.Value, request.Reason), ct);
            var result = new DueDateHistoryEntry(change.Id, change.Revision, change.PreviousDueDate, change.DueDate,
                change.Reason, change.CreatedByUserId, change.CreatedByName, change.CreatedAtUtc);
            return StatusCode(replayed ? 200 : 201, result);
        }
        catch (KeyNotFoundException) { return NotFound(); }
        catch (SaleDueDateConflictException) { return Problem(statusCode: 409, title: "İşlem anahtarı farklı bir vade değişikliği için kullanılmış."); }
        catch (SaleDueDateStaleException) { return Problem(statusCode: 409, title: "Vade başka bir oturumda değişti. Güncel bilgiyi kontrol edip tekrar kaydedin.", extensions: new Dictionary<string, object?> { ["code"] = "due_date_changed" }); }
        catch (ArgumentException ex) { return Problem(statusCode: 400, title: ex.Message); }
    }
}
