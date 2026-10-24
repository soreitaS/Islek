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

public sealed class BusinessExpenseDomainTests
{
    private static FinancialAccount Account(Guid tenant, Guid user, FinancialAccountKind kind = FinancialAccountKind.Cash) => new(Guid.NewGuid(), tenant, "A", "Hesap", kind, new(2026, 10, 19), user, "Kullanıcı", new string('A', 64));
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(0.001)]
    [InlineData(1000000001)]
    public void Expense_rejects_invalid_amount(decimal amount)
    {
        var tenant = Guid.NewGuid(); var user = Guid.NewGuid();
        Assert.Throws<ArgumentException>(() => new BusinessExpense(Guid.NewGuid(), tenant, user, "Kullanıcı", Account(tenant, user), ExpenseCategory.Rent, amount, new(2026, 10, 19), 1, "Kira", null, new string('A', 64)));
    }
    [Fact]
    public void Expense_requires_cash_or_bank_valid_category_date_description_and_same_tenant()
    {
        var tenant = Guid.NewGuid(); var user = Guid.NewGuid();
        BusinessExpense Create(FinancialAccount account, ExpenseCategory category, DateOnly date, string description) => new(Guid.NewGuid(), tenant, user, "Kullanıcı", account, category, 1.25m, date, 1, description, " REF ", new string('A', 64));
        Assert.Throws<ArgumentException>(() => Create(Account(tenant, user, FinancialAccountKind.Pos), ExpenseCategory.Rent, new(2026, 10, 19), "Kira"));
        Assert.Throws<ArgumentException>(() => Create(Account(Guid.NewGuid(), user), ExpenseCategory.Rent, new(2026, 10, 19), "Kira"));
        Assert.Throws<ArgumentException>(() => Create(Account(tenant, user), (ExpenseCategory)999, new(2026, 10, 19), "Kira"));
        Assert.Throws<ArgumentException>(() => Create(Account(tenant, user), ExpenseCategory.Rent, new(2026, 10, 18), "Kira"));
        Assert.Throws<ArgumentException>(() => Create(Account(tenant, user), ExpenseCategory.Rent, new(2026, 10, 19), "  "));
        var expense = Create(Account(tenant, user, FinancialAccountKind.Bank), ExpenseCategory.Shipping, new(2026, 10, 19), " Kargo ");
        Assert.Equal("Kargo", expense.Description); Assert.Equal("REF", expense.Reference); Assert.Equal("GD-2026-000001", expense.Number); Assert.Equal(-1.25m, new AccountMovement(expense).Amount);
    }
}

