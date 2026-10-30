using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Islek.Domain.Finance;
using Islek.Domain.Tenancy;
using Islek.Infrastructure.Finance;
using Islek.Infrastructure.Persistence;
using Islek.Infrastructure.Sales;
using Islek.Tests.Identity;
using Islek.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace Islek.Tests.Finance;

public sealed class CashCountTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    private static readonly DateOnly Day = new(2026, 10, 26);
    private sealed class Clock : TimeProvider { public override DateTimeOffset GetUtcNow() => new(2026, 10, 26, 21, 0, 0, TimeSpan.Zero); }
    private static CashCountService Service(IslekDbContext db) => new(db, new Clock());
    private static PostCashCount Input(CashCountPreview p, decimal? amount = null, string? reason = null) => new(p.Date, amount ?? p.ExpectedAmount, reason, p.MovementRevision, p.CountRevision);
    private async Task<(SeededTenant Seed, Guid Cash, Guid Bank)> Seed()
    {
        var seed = await database.SeedTenantAsync(); await using var db = database.Context(seed.TenantId);
        var cash = Guid.NewGuid(); var bank = Guid.NewGuid(); var service = new FinancialAccountService(db);
        await service.OpenAsync(cash, seed.UserId, new("CASH", "Nakit kasa", FinancialAccountKind.Cash, Day.AddDays(-1), 1000, null));
        await service.OpenAsync(bank, seed.UserId, new("BANK", "Banka", FinancialAccountKind.Bank, Day.AddDays(-1), 500, null));
        return (seed, cash, bank);
    }
    private static Task<(AccountTransfer Transfer, bool Replayed)> Transfer(IslekDbContext db, SeededTenant seed, Guid from, Guid to, decimal amount, DateOnly? date = null) =>
        new AccountTransferService(db).PostAsync(Guid.NewGuid(), seed.UserId, new(from, to, amount, date ?? Day));

    [PostgresFact]
    public async Task Counts_preserve_ledger_and_history_and_difference_requires_reason_and_is_immutable()
    {
        var (seed, cash, bank) = await Seed(); await using var db = database.Context(seed.TenantId);
        await Transfer(db, seed, bank, cash, 100); await Transfer(db, seed, cash, bank, 25);
        var service = Service(db); var preview = (await service.PreviewAsync(cash, Day))!;
        Assert.Equal(1000, preview.OpeningBalance); Assert.Equal(100, preview.Inflow); Assert.Equal(25, preview.Outflow); Assert.Equal(1075, preview.ExpectedAmount);
        var activity = Assert.Single(preview.Activity); Assert.Equal(seed.UserId, activity.UserId); Assert.Equal(100, activity.Inflow); Assert.Equal(25, activity.Outflow);
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(cash, Guid.NewGuid(), seed.UserId, Input(preview, 1070)));
        var key = Guid.NewGuid(); var input = Input(preview, 1070, "Bozuk para farkı");
        var count = (await service.PostAsync(cash, key, seed.UserId, input))!.Value.Count;
        Assert.Equal(-5, count.Difference); Assert.Equal(1075, count.ExpectedAmount); Assert.Equal(1, count.Revision);
        Assert.True((await service.PostAsync(cash, key, seed.UserId, input))!.Value.Replayed);
        await Assert.ThrowsAsync<CashCountConflictException>(() => service.PostAsync(cash, key, seed.UserId, input with { CountedAmount = 1075 }));
        preview = (await service.PreviewAsync(cash, Day))!; Assert.False(preview.NeedsReview); Assert.Equal(1070, preview.LatestCount!.CountedAmount);
        var corrected = (await service.PostAsync(cash, Guid.NewGuid(), seed.UserId, Input(preview)))!.Value.Count;
        Assert.Equal(2, corrected.Revision); Assert.Equal(0, corrected.Difference);
        var history = (await service.HistoryAsync(cash, limit: 1))!; Assert.Equal(2, history.TotalCount); Assert.True(history.HasMore); Assert.Equal(corrected.Id, Assert.Single(history.Entries).Id);
        Assert.Equal(key, Assert.Single((await service.HistoryAsync(cash, offset: 1, limit: 1))!.Entries).Id);
        Assert.Equal(1075, await db.AccountMovements.Where(x => x.AccountId == cash).SumAsync(x => x.Amount));
        Assert.Equal(2, await db.CashCountOutbox.CountAsync()); Assert.Empty(await db.BusinessExpenses.ToListAsync()); Assert.Empty(await db.PartyMovements.ToListAsync());
        db.ChangeTracker.Clear(); var record = await db.CashCounts.FirstAsync(); db.Remove(record); await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync()); db.ChangeTracker.Clear();
        await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync("DELETE FROM islek.cash_counts"));
        await using var other = database.Context((await database.SeedTenantAsync()).TenantId);
        Assert.Null(await Service(other).PreviewAsync(cash, Day)); Assert.Empty(await other.CashCounts.IgnoreQueryFilters().ToListAsync()); Assert.Empty(await other.CashCountOutbox.IgnoreQueryFilters().ToListAsync());
    }

    [PostgresFact]
    public async Task Stale_and_zero_net_changes_are_detected_late_postings_mark_snapshot_but_future_dates_do_not()
    {
        var (seed, cash, bank) = await Seed(); await using var db = database.Context(seed.TenantId); var service = Service(db);
        var initial = (await service.PreviewAsync(cash, Day))!;
        // Two movements cancel out, so comparing only the balance would miss the change.
        await Transfer(db, seed, bank, cash, 20); await Transfer(db, seed, cash, bank, 20);
        await Assert.ThrowsAsync<CashCountChangedException>(() => service.PostAsync(cash, Guid.NewGuid(), seed.UserId, Input(initial)));
        var current = (await service.PreviewAsync(cash, Day))!; Assert.Equal(initial.ExpectedAmount, current.ExpectedAmount); Assert.NotEqual(initial.MovementRevision, current.MovementRevision);
        var key = Guid.NewGuid(); var input = Input(current); await service.PostAsync(cash, key, seed.UserId, input);
        await Assert.ThrowsAsync<CashCountChangedException>(() => service.PostAsync(cash, Guid.NewGuid(), seed.UserId, input));
        await Transfer(db, seed, bank, cash, 25, Day.AddDays(1)); Assert.False((await service.PreviewAsync(cash, Day))!.NeedsReview);
        await Transfer(db, seed, bank, cash, 10, Day.AddDays(-1));
        var late = (await service.PreviewAsync(cash, Day))!; Assert.True(late.NeedsReview); Assert.Equal(1010, late.ExpectedAmount); Assert.Equal(1000, late.LatestCount!.ExpectedAmount);
        // Retrying the acknowledged command always returns the original snapshot.
        Assert.True((await service.PostAsync(cash, key, seed.UserId, input))!.Value.Replayed);
        await service.PostAsync(cash, Guid.NewGuid(), seed.UserId, Input(late)); Assert.False((await service.PreviewAsync(cash, Day))!.NeedsReview);
    }

    [PostgresFact]
    public async Task Concurrent_duplicate_is_once_and_distinct_commands_from_same_preview_cannot_overwrite()
    {
        var (seed, cash, _) = await Seed(); PostCashCount input;
        await using (var db = database.Context(seed.TenantId)) input = Input((await Service(db).PreviewAsync(cash, Day))!);
        var key = Guid.NewGuid();
        async Task<bool> Post(Guid id, PostCashCount body) { await using var db = database.Context(seed.TenantId); return (await Service(db).PostAsync(cash, id, seed.UserId, body))!.Value.Replayed; }
        Assert.Single(await Task.WhenAll(Post(key, input), Post(key, input)), x => x);
        await using var read = database.Context(seed.TenantId); var next = Input((await Service(read).PreviewAsync(cash, Day))!);
        async Task<bool> Contend() { try { await Post(Guid.NewGuid(), next); return true; } catch (CashCountChangedException) { return false; } }
        var result = await Task.WhenAll(Contend(), Contend()); Assert.Single(result, x => x); Assert.Equal(2, await read.CashCounts.CountAsync());
    }

    [PostgresFact]
    public async Task Invalid_amounts_dates_bank_accounts_and_non_owner_actor_are_rejected()
    {
        var (seed, cash, bank) = await Seed(); await using var db = database.Context(seed.TenantId); var service = Service(db); var preview = (await service.PreviewAsync(cash, Day))!;
        foreach (var amount in new[] { -1m, 1000000001m, 1.001m }) await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(cash, Guid.NewGuid(), seed.UserId, Input(preview, amount, "Geçersiz")));
        await Assert.ThrowsAsync<ArgumentException>(() => service.PreviewAsync(bank, Day));
        await Assert.ThrowsAsync<ArgumentException>(() => service.PreviewAsync(cash, Day.AddDays(-2)));
        // Clock is 00:00 on 27 October in Istanbul, so 28 October is future.
        await Assert.ThrowsAsync<ArgumentException>(() => service.PreviewAsync(cash, Day.AddDays(2)));
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(cash, Guid.NewGuid(), seed.UserId, Input(preview, 1001, new string('x', 501))));
        await Assert.ThrowsAsync<SaleAccessDeniedException>(() => service.PostAsync(cash, Guid.NewGuid(), Guid.NewGuid(), Input(preview)));
        Assert.Empty(await db.CashCounts.ToListAsync()); Assert.Empty(await db.CashCountOutbox.ToListAsync());
        var zero = (await service.PostAsync(cash, Guid.NewGuid(), seed.UserId, Input(preview, 0, "Kasada nakit yok")))!.Value.Count; Assert.Equal(-1000, zero.Difference);
    }

    [PostgresFact]
    public async Task Outbox_failure_rolls_back_count_and_same_command_can_be_retried()
    {
        var (seed, cash, _) = await Seed(); var key = Guid.NewGuid(); PostCashCount input;
        await using (var db = database.Context(seed.TenantId)) input = Input((await Service(db).PreviewAsync(cash, Day))!);
        await using var admin = database.Context(seed.TenantId, admin: true);
        await admin.Database.ExecuteSqlRawAsync("CREATE FUNCTION islek.fail_cash_count() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'injected'; END $$; CREATE TRIGGER fail_cash_count BEFORE INSERT ON islek.cash_count_outbox FOR EACH ROW EXECUTE FUNCTION islek.fail_cash_count();");
        try {
            await using var db = database.Context(seed.TenantId); await Assert.ThrowsAsync<DbUpdateException>(() => Service(db).PostAsync(cash, key, seed.UserId, input));
            await using var check = database.Context(seed.TenantId); Assert.Empty(await check.CashCounts.ToListAsync()); Assert.Empty(await check.CashCountOutbox.ToListAsync());
        } finally { await admin.Database.ExecuteSqlRawAsync("DROP TRIGGER fail_cash_count ON islek.cash_count_outbox; DROP FUNCTION islek.fail_cash_count();"); }
        await using var retry = database.Context(seed.TenantId); Assert.False((await Service(retry).PostAsync(cash, key, seed.UserId, input))!.Value.Replayed);
    }

    [PostgresFact]
    public async Task Api_protects_owner_csrf_tenant_and_contract_and_cashier_activity_uses_payment_actor()
    {
        using var app = new ApiHarness(database); using var owner = app.Client(); using var cashier = app.Client(); using var anonymous = app.Client();
        await ApiHarness.RegisterAsync(owner); var uid = await ApiHarness.RegisterAsync(cashier); var tenant = await ApiHarness.CreateTenantAsync(owner); var mid = await ApiHarness.AddEmployeeAsync(owner, tenant, uid);
        await using (var db = database.Context(tenant)) { var m = await db.Memberships.SingleAsync(x => x.Id == mid); m.ConfigureSalesAccess(MembershipRole.Cashier, true, false, false, false, false, 0); await db.SaveChangesAsync(); }
        var root = $"/api/v1/tenants/{tenant}"; var cash = await TestFinancialAccounts.EnsureApiAsync(owner, tenant, "Cash"); var path = root + $"/financial-accounts/{cash}/cash-counts";
        using var created = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/products", new { sku = "DAY", name = "Hizmet", kind = "Service", unitPrice = 100, taxRate = 20, priceMode = "TaxInclusive" }); await ApiHarness.StatusAsync(created, HttpStatusCode.Created);
        var product = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        using var sale = await ApiHarness.SendAsync(cashier, HttpMethod.Post, root + "/sales", new { useGeneralCustomer = true, operationDate = "2026-10-26", immediatePayment = new { accountId = cash, method = "Cash" }, lines = new[] { new { productId = product, quantity = 1, unitPrice = 100, taxRate = 20, priceMode = "TaxInclusive" } } }, Guid.NewGuid()); await ApiHarness.StatusAsync(sale, HttpStatusCode.Created);
        var preview = (await owner.GetFromJsonAsync<CashCountPreview>(path + "/preview?date=2026-10-26"))!;
        Assert.Equal(10000, preview.OpeningBalance); Assert.Equal(100, preview.Inflow); Assert.Equal(uid, Assert.Single(preview.Activity).UserId);
        var body = Input(preview); var key = Guid.NewGuid();
        using var noCsrf = await owner.PostAsJsonAsync(path, body); await ApiHarness.StatusAsync(noCsrf, HttpStatusCode.BadRequest);
        using var noKey = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, body); await ApiHarness.StatusAsync(noKey, HttpStatusCode.BadRequest);
        using var noDate = await owner.GetAsync(path + "/preview"); await ApiHarness.StatusAsync(noDate, HttpStatusCode.BadRequest);
        using var anon = await anonymous.GetAsync(path); await ApiHarness.StatusAsync(anon, HttpStatusCode.Unauthorized);
        foreach (var suffix in new[] { "", "/preview?date=2026-10-26" }) { using var denied = await cashier.GetAsync(path + suffix); await ApiHarness.StatusAsync(denied, HttpStatusCode.Forbidden); }
        using var forbidden = await ApiHarness.SendAsync(cashier, HttpMethod.Post, path, body, key); await ApiHarness.StatusAsync(forbidden, HttpStatusCode.Forbidden);
        using var posted = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, body, key); await ApiHarness.StatusAsync(posted, HttpStatusCode.Created);
        using var replay = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, body, key); await ApiHarness.StatusAsync(replay, HttpStatusCode.OK);
        var another = await ApiHarness.CreateTenantAsync(owner); var cross = $"/api/v1/tenants/{another}/financial-accounts/{cash}/cash-counts";
        using var hidden = await owner.GetAsync(cross); await ApiHarness.StatusAsync(hidden, HttpStatusCode.NotFound);
        using var crossPost = await ApiHarness.SendAsync(owner, HttpMethod.Post, cross, body, Guid.NewGuid()); await ApiHarness.StatusAsync(crossPost, HttpStatusCode.NotFound);
    }
}
