using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using Islek.Api.Security;
using Islek.Domain.Parties;
using Islek.Infrastructure.Persistence;
using Islek.Infrastructure.Parties;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Islek.Api.Modules.Parties;

public sealed record CreatePartyRequest(
    [Required, StringLength(64)] string Code,
    [Required, StringLength(200)] string Name,
    bool IsCustomer, bool IsSupplier, [StringLength(64)] string? Phone = null, [StringLength(254)] string? Email = null);
public sealed record PartyResponse(Guid Id, string Code, string Name, bool IsCustomer, bool IsSupplier, uint Version, string? Phone = null, string? Email = null, bool IsGeneralCustomer = false);

public sealed record PartyContactRequest([property: JsonRequired] [StringLength(64)] string? Phone,
    [property: JsonRequired] [StringLength(254)] string? Email, [Required] uint? Version);

[ApiController]
[Authorize]
[TenantAccess]
[Route("api/v1/tenants/{tenantId:guid}/parties")]
public sealed class PartiesController(IslekDbContext db, VerifiedTenantContext tenant) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<List<PartyResponse>>> List(
        [FromQuery, Range(1, 100)] int limit = 50, [FromQuery, Range(0, int.MaxValue)] int offset = 0, CancellationToken cancellationToken = default) =>
        Ok(await db.Parties.AsNoTracking().OrderBy(x => x.Code).ThenBy(x => x.Id).Skip(offset).Take(limit)
            .Select(x => new PartyResponse(x.Id, x.Code, x.Name, x.IsCustomer, x.IsSupplier, x.Version, x.Phone, x.Email, x.IsGeneralCustomer))
            .ToListAsync(cancellationToken));

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<PartyResponse>> Get(Guid id, CancellationToken cancellationToken)
    {
        var party = await db.Parties.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
        return party is null ? NotFound() : Ok(ToResponse(party));
    }

    [HttpGet("{id:guid}/statement")]
    [Authorize(Policy = "TenantOwner")]
    public async Task<IActionResult> Statement(Guid id, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to,
        [FromQuery, Range(0, int.MaxValue)] int offset = 0, [FromQuery, Range(1, 100)] int limit = 50, CancellationToken ct = default)
    {
        if (from.HasValue && to.HasValue && from > to)
            return Problem(statusCode: 400, title: "Başlangıç tarihi bitiş tarihinden sonra olamaz.");
        var statement = await new PartyStatementQuery(db).ReadAsync(id, from, to, offset, limit, ct);
        return statement is null ? NotFound() : Ok(statement);
    }

    [HttpPost]
    [Authorize(Policy = "TenantOwner")]
    public async Task<ActionResult<PartyResponse>> Create(CreatePartyRequest request, CancellationToken cancellationToken)
    {
        Party party;
        try
        {
            party = new Party(Guid.NewGuid(), tenant.TenantId!.Value, request.Code, request.Name, request.IsCustomer, request.IsSupplier, request.Phone, request.Email);
        }
        catch (ArgumentException ex)
        {
            return Problem(statusCode: 400, title: ex.Message);
        }
        db.Parties.Add(party);
        await db.SaveChangesAsync(cancellationToken);
        return CreatedAtAction(nameof(Get), new { tenantId = tenant.TenantId, id = party.Id }, ToResponse(party));
    }

    [HttpPut("{id:guid}/contact")]
    [Authorize(Policy = "TenantOwner")]
    public async Task<IActionResult> SetContact(Guid id, PartyContactRequest request, CancellationToken ct)
    {
        var party = await db.Parties.SingleOrDefaultAsync(x => x.Id == id, ct);
        if (party is null) return NotFound();
        if (party.Version != request.Version!.Value) return Changed();
        try {
            party.SetContactDetails(request.Phone, request.Email);
            db.Entry(party).Property(x => x.Version).OriginalValue = request.Version.Value;
            await db.SaveChangesAsync(ct);
        }
        catch (ArgumentException ex) { return Problem(statusCode: 400, title: ex.Message); }
        catch (DbUpdateConcurrencyException) { return Changed(); }
        return Ok(ToResponse(party));
    }
    private ObjectResult Changed() => Problem(statusCode: 409, title: "Cari başka bir oturumda değişti. Güncel iletişim bilgisini kontrol edip tekrar kaydedin.",
        extensions: new Dictionary<string, object?> { ["code"] = "party_changed" });

    private static PartyResponse ToResponse(Party party) => new(party.Id, party.Code, party.Name, party.IsCustomer, party.IsSupplier, party.Version, party.Phone, party.Email, party.IsGeneralCustomer);
}
