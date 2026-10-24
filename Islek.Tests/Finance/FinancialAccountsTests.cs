using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Islek.Domain.Finance;
using Islek.Infrastructure.Finance;
using Islek.Tests.Identity;
using Islek.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace Islek.Tests.Finance;

public sealed class FinancialAccountDomainTests
{
    private static FinancialAccount Card(FinancialAccountKind kind) => new(Guid.NewGuid(), Guid.NewGuid(), " kasa-01 ", " Kasa ", kind, new(2026, 10, 19), Guid.NewGuid(), "İşletme sahibi", new string('A', 64));
    [Theory]
    [InlineData(-1)]
    [InlineData(1000000001)]
    [InlineData(0.001)]
    public void Cash_rejects_negative_excessive_and_subcent_amounts(decimal amount) => Assert.Throws<ArgumentException>(() => new AccountMovement(Card(FinancialAccountKind.Cash), amount, null));
    [Fact]
    public void Accounts_normalize_text_and_allow_zero_and_signed_bank_openings()
    {
        var account = Card(FinancialAccountKind.Cash); Assert.Equal("KASA-01", account.Code); Assert.Equal("Kasa", account.Name); Assert.Equal("TRY", account.CurrencyCode);
        Assert.Equal(0, new AccountMovement(account, 0, null).Amount);
        foreach (var kind in new[] { FinancialAccountKind.Bank, FinancialAccountKind.Pos }) Assert.Equal(-123.45m, new AccountMovement(Card(kind), -123.45m, null).Amount);
        Assert.Throws<ArgumentException>(() => Card((FinancialAccountKind)999));
        Assert.Throws<ArgumentException>(() => new FinancialAccount(Guid.NewGuid(), Guid.NewGuid(), "", "Ad", FinancialAccountKind.Cash, new(1999, 1, 1), Guid.NewGuid(), "Ad", "H"));
    }
}

