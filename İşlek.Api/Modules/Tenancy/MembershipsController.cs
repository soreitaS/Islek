using Islek.Api.Security;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Islek.Domain.Tenancy;
using Islek.Infrastructure.Identity;
using Islek.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Islek.Api.Modules.Tenancy;

public sealed record AddEmployeeRequest(Guid UserId);
public sealed record MemberResponse(Guid Id, Guid UserId, string DisplayName, MembershipRole Role, bool IsActive, uint Version,
    bool CanCollectPayments, bool CanSellOnCredit, bool CanReturnSales, bool CanRefundSales, bool CanChangeSalePrices, decimal MaxDiscountPercent);
public sealed record SalesPermissionsRequest([Required, EnumDataType(typeof(MembershipRole))] MembershipRole? Role,
    bool CanCollectPayments, bool CanSellOnCredit, bool CanReturnSales, bool CanRefundSales, bool CanChangeSalePrices,
    [Required] decimal? MaxDiscountPercent, [Required] uint? Version, [Required, StringLength(500)] string Reason);

[ApiController]
[TenantAccess]
[Authorize(Policy = "TenantOwner")]
[Route("api/v1/tenants/{tenantId:guid}/memberships")]
public sealed class MembershipsController(IslekDbContext db, VerifiedTenantContext tenant,
    UserManager<IslekIdentityUser> users, IUserContext actor) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<List<MemberResponse>>> List(CancellationToken cancellationToken) =>
        Ok(await (from membership in db.Memberships.AsNoTracking()
                  join user in db.Users on membership.UserId equals user.Id
                  orderby user.DisplayName
                  select new MemberResponse(membership.Id, user.Id, user.DisplayName, membership.Role, membership.IsActive, membership.Version, membership.CanCollectPayments, membership.CanSellOnCredit, membership.CanReturnSales, membership.CanRefundSales, membership.CanChangeSalePrices, membership.MaxDiscountPercent))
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
            if (membership.Role == MembershipRole.Owner) return Problem(statusCode: 409, title: "İşletme sahibi bu akıştan değiştirilemez.");
            membership.Reactivate();
        }
        else
        {
            membership = new TenantMembership(Guid.NewGuid(), tenant.TenantId!.Value, user.Id, MembershipRole.Employee);
            db.Memberships.Add(membership);
        }
        await db.SaveChangesAsync(cancellationToken);
        return StatusCode(201, ToResponse(membership, user.DisplayName));
    }

    [HttpDelete("{membershipId:guid}")]
    public async Task<IActionResult> Deactivate(Guid membershipId, CancellationToken cancellationToken)
    {
        var membership = await db.Memberships.AsNoTracking().SingleOrDefaultAsync(x => x.Id == membershipId, cancellationToken);
        if (membership is null)
            return NotFound();
        if (membership.Role == MembershipRole.Owner)
            return Problem(statusCode: 409, title: "İşletme sahibi bu akıştan çıkarılamaz.");
        await new MembershipPermissionService(db).ChangeAsync(membership.Id, membership.Version, actor.UserId!.Value, "İşletme erişimi kaldırıldı.", x => x.Deactivate(), cancellationToken);
        return NoContent();
    }
    [HttpPut("{membershipId:guid}/sales-permissions")]
    public async Task<IActionResult> SetPermissions(Guid membershipId, SalesPermissionsRequest request, CancellationToken ct)
    {
        try {
            var m = await new MembershipPermissionService(db).ChangeAsync(membershipId, request.Version!.Value, actor.UserId!.Value, request.Reason,
                x => x.ConfigureSalesAccess(request.Role!.Value, request.CanCollectPayments, request.CanSellOnCredit, request.CanReturnSales,
                    request.CanRefundSales, request.CanChangeSalePrices, request.MaxDiscountPercent!.Value), ct);
            if (m is null) return NotFound();
            var name = await db.Users.Where(x => x.Id == m.UserId).Select(x => x.DisplayName).SingleAsync(ct);
            return Ok(ToResponse(m, name));
        }
        catch (ArgumentException ex) { return Problem(statusCode: 400, title: ex.Message); }
        catch (DbUpdateConcurrencyException) { return Problem(statusCode: 409, title: "Yetkiler başka bir oturumda değişti. Güncel kaydı yeniden açın.", extensions: new Dictionary<string, object?> { ["code"] = "membership_changed" }); }
    }
    [HttpGet("{membershipId:guid}/sales-permissions/history")]
    public async Task<IActionResult> PermissionHistory(Guid membershipId, CancellationToken ct)
    {
        if (!await db.Memberships.AnyAsync(x => x.Id == membershipId, ct)) return NotFound();
        var rows = await db.MembershipAccessChanges.AsNoTracking().Where(x => x.MembershipId == membershipId).OrderByDescending(x => x.CreatedAtUtc).Take(25).ToListAsync(ct);
        return Ok(rows.Select(x => new { x.CreatedAtUtc, x.CreatedByName, x.Reason, Before = JsonSerializer.Deserialize<JsonElement>(x.BeforeJson), After = JsonSerializer.Deserialize<JsonElement>(x.AfterJson) }));
    }
    private static MemberResponse ToResponse(TenantMembership m, string name) => new(m.Id, m.UserId, name, m.Role, m.IsActive, m.Version,
        m.CanCollectPayments, m.CanSellOnCredit, m.CanReturnSales, m.CanRefundSales, m.CanChangeSalePrices, m.MaxDiscountPercent);

}
