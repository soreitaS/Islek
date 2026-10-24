using System.Data;
using Islek.Domain.Catalog;
using Islek.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Islek.Infrastructure.Catalog;

public enum StockAlertFilter { All, Low, OutOfStock }
public sealed record StockAlert(Guid ProductId, string Sku, string Name, string Unit, decimal StockQuantity,
    decimal? MinimumStockQuantity, StockStatus Status, decimal? ReplenishmentQuantity);
public sealed record StockAlerts(StockAlertFilter Filter, int LowCount, int OutOfStockCount, int TotalCount,
    int Offset, int Limit, bool HasMore, List<StockAlert> Entries);

public sealed class StockAlertsQuery(IslekDbContext db)
{
    public async Task<StockAlerts> ReadAsync(StockAlertFilter filter = StockAlertFilter.All, int offset = 0, int limit = 50, CancellationToken ct = default)
    {
        if (!Enum.IsDefined(filter) || offset < 0 || limit is < 1 or > 100) throw new ArgumentException("Stok filtresi veya sayfalama geçersiz.");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var stocks = db.Products.AsNoTracking().Where(p => p.IsActive && p.Kind == ProductKind.Stock).Select(p => new StockRow {
            Id = p.Id, Sku = p.Sku, Name = p.Name, Unit = p.Unit, Minimum = p.MinimumStockQuantity,
            Quantity = db.StockMovements.Where(m => m.ProductId == p.Id).Sum(m => (decimal?)m.Quantity) ?? 0 });
        var alerts = stocks.Where(p => p.Quantity <= 0 || (p.Minimum.HasValue && p.Quantity < p.Minimum.Value));
        var summary = await alerts.GroupBy(x => 1).Select(g => new { Low = g.Count(x => x.Quantity > 0), Out = g.Count(x => x.Quantity <= 0) }).SingleOrDefaultAsync(ct);
        var selected = filter == StockAlertFilter.Low ? alerts.Where(x => x.Quantity > 0)
            : filter == StockAlertFilter.OutOfStock ? alerts.Where(x => x.Quantity <= 0) : alerts;
        var count = await selected.CountAsync(ct);
        var rows = await selected.OrderBy(x => x.Quantity > 0).ThenBy(x => x.Sku).ThenBy(x => x.Id).Skip(offset).Take(limit).ToListAsync(ct);
        await transaction.CommitAsync(ct);
        var entries = rows.Select(x => new StockAlert(x.Id, x.Sku, x.Name, x.Unit, x.Quantity, x.Minimum,
            x.Quantity <= 0 ? StockStatus.OutOfStock : StockStatus.Low, x.Minimum.HasValue ? Math.Max(0, x.Minimum.Value - x.Quantity) : null)).ToList();
        return new(filter, summary?.Low ?? 0, summary?.Out ?? 0, count, offset, limit, (long)offset + rows.Count < count, entries);
    }
    private sealed class StockRow
    {
        public Guid Id { get; init; }
        public string Sku { get; init; } = "";
        public string Name { get; init; } = "";
        public string Unit { get; init; } = "";
        public decimal? Minimum { get; init; }
        public decimal Quantity { get; init; }
    }
}
