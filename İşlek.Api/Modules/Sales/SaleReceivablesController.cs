using System.ComponentModel.DataAnnotations;
using Islek.Api.Security;
using Islek.Infrastructure.Persistence;
using Islek.Infrastructure.Sales;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Islek.Api.Modules.Sales;

[ApiController]
[Authorize(Policy = "TenantOwner")]
[TenantAccess]
[Route("api/v1/tenants/{tenantId:guid}/sales/receivables")]
public sealed class SaleReceivablesController(IslekDbContext db, TimeProvider clock) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get([FromQuery, EnumDataType(typeof(ReceivableDueFilter))] ReceivableDueFilter filter = ReceivableDueFilter.All,
        [FromQuery, Range(0, int.MaxValue)] int offset = 0, [FromQuery, Range(1, 100)] int limit = 50, CancellationToken ct = default) =>
        Ok(await new SaleReceivablesQuery(db, clock).ReadAsync(filter, offset, limit, ct));
}
