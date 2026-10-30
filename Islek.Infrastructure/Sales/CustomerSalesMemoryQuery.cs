using System.Data;
using Islek.Domain.Catalog;
using Islek.Domain.Sales;
using Islek.Domain.Tenancy;
using Islek.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Islek.Infrastructure.Sales;

public sealed record LastCustomerPrice(Guid SaleId, string SaleNumber, DateOnly OperationDate, int Position,
    decimal Quantity, decimal UnitPrice, decimal TaxRate, PriceMode PriceMode, decimal DiscountAmount,
    decimal EffectiveUnitPrice, decimal NetUnitPrice, decimal GrossUnitPrice, bool CanApplyEffectiveUnitPrice, bool IsApproximate);
public sealed record CustomerPriceMemory(Guid CustomerId, Guid ProductId, DateOnly AsOfDate, LastCustomerPrice? LastSale);
public sealed record RepeatProduct(Guid Id, string Sku, string Name, string Unit, ProductKind Kind, bool IsActive,
    decimal UnitPrice, decimal TaxRate, PriceMode PriceMode, decimal? StockQuantity);
public sealed record RepeatSaleLine(Guid ProductId, string OriginalSku, string OriginalName, string OriginalUnit,
    ProductKind OriginalKind, decimal Quantity, RepeatProduct? CurrentProduct);
public sealed record RepeatSaleTemplate(Guid SourceSaleId, string SourceNumber, DateOnly SourceDate,
    Guid CustomerId, string CustomerName, bool IsGeneralCustomer, bool CustomerAvailable, List<RepeatSaleLine> Lines);

public sealed class CustomerSalesMemoryQuery(IslekDbContext db, TimeProvider clock)
{
    private async Task<IQueryable<Sale>> Visible(Guid actor, CancellationToken ct)
    {
        var member = await SalesAuthorization.RequireAsync(db, actor, SalesOperation.Sell, ct);
        return db.Sales.AsNoTracking().Where(x => member.Role == MembershipRole.Owner || x.CreatedByUserId == actor);
    }
    public async Task<CustomerPriceMemory?> LastPriceAsync(Guid customerId, Guid productId, Guid actor, CancellationToken ct = default)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var sales = await Visible(actor, ct);
        var party = await db.Parties.AsNoTracking().SingleOrDefaultAsync(x => x.Id == customerId, ct);
        if (party is null || !await db.Products.AnyAsync(x => x.Id == productId, ct)) return null;
        if (!party.IsCustomer || party.IsGeneralCustomer) throw new ArgumentException("Kayıtlı müşteri için fiyat geçmişi görüntülenebilir.");
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul")).DateTime);
        var row = await (from sale in sales
                         from line in sale.Lines
                         where sale.CustomerId == customerId && sale.OperationDate <= today && line.ProductId == productId &&
                            line.Quantity > (db.SaleReturnLines.Where(x => x.SaleLineId == line.Id).Sum(x => (decimal?)x.Quantity) ?? 0)
                         orderby sale.OperationDate descending, sale.CreatedAtUtc descending, sale.Id descending, line.Position descending
                         select new { sale.Id, sale.Number, sale.OperationDate, line.Position, line.Quantity, line.UnitPrice,
                             line.TaxRate, line.PriceMode, line.DiscountAmount, line.NetAmount, line.TotalAmount }).FirstOrDefaultAsync(ct);
        LastCustomerPrice? result = row is null ? null : new(row.Id, row.Number, row.OperationDate, row.Position, row.Quantity,
            row.UnitPrice, row.TaxRate, row.PriceMode, row.DiscountAmount,
            decimal.Round((row.PriceMode == PriceMode.TaxInclusive ? row.TotalAmount : row.NetAmount) / row.Quantity, 4, MidpointRounding.AwayFromZero),
            decimal.Round(row.NetAmount / row.Quantity, 4, MidpointRounding.AwayFromZero),
            decimal.Round(row.TotalAmount / row.Quantity, 4, MidpointRounding.AwayFromZero),
            (row.PriceMode == PriceMode.TaxInclusive ? row.TotalAmount : row.NetAmount) == 0 ||
                decimal.Round((row.PriceMode == PriceMode.TaxInclusive ? row.TotalAmount : row.NetAmount) / row.Quantity, 4, MidpointRounding.AwayFromZero) > 0,
            (row.PriceMode == PriceMode.TaxInclusive ? row.TotalAmount : row.NetAmount) / row.Quantity !=
                decimal.Round((row.PriceMode == PriceMode.TaxInclusive ? row.TotalAmount : row.NetAmount) / row.Quantity, 4, MidpointRounding.AwayFromZero));
        await tx.CommitAsync(ct); return new(customerId, productId, today, result);
    }
    public async Task<RepeatSaleTemplate?> RepeatAsync(Guid saleId, Guid actor, CancellationToken ct = default)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var visible = await Visible(actor, ct);
        var sale = await visible.Include(x => x.Lines).SingleOrDefaultAsync(x => x.Id == saleId, ct);
        if (sale is null) return null;
        var party = await db.Parties.AsNoTracking().SingleAsync(x => x.Id == sale.CustomerId, ct);
        var ids = sale.Lines.Select(x => x.ProductId).Distinct().ToArray();
        var products = await db.Products.AsNoTracking().Where(x => ids.Contains(x.Id)).Select(x => new RepeatProduct(x.Id,x.Sku,x.Name,x.Unit,x.Kind,x.IsActive,
            x.UnitPrice,x.TaxRate,x.PriceMode,x.Kind == ProductKind.Stock ? db.StockMovements.Where(m => m.ProductId == x.Id).Sum(m => (decimal?)m.Quantity) ?? 0 : null)).ToDictionaryAsync(x => x.Id, ct);
        var lines = sale.Lines.OrderBy(x => x.Position).Select(x => new RepeatSaleLine(x.ProductId,x.Sku,x.Name,x.Unit,x.Kind,x.Quantity,products.GetValueOrDefault(x.ProductId))).ToList();
        await tx.CommitAsync(ct);
        return new(sale.Id,sale.Number,sale.OperationDate,party.Id,party.Name,party.IsGeneralCustomer,party.IsActive && party.IsCustomer,lines);
    }
}
