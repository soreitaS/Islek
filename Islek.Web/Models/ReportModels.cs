namespace Islek.Web.Models;

public sealed record SalesReportTotals(decimal SalesNetAmount, decimal ReturnsNetAmount, decimal NetDiscountAmount,
    decimal NetSales, decimal NetCost, decimal GrossProfit, decimal? GrossMarginPercent, decimal NetTax, decimal TotalIncludingTax);
public sealed record ReportProduct(Guid ProductId, string Sku, string Name, string Unit, decimal SoldQuantity, decimal ReturnedQuantity,
    decimal NetQuantity, SalesReportTotals Amounts);
public sealed record SalesReportInfo(SalesReportTotals Totals, int TotalCount, int Offset, int Limit, bool HasMore, List<ReportProduct> Products);
