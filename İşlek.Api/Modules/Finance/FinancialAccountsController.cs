using System.ComponentModel.DataAnnotations;
using Islek.Api.Security;
using Islek.Domain.Finance;
using Islek.Domain.Tenancy;
using Islek.Infrastructure.Finance;
using Islek.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Islek.Api.Modules.Finance;

public sealed record OpenAccountRequest([Required, StringLength(64)] string Code, [Required, StringLength(200)] string Name,
    [Required, EnumDataType(typeof(FinancialAccountKind))] FinancialAccountKind? Kind,
    [Required] DateOnly? OpeningDate, [Required] decimal? OpeningBalance, [StringLength(500)] string? Description = null);

[ApiController]
[Authorize(Policy = "TenantOwner")]
[TenantAccess]
[Route("api/v1/tenants/{tenantId:guid}/financial-accounts")]
public sealed class FinancialAccountsController(IslekDbContext db, IUserContext user) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List([FromQuery, Range(0, int.MaxValue)] int offset = 0,
        [FromQuery, Range(1, 100)] int limit = 50, CancellationToken ct = default) =>
        Ok(await new FinancialAccountService(db).ListAsync(offset, limit, ct));
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, [FromQuery, Range(0, int.MaxValue)] int offset = 0, [FromQuery, Range(1, 100)] int limit = 50, CancellationToken ct = default)
    {
        var result = await new FinancialAccountService(db).GetAsync(id, ct, offset, limit);
        return result is null ? NotFound() : Ok(result);
    }
    [HttpPost]
    public async Task<IActionResult> Open(OpenAccountRequest request, CancellationToken ct)
    {
        if (!Guid.TryParseExact(Request.Headers["Idempotency-Key"].ToString(), "D", out var key) || key == Guid.Empty)
            return Problem(statusCode: 400, title: "Idempotency-Key başlığında geçerli bir UUID gereklidir.");
        try
        {
            var service = new FinancialAccountService(db);
            var (id, replayed) = await service.OpenAsync(key, user.UserId!.Value,
                new(request.Code, request.Name, request.Kind!.Value, request.OpeningDate!.Value, request.OpeningBalance!.Value, request.Description), ct);
            var result = await service.GetAsync(id, ct);
            return replayed ? Ok(result) : CreatedAtAction(nameof(Get), new { tenantId = db.CurrentTenantId, id }, result);
        }
        catch (AccountConflictException) { return Problem(statusCode: 409, title: "Bu işlem anahtarı farklı bir hesap açılışı için kullanılmış."); }
        catch (AccountCodeExistsException) { return Problem(statusCode: 409, title: "Bu hesap kodu zaten kullanılıyor. Farklı bir kod girin.", extensions: new Dictionary<string, object?> { ["code"] = "account_code_exists" }); }
        catch (ArgumentException ex) { return Problem(statusCode: 400, title: ex.Message); }
    }
}
