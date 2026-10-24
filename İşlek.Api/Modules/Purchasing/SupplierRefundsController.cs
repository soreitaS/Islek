using Islek.Infrastructure.Finance;
using System.ComponentModel.DataAnnotations;
using Islek.Api.Security;
using Islek.Domain.Payments;
using Islek.Domain.Tenancy;
using Islek.Infrastructure.Purchasing;
using Islek.Domain.Purchasing;
using Islek.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Islek.Api.Modules.Purchasing;

public sealed record SupplierRefundRequest([Required] decimal? Amount, [Required, EnumDataType(typeof(PaymentMethod))] PaymentMethod? Method,
    [Required] DateOnly? OperationDate, [StringLength(200)] string? Reference = null, Guid? AccountId = null);
public sealed record SupplierRefundResponse(Guid Id, string Number, Guid ReceiptId, string ReceiptNumber, Guid SupplierId, string SupplierName,
    decimal Amount, PaymentMethod Method, DateOnly OperationDate, string? Reference, Guid CreatedByUserId, DateTimeOffset CreatedAtUtc, Guid AccountId, string AccountCode, string AccountName, string CreatedByName);

[ApiController]
[Authorize(Policy = "TenantOwner")]
[TenantAccess]
[Route("api/v1/tenants/{tenantId:guid}/goods-receipts/{receiptId:guid}/refunds")]
public sealed class SupplierRefundsController(IslekDbContext db, IUserContext user) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(Guid receiptId, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
        var receipt = await db.GoodsReceipts.AsNoTracking().SingleOrDefaultAsync(x => x.Id == receiptId, ct);
        if (receipt is null) return NotFound();
        var refunds = await db.SupplierRefunds.AsNoTracking().Where(x => x.ReceiptId == receiptId)
            .OrderByDescending(x => x.OperationDate).ThenByDescending(x => x.CreatedAtUtc).ToListAsync(ct);
        var settlement = await ReceiptSettlementQuery.Read(db, [receiptId]).SingleAsync(ct);
        var minimumRefundDate = await SupplierRefundService.MinimumDateAsync(db, receiptId, receipt.OperationDate, ct);
        await transaction.CommitAsync(ct);
        return Ok(new { ReceiptId = receiptId, settlement.TotalAmount, settlement.PaidAmount, settlement.RemainingAmount, settlement.ReturnedAmount, settlement.AdjustedTotalAmount, settlement.RefundDueAmount, settlement.RefundedAmount, settlement.NetPaidAmount, MinimumRefundDate = minimumRefundDate, Refunds = refunds.Select(ToResponse) });
    }
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid receiptId, Guid id, CancellationToken ct)
    {
        var refund = await db.SupplierRefunds.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.ReceiptId == receiptId, ct);
        return refund is null ? NotFound() : Ok(ToResponse(refund));
    }
    [HttpPost]
    public async Task<IActionResult> Post(Guid receiptId, SupplierRefundRequest request, CancellationToken ct)
    {
        if (!Guid.TryParseExact(Request.Headers["Idempotency-Key"].ToString(), "D", out var key) || key == Guid.Empty)
            return Problem(statusCode: 400, title: "Idempotency-Key başlığında geçerli bir UUID gereklidir.");
        try
        {
            var (refund, replayed) = await new SupplierRefundService(db).PostAsync(receiptId, key, user.UserId!.Value,
                new(request.Amount!.Value, request.Method!.Value, request.OperationDate!.Value, request.Reference, request.AccountId), ct);
            return replayed ? Ok(ToResponse(refund)) : CreatedAtAction(nameof(Get), new { tenantId = db.CurrentTenantId, receiptId, id = refund.Id }, ToResponse(refund));
        }
        catch (SupplierRefundReceiptNotFoundException) { return NotFound(); }
        catch (SupplierRefundConflictException) { return Problem(statusCode: 409, title: "Bu işlem anahtarı farklı bir geri ödeme için kullanılmış."); }
        catch (SupplierRefundExceedsDueException) { return Problem(statusCode: 409, title: "Tedarikçiden para iadesi mal girişinin geri alınacak tutarını aşıyor. Güncel geri alınacak tutarı kontrol edin.", extensions: new Dictionary<string, object?> { ["code"] = "supplier_refund_exceeds_due" }); }
        catch (AccountRequiredException) { return Problem(statusCode: 400, title: "Bir hesap seçin. Eski bir isteği doğruluyorsanız formu kapatıp yeniden açın.", extensions: new Dictionary<string, object?> { ["code"] = "account_required" }); }
        catch (ArgumentException ex) { return Problem(statusCode: 400, title: ex.Message); }
    }
    public static SupplierRefundResponse ToResponse(SupplierRefund refund) => new(refund.Id, refund.Number, refund.ReceiptId,
        refund.ReceiptNumber, refund.SupplierId, refund.SupplierName, refund.Amount, refund.Method, refund.OperationDate,
        refund.Reference, refund.CreatedByUserId, refund.CreatedAtUtc, refund.AccountId, refund.AccountCode, refund.AccountName, refund.CreatedByName);
}
