using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Islek.Domain.Finance;
using Islek.Infrastructure.Finance;
using Islek.Infrastructure.Persistence;
using Islek.Infrastructure.Reports;
using Islek.Tests.Identity;
using Islek.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace Islek.Tests.Finance;

public sealed class AccountTransferDomainTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(0.001)]
    [InlineData(1000000001)]
    public void Invalid_amounts_are_rejected(decimal amount)
    {
        var tenant = Guid.NewGuid(); var user = Guid.NewGuid();
        FinancialAccount Card(string code) => new(Guid.NewGuid(), tenant, code, code, FinancialAccountKind.Bank, new(2026, 10, 18), user, "İşletme sahibi", new string('A', 64));
        Assert.Throws<ArgumentException>(() => new AccountTransfer(Guid.NewGuid(), tenant, user, "İşletme sahibi", Card("A"), Card("B"), amount, new(2026, 10, 19), 1, null, new string('A', 64)));
    }
}

public sealed class AccountTransferTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    private static readonly DateOnly Date = new(2026, 10, 19);
    private async Task<(SeededTenant Seed, Guid Cash, Guid Bank, Guid Pos)> Seed()
    {
        var seed = await database.SeedTenantAsync(); await using var db = database.Context(seed.TenantId);
        async Task<Guid> Open(string code, FinancialAccountKind kind, decimal amount) {
            var id = Guid.NewGuid(); await new FinancialAccountService(db).OpenAsync(id, seed.UserId, new(code, code, kind, Date.AddDays(-1), amount, null)); return id;
        }
        return (seed, await Open("CASH", FinancialAccountKind.Cash, 100), await Open("BANK", FinancialAccountKind.Bank, 0), await Open("POS", FinancialAccountKind.Pos, 200));
    }
    [PostgresFact]
    public async Task Transfers_create_equal_opposite_legs_preserve_total_and_replay_after_source_is_empty()
    {
        var (seed, cash, bank, pos) = await Seed(); await using var db = database.Context(seed.TenantId); var service = new AccountTransferService(db);
        await service.PostAsync(Guid.NewGuid(), seed.UserId, new(cash, bank, 100, Date, "Bankaya yatırma"));
        await service.PostAsync(Guid.NewGuid(), seed.UserId, new(bank, cash, 50, Date, "Kasaya çekme"));
        var key = Guid.NewGuid(); var input = new PostAccountTransfer(pos, bank, 200, Date, "POS aktarımı");
        var transfer = await service.PostAsync(key, seed.UserId, input); Assert.False(transfer.Replayed); Assert.Equal("HF-2026-000003", transfer.Transfer.Number);
        Assert.True((await service.PostAsync(key, seed.UserId, input with { Amount = 200.00m, Description = " POS aktarımı " })).Replayed);
        await Assert.ThrowsAsync<TransferConflictException>(() => service.PostAsync(key, seed.UserId, input with { Amount = 1 }));
        Assert.Equal(3, await db.AccountTransfers.CountAsync()); Assert.Equal(3, await db.TransferOutbox.CountAsync());
        var legs = await db.AccountMovements.Where(x => x.TransferOutId == key || x.TransferInId == key).ToListAsync();
        Assert.Equal(2, legs.Count); Assert.Equal(0, legs.Sum(x => x.Amount)); Assert.Equal(-200, Assert.Single(legs, x => x.Source == "TransferOut").Amount); Assert.Equal(200, Assert.Single(legs, x => x.Source == "TransferIn").Amount);
        Assert.Equal(300, await db.AccountMovements.SumAsync(x => x.Amount)); Assert.Equal(50, await db.AccountMovements.Where(x => x.AccountId == cash).SumAsync(x => x.Amount)); Assert.Equal(250, await db.AccountMovements.Where(x => x.AccountId == bank).SumAsync(x => x.Amount)); Assert.Equal(0, await db.AccountMovements.Where(x => x.AccountId == pos).SumAsync(x => x.Amount));
        Assert.Empty(await db.PartyMovements.ToListAsync()); Assert.Empty(await db.StockMovements.ToListAsync()); Assert.Equal(0, (await new SalesReportQuery(db).ReadAsync()).Totals.GrossProfit);
        var history = (await new FinancialAccountService(db).GetAsync(pos))!; Assert.Equal(key, history.Movements.Last().TransferId);
        db.ChangeTracker.Clear(); db.Remove(await db.AccountTransfers.FirstAsync()); await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync()); db.ChangeTracker.Clear();
        await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync("DELETE FROM islek.account_transfers"));
        var other = await database.SeedTenantAsync(); await using var foreign = database.Context(other.TenantId);
        Assert.Empty(await foreign.AccountTransfers.IgnoreQueryFilters().ToListAsync()); Assert.Empty(await foreign.TransferOutbox.IgnoreQueryFilters().ToListAsync());
        await using var noTenant = database.Context(null); Assert.Empty(await noTenant.AccountTransfers.IgnoreQueryFilters().ToListAsync());
    }
    [PostgresFact]
    public async Task Transfer_checks_foreign_same_accounts_opening_dates_historical_funds_and_later_cash_deficit()
    {
        var (seed, cash, bank, pos) = await Seed(); var other = await database.SeedTenantAsync(withFinancialAccounts: true); await using var db = database.Context(seed.TenantId); var service = new AccountTransferService(db);
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(Guid.NewGuid(), seed.UserId, new(cash, cash, 1, Date)));
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(Guid.NewGuid(), seed.UserId, new(cash, Guid.NewGuid(), 1, Date)));
        await using var foreign = database.Context(other.TenantId); var foreignAccount = (await foreign.FinancialAccounts.FirstAsync()).Id;
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(Guid.NewGuid(), seed.UserId, new(cash, foreignAccount, 1, Date)));
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(Guid.NewGuid(), seed.UserId, new(cash, bank, 1, Date.AddDays(-2))));
        await service.PostAsync(Guid.NewGuid(), seed.UserId, new(cash, bank, 80, Date.AddDays(1)));
        await Assert.ThrowsAsync<InsufficientTransferBalanceException>(() => service.PostAsync(Guid.NewGuid(), seed.UserId, new(bank, pos, 1, Date)));
        // Funds on the chosen date suffice, but a later posted cash withdrawal would go negative.
        await Assert.ThrowsAsync<InsufficientCashException>(() => service.PostAsync(Guid.NewGuid(), seed.UserId, new(cash, bank, 30, Date)));
        await Assert.ThrowsAsync<InsufficientTransferBalanceException>(() => service.PostAsync(Guid.NewGuid(), seed.UserId, new(pos, bank, 201, Date)));
        Assert.Single(await db.AccountTransfers.ToListAsync()); Assert.Equal(5, await db.AccountMovements.CountAsync());
    }
    [PostgresFact]
    public async Task Concurrent_transfers_share_balance_and_duplicate_requests_post_once()
    {
        var (seed, cash, bank, pos) = await Seed();
        async Task<bool?> Post(Guid key, decimal amount, Guid target) {
            await using var db = new IslekDbContext(new DbContextOptionsBuilder<IslekDbContext>().UseNpgsql(new NpgsqlConnectionStringBuilder(database.AppConnectionString) { MaxPoolSize = 10 }.ConnectionString).Options, new TestTenantContext(seed.TenantId));
            try { return (await new AccountTransferService(db).PostAsync(key, seed.UserId, new(cash, target, amount, Date))).Replayed; }
            catch (InsufficientTransferBalanceException) { return null; }
        }
        var first = await Task.WhenAll(Post(Guid.NewGuid(), 80, bank), Post(Guid.NewGuid(), 80, pos)); Assert.Single(first, x => x.HasValue); Assert.Single(first, x => !x.HasValue);
        var key = Guid.NewGuid(); var second = await Task.WhenAll(Post(key, 20, bank), Post(key, 20, bank)); Assert.Single(second, x => x == false); Assert.Single(second, x => x == true);
        await using var verify = database.Context(seed.TenantId); Assert.Equal(0, await verify.AccountMovements.Where(x => x.AccountId == cash).SumAsync(x => x.Amount)); Assert.Equal(2, await verify.AccountTransfers.CountAsync()); Assert.Equal(7, await verify.AccountMovements.CountAsync());
    }
    [PostgresFact]
    public async Task Outbox_failure_rolls_back_both_accounts_and_header_and_sequence_then_key_can_retry()
    {
        var (seed, cash, bank, _) = await Seed(); var key = Guid.NewGuid(); var input = new PostAccountTransfer(cash, bank, 70, Date);
        await using (var admin = database.Context(seed.TenantId, admin: true)) await admin.Database.ExecuteSqlRawAsync("CREATE FUNCTION islek.fail_transfer() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'injected'; END $$; CREATE TRIGGER fail_transfer BEFORE INSERT ON islek.transfer_outbox FOR EACH ROW EXECUTE FUNCTION islek.fail_transfer();");
        try {
            await using var db = database.Context(seed.TenantId); await Assert.ThrowsAsync<DbUpdateException>(() => new AccountTransferService(db).PostAsync(key, seed.UserId, input));
            await using var verify = database.Context(seed.TenantId); Assert.Empty(await verify.AccountTransfers.ToListAsync()); Assert.Empty(await verify.TransferOutbox.ToListAsync()); Assert.Equal(3, await verify.AccountMovements.CountAsync()); Assert.Equal(100, await verify.AccountMovements.Where(x => x.AccountId == cash).SumAsync(x => x.Amount)); Assert.Equal(0, await verify.AccountMovements.Where(x => x.AccountId == bank).SumAsync(x => x.Amount));
        } finally {
            await using var admin = database.Context(seed.TenantId, admin: true); await admin.Database.ExecuteSqlRawAsync("DROP TRIGGER fail_transfer ON islek.transfer_outbox; DROP FUNCTION islek.fail_transfer();");
        }
        await using var retry = database.Context(seed.TenantId); Assert.Equal(1, (await new AccountTransferService(retry).PostAsync(key, seed.UserId, input)).Transfer.Sequence);
    }
    [PostgresFact]
    public async Task Database_prevents_transfer_leg_from_pointing_to_wrong_account()
    {
        var (seed, cash, bank, pos) = await Seed(); await using var db = database.Context(seed.TenantId);
        var source = await db.FinancialAccounts.SingleAsync(x => x.Id == cash); var target = await db.FinancialAccounts.SingleAsync(x => x.Id == bank);
        var transfer = new AccountTransfer(Guid.NewGuid(), seed.TenantId, seed.UserId, "İşletme sahibi", source, target, 10, Date, 1, null, new string('A', 64));
        var outgoing = new AccountMovement(transfer, true); db.Entry(outgoing).Property(x => x.AccountId).CurrentValue = pos;
        db.AccountTransfers.Add(transfer); db.AccountMovements.Add(outgoing);
        var failure = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync()); Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, ((PostgresException)failure.InnerException!).SqlState);
    }
    [PostgresFact]
    public async Task Api_requires_owner_csrf_valid_contract_and_returns_stable_transfer_details()
    {
        using var app = new ApiHarness(database); using var owner = app.Client(); using var employee = app.Client(); using var anonymous = app.Client();
        await ApiHarness.RegisterAsync(owner); var user = await ApiHarness.RegisterAsync(employee); var tenant = await ApiHarness.CreateTenantAsync(owner); await ApiHarness.AddEmployeeAsync(owner, tenant, user);
        var cash = await TestFinancialAccounts.EnsureApiAsync(owner, tenant, "Cash"); var bank = await TestFinancialAccounts.EnsureApiAsync(owner, tenant, "Bank"); var path = $"/api/v1/tenants/{tenant}/account-transfers";
        var input = new { sourceAccountId = cash, targetAccountId = bank, amount = 100, operationDate = "2026-10-19", description = "Bankaya yatırılan" }; var key = Guid.NewGuid();
        using var noCsrf = await owner.PostAsJsonAsync(path, input); await ApiHarness.StatusAsync(noCsrf, HttpStatusCode.BadRequest);
        using var noKey = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input); await ApiHarness.StatusAsync(noKey, HttpStatusCode.BadRequest);
        using var forbidden = await ApiHarness.SendAsync(employee, HttpMethod.Post, path, input, key); await ApiHarness.StatusAsync(forbidden, HttpStatusCode.Forbidden);
        using var created = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input, key); await ApiHarness.StatusAsync(created, HttpStatusCode.Created);
        using var replay = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input, key); await ApiHarness.StatusAsync(replay, HttpStatusCode.OK); Assert.Equal(await created.Content.ReadAsStringAsync(), await replay.Content.ReadAsStringAsync());
        using var conflict = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input with { amount = 101 }, key); await ApiHarness.StatusAsync(conflict, HttpStatusCode.Conflict);
        using var details = await owner.GetAsync(path + "/" + key); await ApiHarness.StatusAsync(details, HttpStatusCode.OK); Assert.True(details.Headers.CacheControl!.NoStore); Assert.Equal("Pilot kullanıcı", (await details.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("createdByName").GetString());
        using var hidden = await employee.GetAsync(path + "/" + key); await ApiHarness.StatusAsync(hidden, HttpStatusCode.Forbidden);
        using var unauthenticated = await anonymous.GetAsync(path + "/" + key); await ApiHarness.StatusAsync(unauthenticated, HttpStatusCode.Unauthorized);
        using var same = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input with { targetAccountId = cash }, Guid.NewGuid()); await ApiHarness.StatusAsync(same, HttpStatusCode.BadRequest);
        using var missing = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, new { amount = 1, operationDate = "2026-10-19" }, Guid.NewGuid()); await ApiHarness.StatusAsync(missing, HttpStatusCode.BadRequest);
        using var exceeded = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input with { amount = 10001 }, Guid.NewGuid()); await ApiHarness.StatusAsync(exceeded, HttpStatusCode.Conflict); Assert.Equal("insufficient_transfer_balance", (await exceeded.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        var other = await ApiHarness.CreateTenantAsync(owner, "Diğer"); using var foreign = await owner.GetAsync($"/api/v1/tenants/{other}/account-transfers/{key}"); await ApiHarness.StatusAsync(foreign, HttpStatusCode.NotFound);
    }
}
