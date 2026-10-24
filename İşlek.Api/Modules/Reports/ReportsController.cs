using System.ComponentModel.DataAnnotations;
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
public sealed class ReportsController(IslekDbContext db) : ControllerBase
{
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
