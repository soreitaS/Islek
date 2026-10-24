using System.ComponentModel.DataAnnotations;
using Islek.Infrastructure.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Islek.Api.Modules.Tenancy;

public sealed record CreateTenantRequest([Required, StringLength(200, MinimumLength = 1)] string Name);

[ApiController]
[Authorize]
[Route("api/v1/tenants")]
public sealed class TenantsController(MembershipDirectory directory) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<List<MembershipSummary>>> List(CancellationToken cancellationToken) =>
        Ok(await directory.ListActiveAsync(cancellationToken));

    [HttpPost]
    public async Task<ActionResult<MembershipSummary>> Create(CreateTenantRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            return Problem(statusCode: 400, title: "İşletme adı boş olamaz.");
        var tenant = await directory.CreateTenantAsync(request.Name, cancellationToken);
        return StatusCode(201, tenant);
    }
}