public sealed class FinancialAccountsTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    private static OpenFinancialAccount Input(string code = "KASA-01", decimal amount = 1250.50m) => new(code, "Mağaza kasası", FinancialAccountKind.Cash, new(2026, 10, 19), amount, "Devir");
    [PostgresFact]
    public async Task Opening_is_atomic_immutable_idempotent_and_isolated_with_ledger_balance()
    {
        var seed = await database.SeedTenantAsync(); var other = await database.SeedTenantAsync();
        await using var db = database.Context(seed.TenantId); var service = new FinancialAccountService(db); var key = Guid.NewGuid();
        Assert.False((await service.OpenAsync(key, seed.UserId, Input())).Replayed);
        Assert.True((await service.OpenAsync(key, seed.UserId, Input(" kasa-01 ", 1250.500m))).Replayed);
        await Assert.ThrowsAsync<AccountConflictException>(() => service.OpenAsync(key, seed.UserId, Input(amount: 0)));
        await Assert.ThrowsAsync<AccountCodeExistsException>(() => service.OpenAsync(Guid.NewGuid(), seed.UserId, Input()));
        var result = (await service.GetAsync(key))!; Assert.Equal(1250.50m, result.Account.Balance); Assert.Equal("İşletme sahibi", result.Account.CreatedByName);
        Assert.Equal(1250.50m, Assert.Single(result.Movements).Amount); Assert.Equal("Opening", result.Movements[0].Source); Assert.Equal("Devir", result.Movements[0].Description);
        Assert.Single(await db.AccountOutbox.ToListAsync()); Assert.Empty(await db.PartyMovements.ToListAsync()); Assert.Empty(await db.StockMovements.ToListAsync());
        db.ChangeTracker.Clear(); var movement = await db.AccountMovements.SingleAsync(); db.Remove(movement);
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync()); db.ChangeTracker.Clear();
        await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync("DELETE FROM islek.account_movements"));
        await using var foreign = database.Context(other.TenantId); var foreignService = new FinancialAccountService(foreign);
        Assert.Null(await foreignService.GetAsync(key)); Assert.Empty((await foreignService.ListAsync()).Entries);
        // Raw reads also use RLS, even without the EF filter.
        Assert.Empty(await foreign.FinancialAccounts.IgnoreQueryFilters().ToListAsync()); Assert.Empty(await foreign.AccountMovements.IgnoreQueryFilters().ToListAsync()); Assert.Empty(await foreign.AccountOutbox.IgnoreQueryFilters().ToListAsync());
        await foreignService.OpenAsync(key, other.UserId, Input()); // same key/code may exist in another tenant
        await using var noTenant = database.Context(null); Assert.Empty(await noTenant.FinancialAccounts.IgnoreQueryFilters().ToListAsync());
    }
    [PostgresFact]
    public async Task Pages_include_more_than_hundred_accounts_with_stable_order_and_signed_balances()
    {
        var seed = await database.SeedTenantAsync(); await using var db = database.Context(seed.TenantId); var service = new FinancialAccountService(db);
        for (var i = 0; i < 105; i++) await service.OpenAsync(Guid.NewGuid(), seed.UserId, Input($"BANK-{i:D3}", 0) with { Kind = FinancialAccountKind.Bank, OpeningBalance = -10 });
        var ids = new List<Guid>();
        for (var offset = 0; offset < 105; offset += 50) {
            var page = await service.ListAsync(offset); Assert.Equal(105, page.TotalCount); Assert.Equal(offset < 100, page.HasMore);
            Assert.All(page.Entries, x => Assert.Equal(-10, x.Balance)); ids.AddRange(page.Entries.Select(x => x.Id));
        }
        Assert.Equal(105, ids.Distinct().Count()); Assert.Empty((await service.ListAsync(int.MaxValue)).Entries);
    }
    [PostgresFact]
    public async Task Concurrent_same_key_posts_one_opening()
    {
        var seed = await database.SeedTenantAsync(); var key = Guid.NewGuid();
        await using var first = database.Context(seed.TenantId); await using var second = database.Context(seed.TenantId);
        var results = await Task.WhenAll(new FinancialAccountService(first).OpenAsync(key, seed.UserId, Input()), new FinancialAccountService(second).OpenAsync(key, seed.UserId, Input()));
        Assert.Single(results, x => !x.Replayed); Assert.Single(results, x => x.Replayed);
        await using var verify = database.Context(seed.TenantId); Assert.Single(await verify.FinancialAccounts.ToListAsync()); Assert.Single(await verify.AccountMovements.ToListAsync()); Assert.Single(await verify.AccountOutbox.ToListAsync());
    }
    [PostgresFact]
    public async Task Outbox_failure_rolls_back_account_and_opening_and_retry_succeeds()
    {
        var seed = await database.SeedTenantAsync(); var key = Guid.NewGuid();
        await using (var admin = database.Context(seed.TenantId, admin: true)) await admin.Database.ExecuteSqlRawAsync("CREATE FUNCTION islek.reject_account_test() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'Test rollback'; END $$; CREATE TRIGGER reject_account_test BEFORE INSERT ON islek.account_outbox FOR EACH ROW EXECUTE FUNCTION islek.reject_account_test();");
        try {
            await using var db = database.Context(seed.TenantId);
            await Assert.ThrowsAsync<DbUpdateException>(() => new FinancialAccountService(db).OpenAsync(key, seed.UserId, Input()));
            await using var verify = database.Context(seed.TenantId); Assert.Empty(await verify.FinancialAccounts.ToListAsync()); Assert.Empty(await verify.AccountMovements.ToListAsync()); Assert.Empty(await verify.AccountOutbox.ToListAsync());
        } finally {
            await using var admin = database.Context(seed.TenantId, admin: true); await admin.Database.ExecuteSqlRawAsync("DROP TRIGGER reject_account_test ON islek.account_outbox; DROP FUNCTION islek.reject_account_test();");
        }
        await using var retry = database.Context(seed.TenantId); await new FinancialAccountService(retry).OpenAsync(key, seed.UserId, Input()); Assert.Single(await retry.AccountMovements.ToListAsync());
    }
    [PostgresFact]
    public async Task Api_protects_owner_csrf_and_contract_and_replays_opening()
    {
        using var app = new ApiHarness(database); using var owner = app.Client(); using var employee = app.Client(); using var anonymous = app.Client();
        await ApiHarness.RegisterAsync(owner); var user = await ApiHarness.RegisterAsync(employee); var tenant = await ApiHarness.CreateTenantAsync(owner); await ApiHarness.AddEmployeeAsync(owner, tenant, user);
        var path = $"/api/v1/tenants/{tenant}/financial-accounts"; var key = Guid.NewGuid();
        var input = new { code = "KASA", name = "Mağaza", kind = "Cash", openingDate = "2026-10-19", openingBalance = 100.25 };
        using var unauthenticated = await anonymous.GetAsync(path); await ApiHarness.StatusAsync(unauthenticated, HttpStatusCode.Unauthorized);
        using var forbidden = await employee.GetAsync(path); await ApiHarness.StatusAsync(forbidden, HttpStatusCode.Forbidden);
        using var noCsrf = await owner.PostAsJsonAsync(path, input); await ApiHarness.StatusAsync(noCsrf, HttpStatusCode.BadRequest);
        using var noKey = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input); await ApiHarness.StatusAsync(noKey, HttpStatusCode.BadRequest);
        using var created = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input, key); await ApiHarness.StatusAsync(created, HttpStatusCode.Created);
        Assert.Equal(key, (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("account").GetProperty("id").GetGuid());
        using var replay = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input, key); await ApiHarness.StatusAsync(replay, HttpStatusCode.OK);
        using var duplicate = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input, Guid.NewGuid()); await ApiHarness.StatusAsync(duplicate, HttpStatusCode.Conflict);
        Assert.Equal("account_code_exists", (await duplicate.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        using var forbiddenWrite = await ApiHarness.SendAsync(employee, HttpMethod.Post, path, input, Guid.NewGuid()); await ApiHarness.StatusAsync(forbiddenWrite, HttpStatusCode.Forbidden);
        using var detail = await owner.GetAsync(path + "/" + key); await ApiHarness.StatusAsync(detail, HttpStatusCode.OK); Assert.True(detail.Headers.CacheControl!.NoStore);
        foreach (var bad in new object[] {
            new { code = "A", name = "Hesap", kind = "Cash", openingDate = "2026-10-19", openingBalance = -1 },
            new { code = "A", name = "Hesap", kind = "Bank", openingDate = "2026-10-19", openingBalance = 0.001 },
            new { code = "A", name = "Hesap", kind = "Other", openingDate = "2026-10-19", openingBalance = 0 },
            new { code = "A", name = "Hesap", kind = "Cash", openingDate = "1999-10-19", openingBalance = 0 },
            new { code = "A", name = "Hesap", kind = "Cash", openingDate = "2026-10-19" } }) {
            using var invalid = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, bad, Guid.NewGuid()); await ApiHarness.StatusAsync(invalid, HttpStatusCode.BadRequest);
        }
        foreach (var query in new[] { "?offset=-1", "?limit=0", "?limit=101" }) { using var invalid = await owner.GetAsync(path + query); await ApiHarness.StatusAsync(invalid, HttpStatusCode.BadRequest); }
        var other = await ApiHarness.CreateTenantAsync(owner, "Diğer"); using var foreign = await owner.GetAsync($"/api/v1/tenants/{other}/financial-accounts/{key}"); await ApiHarness.StatusAsync(foreign, HttpStatusCode.NotFound);
    }
}
