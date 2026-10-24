using Islek.Infrastructure.Finance;
using System.ComponentModel.DataAnnotations;
using Islek.Api.Security;
using Islek.Domain.Payments;
using Islek.Domain.Purchasing;
using Islek.Domain.Tenancy;
using Islek.Infrastructure.Purchasing;
using Islek.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Islek.Api.Modules.Purchasing;

public sealed record SupplierPaymentRequest([Required] decimal? Amount, [Required, EnumDataType(typeof(PaymentMethod))] PaymentMethod? Method,
    [Required] DateOnly? OperationDate, [StringLength(200)] string? Reference = null, Guid? AccountId = null);
public sealed record SupplierPaymentResponse(Guid Id, string Number, Guid ReceiptId, string ReceiptNumber, Guid SupplierId, string SupplierName,
    decimal Amount, PaymentMethod Method, DateOnly OperationDate, string? Reference, Guid CreatedByUserId, DateTimeOffset CreatedAtUtc, Guid? AccountId, string? AccountCode, string? AccountName);

[ApiController]
[Authorize(Policy = "TenantOwner")]
[TenantAccess]
[Route("api/v1/tenants/{tenantId:guid}/goods-receipts/{receiptId:guid}/payments")]
public sealed class SupplierPaymentsController(IslekDbContext db, IUserContext user) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(Guid receiptId, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
        var receipt = await db.GoodsReceipts.AsNoTracking().SingleOrDefaultAsync(x => x.Id == receiptId, ct);
        if (receipt is null) return NotFound();
        var payments = await db.SupplierPayments.AsNoTracking().Where(x => x.ReceiptId == receiptId)
            .OrderByDescending(x => x.OperationDate).ThenByDescending(x => x.CreatedAtUtc).ToListAsync(ct);
        var settlement = await ReceiptSettlementQuery.Read(db, [receiptId]).SingleAsync(ct);
        await transaction.CommitAsync(ct);
        return Ok(new { ReceiptId = receiptId, settlement.TotalAmount, settlement.PaidAmount, settlement.RemainingAmount, settlement.ReturnedAmount, settlement.AdjustedTotalAmount, settlement.RefundDueAmount, settlement.RefundedAmount, settlement.NetPaidAmount, Payments = payments.Select(ToResponse) });
    }
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid receiptId, Guid id, CancellationToken ct)
    {
        var payment = await db.SupplierPayments.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.ReceiptId == receiptId, ct);
        return payment is null ? NotFound() : Ok(ToResponse(payment));
    }
    [HttpPost]
    public async Task<IActionResult> Post(Guid receiptId, SupplierPaymentRequest request, CancellationToken ct)
    {
        if (!Guid.TryParseExact(Request.Headers["Idempotency-Key"].ToString(), "D", out var key) || key == Guid.Empty)
            return Problem(statusCode: 400, title: "Idempotency-Key başlığında geçerli bir UUID gereklidir.");
        try
        {
            var (payment, replayed) = await new SupplierPaymentService(db).PostAsync(receiptId, key, user.UserId!.Value,
                new(request.Amount!.Value, request.Method!.Value, request.OperationDate!.Value, request.Reference, request.AccountId), ct);
            return replayed ? Ok(ToResponse(payment)) : CreatedAtAction(nameof(Get), new { tenantId = db.CurrentTenantId, receiptId, id = payment.Id }, ToResponse(payment));
        }
        catch (SupplierPaymentReceiptNotFoundException) { return NotFound(); }
        catch (SupplierPaymentConflictException) { return Problem(statusCode: 409, title: "Bu işlem anahtarı farklı bir tedarikçi ödemesi için kullanılmış."); }
        catch (SupplierPaymentExceedsRemainingException) { return Problem(statusCode: 409, title: "Tedarikçi ödemesi mal girişinin kalan borcunu aşıyor. Güncel kalan borcu kontrol edin.", extensions: new Dictionary<string, object?> { ["code"] = "supplier_payment_exceeds_remaining" }); }
        catch (AccountRequiredException) { return Problem(statusCode: 400, title: "Bir hesap seçin. Eski bir isteği doğruluyorsanız formu kapatıp yeniden açın.", extensions: new Dictionary<string, object?> { ["code"] = "account_required" }); }
        catch (InsufficientCashException) { return Problem(statusCode: 409, title: "Nakit kasanın bakiyesi bu ödeme için yetersiz. Geçmiş tarihli işlem kasanın dönem sonu bakiyesini de eksiye düşüremez.", extensions: new Dictionary<string, object?> { ["code"] = "insufficient_cash" }); }
        catch (ArgumentException ex) { return Problem(statusCode: 400, title: ex.Message); }
    }
    public static SupplierPaymentResponse ToResponse(SupplierPayment payment) => new(payment.Id, payment.Number, payment.ReceiptId,
        payment.ReceiptNumber, payment.SupplierId, payment.SupplierName, payment.Amount, payment.Method, payment.OperationDate,
        payment.Reference, payment.CreatedByUserId, payment.CreatedAtUtc, payment.AccountId, payment.AccountCode, payment.AccountName);
}
