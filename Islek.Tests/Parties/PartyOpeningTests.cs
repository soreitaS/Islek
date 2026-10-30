using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Islek.Domain.Parties;
using Islek.Domain.Sales;
using Islek.Infrastructure.Parties;
using Islek.Infrastructure.Persistence;
using Islek.Infrastructure.Sales;
using Islek.Tests.Identity;
using Islek.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace Islek.Tests.Parties;
public sealed class PartyOpeningTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    private static readonly DateOnly Date = new(2026, 10, 1);
    private sealed class Clock : TimeProvider { public override DateTimeOffset GetUtcNow() => new(2026, 10, 26, 12, 0, 0, TimeSpan.Zero); }
    private static PartyOpeningService Service(IslekDbContext db) => new(db, new Clock());
    private static PostPartyOpening Input(decimal balance = 1000, PartyBalanceSide side = PartyBalanceSide.Customer, int revision = 0) => new(side, balance, Date, revision, "Eski defterden devir");
    private static async Task<Guid> Party(IslekDbContext db) => (await db.Parties.SingleAsync()).Id;

    [PostgresFact]
    public async Task Separate_sides_and_corrections_affect_only_party_ledger_and_statement_and_preserve_history()
    {
        var seed = await database.SeedTenantAsync(); await using var db = database.Context(seed.TenantId); var party = await Party(db); var service = Service(db);
        var key = Guid.NewGuid(); var first = (await service.PostAsync(party, key, seed.UserId, Input()))!.Value;
        Assert.False(first.Replayed); Assert.Equal(1000, first.Entry.MovementAmount);
        Assert.True((await service.PostAsync(party, key, seed.UserId, Input()))!.Value.Replayed);
        await service.PostAsync(party, Guid.NewGuid(), seed.UserId, Input(600, PartyBalanceSide.Supplier));
        await service.PostAsync(party, Guid.NewGuid(), seed.UserId, Input(750, revision: 1));
        var state = (await service.ReadAsync(party, limit: 2))!; Assert.Equal(750, state.Customer!.Balance); Assert.Equal(600, state.Supplier!.Balance);
        Assert.Equal(3, state.TotalCount); Assert.True(state.HasMore); Assert.Single((await service.ReadAsync(party, offset: 2, limit: 2))!.Entries);
        var statement = (await new PartyStatementQuery(db).ReadAsync(party))!;
        Assert.Equal(3, statement.TotalCount); Assert.Equal(1000, statement.DebitTotal); Assert.Equal(850, statement.CreditTotal); Assert.Equal(150, statement.ClosingBalance);
        Assert.All(statement.Entries, x => Assert.Equal(StatementEntryType.OpeningBalance, x.Type));
        var filtered = (await new PartyStatementQuery(db).ReadAsync(party, Date.AddDays(1)))!; Assert.Equal(150, filtered.OpeningBalance); Assert.Empty(filtered.Entries);
        await service.PostAsync(party, Guid.NewGuid(), seed.UserId, Input(0, revision: 2));
        Assert.Equal(-600, (await new PartyStatementQuery(db).ReadAsync(party))!.ClosingBalance);
        Assert.Empty(await db.Sales.ToListAsync()); Assert.Empty(await db.GoodsReceipts.ToListAsync()); Assert.Empty(await db.AccountMovements.ToListAsync()); Assert.Empty(await db.StockMovements.ToListAsync()); Assert.Empty(await db.BusinessExpenses.ToListAsync());
        Assert.Equal(4, await db.PartyOpeningOutbox.CountAsync()); Assert.Equal(4, await db.PartyMovements.CountAsync());
        db.ChangeTracker.Clear(); db.Remove(await db.PartyOpeningBalances.FirstAsync()); await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync()); db.ChangeTracker.Clear();
        await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync("DELETE FROM islek.party_opening_balances"));
    }
    [PostgresFact]
    public async Task Customer_credit_and_supplier_advance_keep_opposite_signs_and_tenant_rls_applies()
    {
        var seed = await database.SeedTenantAsync(); var otherSeed = await database.SeedTenantAsync(); await using var db = database.Context(seed.TenantId); var party = await Party(db);
        await Service(db).PostAsync(party, Guid.NewGuid(), seed.UserId, Input(-100));
        await Service(db).PostAsync(party, Guid.NewGuid(), seed.UserId, Input(-200, PartyBalanceSide.Supplier));
        var rows = await db.PartyMovements.OrderBy(x => x.Amount).ToListAsync(); Assert.Equal(new[] { -100m, 200m }, rows.Select(x => x.Amount));
        await using var other = database.Context(otherSeed.TenantId); Assert.Null(await Service(other).ReadAsync(party));
        Assert.Null(await Service(other).PostAsync(party, Guid.NewGuid(), otherSeed.UserId, Input()));
        Assert.Empty(await other.PartyOpeningBalances.IgnoreQueryFilters().ToListAsync()); Assert.Empty(await other.PartyOpeningOutbox.IgnoreQueryFilters().ToListAsync());
        await using var unresolved = database.Context(null); Assert.Empty(await unresolved.PartyOpeningBalances.IgnoreQueryFilters().ToListAsync());
    }
    [PostgresFact]
    public async Task Invalid_values_roles_dates_and_general_customer_do_not_post_and_existing_sale_remains_unchanged()
    {
        var seed = await database.SeedTenantAsync(); await using var db = database.Context(seed.TenantId); var party = await Party(db); var service = Service(db);
        foreach (var body in new[] { Input(0), Input(1.001m), Input(1000000001), Input(-1000000001), Input() with { Reason = " " }, Input() with { Reason = new string('x',501) }, Input() with { Side = (PartyBalanceSide)100 }, Input() with { OperationDate = new(1999,12,31) }, Input() with { OperationDate = new(2026,10,27) } })
            await Assert.ThrowsAnyAsync<ArgumentException>(() => service.PostAsync(party, Guid.NewGuid(), seed.UserId, body));
        var general = PartyGeneral(seed.TenantId); db.Parties.Add(general);
        var supplier = new Party(Guid.NewGuid(), seed.TenantId, "SUP", "Tedarikçi", false, true); db.Parties.Add(supplier); await db.SaveChangesAsync();
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(general.Id, Guid.NewGuid(), seed.UserId, Input()));
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(supplier.Id, Guid.NewGuid(), seed.UserId, Input()));
        // A real sale sets the latest allowed initial opening date; use a service product.
        var product = new Islek.Domain.Catalog.Product(Guid.NewGuid(), seed.TenantId, "SERVICE", "Hizmet", kind: Islek.Domain.Catalog.ProductKind.Service);
        db.Products.Add(product); await db.SaveChangesAsync();
        var sale = (await new SaleService(db).PostAsync(Guid.NewGuid(), seed.UserId, new(party, Date.AddDays(2), null, [new(product.Id, 1, 120, 20, PriceMode.TaxInclusive)]))).Sale;
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(party, Guid.NewGuid(), seed.UserId, Input() with { OperationDate = Date.AddDays(3) }));
        await service.PostAsync(party, Guid.NewGuid(), seed.UserId, Input() with { OperationDate = sale.OperationDate });
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(party, Guid.NewGuid(), seed.UserId, Input(500, revision: 1)));
        Assert.Equal(120, (await db.Sales.SingleAsync()).TotalAmount);
        var statement = (await new PartyStatementQuery(db).ReadAsync(party))!; Assert.Equal(StatementEntryType.OpeningBalance, statement.Entries[0].Type); Assert.Equal(1120, statement.ClosingBalance);
    }
    private static Party PartyGeneral(Guid tenant) => Islek.Domain.Parties.Party.GeneralCustomer(tenant, "GENERAL");

    [PostgresFact]
    public async Task Concurrent_duplicate_and_stale_edit_are_safe_and_idempotency_detects_changed_payload()
    {
        var seed = await database.SeedTenantAsync(); Guid party; await using (var db = database.Context(seed.TenantId)) party = await Party(db);
        var key = Guid.NewGuid();
        async Task<bool> Post(Guid id, PostPartyOpening input) { await using var db = database.Context(seed.TenantId); return (await Service(db).PostAsync(party, id, seed.UserId, input))!.Value.Replayed; }
        Assert.Single(await Task.WhenAll(Post(key, Input()), Post(key, Input())), x => x);
        await Assert.ThrowsAsync<PartyOpeningConflictException>(() => Post(key, Input(999)));
        await Assert.ThrowsAsync<PartyOpeningChangedException>(() => Post(Guid.NewGuid(), Input(999)));
        async Task<bool> Contend(decimal amount) { try { await Post(Guid.NewGuid(), Input(amount, revision: 1)); return true; } catch (PartyOpeningChangedException) { return false; } }
        Assert.Single(await Task.WhenAll(Contend(800), Contend(700)), x => x);
        await using var check = database.Context(seed.TenantId); Assert.Equal(2, await check.PartyOpeningBalances.CountAsync()); Assert.Equal(2, await check.PartyMovements.CountAsync()); Assert.Equal(2, await check.PartyOpeningOutbox.CountAsync());
    }
    [PostgresFact]
    public async Task Outbox_failure_rolls_back_document_movement_and_number_and_retry_succeeds()
    {
        var seed = await database.SeedTenantAsync(); Guid party; await using (var db = database.Context(seed.TenantId)) party = await Party(db); var key = Guid.NewGuid();
        await using var admin = database.Context(seed.TenantId, admin: true);
        await admin.Database.ExecuteSqlRawAsync("CREATE FUNCTION islek.fail_opening() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'injected'; END $$; CREATE TRIGGER fail_opening BEFORE INSERT ON islek.party_opening_outbox FOR EACH ROW EXECUTE FUNCTION islek.fail_opening();");
        try {
            await using var db = database.Context(seed.TenantId); await Assert.ThrowsAsync<DbUpdateException>(() => Service(db).PostAsync(party, key, seed.UserId, Input()));
            await using var check = database.Context(seed.TenantId); Assert.Empty(await check.PartyOpeningBalances.ToListAsync()); Assert.Empty(await check.PartyMovements.ToListAsync()); Assert.Empty(await check.PartyOpeningOutbox.ToListAsync());
        } finally { await admin.Database.ExecuteSqlRawAsync("DROP TRIGGER fail_opening ON islek.party_opening_outbox; DROP FUNCTION islek.fail_opening();"); }
        await using var retry = database.Context(seed.TenantId); var result = (await Service(retry).PostAsync(party, key, seed.UserId, Input()))!.Value;
        Assert.Equal(1, result.Entry.Sequence); Assert.Equal(1, result.Entry.Revision);
    }
    [PostgresFact]
    public async Task Api_balances_are_separate_and_owner_csrf_contract_and_tenant_boundaries_apply()
    {
        using var app = new ApiHarness(database); using var owner = app.Client(); using var employee = app.Client(); using var anonymous = app.Client();
        await ApiHarness.RegisterAsync(owner); var uid = await ApiHarness.RegisterAsync(employee); var tenant = await ApiHarness.CreateTenantAsync(owner); await ApiHarness.AddEmployeeAsync(owner, tenant, uid);
        var root = $"/api/v1/tenants/{tenant}"; using var created = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/parties", new { code = "OPEN", name = "Cari", isCustomer = true, isSupplier = true }); await ApiHarness.StatusAsync(created, HttpStatusCode.Created);
        static object Body(PostPartyOpening x) => new { side = x.Side.ToString(), x.Balance, x.OperationDate, x.ExpectedRevision, x.Reason };
        var party = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid(); var path = root + $"/parties/{party}/opening-balances"; var key = Guid.NewGuid();
        using var noCsrf = await owner.PostAsJsonAsync(path, Body(Input())); await ApiHarness.StatusAsync(noCsrf, HttpStatusCode.BadRequest);
        using var noKey = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, Body(Input())); await ApiHarness.StatusAsync(noKey, HttpStatusCode.BadRequest);
        using var anon = await anonymous.GetAsync(path); await ApiHarness.StatusAsync(anon, HttpStatusCode.Unauthorized);
        using var deniedRead = await employee.GetAsync(path); await ApiHarness.StatusAsync(deniedRead, HttpStatusCode.Forbidden);
        using var deniedWrite = await ApiHarness.SendAsync(employee, HttpMethod.Post, path, Body(Input()), key); await ApiHarness.StatusAsync(deniedWrite, HttpStatusCode.Forbidden);
        using var posted = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, Body(Input()), key); await ApiHarness.StatusAsync(posted, HttpStatusCode.Created);
        using var replay = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, Body(Input()), key); await ApiHarness.StatusAsync(replay, HttpStatusCode.OK);
        using var supplier = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, Body(Input(600, PartyBalanceSide.Supplier)), Guid.NewGuid()); await ApiHarness.StatusAsync(supplier, HttpStatusCode.Created);
        var customers = await owner.GetFromJsonAsync<JsonElement>(root + "/sales/customer-balances"); Assert.Equal(1000, customers[0].GetProperty("receivable").GetDecimal());
        var suppliers = await owner.GetFromJsonAsync<JsonElement>(root + "/goods-receipts/supplier-balances"); Assert.Equal(600, suppliers[0].GetProperty("payable").GetDecimal());
        var another = await ApiHarness.CreateTenantAsync(owner); using var cross = await owner.GetAsync($"/api/v1/tenants/{another}/parties/{party}/opening-balances"); await ApiHarness.StatusAsync(cross, HttpStatusCode.NotFound);
        using var forged = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, new { side = "Customer", balance = 700, operationDate = "2026-10-01", expectedRevision = 1, reason = "test", tenantId = another }, Guid.NewGuid()); await ApiHarness.StatusAsync(forged, HttpStatusCode.BadRequest);
    }
}
