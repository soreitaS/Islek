using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Islek.Domain.Finance;
using Islek.Domain.Payments;
using Islek.Domain.Purchasing;
using Islek.Domain.Sales;
using Islek.Infrastructure.Finance;
using Islek.Infrastructure.Inventory;
using Islek.Infrastructure.Parties;
using Islek.Infrastructure.Persistence;
using Islek.Infrastructure.Purchasing;
using Islek.Infrastructure.Reports;
using Islek.Tests.Identity;
using Islek.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace Islek.Tests.Purchasing;

public sealed class SupplierRefundTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    private static readonly DateOnly Date = new(2026, 10, 20);
    private async Task<(SeededTenant Seed, GoodsReceipt Receipt)> Seed(bool paid = true, decimal returned = 2)
    {
        var seed = await database.SeedTenantAsync(withFinancialAccounts: true); await using var db = database.Context(seed.TenantId);
        var supplier = (await db.Parties.SingleAsync()).Id;
        var receipt = (await new GoodsReceiptService(db).PostAsync(Guid.NewGuid(), seed.UserId, new(supplier, Date, null,
            [new(seed.ProductId, 2, 120, 20, PriceMode.TaxInclusive)]))).Receipt;
        if (paid) await new SupplierPaymentService(db).PostAsync(receipt.Id, Guid.NewGuid(), seed.UserId,
            new(240, PaymentMethod.Bank, Date, AccountId: TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Bank)));
        if (returned > 0) await new PurchaseReturnService(db).PostAsync(receipt.Id, Guid.NewGuid(), seed.UserId, new(Date, "Hasarlı", [new(receipt.Lines[0].Id, returned)]));
        return (seed, receipt);
    }
    private IslekDbContext ConcurrentContext(Guid tenant) => new(new DbContextOptionsBuilder<IslekDbContext>().UseNpgsql(
        new NpgsqlConnectionStringBuilder(database.AppConnectionString) { MaxPoolSize = 10 }.ConnectionString).Options, new TestTenantContext(tenant));

    [PostgresFact]
    public async Task Partial_then_full_refund_credits_cash_bank_reduces_supplier_receivable_and_replays_after_closure()
    {
        var (seed, receipt) = await Seed(); await using var db = database.Context(seed.TenantId);
        var cash = TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Cash); var bank = TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Bank);
        var stock = await StockStateQuery.ReadAsync(db, seed.ProductId); var profit = await new ProfitabilityQuery(db).ReadAsync();
        var service = new SupplierRefundService(db); var key = Guid.NewGuid(); var input = new RecordSupplierRefund(100, PaymentMethod.Cash, Date, " İlk iade ", cash);
        var first = await service.PostAsync(receipt.Id, key, seed.UserId, input);
        Assert.False(first.Replayed); Assert.Equal("TI-2026-000001", first.Refund.Number); Assert.Equal("İşletme sahibi", first.Refund.CreatedByName); Assert.Equal("İlk iade", first.Refund.Reference);
        var totals = await ReceiptSettlementQuery.Read(db, [receipt.Id]).SingleAsync();
        Assert.Equal(240, totals.PaidAmount); Assert.Equal(100, totals.RefundedAmount); Assert.Equal(140, totals.NetPaidAmount); Assert.Equal(140, totals.RefundDueAmount); Assert.Equal(0, totals.RemainingAmount);
        Assert.Equal(10100, await db.AccountMovements.Where(x => x.AccountId == cash).SumAsync(x => x.Amount)); Assert.Equal(140, await db.PartyMovements.SumAsync(x => x.Amount));
        Assert.True((await service.PostAsync(receipt.Id, key, seed.UserId, input with { Amount = 100.00m, Reference = "İlk iade" })).Replayed);
        await Assert.ThrowsAsync<SupplierRefundConflictException>(() => service.PostAsync(receipt.Id, key, seed.UserId, input with { AccountId = bank }));
        await Assert.ThrowsAsync<SupplierRefundExceedsDueException>(() => service.PostAsync(receipt.Id, Guid.NewGuid(), seed.UserId, input with { Amount = 140.01m }));
        await service.PostAsync(receipt.Id, Guid.NewGuid(), seed.UserId, new(140, PaymentMethod.Bank, Date, AccountId: bank));
        totals = await ReceiptSettlementQuery.Read(db, [receipt.Id]).SingleAsync(); Assert.Equal(0, totals.RefundDueAmount); Assert.Equal(0, totals.NetPaidAmount); Assert.Equal(0, totals.RemainingAmount);
        Assert.Equal(0, await db.PartyMovements.SumAsync(x => x.Amount)); Assert.Equal(9900, await db.AccountMovements.Where(x => x.AccountId == bank).SumAsync(x => x.Amount));
        Assert.True((await service.PostAsync(receipt.Id, key, seed.UserId, input)).Replayed);
        Assert.Equal(stock, await StockStateQuery.ReadAsync(db, seed.ProductId)); Assert.Equal(profit.PeriodResult, (await new ProfitabilityQuery(db).ReadAsync()).PeriodResult);
        Assert.Equal(2, await db.SupplierRefunds.CountAsync()); Assert.Equal(2, await db.SupplierRefundOutbox.CountAsync()); Assert.Equal(2, await db.AccountMovements.CountAsync(x => x.SupplierRefundId != null));
        var statement = (await new PartyStatementQuery(db).ReadAsync(receipt.SupplierId))!;
        Assert.Equal(0, statement.ClosingBalance); Assert.Equal(2, statement.Entries.Count(x => x.Type == StatementEntryType.SupplierRefund));
        Assert.All(statement.Entries.Where(x => x.Type == StatementEntryType.SupplierRefund), x => { Assert.True(x.Credit > 0); Assert.Equal(receipt.Number, x.RelatedReceiptNumber); Assert.NotNull(x.PaymentMethod); });
        var history = (await new FinancialAccountService(db).GetAsync(cash))!; Assert.Equal("SupplierRefund", history.Movements.Last().Source); Assert.Equal(100, history.Movements.Last().Amount);
        await Assert.ThrowsAsync<SupplierPaymentExceedsRemainingException>(() => new SupplierPaymentService(db).PostAsync(receipt.Id, Guid.NewGuid(), seed.UserId, new(1, PaymentMethod.Bank, Date, AccountId: bank)));
    }

    [PostgresFact]
    public async Task Unpaid_returns_and_paid_receipts_without_returns_cannot_create_money()
    {
        foreach (var scenario in new[] { (Paid: false, Returned: 2m), (Paid: true, Returned: 0m) })
        {
            var (seed, receipt) = await Seed(scenario.Paid, scenario.Returned); await using var db = database.Context(seed.TenantId);
            await Assert.ThrowsAsync<SupplierRefundExceedsDueException>(() => new SupplierRefundService(db).PostAsync(receipt.Id, Guid.NewGuid(), seed.UserId,
                new(1, PaymentMethod.Cash, Date, AccountId: TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Cash))));
            Assert.Empty(await db.SupplierRefunds.ToListAsync()); Assert.Empty(await db.AccountMovements.Where(x => x.SupplierRefundId != null).ToListAsync());
        }
    }

    [PostgresFact]
    public async Task Later_product_return_creates_only_the_additional_credit_after_money_was_received()
    {
        var (seed, receipt) = await Seed(returned: 1); await using var db = database.Context(seed.TenantId);
        var bank = TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Bank); var service = new SupplierRefundService(db);
        await service.PostAsync(receipt.Id, Guid.NewGuid(), seed.UserId, new(120, PaymentMethod.Bank, Date, AccountId: bank));
        var first = await ReceiptSettlementQuery.Read(db, [receipt.Id]).SingleAsync(); Assert.Equal(120, first.NetPaidAmount); Assert.Equal(120, first.AdjustedTotalAmount); Assert.Equal(0, first.RefundDueAmount); Assert.Equal(0, first.RemainingAmount);
        await new PurchaseReturnService(db).PostAsync(receipt.Id, Guid.NewGuid(), seed.UserId, new(Date.AddDays(1), "Kalan", [new(receipt.Lines[0].Id, 1)]));
        Assert.Equal(120, (await ReceiptSettlementQuery.Read(db, [receipt.Id]).SingleAsync()).RefundDueAmount);
        await service.PostAsync(receipt.Id, Guid.NewGuid(), seed.UserId, new(120, PaymentMethod.Bank, Date.AddDays(1), AccountId: bank));
        Assert.Equal(0, (await ReceiptSettlementQuery.Read(db, [receipt.Id]).SingleAsync()).RefundDueAmount);
    }

    [PostgresFact]
    public async Task Source_dates_precision_account_kind_opening_and_tenant_boundaries_are_enforced()
    {
        var (seed, receipt) = await Seed(returned: 0); var other = await database.SeedTenantAsync(withFinancialAccounts: true); await using var db = database.Context(seed.TenantId);
        await new PurchaseReturnService(db).PostAsync(receipt.Id, Guid.NewGuid(), seed.UserId, new(Date.AddDays(1), "İade", [new(receipt.Lines[0].Id, 2)]));
        var service = new SupplierRefundService(db); var input = new RecordSupplierRefund(10, PaymentMethod.Cash, Date.AddDays(1), AccountId: TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Cash));
        foreach (var amount in new[] { 0m, -1m, 0.001m }) await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(receipt.Id, Guid.NewGuid(), seed.UserId, input with { Amount = amount }));
        foreach (var method in new[] { PaymentMethod.Card, (PaymentMethod)999 }) await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(receipt.Id, Guid.NewGuid(), seed.UserId, input with { Method = method }));
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(receipt.Id, Guid.NewGuid(), seed.UserId, input with { OperationDate = Date }));
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(receipt.Id, Guid.NewGuid(), seed.UserId, input with { OperationDate = new(2101, 1, 1) }));
        await Assert.ThrowsAsync<AccountRequiredException>(() => service.PostAsync(receipt.Id, Guid.NewGuid(), seed.UserId, input with { AccountId = null }));
        foreach (var account in new[] { Guid.NewGuid(), TestFinancialAccounts.Id(other.TenantId, PaymentMethod.Cash), TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Card), TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Bank) })
            await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(receipt.Id, Guid.NewGuid(), seed.UserId, input with { AccountId = account }));
        var futureAccount = Guid.NewGuid(); await new FinancialAccountService(db).OpenAsync(futureAccount, seed.UserId, new("FUTURE", "Banka", FinancialAccountKind.Bank, Date.AddDays(2), 0, null));
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(receipt.Id, Guid.NewGuid(), seed.UserId, input with { Method = PaymentMethod.Bank, AccountId = futureAccount }));
        await service.PostAsync(receipt.Id, Guid.NewGuid(), seed.UserId, input);
        await using var foreign = database.Context(other.TenantId);
        await Assert.ThrowsAsync<SupplierRefundReceiptNotFoundException>(() => new SupplierRefundService(foreign).PostAsync(receipt.Id, Guid.NewGuid(), other.UserId, input));
        Assert.Empty(await foreign.SupplierRefunds.IgnoreQueryFilters().ToListAsync()); Assert.Empty(await foreign.SupplierRefundOutbox.IgnoreQueryFilters().ToListAsync());
        await using var noTenant = database.Context(null); Assert.Empty(await noTenant.SupplierRefunds.IgnoreQueryFilters().ToListAsync());
        var denied = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync("DELETE FROM islek.supplier_refunds")); Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, denied.SqlState);
        db.ChangeTracker.Clear(); db.Remove(await db.SupplierRefunds.FirstAsync()); await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
    }

    [PostgresFact]
    public async Task Concurrent_refunds_cannot_exceed_credit_and_duplicate_commands_post_once()
    {
        var (seed, receipt) = await Seed();
        async Task<bool?> Post(Guid key, decimal amount) {
            await using var db = ConcurrentContext(seed.TenantId);
            try { return (await new SupplierRefundService(db).PostAsync(receipt.Id, key, seed.UserId, new(amount, PaymentMethod.Bank, Date, AccountId: TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Bank)))).Replayed; }
            catch (SupplierRefundExceedsDueException) { return null; }
        }
        var first = await Task.WhenAll(Post(Guid.NewGuid(), 200), Post(Guid.NewGuid(), 200)); Assert.Single(first, x => x.HasValue); Assert.Single(first, x => !x.HasValue);
        var key = Guid.NewGuid(); var same = await Task.WhenAll(Post(key, 40), Post(key, 40)); Assert.Single(same, x => x == true); Assert.Single(same, x => x == false);
        await using var check = database.Context(seed.TenantId); Assert.Equal(240, await check.SupplierRefunds.SumAsync(x => x.Amount)); Assert.Equal(2, await check.SupplierRefundOutbox.CountAsync()); Assert.Equal(0, await check.PartyMovements.SumAsync(x => x.Amount));
    }

    [PostgresFact]
    public async Task Concurrent_product_return_and_money_refund_keep_only_the_unpaid_credit()
    {
        var (seed, receipt) = await Seed(returned: 1);
        async Task Return() { await using var db = ConcurrentContext(seed.TenantId); await new PurchaseReturnService(db).PostAsync(receipt.Id, Guid.NewGuid(), seed.UserId, new(Date, "Kalan", [new(receipt.Lines[0].Id, 1)])); }
        async Task Refund() { await using var db = ConcurrentContext(seed.TenantId); await new SupplierRefundService(db).PostAsync(receipt.Id, Guid.NewGuid(), seed.UserId, new(120, PaymentMethod.Cash, Date, AccountId: TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Cash))); }
        await Task.WhenAll(Return(), Refund());
        await using var check = database.Context(seed.TenantId); var settlement = await ReceiptSettlementQuery.Read(check, [receipt.Id]).SingleAsync();
        Assert.Equal(120, settlement.RefundDueAmount); Assert.Equal(120, await check.PartyMovements.SumAsync(x => x.Amount)); Assert.Equal(0, await check.StockMovements.SumAsync(x => x.Quantity));
    }

    [PostgresFact]
    public async Task Outbox_failure_rolls_back_money_party_and_document_then_retry_keeps_sequence()
    {
        var (seed, receipt) = await Seed(); var key = Guid.NewGuid(); var bank = TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Bank); var input = new RecordSupplierRefund(100, PaymentMethod.Bank, Date, AccountId: bank);
        await using var admin = database.Context(seed.TenantId, admin: true);
        await admin.Database.ExecuteSqlRawAsync("CREATE FUNCTION islek.fail_supplier_refund() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'injected'; END $$; CREATE TRIGGER fail_supplier_refund BEFORE INSERT ON islek.supplier_refund_outbox FOR EACH ROW EXECUTE FUNCTION islek.fail_supplier_refund();");
        try {
            await using var db = database.Context(seed.TenantId); await Assert.ThrowsAsync<DbUpdateException>(() => new SupplierRefundService(db).PostAsync(receipt.Id, key, seed.UserId, input));
            await using var check = database.Context(seed.TenantId); Assert.Empty(await check.SupplierRefunds.ToListAsync()); Assert.Empty(await check.SupplierRefundOutbox.ToListAsync()); Assert.Empty(await check.PartyMovements.Where(x => x.SupplierRefundId != null).ToListAsync()); Assert.Empty(await check.AccountMovements.Where(x => x.SupplierRefundId != null).ToListAsync());
            Assert.Equal(9760, await check.AccountMovements.Where(x => x.AccountId == bank).SumAsync(x => x.Amount)); Assert.Equal(240, (await ReceiptSettlementQuery.Read(check, [receipt.Id]).SingleAsync()).RefundDueAmount);
        } finally { await admin.Database.ExecuteSqlRawAsync("DROP TRIGGER fail_supplier_refund ON islek.supplier_refund_outbox; DROP FUNCTION islek.fail_supplier_refund();"); }
        await using var retry = database.Context(seed.TenantId); Assert.Equal(1, (await new SupplierRefundService(retry).PostAsync(receipt.Id, key, seed.UserId, input)).Refund.Sequence);
    }

    [PostgresFact]
    public async Task Composite_account_key_rejects_ledger_entry_for_the_wrong_account()
    {
        var (seed, receipt) = await Seed(); await using var db = database.Context(seed.TenantId);
        var account = await db.FinancialAccounts.SingleAsync(x => x.Id == TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Cash));
        var refund = new SupplierRefund(Guid.NewGuid(), seed.TenantId, seed.UserId, receipt, 10, PaymentMethod.Cash, Date, 1, new string('A', 64), null, account, "Kullanıcı");
        var movement = new AccountMovement(refund); db.Entry(movement).Property(x => x.AccountId).CurrentValue = TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Bank);
        db.SupplierRefunds.Add(refund); db.AccountMovements.Add(movement);
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync()); Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, ((PostgresException)error.InnerException!).SqlState);
    }

    [PostgresFact]
    public async Task Api_requires_owner_csrf_cash_bank_and_exposes_updated_settlement_statement_and_history()
    {
        using var app = new ApiHarness(database); using var owner = app.Client(); using var employee = app.Client(); using var anonymous = app.Client();
        await ApiHarness.RegisterAsync(owner); var user = await ApiHarness.RegisterAsync(employee); var tenant = await ApiHarness.CreateTenantAsync(owner); await ApiHarness.AddEmployeeAsync(owner, tenant, user);
        var root = $"/api/v1/tenants/{tenant}";
        using var p = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/products", new { sku = "P", name = "Ürün", kind = "Stock", unitPrice = 120, taxRate = 20, priceMode = "TaxInclusive" }); await ApiHarness.StatusAsync(p, HttpStatusCode.Created); var product = (await p.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        using var c = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/parties", new { code = "S", name = "Tedarikçi", isSupplier = true, isCustomer = false }); await ApiHarness.StatusAsync(c, HttpStatusCode.Created); var supplier = (await c.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        using var r = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/goods-receipts", new { supplierId = supplier, operationDate = "2026-10-20", lines = new[] { new { productId = product, quantity = 2, unitPrice = 120, taxRate = 20, priceMode = "TaxInclusive" } } }, Guid.NewGuid()); await ApiHarness.StatusAsync(r, HttpStatusCode.Created);
        var receipt = await r.Content.ReadFromJsonAsync<JsonElement>(); var id = receipt.GetProperty("id").GetGuid(); var line = receipt.GetProperty("lines")[0].GetProperty("id").GetGuid(); var bank = await TestFinancialAccounts.EnsureApiAsync(owner, tenant, "Bank"); var pos = await TestFinancialAccounts.EnsureApiAsync(owner, tenant, "Card");
        using var pay = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + $"/goods-receipts/{id}/payments", new { amount = 240, method = "Bank", accountId = bank, operationDate = "2026-10-20" }, Guid.NewGuid()); await ApiHarness.StatusAsync(pay, HttpStatusCode.Created);
        using var ret = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + $"/goods-receipts/{id}/returns", new { operationDate = "2026-10-20", reason = "İade", lines = new[] { new { receiptLineId = line, quantity = 2 } } }, Guid.NewGuid()); await ApiHarness.StatusAsync(ret, HttpStatusCode.Created);
        var path = root + $"/goods-receipts/{id}/refunds"; var key = Guid.NewGuid(); var input = new { amount = 100m, method = "Bank", accountId = bank, operationDate = "2026-10-20", reference = "İade alındı" };
        using var noAuth = await anonymous.GetAsync(path); await ApiHarness.StatusAsync(noAuth, HttpStatusCode.Unauthorized);
        using var hidden = await employee.GetAsync(path); await ApiHarness.StatusAsync(hidden, HttpStatusCode.Forbidden);
        using var denied = await ApiHarness.SendAsync(employee, HttpMethod.Post, path, input, Guid.NewGuid()); await ApiHarness.StatusAsync(denied, HttpStatusCode.Forbidden);
        using var noCsrf = await owner.PostAsJsonAsync(path, input); await ApiHarness.StatusAsync(noCsrf, HttpStatusCode.BadRequest);
        using var noKey = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input); await ApiHarness.StatusAsync(noKey, HttpStatusCode.BadRequest);
        foreach (var invalid in new object[] { input with { amount = 0 }, input with { amount = 0.001m }, input with { method = "Card", accountId = pos }, input with { method = "Unknown" }, input with { accountId = pos }, input with { operationDate = "2026-10-19" }, new { amount = 1, method = "Bank", operationDate = "2026-10-20" }, new { input.amount, input.method, input.accountId, input.operationDate, extra = 1 } }) {
            using var bad = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, invalid, Guid.NewGuid()); await ApiHarness.StatusAsync(bad, HttpStatusCode.BadRequest);
        }
        using var posted = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input, key); await ApiHarness.StatusAsync(posted, HttpStatusCode.Created);
        using var replay = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input, key); await ApiHarness.StatusAsync(replay, HttpStatusCode.OK); Assert.Equal(await posted.Content.ReadAsStringAsync(), await replay.Content.ReadAsStringAsync());
        var doc = await posted.Content.ReadFromJsonAsync<JsonElement>(); Assert.Equal("Pilot kullanıcı", doc.GetProperty("createdByName").GetString()); Assert.Equal("TI-2026-000001", doc.GetProperty("number").GetString());
        using var get = await owner.GetAsync(posted.Headers.Location); await ApiHarness.StatusAsync(get, HttpStatusCode.OK); Assert.True(get.Headers.CacheControl!.NoStore);
        using var excess = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input with { amount = 140.01m }, Guid.NewGuid()); await ApiHarness.StatusAsync(excess, HttpStatusCode.Conflict); Assert.Equal("supplier_refund_exceeds_due", (await excess.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        using var conflict = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input with { amount = 99 }, key); await ApiHarness.StatusAsync(conflict, HttpStatusCode.Conflict);
        foreach (var url in new[] { root + $"/goods-receipts/{id}", root + $"/goods-receipts/{id}/payments", path }) {
            var result = await owner.GetFromJsonAsync<JsonElement>(url); Assert.Equal(140, result.GetProperty("refundDueAmount").GetDecimal()); Assert.Equal(100, result.GetProperty("refundedAmount").GetDecimal()); Assert.Equal(140, result.GetProperty("netPaidAmount").GetDecimal()); Assert.Equal(0, result.GetProperty("remainingAmount").GetDecimal());
        }
        var list = await owner.GetFromJsonAsync<JsonElement>(root + "/goods-receipts"); Assert.Equal(140, list[0].GetProperty("refundDueAmount").GetDecimal());
        var statement = await owner.GetFromJsonAsync<JsonElement>(root + $"/parties/{supplier}/statement"); Assert.Equal(140, statement.GetProperty("closingBalance").GetDecimal()); var entry = Assert.Single(statement.GetProperty("entries").EnumerateArray(), x => x.GetProperty("type").GetString() == "SupplierRefund"); Assert.Equal(100, entry.GetProperty("credit").GetDecimal()); Assert.Equal(receipt.GetProperty("number").GetString(), entry.GetProperty("relatedReceiptNumber").GetString());
        var balances = await owner.GetFromJsonAsync<JsonElement>(root + "/goods-receipts/supplier-balances"); Assert.Equal(-140, balances[0].GetProperty("payable").GetDecimal());
        var account = await owner.GetFromJsonAsync<JsonElement>(root + $"/financial-accounts/{bank}"); Assert.Equal(9860, account.GetProperty("account").GetProperty("balance").GetDecimal()); Assert.Equal("SupplierRefund", account.GetProperty("movements")[2].GetProperty("source").GetString());
        var other = await ApiHarness.CreateTenantAsync(owner, "Diğer"); using var foreign = await owner.GetAsync($"/api/v1/tenants/{other}/goods-receipts/{id}/refunds/{key}"); await ApiHarness.StatusAsync(foreign, HttpStatusCode.NotFound);
    }
}
