using System.ComponentModel.DataAnnotations;
using Islek.Api.Security;
using Islek.Domain.Returns;
using Islek.Domain.Sales;
using Islek.Domain.Tenancy;
using Islek.Infrastructure.Persistence;
using Islek.Infrastructure.Returns;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Islek.Api.Modules.Returns;

public sealed record SaleReturnLineRequest(Guid SaleLineId, [Required] decimal? Quantity);
public sealed record SaleReturnRequest([Required] DateOnly? OperationDate, [Required, StringLength(500)] string Reason,
    [Required, MinLength(1), MaxLength(100)] List<SaleReturnLineRequest> Lines);
public sealed record ReturnLineResponse(Guid SaleLineId, Guid ProductId, string Sku, string Name, string Unit,
    decimal Quantity, decimal UnitPrice, decimal TaxRate, decimal NetAmount, decimal TaxAmount, decimal TotalAmount, DiscountKind DiscountKind = DiscountKind.None, decimal DiscountValue = 0, decimal DiscountAmount = 0, decimal DiscountNetAmount = 0, string? DiscountReason = null);
public sealed record SaleReturnResponse(Guid Id, string Number, Guid SaleId, string SaleNumber, Guid CustomerId, string CustomerName,
    DateOnly OperationDate, string Reason, decimal NetAmount, decimal TaxAmount, decimal TotalAmount, Guid CreatedByUserId,
    DateTimeOffset CreatedAtUtc, List<ReturnLineResponse> Lines);

[ApiController]
[Authorize(Policy = "SalesAccess")]
[TenantAccess]
[Route("api/v1/tenants/{tenantId:guid}/sales/{saleId:guid}/returns")]
public sealed class SaleReturnsController(IslekDbContext db, IUserContext user, VerifiedTenantContext tenant) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(Guid saleId, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
        var sale = await SalesVisibility.Query(db, tenant, user).Include(x => x.Lines).SingleOrDefaultAsync(x => x.Id == saleId, ct);
        if (sale is null) return NotFound();
        var returns = await db.SaleReturns.AsNoTracking().Where(x => x.SaleId == saleId).Include(x => x.Lines)
            .OrderByDescending(x => x.OperationDate).ThenByDescending(x => x.CreatedAtUtc).ToListAsync(ct);
        var quantities = returns.SelectMany(x => x.Lines).GroupBy(x => x.SaleLineId).ToDictionary(g => g.Key, g => g.Sum(x => x.Quantity));
        var lines = sale.Lines.OrderBy(x => x.Position).Select(x => new { SaleLineId = x.Id, ReturnedQuantity = quantities.GetValueOrDefault(x.Id),
            ReturnableQuantity = x.Quantity - quantities.GetValueOrDefault(x.Id) }).ToList();
        await transaction.CommitAsync(ct);
        return Ok(new { SaleId = saleId, Returns = returns.Select(ToResponse), ReturnableLines = lines });
    }
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid saleId, Guid id, CancellationToken ct)
    {
        if (!await SalesVisibility.Query(db, tenant, user).AnyAsync(x => x.Id == saleId, ct)) return NotFound();
        var document = await db.SaleReturns.AsNoTracking().Include(x => x.Lines).SingleOrDefaultAsync(x => x.Id == id && x.SaleId == saleId, ct);
        return document is null ? NotFound() : Ok(ToResponse(document));
    }
    [HttpPost]
    [Authorize(Policy = "SalesReturn")]
    public async Task<IActionResult> Post(Guid saleId, SaleReturnRequest request, CancellationToken ct)
    {
        if (!Guid.TryParseExact(Request.Headers["Idempotency-Key"].ToString(), "D", out var key) || key == Guid.Empty)
            return Problem(statusCode: 400, title: "Idempotency-Key başlığında geçerli bir UUID gereklidir.");
        if (request.Lines.Any(x => x is null)) return Problem(statusCode: 400, title: "İade satırı boş olamaz.");
        try
        {
            var (document, replayed) = await new SaleReturnService(db).PostAsync(saleId, key, user.UserId!.Value,
                new(request.OperationDate!.Value, request.Reason, request.Lines.Select(x => new ReturnLineInput(x.SaleLineId, x.Quantity!.Value)).ToArray()), ct);
            return replayed ? Ok(ToResponse(document)) : CreatedAtAction(nameof(Get), new { tenantId = db.CurrentTenantId, saleId, id = document.Id }, ToResponse(document));
        }
        catch (ReturnSaleNotFoundException) { return NotFound(); }
        catch (ReturnConflictException) { return Problem(statusCode: 409, title: "Bu işlem anahtarı farklı bir iade için kullanılmış."); }
        catch (ReturnExceedsQuantityException) { return Problem(statusCode: 409, title: "İade miktarı kalan iade edilebilir miktarı aşıyor. Satış detayını yenileyin.", extensions: new Dictionary<string, object?> { ["code"] = "return_exceeds_quantity" }); }
        catch (ArgumentException ex) { return Problem(statusCode: 400, title: ex.Message); }
    }
    private static SaleReturnResponse ToResponse(SaleReturn r) => new(r.Id, r.Number, r.SaleId, r.SaleNumber, r.CustomerId, r.CustomerName,
        r.OperationDate, r.Reason, r.NetAmount, r.TaxAmount, r.TotalAmount, r.CreatedByUserId, r.CreatedAtUtc,
        r.Lines.OrderBy(x => x.SaleLineId).Select(x => new ReturnLineResponse(x.SaleLineId, x.ProductId, x.Sku, x.Name, x.Unit,
            x.Quantity, x.UnitPrice, x.TaxRate, x.NetAmount, x.TaxAmount, x.TotalAmount, x.DiscountKind, x.DiscountValue, x.DiscountAmount, x.DiscountNetAmount, x.DiscountReason)).ToList());
}