public sealed class BusinessExpenseTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    private static readonly DateOnly Date = new(2026, 10, 19);
    private async Task<(SeededTenant Seed, Guid Cash, Guid Bank, Guid Pos)> Seed()
    {
        var seed = await database.SeedTenantAsync(); await using var db = database.Context(seed.TenantId);
        async Task<Guid> Open(string code, FinancialAccountKind kind, decimal balance) { var id = Guid.NewGuid(); await new FinancialAccountService(db).OpenAsync(id, seed.UserId, new(code, code, kind, Date.AddDays(-1), balance, null)); return id; }
        return (seed, await Open("C", FinancialAccountKind.Cash, 100), await Open("B", FinancialAccountKind.Bank, 1000), await Open("P", FinancialAccountKind.Pos, 0));
    }
    [PostgresFact]
    public async Task Paid_expense_debits_account_once_is_immutable_isolated_and_leaves_sales_stock_and_party_unchanged()
    {
        var (seed, cash, bank, _) = await Seed(); await using var db = database.Context(seed.TenantId); var service = new BusinessExpenseService(db); var key = Guid.NewGuid();
        var input = new PostBusinessExpense(cash, ExpenseCategory.Rent, 100, Date, "Kira", "REF");
        var first = await service.PostAsync(key, seed.UserId, input); Assert.Equal("GD-2026-000001", first.Expense.Number); Assert.Equal("İşletme sahibi", first.Expense.CreatedByName);
        Assert.True((await service.PostAsync(key, seed.UserId, input with { Amount = 100.00m, Description = " Kira ", Reference = " REF " })).Replayed);
        await Assert.ThrowsAsync<ExpenseConflictException>(() => service.PostAsync(key, seed.UserId, input with { AccountId = bank }));
        await service.PostAsync(Guid.NewGuid(), seed.UserId, new(bank, ExpenseCategory.Electricity, 1500, Date, "Elektrik"));
        Assert.Equal(0, await db.AccountMovements.Where(x => x.AccountId == cash).SumAsync(x => x.Amount)); Assert.Equal(-500, await db.AccountMovements.Where(x => x.AccountId == bank).SumAsync(x => x.Amount));
        Assert.Equal(2, await db.AccountMovements.CountAsync(x => x.ExpenseId != null)); Assert.Equal(2, await db.BusinessExpenses.CountAsync()); Assert.Equal(2, await db.ExpenseOutbox.CountAsync());
        var history = (await new FinancialAccountService(db).GetAsync(cash))!; Assert.Equal(key, history.Movements.Last().ExpenseId);
        Assert.Empty(await db.StockMovements.ToListAsync()); Assert.Empty(await db.PartyMovements.ToListAsync()); Assert.Empty(await db.PosCommissionExpenses.ToListAsync()); Assert.Equal(0, (await new SalesReportQuery(db).ReadAsync()).Totals.GrossProfit);
        db.ChangeTracker.Clear(); db.Remove(await db.BusinessExpenses.FirstAsync()); await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync()); db.ChangeTracker.Clear();
        await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync("DELETE FROM islek.business_expenses"));
        var other = await database.SeedTenantAsync(); await using var foreign = database.Context(other.TenantId);
        Assert.Empty(await foreign.BusinessExpenses.IgnoreQueryFilters().ToListAsync()); Assert.Empty(await foreign.ExpenseOutbox.IgnoreQueryFilters().ToListAsync()); Assert.Empty((await new BusinessExpenseService(foreign).ReadAsync()).Entries);
        await using var noTenant = database.Context(null); Assert.Empty(await noTenant.BusinessExpenses.IgnoreQueryFilters().ToListAsync());
    }
    [PostgresFact]
    public async Task Expense_rejects_foreign_pos_and_early_account_and_protects_later_cash_balance()
    {
        var (seed, cash, bank, pos) = await Seed(); var other = await database.SeedTenantAsync(withFinancialAccounts: true); await using var db = database.Context(seed.TenantId); var service = new BusinessExpenseService(db);
        var input = new PostBusinessExpense(cash, ExpenseCategory.Other, 10, Date, "Gider");
        await using var foreign = database.Context(other.TenantId); var foreignAccount = (await foreign.FinancialAccounts.FirstAsync()).Id;
        foreach (var account in new[] { foreignAccount, Guid.NewGuid(), pos }) await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(Guid.NewGuid(), seed.UserId, input with { AccountId = account }));
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(Guid.NewGuid(), seed.UserId, input with { OperationDate = Date.AddDays(-2) }));
        await service.PostAsync(Guid.NewGuid(), seed.UserId, input with { Amount = 80, OperationDate = Date.AddDays(1) });
        await Assert.ThrowsAsync<InsufficientCashException>(() => service.PostAsync(Guid.NewGuid(), seed.UserId, input with { Amount = 30 }));
        await Assert.ThrowsAsync<InsufficientCashException>(() => service.PostAsync(Guid.NewGuid(), seed.UserId, input with { Amount = 21, OperationDate = Date.AddDays(1) }));
        Assert.Single(await db.BusinessExpenses.ToListAsync()); Assert.Equal(20, await db.AccountMovements.Where(x => x.AccountId == cash).SumAsync(x => x.Amount));
    }
    [PostgresFact]
    public async Task Concurrent_expenses_share_cash_balance_and_same_key_posts_once()
    {
        var (seed, cash, _, _) = await Seed();
        async Task<bool?> Post(Guid key, decimal amount) {
            await using var db = new IslekDbContext(new DbContextOptionsBuilder<IslekDbContext>().UseNpgsql(new NpgsqlConnectionStringBuilder(database.AppConnectionString) { MaxPoolSize = 10 }.ConnectionString).Options, new TestTenantContext(seed.TenantId));
            try { return (await new BusinessExpenseService(db).PostAsync(key, seed.UserId, new(cash, ExpenseCategory.Maintenance, amount, Date, "Bakım"))).Replayed; }
            catch (InsufficientCashException) { return null; }
        }
        var first = await Task.WhenAll(Post(Guid.NewGuid(), 80), Post(Guid.NewGuid(), 80)); Assert.Single(first, x => x.HasValue); Assert.Single(first, x => !x.HasValue);
        var key = Guid.NewGuid(); var second = await Task.WhenAll(Post(key, 20), Post(key, 20)); Assert.Single(second, x => x == false); Assert.Single(second, x => x == true);
        await using var check = database.Context(seed.TenantId); Assert.Equal(2, await check.BusinessExpenses.CountAsync()); Assert.Equal(2, await check.ExpenseOutbox.CountAsync()); Assert.Equal(0, await check.AccountMovements.Where(x => x.AccountId == cash).SumAsync(x => x.Amount));
    }
    [PostgresFact]
    public async Task Outbox_failure_rolls_back_expense_and_account_then_key_retries_without_sequence_gap()
    {
        var (seed, cash, _, _) = await Seed(); var key = Guid.NewGuid(); var input = new PostBusinessExpense(cash, ExpenseCategory.Water, 50, Date, "Su gideri");
        await using (var admin = database.Context(seed.TenantId, admin: true)) await admin.Database.ExecuteSqlRawAsync("CREATE FUNCTION islek.fail_expense() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'injected'; END $$; CREATE TRIGGER fail_expense BEFORE INSERT ON islek.expense_outbox FOR EACH ROW EXECUTE FUNCTION islek.fail_expense();");
        try {
            await using var db = database.Context(seed.TenantId); await Assert.ThrowsAsync<DbUpdateException>(() => new BusinessExpenseService(db).PostAsync(key, seed.UserId, input));
            await using var check = database.Context(seed.TenantId); Assert.Empty(await check.BusinessExpenses.ToListAsync()); Assert.Empty(await check.ExpenseOutbox.ToListAsync()); Assert.Equal(3, await check.AccountMovements.CountAsync()); Assert.Equal(100, await check.AccountMovements.Where(x => x.AccountId == cash).SumAsync(x => x.Amount));
        } finally { await using var admin = database.Context(seed.TenantId, admin: true); await admin.Database.ExecuteSqlRawAsync("DROP TRIGGER fail_expense ON islek.expense_outbox; DROP FUNCTION islek.fail_expense();"); }
        await using var retry = database.Context(seed.TenantId); Assert.Equal(1, (await new BusinessExpenseService(retry).PostAsync(key, seed.UserId, input)).Expense.Sequence);
    }
    [PostgresFact]
    public async Task Filters_and_pages_include_all_expenses_with_full_period_totals()
    {
        var (seed, _, bank, _) = await Seed(); await using var db = database.Context(seed.TenantId); var service = new BusinessExpenseService(db);
        for (var i = 0; i < 120; i++) await service.PostAsync(Guid.NewGuid(), seed.UserId, new(bank, i % 2 == 0 ? ExpenseCategory.Rent : ExpenseCategory.Electricity, 1, i < 60 ? Date : Date.AddDays(1), "Gider"));
        var ids = new List<Guid>();
        for (var offset = 0; offset < 120; offset += 50) {
            var page = await service.ReadAsync(offset: offset); Assert.Equal(120, page.TotalCount); Assert.Equal(120, page.TotalAmount); Assert.Equal(offset < 100, page.HasMore); ids.AddRange(page.Entries.Select(x => x.Id));
            Assert.Equal(page.Entries, (await service.ReadAsync(offset: offset)).Entries);
        }
        Assert.Equal(120, ids.Distinct().Count()); var selected = await service.ReadAsync(Date, Date, ExpenseCategory.Rent); Assert.Equal(30, selected.TotalAmount); Assert.Equal(30, selected.TotalCount);
        Assert.Empty((await service.ReadAsync(Date.AddDays(2))).Entries); Assert.Empty((await service.ReadAsync(offset: int.MaxValue)).Entries);
        await Assert.ThrowsAsync<ArgumentException>(() => service.ReadAsync(Date.AddDays(1), Date)); await Assert.ThrowsAsync<ArgumentException>(() => service.ReadAsync(category: (ExpenseCategory)999));
    }
    [PostgresFact]
    public async Task Database_rejects_expense_movement_pointing_to_different_account()
    {
        var (seed, cash, bank, _) = await Seed(); await using var db = database.Context(seed.TenantId); var account = await db.FinancialAccounts.SingleAsync(x => x.Id == cash);
        var expense = new BusinessExpense(Guid.NewGuid(), seed.TenantId, seed.UserId, "Kullanıcı", account, ExpenseCategory.Other, 1, Date, 1, "Gider", null, new string('A', 64));
        var movement = new AccountMovement(expense); db.Entry(movement).Property(x => x.AccountId).CurrentValue = bank; db.BusinessExpenses.Add(expense); db.AccountMovements.Add(movement);
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync()); Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, ((PostgresException)error.InnerException!).SqlState);
    }
    [PostgresFact]
    public async Task Api_requires_owner_csrf_and_valid_fields_returns_stable_audited_expense_and_account_history()
    {
        using var app = new ApiHarness(database); using var owner = app.Client(); using var employee = app.Client(); using var anonymous = app.Client();
        await ApiHarness.RegisterAsync(owner); var user = await ApiHarness.RegisterAsync(employee); var tenant = await ApiHarness.CreateTenantAsync(owner); await ApiHarness.AddEmployeeAsync(owner, tenant, user);
        var cash = await TestFinancialAccounts.EnsureApiAsync(owner, tenant, "Cash"); var path = $"/api/v1/tenants/{tenant}/business-expenses"; var key = Guid.NewGuid();
        var input = new { accountId = cash, category = "Rent", amount = 50.25m, operationDate = "2026-10-20", description = "Ekim kira", reference = "BELGE-1" };
        using var unauthenticated = await anonymous.GetAsync(path); await ApiHarness.StatusAsync(unauthenticated, HttpStatusCode.Unauthorized);
        using var forbidden = await ApiHarness.SendAsync(employee, HttpMethod.Post, path, input, key); await ApiHarness.StatusAsync(forbidden, HttpStatusCode.Forbidden);
        using var noCsrf = await owner.PostAsJsonAsync(path, input); await ApiHarness.StatusAsync(noCsrf, HttpStatusCode.BadRequest);
        using var noKey = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input); await ApiHarness.StatusAsync(noKey, HttpStatusCode.BadRequest);
        using var posted = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input, key); await ApiHarness.StatusAsync(posted, HttpStatusCode.Created);
        using var replay = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input, key); await ApiHarness.StatusAsync(replay, HttpStatusCode.OK); Assert.Equal(await posted.Content.ReadAsStringAsync(), await replay.Content.ReadAsStringAsync());
        var result = await posted.Content.ReadFromJsonAsync<JsonElement>(); Assert.Equal(cash, result.GetProperty("accountId").GetGuid()); Assert.Equal("Pilot kullanıcı", result.GetProperty("createdByName").GetString()); Assert.Equal("GD-2026-000001", result.GetProperty("number").GetString());
        using var get = await owner.GetAsync(path + "/" + key); await ApiHarness.StatusAsync(get, HttpStatusCode.OK); Assert.True(get.Headers.CacheControl!.NoStore);
        using var hidden = await employee.GetAsync(path); await ApiHarness.StatusAsync(hidden, HttpStatusCode.Forbidden);
        using var hiddenDetail = await employee.GetAsync(path + "/" + key); await ApiHarness.StatusAsync(hiddenDetail, HttpStatusCode.Forbidden);
        using var conflict = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input with { amount = 51 }, key); await ApiHarness.StatusAsync(conflict, HttpStatusCode.Conflict);
        foreach (var body in new object[] { input with { amount = 0 }, input with { amount = 0.001m }, input with { category = "Unknown" }, input with { description = "   " }, input with { operationDate = "1999-01-01" }, new { category = "Rent", amount = 1, operationDate = "2026-10-20", description = "Gider" } }) { using var invalid = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, body, Guid.NewGuid()); await ApiHarness.StatusAsync(invalid, HttpStatusCode.BadRequest); }
        using var excessive = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input with { amount = 10001 }, Guid.NewGuid()); await ApiHarness.StatusAsync(excessive, HttpStatusCode.Conflict); Assert.Equal("insufficient_cash", (await excessive.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        foreach (var query in new[] { "?category=Unknown", "?category=999", "?from=invalid", "?from=2026-10-21&to=2026-10-20", "?to=2101-01-01", "?offset=-1", "?limit=0", "?limit=101" }) { using var invalid = await owner.GetAsync(path + query); await ApiHarness.StatusAsync(invalid, HttpStatusCode.BadRequest); }
        var history = await owner.GetFromJsonAsync<JsonElement>($"/api/v1/tenants/{tenant}/financial-accounts/{cash}"); Assert.Equal(9949.75m, history.GetProperty("account").GetProperty("balance").GetDecimal()); Assert.Equal(key, history.GetProperty("movements")[1].GetProperty("expenseId").GetGuid());
        var other = await ApiHarness.CreateTenantAsync(owner, "Diğer"); using var foreign = await owner.GetAsync($"/api/v1/tenants/{other}/business-expenses/{key}"); await ApiHarness.StatusAsync(foreign, HttpStatusCode.NotFound);
    }
}
