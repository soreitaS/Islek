using Islek.Infrastructure.Finance;
using System.ComponentModel.DataAnnotations;
using Islek.Api.Security;
using Islek.Domain.Payments;
using Islek.Domain.Tenancy;
using Islek.Infrastructure.Payments;
using Islek.Infrastructure.Sales;
using Islek.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Islek.Api.Modules.Payments;

public sealed record SalePaymentRequest([Required] decimal? Amount, [Required, EnumDataType(typeof(PaymentMethod))] PaymentMethod? Method,
    [Required] DateOnly? OperationDate, [StringLength(200)] string? Reference = null, Guid? AccountId = null);
public sealed record SalePaymentResponse(Guid Id, string Number, Guid SaleId, string SaleNumber, Guid CustomerId, string CustomerName,
    decimal Amount, PaymentMethod Method, DateOnly OperationDate, string? Reference, Guid CreatedByUserId, DateTimeOffset CreatedAtUtc, Guid? AccountId, string? AccountCode, string? AccountName, Guid? CollectionId = null);

[ApiController]
[Authorize(Policy = "SalesAccess")]
[TenantAccess]
[Route("api/v1/tenants/{tenantId:guid}/sales/{saleId:guid}/payments")]
public sealed class SalePaymentsController(IslekDbContext db, IUserContext user, VerifiedTenantContext tenant) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(Guid saleId, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
        var sale = await SalesVisibility.Query(db, tenant, user).SingleOrDefaultAsync(x => x.Id == saleId, ct);
        if (sale is null) return NotFound();
        var payments = await db.SalePayments.AsNoTracking().Where(x => x.SaleId == saleId)
            .OrderByDescending(x => x.OperationDate).ThenByDescending(x => x.CreatedAtUtc).ToListAsync(ct);
        var settlement = await SaleSettlementQuery.Read(db, [saleId]).SingleAsync(ct);
        await transaction.CommitAsync(ct);
        return Ok(new { SaleId = saleId, settlement.TotalAmount, settlement.PaidAmount, settlement.RemainingAmount, settlement.ReturnedAmount, settlement.AdjustedTotalAmount, settlement.RefundDueAmount, settlement.RefundedAmount, settlement.NetPaidAmount, Payments = payments.Select(ToResponse) });
    }
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid saleId, Guid id, CancellationToken ct)
    {
        if (!await SalesVisibility.Query(db, tenant, user).AnyAsync(x => x.Id == saleId, ct)) return NotFound();
        var payment = await db.SalePayments.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.SaleId == saleId, ct);
        return payment is null ? NotFound() : Ok(ToResponse(payment));
    }
    [HttpPost]
    [Authorize(Policy = "SalesCollect")]
    public async Task<IActionResult> Post(Guid saleId, SalePaymentRequest request, CancellationToken ct)
    {
        if (!Guid.TryParseExact(Request.Headers["Idempotency-Key"].ToString(), "D", out var key) || key == Guid.Empty)
            return Problem(statusCode: 400, title: "Idempotency-Key başlığında geçerli bir UUID gereklidir.");
        try
        {
            var (payment, replayed) = await new SalePaymentService(db).PostAsync(saleId, key, user.UserId!.Value,
                new(request.Amount!.Value, request.Method!.Value, request.OperationDate!.Value, request.Reference, request.AccountId), ct);
            return replayed ? Ok(ToResponse(payment)) : CreatedAtAction(nameof(Get), new { tenantId = db.CurrentTenantId, saleId, id = payment.Id }, ToResponse(payment));
        }
        catch (PaymentSaleNotFoundException) { return NotFound(); }
        catch (PaymentConflictException) { return Problem(statusCode: 409, title: "Bu işlem anahtarı farklı bir tahsilat için kullanılmış."); }
        catch (PaymentExceedsRemainingException) { return Problem(statusCode: 409, title: "Tahsilat satışın kalan borcunu aşıyor. Güncel kalan borcu kontrol edin.", extensions: new Dictionary<string, object?> { ["code"] = "payment_exceeds_remaining" }); }
        catch (AccountRequiredException) { return Problem(statusCode: 400, title: "Bir hesap seçin. Eski bir isteği doğruluyorsanız formu kapatıp yeniden açın.", extensions: new Dictionary<string, object?> { ["code"] = "account_required" }); }
        catch (InsufficientCashException) { return Problem(statusCode: 409, title: "Nakit kasanın bakiyesi bu ödeme için yetersiz. Geçmiş tarihli işlem kasanın dönem sonu bakiyesini de eksiye düşüremez.", extensions: new Dictionary<string, object?> { ["code"] = "insufficient_cash" }); }
        catch (ArgumentException ex) { return Problem(statusCode: 400, title: ex.Message); }
    }
    public static SalePaymentResponse ToResponse(SalePayment payment) => new(payment.Id, payment.Number, payment.SaleId,
        payment.SaleNumber, payment.CustomerId, payment.CustomerName, payment.Amount, payment.Method, payment.OperationDate,
        payment.Reference, payment.CreatedByUserId, payment.CreatedAtUtc, payment.AccountId, payment.AccountCode, payment.AccountName, payment.CollectionId);
}
