using Islek.Api.Security;
using Islek.Domain.Tenancy;
using Islek.Infrastructure.Identity;
using Islek.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Islek.Api.Modules.Tenancy;

public sealed record AddEmployeeRequest(Guid UserId);
public sealed record MemberResponse(Guid Id, Guid UserId, string DisplayName, MembershipRole Role, bool IsActive);

[ApiController]
[TenantAccess]
[Authorize(Policy = "TenantOwner")]
[Route("api/v1/tenants/{tenantId:guid}/memberships")]
public sealed class MembershipsController(IslekDbContext db, VerifiedTenantContext tenant,
    UserManager<IslekIdentityUser> users) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<List<MemberResponse>>> List(CancellationToken cancellationToken) =>
        Ok(await (from membership in db.Memberships.AsNoTracking()
                  join user in db.Users on membership.UserId equals user.Id
                  orderby user.DisplayName
                  select new MemberResponse(membership.Id, user.Id, user.DisplayName, membership.Role, membership.IsActive))
            .ToListAsync(cancellationToken));

    [HttpPost]
    public async Task<ActionResult<MemberResponse>> AddEmployee(AddEmployeeRequest request, CancellationToken cancellationToken)
    {
        var user = await users.FindByIdAsync(request.UserId.ToString());
        if (user is null)
            return NotFound();
        var membership = await db.Memberships.SingleOrDefaultAsync(x => x.UserId == request.UserId, cancellationToken);
        if (membership is not null)
        {
            if (membership.IsActive)
                return Conflict(new ProblemDetails { Status = 409, Title = "Kullanıcı zaten işletmenin üyesi." });
            membership.Reactivate();
        }
        else
        {
            membership = new TenantMembership(Guid.NewGuid(), tenant.TenantId!.Value, user.Id, MembershipRole.Employee);
            db.Memberships.Add(membership);
        }
        await db.SaveChangesAsync(cancellationToken);
        return StatusCode(201, new MemberResponse(membership.Id, user.Id, user.DisplayName, membership.Role, membership.IsActive));
    }

    [HttpDelete("{membershipId:guid}")]
    public async Task<IActionResult> Deactivate(Guid membershipId, CancellationToken cancellationToken)
    {
        var membership = await db.Memberships.SingleOrDefaultAsync(x => x.Id == membershipId, cancellationToken);
        if (membership is null)
            return NotFound();
        if (membership.Role == MembershipRole.Owner)
            return Problem(statusCode: 409, title: "İşletme sahibi bu akıştan çıkarılamaz.");
        membership.Deactivate();
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }
}
