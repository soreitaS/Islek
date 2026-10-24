using System.ComponentModel.DataAnnotations;
using Islek.Api.Security;
using Islek.Domain.Finance;
using Islek.Domain.Tenancy;
using Islek.Infrastructure.Finance;
using Islek.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Islek.Api.Modules.Finance;

public sealed record TransferRequest([Required] Guid? SourceAccountId, [Required] Guid? TargetAccountId,
    [Required] decimal? Amount, [Required] DateOnly? OperationDate, [StringLength(500)] string? Description = null, decimal CommissionAmount = 0);
public sealed record TransferResponse(Guid Id, string Number, Guid SourceAccountId, string SourceCode, string SourceName,
    Guid TargetAccountId, string TargetCode, string TargetName, string CurrencyCode, decimal Amount, DateOnly OperationDate,
    string Description, Guid CreatedByUserId, string CreatedByName, DateTimeOffset RecordedAt, decimal CommissionAmount, decimal NetAmount, Guid? CommissionExpenseId);

[ApiController]
[Authorize(Policy = "TenantOwner")]
[TenantAccess]
[Route("api/v1/tenants/{tenantId:guid}/account-transfers")]
public sealed class AccountTransfersController(IslekDbContext db, IUserContext user) : ControllerBase
{
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct)
    {
        var transfer = await db.AccountTransfers.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        return transfer is null ? NotFound() : Ok(ToResponse(transfer));
    }
    [HttpPost]
    public async Task<IActionResult> Post(TransferRequest request, CancellationToken ct)
    {
        if (!Guid.TryParseExact(Request.Headers["Idempotency-Key"].ToString(), "D", out var key) || key == Guid.Empty)
            return Problem(statusCode: 400, title: "Idempotency-Key başlığında geçerli bir UUID gereklidir.");
        try {
            var (transfer, replayed) = await new AccountTransferService(db).PostAsync(key, user.UserId!.Value,
                new(request.SourceAccountId!.Value, request.TargetAccountId!.Value, request.Amount!.Value, request.OperationDate!.Value, request.Description, request.CommissionAmount), ct);
            return replayed ? Ok(ToResponse(transfer)) : CreatedAtAction(nameof(Get), new { tenantId = db.CurrentTenantId, id = transfer.Id }, ToResponse(transfer));
        }
        catch (TransferConflictException) { return Problem(statusCode: 409, title: "Bu işlem anahtarı farklı bir transfer için kullanılmış."); }
        catch (InsufficientTransferBalanceException) { return Problem(statusCode: 409, title: "Kaynak hesabın transfer tarihindeki bakiyesi yetersiz.", extensions: new Dictionary<string, object?> { ["code"] = "insufficient_transfer_balance" }); }
        catch (InsufficientCashException) { return Problem(statusCode: 409, title: "Transfer geçmiş bir günün kasa bakiyesini eksiye düşürüyor.", extensions: new Dictionary<string, object?> { ["code"] = "insufficient_cash" }); }
        catch (ArgumentException ex) { return Problem(statusCode: 400, title: ex.Message); }
    }
    private static TransferResponse ToResponse(AccountTransfer x) => new(x.Id, x.Number, x.SourceAccountId, x.SourceCode, x.SourceName,
        x.TargetAccountId, x.TargetCode, x.TargetName, x.CurrencyCode, x.Amount, x.OperationDate, x.Description, x.CreatedByUserId, x.CreatedByName, x.CreatedAtUtc, x.CommissionAmount, x.NetAmount, x.CommissionAmount > 0 ? x.Id : null);
}
