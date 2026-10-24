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
using Xunit;

namespace Islek.Tests.Finance;

public sealed class PosCommissionDomainTests
{
    [Theory]
    [InlineData(-1)]
    [InlineData(0.001)]
    [InlineData(100)]
    [InlineData(101)]
    public void Invalid_commissions_are_rejected(decimal commission)
    {
        var tenant = Guid.NewGuid(); var user = Guid.NewGuid();
        var source = new FinancialAccount(Guid.NewGuid(), tenant, "P", "POS", FinancialAccountKind.Pos, new(2026, 10, 19), user, "Kullanıcı", new string('A', 64));
        var target = new FinancialAccount(Guid.NewGuid(), tenant, "B", "Banka", FinancialAccountKind.Bank, new(2026, 10, 19), user, "Kullanıcı", new string('A', 64));
        Assert.Throws<ArgumentException>(() => new AccountTransfer(Guid.NewGuid(), tenant, user, "Kullanıcı", source, target, 100, new(2026, 10, 19), 1, null, new string('A', 64), commission));
    }
    [Fact]
    public void Commission_requires_pos_to_bank_and_preserves_cent_amounts()
    {
        var tenant = Guid.NewGuid(); var user = Guid.NewGuid();
        FinancialAccount Card(string code, FinancialAccountKind kind) => new(Guid.NewGuid(), tenant, code, code, kind, new(2026, 10, 19), user, "Kullanıcı", new string('A', 64));
        var pos = Card("P", FinancialAccountKind.Pos); var bank = Card("B", FinancialAccountKind.Bank); var cash = Card("C", FinancialAccountKind.Cash);
        AccountTransfer Transfer(FinancialAccount from, FinancialAccount to, decimal fee) => new(Guid.NewGuid(), tenant, user, "Kullanıcı", from, to, 120.33m, new(2026, 10, 19), 1, null, new string('A', 64), fee);
        Assert.Throws<ArgumentException>(() => Transfer(bank, pos, 1)); Assert.Throws<ArgumentException>(() => Transfer(pos, cash, 1)); Assert.Throws<ArgumentException>(() => Transfer(cash, bank, 1));
        var transfer = Transfer(pos, bank, 1.11m); Assert.Equal(119.22m, transfer.NetAmount); Assert.Equal(-120.33m, new AccountMovement(transfer, true).Amount); Assert.Equal(119.22m, new AccountMovement(transfer, false).Amount);
        Assert.Equal(1.11m, new PosCommissionExpense(transfer).Amount); Assert.Throws<ArgumentException>(() => new PosCommissionExpense(Transfer(pos, bank, 0)));
    }
}

