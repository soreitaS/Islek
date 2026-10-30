using System.ComponentModel.DataAnnotations;
using Islek.Api.Security;
using Islek.Domain.Purchasing;
using Islek.Domain.Sales;
using Islek.Domain.Tenancy;
using Islek.Infrastructure.Persistence;
using Islek.Infrastructure.Purchasing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Islek.Api.Modules.Purchasing;

public sealed record ReceiptLineRequest(Guid ProductId, [Required] decimal? Quantity, [Required] decimal? UnitPrice,
    [Required] decimal? TaxRate, [Required, EnumDataType(typeof(PriceMode))] PriceMode? PriceMode);
public sealed record ReceiptRequest(Guid SupplierId, [Required] DateOnly? OperationDate,
    [Required, MinLength(1), MaxLength(100)] List<ReceiptLineRequest> Lines, [StringLength(200)] string? Reference = null);
public sealed record ReceiptLineResponse(Guid Id, Guid ProductId, int Position, string Sku, string Name, string Unit,
    decimal Quantity, decimal UnitPrice, decimal TaxRate, PriceMode PriceMode, decimal NetAmount, decimal TaxAmount, decimal TotalAmount);
public sealed record ReceiptResponse(Guid Id, string Number, Guid SupplierId, string SupplierCode, string SupplierName,
    DateOnly OperationDate, string? Reference, decimal NetAmount, decimal TaxAmount, decimal TotalAmount,
    Guid CreatedByUserId, DateTimeOffset CreatedAtUtc, List<ReceiptLineResponse> Lines, decimal PaidAmount, decimal RemainingAmount, decimal ReturnedAmount, decimal AdjustedTotalAmount, decimal RefundDueAmount, decimal RefundedAmount, decimal NetPaidAmount);

[ApiController]
[Authorize(Policy = "TenantOwner")]
[TenantAccess]
[Route("api/v1/tenants/{tenantId:guid}/goods-receipts")]
public sealed class GoodsReceiptsController(IslekDbContext db, IUserContext user) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List([FromQuery, Range(1, 100)] int limit = 100, CancellationToken ct = default)
    {
        var receipts = await db.GoodsReceipts.AsNoTracking().OrderByDescending(x => x.CreatedAtUtc).Take(limit).Include(x => x.Lines).ToListAsync(ct);
        var ids = receipts.Select(x => x.Id).ToArray();
        var settlements = await ReceiptSettlementQuery.Read(db, ids).ToDictionaryAsync(x => x.ReceiptId, ct);
        return Ok(receipts.Select(x => ToResponse(x, settlements[x.Id])));
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct)
    {
        var receipt = await db.GoodsReceipts.AsNoTracking().Include(x => x.Lines).SingleOrDefaultAsync(x => x.Id == id, ct);
        if (receipt is null) return NotFound();
        var settlement = await ReceiptSettlementQuery.Read(db, [id]).SingleAsync(ct);
        return Ok(ToResponse(receipt, settlement));
    }

    [HttpGet("supplier-balances")]
    public async Task<IActionResult> Balances(CancellationToken ct) => Ok(await db.PartyMovements.AsNoTracking().Where(x => x.ReceiptId != null || x.SupplierPaymentId != null || x.PurchaseReturnId != null || x.SupplierRefundId != null || (x.OpeningBalanceId != null && db.PartyOpeningBalances.Any(o => o.Id == x.OpeningBalanceId && o.Side == Islek.Domain.Parties.PartyBalanceSide.Supplier)))
        .GroupBy(x => x.PartyId).Select(x => new { PartyId = x.Key, Payable = -x.Sum(m => m.Amount) }).ToListAsync(ct));

    [HttpPost]
    public async Task<IActionResult> Post(ReceiptRequest request, CancellationToken ct)
    {
        if (!Guid.TryParseExact(Request.Headers["Idempotency-Key"].ToString(), "D", out var key) || key == Guid.Empty)
            return Problem(statusCode: 400, title: "Idempotency-Key başlığında geçerli bir UUID gereklidir.");
        if (request.Lines.Any(x => x is null)) return Problem(statusCode: 400, title: "Ürün satırı boş olamaz.");
        try
        {
            var input = new ReceiveGoods(request.SupplierId, request.OperationDate!.Value, request.Reference,
                request.Lines.Select(x => new ReceiptLineInput(x.ProductId, x.Quantity!.Value, x.UnitPrice!.Value, x.TaxRate!.Value, x.PriceMode!.Value)).ToArray());
            var (receipt, replayed) = await new GoodsReceiptService(db).PostAsync(key, user.UserId!.Value, input, ct);
            var settlement = await ReceiptSettlementQuery.Read(db, [receipt.Id]).SingleAsync(ct);
            var response = ToResponse(receipt, settlement);
            return replayed ? Ok(response) : CreatedAtAction(nameof(Get), new { tenantId = db.CurrentTenantId, id = receipt.Id }, response);
        }
        catch (ReceiptConflictException) { return Problem(statusCode: 409, title: "Bu işlem anahtarı farklı bir mal girişi için kullanılmış."); }
        catch (ArgumentException ex) { return Problem(statusCode: 400, title: ex.Message); }
    }

    private static ReceiptResponse ToResponse(GoodsReceipt receipt, ReceiptSettlement settlement) => new(receipt.Id, receipt.Number, receipt.SupplierId,
        receipt.SupplierCode, receipt.SupplierName, receipt.OperationDate, receipt.Reference, receipt.NetAmount,
        receipt.TaxAmount, receipt.TotalAmount, receipt.CreatedByUserId, receipt.CreatedAtUtc,
        receipt.Lines.OrderBy(x => x.Position).Select(x => new ReceiptLineResponse(x.Id, x.ProductId, x.Position, x.Sku, x.Name, x.Unit,
            x.Quantity, x.UnitPrice, x.TaxRate, x.PriceMode, x.NetAmount, x.TaxAmount, x.TotalAmount)).ToList(), settlement.PaidAmount, settlement.RemainingAmount, settlement.ReturnedAmount, settlement.AdjustedTotalAmount, settlement.RefundDueAmount, settlement.RefundedAmount, settlement.NetPaidAmount);
}
