using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Islek.Api.Security;
using Islek.Infrastructure.Persistence;
using Islek.Infrastructure.Reports;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Islek.Api.Modules.Reports;

[ApiController]
[Authorize(Policy = "TenantOwner")]
[TenantAccess]
[Route("api/v1/tenants/{tenantId:guid}/reports")]
public sealed class ReportsController(IslekDbContext db, TimeProvider clock) : ControllerBase
{
    [HttpGet("customer-receivables/{customerId:guid}/items")]
    public async Task<IActionResult> CustomerAgingItems(Guid customerId,
        [FromQuery, Range(0, int.MaxValue)] int offset = 0, [FromQuery, Range(1, 100)] int limit = 50,
        CancellationToken ct = default)
    {
        foreach (var key in new[] { "offset", "limit" })
            if (Request.Query.TryGetValue(key, out var values) && values.Count != 1)
                return Problem(statusCode: 400, title: "Sayfalama parametreleri yalnız bir kez gönderilmelidir.");
        try
        {
            var detail = await new CustomerAgingDetailQuery(db, clock).ReadAsync(customerId, offset, limit, ct);
            return detail is null ? NotFound() : Ok(detail);
        }
        catch (ArgumentException ex) { return Problem(statusCode: 400, title: ex.Message); }
    }

    [HttpGet("customer-receivables")]
    public async Task<IActionResult> CustomerReceivables([FromQuery] string? search,
        [FromQuery] CustomerAgingFilter filter = CustomerAgingFilter.All,
        [FromQuery] CustomerAgingView view = CustomerAgingView.OpenReceivables,
        [FromQuery] CustomerAgingSort sort = CustomerAgingSort.OverdueAmount,
        [FromQuery] bool descending = true,
        [FromQuery, Range(0, int.MaxValue)] int offset = 0, [FromQuery, Range(1, 100)] int limit = 50,
        CancellationToken ct = default)
    {
        foreach (var key in new[] { "search", "filter", "view", "sort", "descending", "offset", "limit" })
            if (Request.Query.TryGetValue(key, out var values) && values.Count != 1)
                return Problem(statusCode: 400, title: "Sorgu parametreleri yalnız bir kez gönderilmelidir.");
        try { return Ok(await new CustomerReceivablesQuery(db, clock).ReadAsync(search, filter, view, sort, descending, offset, limit, ct)); }
        catch (ArgumentException ex) { return Problem(statusCode: 400, title: ex.Message); }
    }

    [HttpGet("daily/movements")]
    public async Task<IActionResult> DailyMovements([FromQuery] string? date, [FromQuery] string? kind,
        [FromQuery, Range(0, int.MaxValue)] int offset = 0, [FromQuery, Range(1, 100)] int limit = 50,
        CancellationToken ct = default)
    {
        if (!Request.Query.TryGetValue("date", out var dates) || dates.Count != 1 ||
            !DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
            return Problem(statusCode: 400, title: "Tek bir tarih yyyy-MM-dd biçiminde girilmelidir.");
        if (!Request.Query.TryGetValue("kind", out var kinds) || kinds.Count != 1 || kind is not ("Collections" or "Outflows"))
            return Problem(statusCode: 400, title: "Hareket türü Collections veya Outflows olmalıdır.");
        try { return Ok(await new DailyMoneyMovementQuery(db).ReadAsync(day,
            kind == "Collections" ? DailyMoneyDirection.Collections : DailyMoneyDirection.Outflows, offset, limit, ct)); }
        catch (ArgumentException ex) { return Problem(statusCode: 400, title: ex.Message); }
    }

    [HttpGet("daily")]
    public async Task<IActionResult> Daily([FromQuery] string? date, CancellationToken ct = default)
    {
        DateOnly? selectedDate = null;
        if (Request.Query.TryGetValue("date", out var values))
        {
            if (values.Count != 1 || !DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var parsed))
                return Problem(statusCode: 400, title: "Tek bir tarih yyyy-MM-dd biçiminde girilmelidir.");
            selectedDate = parsed;
        }
        try { return Ok(await new DailyOverviewQuery(db, clock).ReadAsync(selectedDate, ct)); }
        catch (ArgumentException ex) { return Problem(statusCode: 400, title: ex.Message); }
    }

    [HttpGet("profitability")]
    public async Task<IActionResult> Profitability([FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken ct = default)
    {
        try { return Ok(await new ProfitabilityQuery(db).ReadAsync(from, to, ct)); }
        catch (ArgumentException ex) { return Problem(statusCode: 400, title: ex.Message); }
    }
    [HttpGet("sales")]
    public async Task<IActionResult> Sales([FromQuery] DateOnly? from, [FromQuery] DateOnly? to,
        [FromQuery, Range(0, int.MaxValue)] int offset = 0, [FromQuery, Range(1, 100)] int limit = 50, CancellationToken ct = default)
    {
        try { return Ok(await new SalesReportQuery(db).ReadAsync(from, to, offset, limit, ct)); }
        catch (ArgumentException ex) { return Problem(statusCode: 400, title: ex.Message); }
    }
}
