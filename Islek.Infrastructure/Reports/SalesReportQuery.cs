using System.Data;
using Islek.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Islek.Infrastructure.Reports;

public sealed record SalesReportAmounts(decimal SalesNetAmount, decimal ReturnsNetAmount, decimal SalesTaxAmount,
    decimal ReturnsTaxAmount, decimal SalesCost, decimal ReturnsCost, decimal SalesDiscountNetAmount = 0, decimal ReturnsDiscountNetAmount = 0)
{
    public decimal NetDiscountAmount => SalesDiscountNetAmount - ReturnsDiscountNetAmount;
    public decimal NetSales => SalesNetAmount - ReturnsNetAmount;
    public decimal NetTax => SalesTaxAmount - ReturnsTaxAmount;
    public decimal TotalIncludingTax => NetSales + NetTax;
    public decimal NetCost => SalesCost - ReturnsCost;
    public decimal GrossProfit => NetSales - NetCost;
    public decimal? GrossMarginPercent => NetSales > 0 ? decimal.Round(GrossProfit / NetSales * 100, 2, MidpointRounding.AwayFromZero) : null;
}
public sealed record ProductSalesReport(Guid ProductId, string Sku, string Name, string Unit,
    decimal SoldQuantity, decimal ReturnedQuantity, SalesReportAmounts Amounts)
{
    public decimal NetQuantity => SoldQuantity - ReturnedQuantity;
}
public sealed record SalesReport(DateOnly? From, DateOnly? To, SalesReportAmounts Totals,
    int TotalCount, int Offset, int Limit, bool HasMore, List<ProductSalesReport> Products);

public sealed class SalesReportQuery(IslekDbContext db)
{
    public async Task<SalesReport> ReadAsync(DateOnly? fromDate = null, DateOnly? toDate = null, int offset = 0, int limit = 50, CancellationToken ct = default)
    {
        if (fromDate > new DateOnly(2100, 12, 31) || toDate < new DateOnly(2000, 1, 1) || fromDate > toDate || fromDate < new DateOnly(2000, 1, 1) || toDate > new DateOnly(2100, 12, 31) || offset < 0 || limit is < 1 or > 100)
            throw new ArgumentException("Tarih aralığı veya sayfalama geçersiz.");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var rows = Rows(fromDate, toDate);
        var totals = await ReadTotalsAsync(fromDate, toDate, ct);
        var grouped = rows.GroupBy(x => x.ProductId).Select(g => new {
            ProductId = g.Key, Sold = g.Sum(x => x.Sold), Returned = g.Sum(x => x.Returned),
            SalesNet = g.Sum(x => x.SalesNet), ReturnsNet = g.Sum(x => x.ReturnsNet),
            SalesTax = g.Sum(x => x.SalesTax), ReturnsTax = g.Sum(x => x.ReturnsTax),
            SalesCost = g.Sum(x => x.SalesCost), ReturnsCost = g.Sum(x => x.ReturnsCost), Discount = g.Sum(x => x.Discount), ReturnedDiscount = g.Sum(x => x.ReturnedDiscount) });
        var count = await grouped.CountAsync(ct);
        var selected = await (from row in grouped join product in db.Products on row.ProductId equals product.Id
            orderby row.Sold - row.Returned descending, product.Sku, product.Id
            select new { row, product.Sku, product.Name, product.Unit }).Skip(offset).Take(limit).ToListAsync(ct);
        await transaction.CommitAsync(ct);
        return new(fromDate, toDate, totals, count, offset, limit, (long)offset + selected.Count < count,
            selected.Select(x => new ProductSalesReport(x.row.ProductId, x.Sku, x.Name, x.Unit, x.row.Sold, x.row.Returned,
                new(x.row.SalesNet, x.row.ReturnsNet, x.row.SalesTax, x.row.ReturnsTax, x.row.SalesCost, x.row.ReturnsCost, x.row.Discount, x.row.ReturnedDiscount))).ToList());
    }
    // Caller owns the transaction so reports can share one consistent database snapshot.
    internal async Task<SalesReportAmounts> ReadTotalsAsync(DateOnly? fromDate, DateOnly? toDate, CancellationToken ct)
    {
        var rows = Rows(fromDate, toDate);
        return await rows.GroupBy(x => 1).Select(g => new SalesReportAmounts(g.Sum(x => x.SalesNet), g.Sum(x => x.ReturnsNet),
            g.Sum(x => x.SalesTax), g.Sum(x => x.ReturnsTax), g.Sum(x => x.SalesCost), g.Sum(x => x.ReturnsCost), g.Sum(x => x.Discount), g.Sum(x => x.ReturnedDiscount))).SingleOrDefaultAsync(ct)
            ?? new SalesReportAmounts(0, 0, 0, 0, 0, 0);
    }
    private IQueryable<Row> Rows(DateOnly? fromDate, DateOnly? toDate)
    {
        var sales = from line in db.SaleLines.AsNoTracking()
                    join sale in db.Sales on new { line.TenantId, Id = line.SaleId } equals new { sale.TenantId, sale.Id }
                    where (!fromDate.HasValue || sale.OperationDate >= fromDate.Value) && (!toDate.HasValue || sale.OperationDate <= toDate.Value)
                    select new Row { ProductId = line.ProductId, Sold = line.Quantity, Returned = 0,
                        SalesNet = line.NetAmount, ReturnsNet = 0, SalesTax = line.TaxAmount, ReturnsTax = 0, SalesCost = line.NetCost, ReturnsCost = 0, Discount = line.DiscountNetAmount, ReturnedDiscount = 0 };
        var returns = from line in db.SaleReturnLines.AsNoTracking()
                      join document in db.SaleReturns on new { line.TenantId, Id = line.ReturnId } equals new { document.TenantId, document.Id }
                      where (!fromDate.HasValue || document.OperationDate >= fromDate.Value) && (!toDate.HasValue || document.OperationDate <= toDate.Value)
                      select new Row { ProductId = line.ProductId, Sold = 0, Returned = line.Quantity,
                          SalesNet = 0, ReturnsNet = line.NetAmount, SalesTax = 0, ReturnsTax = line.TaxAmount, SalesCost = 0, ReturnsCost = line.NetCost, Discount = 0, ReturnedDiscount = line.DiscountNetAmount };
        return sales.Concat(returns);
    }
    private sealed class Row
    {
        public decimal Discount { get; init; }
        public decimal ReturnedDiscount { get; init; }
        public Guid ProductId { get; init; }
        public decimal Sold { get; init; }
        public decimal Returned { get; init; }
        public decimal SalesNet { get; init; }
        public decimal ReturnsNet { get; init; }
        public decimal SalesTax { get; init; }
        public decimal ReturnsTax { get; init; }
        public decimal SalesCost { get; init; }
        public decimal ReturnsCost { get; init; }
    }
}
