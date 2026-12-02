using Islek.Api.Security;
using Islek.Infrastructure.Persistence;
using Islek.Infrastructure.Reports;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Islek.Api.Modules.Overview;

[ApiController]
[Authorize]
[TenantAccess]
[Route("api/v1/tenants/{tenantId:guid}/overview")]
public sealed class OverviewController(IslekDbContext db) : ControllerBase
{
    // Card counts are available to active members, like the existing product/party catalogues.
    [HttpGet("card-counts")]
    public async Task<ActionResult<OverviewCardCounts>> CardCounts(CancellationToken ct = default) =>
        Ok(await new OverviewCardCountsQuery(db).ReadAsync(ct));
}
