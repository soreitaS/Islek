using System.ComponentModel.DataAnnotations;
using Islek.Api.Security;
using Islek.Domain.Purchasing;
using Islek.Domain.Tenancy;
using Islek.Infrastructure.Persistence;
using Islek.Infrastructure.Purchasing;
using Islek.Infrastructure.Sales;
using Islek.Infrastructure.Inventory;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Islek.Api.Modules.Purchasing;

public sealed record PurchaseReturnLineRequest(Guid ReceiptLineId, [Required] decimal? Quantity);
public sealed record PurchaseReturnRequest([Required] DateOnly? OperationDate, [Required, StringLength(500)] string Reason,
    [Required, MinLength(1), MaxLength(100)] List<PurchaseReturnLineRequest> Lines);
public sealed record PurchaseReturnLineResponse(Guid ReceiptLineId, Guid ProductId, string Sku, string Name, string Unit,
    decimal Quantity, decimal UnitPrice, decimal TaxRate, decimal NetAmount, decimal TaxAmount, decimal TotalAmount);
public sealed record PurchaseReturnResponse(Guid Id, string Number, Guid ReceiptId, string ReceiptNumber, Guid SupplierId, string SupplierName,
    DateOnly OperationDate, string Reason, decimal NetAmount, decimal TaxAmount, decimal TotalAmount, Guid CreatedByUserId,
    DateTimeOffset CreatedAtUtc, string CreatedByName, List<PurchaseReturnLineResponse> Lines);

[ApiController]
[Authorize(Policy = "TenantOwner")]
[TenantAccess]
[Route("api/v1/tenants/{tenantId:guid}/goods-receipts/{receiptId:guid}/returns")]
public sealed class PurchaseReturnsController(IslekDbContext db, IUserContext user) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(Guid receiptId, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
        var receipt = await db.GoodsReceipts.AsNoTracking().Include(x => x.Lines).SingleOrDefaultAsync(x => x.Id == receiptId, ct);
        if (receipt is null) return NotFound();
        var returns = await db.PurchaseReturns.AsNoTracking().Where(x => x.ReceiptId == receiptId).Include(x => x.Lines)
            .OrderByDescending(x => x.OperationDate).ThenByDescending(x => x.CreatedAtUtc).ToListAsync(ct);
        var quantities = returns.SelectMany(x => x.Lines).GroupBy(x => x.ReceiptLineId).ToDictionary(g => g.Key, g => g.Sum(x => x.Quantity));
        var stocks = new Dictionary<Guid, StockState>();
        foreach (var product in receipt.Lines.Select(x => x.ProductId).Distinct()) stocks[product] = await StockStateQuery.ReadAsync(db, product, ct);
        var lines = receipt.Lines.OrderBy(x => x.Position).Select(x => new { ReceiptLineId = x.Id, ReturnedQuantity = quantities.GetValueOrDefault(x.Id),
            ReturnableQuantity = x.Quantity - quantities.GetValueOrDefault(x.Id), StockQuantity = stocks[x.ProductId].Quantity, MinimumDate = stocks[x.ProductId].MinimumDate }).ToList();
        await transaction.CommitAsync(ct);
        return Ok(new { ReceiptId = receiptId, Returns = returns.Select(ToResponse), ReturnableLines = lines });
    }
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid receiptId, Guid id, CancellationToken ct)
    {
        var document = await db.PurchaseReturns.AsNoTracking().Include(x => x.Lines).SingleOrDefaultAsync(x => x.Id == id && x.ReceiptId == receiptId, ct);
        return document is null ? NotFound() : Ok(ToResponse(document));
    }
    [HttpPost]
    public async Task<IActionResult> Post(Guid receiptId, PurchaseReturnRequest request, CancellationToken ct)
    {
        if (!Guid.TryParseExact(Request.Headers["Idempotency-Key"].ToString(), "D", out var key) || key == Guid.Empty)
            return Problem(statusCode: 400, title: "Idempotency-Key başlığında geçerli bir UUID gereklidir.");
        if (request.Lines.Any(x => x is null)) return Problem(statusCode: 400, title: "İade satırı boş olamaz.");
        try
        {
            var (document, replayed) = await new PurchaseReturnService(db).PostAsync(receiptId, key, user.UserId!.Value,
                new(request.OperationDate!.Value, request.Reason, request.Lines.Select(x => new PurchaseReturnLineInput(x.ReceiptLineId, x.Quantity!.Value)).ToArray()), ct);
            return replayed ? Ok(ToResponse(document)) : CreatedAtAction(nameof(Get), new { tenantId = db.CurrentTenantId, receiptId, id = document.Id }, ToResponse(document));
        }
        catch (ReturnReceiptNotFoundException) { return NotFound(); }
        catch (PurchaseReturnConflictException) { return Problem(statusCode: 409, title: "Bu işlem anahtarı farklı bir iade için kullanılmış."); }
        catch (PurchaseReturnExceedsQuantityException) { return Problem(statusCode: 409, title: "İade miktarı kalan iade edilebilir miktarı aşıyor. Mal girişi detayını yenileyin.", extensions: new Dictionary<string, object?> { ["code"] = "purchase_return_exceeds_quantity" }); }
        catch (InsufficientStockException ex) { return Problem(statusCode: 409, title: ex.Message, extensions: new Dictionary<string, object?> { ["code"] = "insufficient_stock" }); }
        catch (ArgumentException ex) { return Problem(statusCode: 400, title: ex.Message); }
    }
    private static PurchaseReturnResponse ToResponse(PurchaseReturn r) => new(r.Id, r.Number, r.ReceiptId, r.ReceiptNumber, r.SupplierId, r.SupplierName,
        r.OperationDate, r.Reason, r.NetAmount, r.TaxAmount, r.TotalAmount, r.CreatedByUserId, r.CreatedAtUtc, r.CreatedByName,
        r.Lines.OrderBy(x => x.ReceiptLineId).Select(x => new PurchaseReturnLineResponse(x.ReceiptLineId, x.ProductId, x.Sku, x.Name, x.Unit,
            x.Quantity, x.UnitPrice, x.TaxRate, x.NetAmount, x.TaxAmount, x.TotalAmount)).ToList());
}
