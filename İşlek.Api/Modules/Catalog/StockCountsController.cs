using System.ComponentModel.DataAnnotations;
using Islek.Api.Security;
using Islek.Domain.Catalog;
using Islek.Domain.Inventory;
using Islek.Domain.Tenancy;
using Islek.Infrastructure.Inventory;
using Islek.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Islek.Api.Modules.Catalog;

public sealed record StockCountRequest([Required] decimal? ExpectedQuantity, [Required] long? ExpectedRevision,
    [Required] decimal? CountedQuantity, [Required] DateOnly? OperationDate, [Required, StringLength(500)] string Reason, decimal? InitialUnitCost = null);
public sealed record StockCountResponse(Guid Id, string Number, Guid ProductId, string Sku, string Name, string Unit,
    decimal SystemQuantity, decimal CountedQuantity, decimal Difference, string Reason, DateOnly OperationDate,
    Guid CreatedByUserId, string CreatedByName, DateTimeOffset CreatedAtUtc);

[ApiController]
[Authorize(Policy = "TenantOwner")]
[TenantAccess]
[Route("api/v1/tenants/{tenantId:guid}/products/{productId:guid}/stock-counts")]
public sealed class StockCountsController(IslekDbContext db, IUserContext user) : ControllerBase
{
    [HttpGet("state")]
    public async Task<IActionResult> State(Guid productId, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
        var product = await db.Products.AsNoTracking().SingleOrDefaultAsync(x => x.Id == productId, ct);
        if (product is null) return NotFound();
        if (product.Kind != ProductKind.Stock || !product.IsActive) return Problem(statusCode: 400, title: "Aktif bir stok ürünü seçin.");
        var state = await StockStateQuery.ReadAsync(db, productId, ct);
        await transaction.CommitAsync(ct);
        return Ok(new { ProductId = productId, product.Sku, product.Name, product.Unit, SystemQuantity = state.Quantity,
            ExpectedRevision = state.Revision, MinimumDate = state.MinimumDate, RequiresUnitCost = state.Quantity == 0 });
    }
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid productId, Guid id, CancellationToken ct)
    {
        var count = await db.StockCounts.AsNoTracking().SingleOrDefaultAsync(x => x.ProductId == productId && x.Id == id, ct);
        return count is null ? NotFound() : Ok(ToResponse(count));
    }
    [HttpPost]
    public async Task<IActionResult> Post(Guid productId, StockCountRequest request, CancellationToken ct)
    {
        if (!Guid.TryParseExact(Request.Headers["Idempotency-Key"].ToString(), "D", out var key) || key == Guid.Empty)
            return Problem(statusCode: 400, title: "Idempotency-Key başlığında geçerli bir UUID gereklidir.");
        try
        {
            var (count, replayed) = await new StockCountService(db).PostAsync(productId, key, user.UserId!.Value,
                new(request.ExpectedQuantity!.Value, request.ExpectedRevision!.Value, request.CountedQuantity!.Value,
                    request.OperationDate!.Value, request.Reason, request.InitialUnitCost), ct);
            return replayed ? Ok(ToResponse(count)) : CreatedAtAction(nameof(Get), new { tenantId = db.CurrentTenantId, productId, id = count.Id }, ToResponse(count));
        }
        catch (CountProductNotFoundException) { return NotFound(); }
        catch (StockCountConflictException) { return Problem(statusCode: 409, title: "Bu işlem anahtarı farklı bir sayım için kullanılmış."); }
        catch (StockChangedException) { return Problem(statusCode: 409, title: "Sayım açıldıktan sonra stok değişti. Güncel miktarı kontrol edip sayımı yeniden girin.", extensions: new Dictionary<string, object?> { ["code"] = "stock_changed" }); }
        catch (ArgumentException ex) { return Problem(statusCode: 400, title: ex.Message); }
    }
    private static StockCountResponse ToResponse(StockCount x) => new(x.Id, x.Number, x.ProductId, x.Sku, x.Name, x.Unit,
        x.SystemQuantity, x.CountedQuantity, x.Difference, x.Reason, x.OperationDate, x.CreatedByUserId, x.CreatedByName, x.CreatedAtUtc);
}