public sealed class PosCommissionTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    private static readonly DateOnly Date = new(2026, 10, 19);
    private async Task<(SeededTenant Seed, Guid Pos, Guid Bank)> Seed()
    {
        var seed = await database.SeedTenantAsync(); await using var db = database.Context(seed.TenantId); var pos = Guid.NewGuid(); var bank = Guid.NewGuid(); var accounts = new FinancialAccountService(db);
        await accounts.OpenAsync(pos, seed.UserId, new("POS", "Mağaza POS", FinancialAccountKind.Pos, Date, 1000, null));
        await accounts.OpenAsync(bank, seed.UserId, new("BANK", "Banka", FinancialAccountKind.Bank, Date, 0, null)); return (seed, pos, bank);
    }
    [PostgresFact]
    public async Task Fee_is_one_expense_net_bank_entry_and_gross_pos_exit_with_safe_replay_and_isolation()
    {
        var (seed, pos, bank) = await Seed(); await using var db = database.Context(seed.TenantId); var service = new AccountTransferService(db); var key = Guid.NewGuid();
        var input = new PostAccountTransfer(pos, bank, 1000, Date, "POS aktarımı", 20);
        var first = await service.PostAsync(key, seed.UserId, input); Assert.Equal(980, first.Transfer.NetAmount); Assert.Equal(20, first.Transfer.CommissionAmount);
        Assert.True((await service.PostAsync(key, seed.UserId, input with { CommissionAmount = 20.00m })).Replayed);
        await Assert.ThrowsAsync<TransferConflictException>(() => service.PostAsync(key, seed.UserId, input with { CommissionAmount = 21 }));
        await Assert.ThrowsAsync<TransferConflictException>(() => service.PostAsync(key, seed.UserId, input with { CommissionAmount = 0 }));
        Assert.Equal(0, await db.AccountMovements.Where(x => x.AccountId == pos).SumAsync(x => x.Amount)); Assert.Equal(980, await db.AccountMovements.Where(x => x.AccountId == bank).SumAsync(x => x.Amount));
        var expense = await db.PosCommissionExpenses.SingleAsync(); Assert.Equal(key, expense.TransferId); Assert.Equal(20, expense.Amount); Assert.Equal(Date, expense.OperationDate);
        Assert.Equal(1000, await db.AccountMovements.SumAsync(x => x.Amount) + expense.Amount); Assert.Single(await db.TransferOutbox.ToListAsync());
        Assert.Empty(await db.PartyMovements.ToListAsync()); Assert.Empty(await db.StockMovements.ToListAsync()); Assert.Equal(0, (await new SalesReportQuery(db).ReadAsync()).Totals.GrossProfit);
        var query = new PosCommissionQuery(db); var page = await query.ReadAsync(Date, Date); Assert.Equal(20, page.TotalAmount); Assert.Equal(980, Assert.Single(page.Entries).NetAmount); Assert.Equal("İşletme sahibi", page.Entries[0].CreatedByName);
        Assert.Empty((await query.ReadAsync(Date.AddDays(1))).Entries);
        db.ChangeTracker.Clear(); db.Remove(await db.PosCommissionExpenses.SingleAsync()); await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync()); db.ChangeTracker.Clear();
        var other = await database.SeedTenantAsync(); await using var foreign = database.Context(other.TenantId); Assert.Empty(await foreign.PosCommissionExpenses.IgnoreQueryFilters().ToListAsync()); Assert.Empty((await new PosCommissionQuery(foreign).ReadAsync()).Entries);
        await using var noTenant = database.Context(null); Assert.Empty(await noTenant.PosCommissionExpenses.IgnoreQueryFilters().ToListAsync());
    }
    [PostgresFact]
    public async Task Commission_failure_rolls_back_transfer_both_accounts_and_outbox_then_same_key_can_retry()
    {
        var (seed, pos, bank) = await Seed(); var key = Guid.NewGuid(); var input = new PostAccountTransfer(pos, bank, 1000, Date, CommissionAmount: 20);
        await using (var admin = database.Context(seed.TenantId, admin: true)) await admin.Database.ExecuteSqlRawAsync("CREATE FUNCTION islek.fail_commission() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'injected'; END $$; CREATE TRIGGER fail_commission BEFORE INSERT ON islek.pos_commission_expenses FOR EACH ROW EXECUTE FUNCTION islek.fail_commission();");
        try {
            await using var db = database.Context(seed.TenantId); await Assert.ThrowsAsync<DbUpdateException>(() => new AccountTransferService(db).PostAsync(key, seed.UserId, input));
            await using var verify = database.Context(seed.TenantId); Assert.Empty(await verify.AccountTransfers.ToListAsync()); Assert.Empty(await verify.PosCommissionExpenses.ToListAsync()); Assert.Empty(await verify.TransferOutbox.ToListAsync()); Assert.Equal(2, await verify.AccountMovements.CountAsync());
            Assert.Equal(1000, await verify.AccountMovements.Where(x => x.AccountId == pos).SumAsync(x => x.Amount)); Assert.Equal(0, await verify.AccountMovements.Where(x => x.AccountId == bank).SumAsync(x => x.Amount));
        } finally {
            await using var admin = database.Context(seed.TenantId, admin: true); await admin.Database.ExecuteSqlRawAsync("DROP TRIGGER fail_commission ON islek.pos_commission_expenses; DROP FUNCTION islek.fail_commission();");
        }
        await using var retry = database.Context(seed.TenantId); Assert.Equal(1, (await new AccountTransferService(retry).PostAsync(key, seed.UserId, input)).Transfer.Sequence); Assert.Single(await retry.PosCommissionExpenses.ToListAsync());
    }
    [PostgresFact]
    public async Task Date_filtered_expense_pages_cover_all_records_with_unpaginated_totals()
    {
        var (seed, pos, bank) = await Seed(); await using var db = database.Context(seed.TenantId); var service = new AccountTransferService(db);
        for (var i = 0; i < 120; i++) await service.PostAsync(Guid.NewGuid(), seed.UserId, new(pos, bank, 1, i < 60 ? Date : Date.AddDays(1), CommissionAmount: 0.1m));
        var query = new PosCommissionQuery(db); var ids = new List<Guid>();
        for (var offset = 0; offset < 120; offset += 50) {
            var page = await query.ReadAsync(offset: offset); Assert.Equal(120, page.TotalCount); Assert.Equal(12, page.TotalAmount); Assert.Equal(offset < 100, page.HasMore); ids.AddRange(page.Entries.Select(x => x.Id));
            Assert.Equal(page.Entries, (await query.ReadAsync(offset: offset)).Entries);
        }
        Assert.Equal(120, ids.Distinct().Count()); Assert.Equal(6, (await query.ReadAsync(Date, Date)).TotalAmount); Assert.Empty((await query.ReadAsync(offset: int.MaxValue)).Entries);
        await Assert.ThrowsAsync<ArgumentException>(() => query.ReadAsync(Date.AddDays(1), Date));
    }
    [PostgresFact]
    public async Task Api_exposes_expense_to_owner_validates_commission_and_preserves_zero_fee_compatibility()
    {
        using var app = new ApiHarness(database); using var owner = app.Client(); using var employee = app.Client(); using var anonymous = app.Client();
        await ApiHarness.RegisterAsync(owner); var user = await ApiHarness.RegisterAsync(employee); var tenant = await ApiHarness.CreateTenantAsync(owner); await ApiHarness.AddEmployeeAsync(owner, tenant, user);
        var pos = await TestFinancialAccounts.EnsureApiAsync(owner, tenant, "Card"); var bank = await TestFinancialAccounts.EnsureApiAsync(owner, tenant, "Bank"); var cash = await TestFinancialAccounts.EnsureApiAsync(owner, tenant, "Cash");
        var root = $"/api/v1/tenants/{tenant}"; var path = root + "/account-transfers"; var expenses = root + "/pos-commission-expenses";
        var input = new { sourceAccountId = pos, targetAccountId = bank, amount = 1000, operationDate = "2026-10-19", commissionAmount = 20m };
        foreach (var fee in new[] { -1m, 1000m, 1001m, 0.001m }) { using var invalid = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input with { commissionAmount = fee }, Guid.NewGuid()); await ApiHarness.StatusAsync(invalid, HttpStatusCode.BadRequest); }
        using var wrongSource = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input with { sourceAccountId = cash }, Guid.NewGuid()); await ApiHarness.StatusAsync(wrongSource, HttpStatusCode.BadRequest);
        using var wrongTarget = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input with { targetAccountId = cash }, Guid.NewGuid()); await ApiHarness.StatusAsync(wrongTarget, HttpStatusCode.BadRequest);
        var key = Guid.NewGuid(); using var posted = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input, key); await ApiHarness.StatusAsync(posted, HttpStatusCode.Created);
        var body = await posted.Content.ReadFromJsonAsync<JsonElement>(); Assert.Equal(20, body.GetProperty("commissionAmount").GetDecimal()); Assert.Equal(980, body.GetProperty("netAmount").GetDecimal()); Assert.Equal(key, body.GetProperty("commissionExpenseId").GetGuid());
        using var success = await owner.GetAsync(expenses); await ApiHarness.StatusAsync(success, HttpStatusCode.OK); Assert.True(success.Headers.CacheControl!.NoStore); Assert.Equal(20, (await success.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("totalAmount").GetDecimal());
        using var forbidden = await employee.GetAsync(expenses); await ApiHarness.StatusAsync(forbidden, HttpStatusCode.Forbidden);
        using var unauthenticated = await anonymous.GetAsync(expenses); await ApiHarness.StatusAsync(unauthenticated, HttpStatusCode.Unauthorized);
        foreach (var query in new[] { "?from=2026-10-20&to=2026-10-19", "?from=1999-01-01", "?to=2101-01-01", "?from=invalid", "?limit=0", "?limit=101", "?offset=-1" }) { using var invalid = await owner.GetAsync(expenses + query); await ApiHarness.StatusAsync(invalid, HttpStatusCode.BadRequest); }
        // The old body has no commission field. Adding an explicit zero must replay it rather than conflict.
        var oldKey = Guid.NewGuid(); var oldInput = new { sourceAccountId = cash, targetAccountId = bank, amount = 1, operationDate = "2026-10-19" };
        using var old = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, oldInput, oldKey); await ApiHarness.StatusAsync(old, HttpStatusCode.Created);
        using var replay = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, new { oldInput.sourceAccountId, oldInput.targetAccountId, oldInput.amount, oldInput.operationDate, commissionAmount = 0 }, oldKey); await ApiHarness.StatusAsync(replay, HttpStatusCode.OK); Assert.Equal(await old.Content.ReadAsStringAsync(), await replay.Content.ReadAsStringAsync());
        var other = await ApiHarness.CreateTenantAsync(owner, "Diğer"); Assert.Equal(0, (await owner.GetFromJsonAsync<JsonElement>($"/api/v1/tenants/{other}/pos-commission-expenses")).GetProperty("totalCount").GetInt32());
    }
}
