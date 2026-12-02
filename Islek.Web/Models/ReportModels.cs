namespace Islek.Web.Models;

public sealed record OverviewCardCountsInfo(int ProductCount, int PartyCount, int CustomerCount, int SupplierCount);

public enum DailyOverviewTarget { Sales, Returns, NetSales, Collections, Outflows }
public sealed record DailyOverviewSelection(DateOnly Date, DailyOverviewTarget Target);
public sealed record DailyMoneyMovementInfo(Guid Id, string Source, string Number, DateOnly OperationDate,
    string? PartyName, string? AccountCode, string? Method, decimal Amount);
public sealed record DailyMoneyMovementsInfo(DateOnly Date, string Kind, decimal TotalAmount, int TotalCount,
    int Offset, int Limit, bool HasMore, List<DailyMoneyMovementInfo> Entries);

public sealed record DailyOverviewInfo(DateOnly Date, DateOnly Today, string TimeZone, DateTimeOffset RequestedAtUtc,
    decimal SalesNetAmount, decimal ReturnsNetAmount, decimal NetSalesAmount, decimal CustomerCollectionAmount,
    decimal MoneyOutAmount);

public sealed record SalesReportTotals(decimal SalesNetAmount, decimal ReturnsNetAmount, decimal NetDiscountAmount,
    decimal NetSales, decimal NetCost, decimal GrossProfit, decimal? GrossMarginPercent, decimal NetTax, decimal TotalIncludingTax);
public sealed record ReportProduct(Guid ProductId, string Sku, string Name, string Unit, decimal SoldQuantity, decimal ReturnedQuantity,
    decimal NetQuantity, SalesReportTotals Amounts);
public sealed record SalesReportInfo(SalesReportTotals Totals, int TotalCount, int Offset, int Limit, bool HasMore, List<ReportProduct> Products);
