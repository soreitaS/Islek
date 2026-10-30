using System.ComponentModel.DataAnnotations;
using Islek.Api.Security;
using Islek.Domain.Parties;
using Islek.Domain.Tenancy;
using Islek.Infrastructure.Parties;
using Islek.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace Islek.Api.Modules.Parties;

public sealed record PartyOpeningRequest([Required, EnumDataType(typeof(PartyBalanceSide))] PartyBalanceSide? Side, [Required] decimal? Balance,
    [Required] DateOnly? OperationDate, [Required, Range(0,int.MaxValue)] int? ExpectedRevision, [Required, StringLength(500)] string Reason);
[ApiController]
[TenantAccess]
[Authorize(Policy = "TenantOwner")]
[Route("api/v1/tenants/{tenantId:guid}/parties/{partyId:guid}/opening-balances")]
public sealed class PartyOpeningsController(IslekDbContext db, IUserContext user, TimeProvider clock) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(Guid partyId, [FromQuery, Range(0,int.MaxValue)] int offset = 0, [FromQuery, Range(1,100)] int limit = 25, CancellationToken ct = default)
    {
        try { var result = await new PartyOpeningService(db, clock).ReadAsync(partyId, offset, limit, ct); return result is null ? NotFound() : Ok(result); }
        catch (ArgumentException ex) { return Problem(statusCode: 400, title: ex.Message); }
    }
    [HttpPost]
    public async Task<IActionResult> Post(Guid partyId, PartyOpeningRequest request, CancellationToken ct)
    {
        if (!Guid.TryParseExact(Request.Headers["Idempotency-Key"].ToString(), "D", out var key) || key == Guid.Empty) return Problem(statusCode: 400, title: "Idempotency-Key başlığında geçerli bir UUID gereklidir.");
        try {
            var result = await new PartyOpeningService(db, clock).PostAsync(partyId, key, user.UserId!.Value,
                new(request.Side!.Value, request.Balance!.Value, request.OperationDate!.Value, request.ExpectedRevision!.Value, request.Reason), ct);
            if (result is null) return NotFound(); var body = PartyOpeningService.Response(result.Value.Entry);
            return result.Value.Replayed ? Ok(body) : StatusCode(201, body);
        }
        catch (PartyOpeningChangedException) { return Problem(statusCode: 409, title: "Devir başka bir oturumda değişti. Güncel kaydı kontrol edin.", extensions: new Dictionary<string, object?> { ["code"] = "party_opening_changed" }); }
        catch (PartyOpeningConflictException) { return Problem(statusCode: 409, title: "Bu işlem anahtarı farklı bir devir için kullanılmış.", extensions: new Dictionary<string, object?> { ["code"] = "party_opening_conflict" }); }
        catch (ArgumentException ex) { return Problem(statusCode: 400, title: ex.Message); }
    }
}
