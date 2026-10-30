using Islek.Infrastructure.Finance;
using System.ComponentModel.DataAnnotations;
using Islek.Api.Security;
using Islek.Domain.Payments;
using Islek.Domain.Tenancy;
using Islek.Infrastructure.Refunds;
using Islek.Domain.Refunds;
using Islek.Infrastructure.Sales;
using Islek.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Islek.Api.Modules.Refunds;

public sealed record SaleRefundRequest([Required] decimal? Amount, [Required, EnumDataType(typeof(PaymentMethod))] PaymentMethod? Method,
    [Required] DateOnly? OperationDate, [StringLength(200)] string? Reference = null, Guid? AccountId = null);
public sealed record SaleRefundResponse(Guid Id, string Number, Guid SaleId, string SaleNumber, Guid CustomerId, string CustomerName,
    decimal Amount, PaymentMethod Method, DateOnly OperationDate, string? Reference, Guid CreatedByUserId, DateTimeOffset CreatedAtUtc, Guid? AccountId, string? AccountCode, string? AccountName);

[ApiController]
[Authorize(Policy = "SalesAccess")]
[TenantAccess]
[Route("api/v1/tenants/{tenantId:guid}/sales/{saleId:guid}/refunds")]
public sealed class SaleRefundsController(IslekDbContext db, IUserContext user, VerifiedTenantContext tenant) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(Guid saleId, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
        var sale = await SalesVisibility.Query(db, tenant, user).SingleOrDefaultAsync(x => x.Id == saleId, ct);
        if (sale is null) return NotFound();
        var refunds = await db.SaleRefunds.AsNoTracking().Where(x => x.SaleId == saleId)
            .OrderByDescending(x => x.OperationDate).ThenByDescending(x => x.CreatedAtUtc).ToListAsync(ct);
        var settlement = await SaleSettlementQuery.Read(db, [saleId]).SingleAsync(ct);
        var minimumRefundDate = await SaleRefundService.MinimumDateAsync(db, saleId, sale.OperationDate, ct);
        await transaction.CommitAsync(ct);
        return Ok(new { SaleId = saleId, settlement.TotalAmount, settlement.PaidAmount, settlement.RemainingAmount, settlement.ReturnedAmount, settlement.AdjustedTotalAmount, settlement.RefundDueAmount, settlement.RefundedAmount, settlement.NetPaidAmount, MinimumRefundDate = minimumRefundDate, Refunds = refunds.Select(ToResponse) });
    }
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid saleId, Guid id, CancellationToken ct)
    {
        if (!await SalesVisibility.Query(db, tenant, user).AnyAsync(x => x.Id == saleId, ct)) return NotFound();
        var refund = await db.SaleRefunds.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.SaleId == saleId, ct);
        return refund is null ? NotFound() : Ok(ToResponse(refund));
    }
    [HttpPost]
    [Authorize(Policy = "SalesRefund")]
    public async Task<IActionResult> Post(Guid saleId, SaleRefundRequest request, CancellationToken ct)
    {
        if (!Guid.TryParseExact(Request.Headers["Idempotency-Key"].ToString(), "D", out var key) || key == Guid.Empty)
            return Problem(statusCode: 400, title: "Idempotency-Key başlığında geçerli bir UUID gereklidir.");
        try
        {
            var (refund, replayed) = await new SaleRefundService(db).PostAsync(saleId, key, user.UserId!.Value,
                new(request.Amount!.Value, request.Method!.Value, request.OperationDate!.Value, request.Reference, request.AccountId), ct);
            return replayed ? Ok(ToResponse(refund)) : CreatedAtAction(nameof(Get), new { tenantId = db.CurrentTenantId, saleId, id = refund.Id }, ToResponse(refund));
        }
        catch (RefundSaleNotFoundException) { return NotFound(); }
        catch (RefundConflictException) { return Problem(statusCode: 409, title: "Bu işlem anahtarı farklı bir geri ödeme için kullanılmış."); }
        catch (RefundExceedsDueException) { return Problem(statusCode: 409, title: "Geri ödeme satışın geri ödenecek tutarını aşıyor. Güncel geri ödenecek tutarı kontrol edin.", extensions: new Dictionary<string, object?> { ["code"] = "refund_exceeds_due" }); }
        catch (AccountRequiredException) { return Problem(statusCode: 400, title: "Bir hesap seçin. Eski bir isteği doğruluyorsanız formu kapatıp yeniden açın.", extensions: new Dictionary<string, object?> { ["code"] = "account_required" }); }
        catch (InsufficientCashException) { return Problem(statusCode: 409, title: "Nakit kasanın bakiyesi bu ödeme için yetersiz. Geçmiş tarihli işlem kasanın dönem sonu bakiyesini de eksiye düşüremez.", extensions: new Dictionary<string, object?> { ["code"] = "insufficient_cash" }); }
        catch (ArgumentException ex) { return Problem(statusCode: 400, title: ex.Message); }
    }
    public static SaleRefundResponse ToResponse(SaleRefund refund) => new(refund.Id, refund.Number, refund.SaleId,
        refund.SaleNumber, refund.CustomerId, refund.CustomerName, refund.Amount, refund.Method, refund.OperationDate,
        refund.Reference, refund.CreatedByUserId, refund.CreatedAtUtc, refund.AccountId, refund.AccountCode, refund.AccountName);
}
