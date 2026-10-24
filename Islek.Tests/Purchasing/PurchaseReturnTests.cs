using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Islek.Domain.Payments;
using Islek.Domain.Purchasing;
using Islek.Domain.Sales;
using Islek.Infrastructure.Catalog;
using Islek.Infrastructure.Inventory;
using Islek.Infrastructure.Parties;
using Islek.Infrastructure.Persistence;
using Islek.Infrastructure.Purchasing;
using Islek.Infrastructure.Reports;
using Islek.Infrastructure.Sales;
using Islek.Tests.Identity;
using Islek.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace Islek.Tests.Purchasing;

public sealed class PurchaseReturnTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    private static readonly DateOnly Date = new(2026, 10, 20);
    private async Task<(SeededTenant Seed, GoodsReceipt Receipt)> Seed(decimal quantity = 10, decimal price = 120, bool twoLines = false)
    {
        var seed = await database.SeedTenantAsync(withFinancialAccounts: true); await using var db = database.Context(seed.TenantId);
        var party = (await db.Parties.SingleAsync()).Id;
        var lines = twoLines ? new ReceiptLineInput[] { new(seed.ProductId, 1, 120, 20, PriceMode.TaxInclusive), new(seed.ProductId, 1, 240, 20, PriceMode.TaxInclusive) }
            : [new(seed.ProductId, quantity, price, 20, PriceMode.TaxInclusive)];
        var receipt = (await new GoodsReceiptService(db).PostAsync(Guid.NewGuid(), seed.UserId, new(party, Date, null, lines))).Receipt;
        return (seed, receipt);
    }
    private IslekDbContext ConcurrentContext(Guid tenant) => new(new DbContextOptionsBuilder<IslekDbContext>().UseNpgsql(
        new NpgsqlConnectionStringBuilder(database.AppConnectionString) { MaxPoolSize = 10 }.ConnectionString).Options, new TestTenantContext(tenant));

    [PostgresFact]
    public async Task Partial_and_full_returns_use_original_cents_reduce_stock_and_debt_and_replay_after_depletion()
    {
        var (seed, receipt) = await Seed(3, 0.3333m); var line = Assert.Single(receipt.Lines); await using var db = database.Context(seed.TenantId);
        var service = new PurchaseReturnService(db); var key = Guid.NewGuid(); var input = new PostPurchaseReturn(Date, "Hasarlı", [new(line.Id, 1)]);
        var first = await service.PostAsync(receipt.Id, key, seed.UserId, input);
        Assert.False(first.Replayed); Assert.Equal("AI-2026-000001", first.Return.Number); Assert.Equal("İşletme sahibi", first.Return.CreatedByName);
        Assert.True((await service.PostAsync(receipt.Id, key, seed.UserId, input with { Reason = " Hasarlı ", Lines = [new(line.Id, 1.0000m)] })).Replayed);
        await Assert.ThrowsAsync<PurchaseReturnConflictException>(() => service.PostAsync(receipt.Id, key, seed.UserId, input with { Reason = "Farklı" }));
        await service.PostAsync(receipt.Id, Guid.NewGuid(), seed.UserId, input);
        await service.PostAsync(receipt.Id, Guid.NewGuid(), seed.UserId, input);
        Assert.Equal(receipt.NetAmount, await db.PurchaseReturns.SumAsync(x => x.NetAmount)); Assert.Equal(receipt.TaxAmount, await db.PurchaseReturns.SumAsync(x => x.TaxAmount));
        Assert.Equal(receipt.TotalAmount, await db.PurchaseReturns.SumAsync(x => x.TotalAmount));
        Assert.Equal(0, await db.StockMovements.SumAsync(x => x.Quantity)); Assert.Equal(0, await db.StockMovements.SumAsync(x => x.NetCost)); Assert.Equal(0, await db.PartyMovements.SumAsync(x => x.Amount));
        Assert.True((await service.PostAsync(receipt.Id, key, seed.UserId, input)).Replayed);
        await Assert.ThrowsAsync<PurchaseReturnExceedsQuantityException>(() => service.PostAsync(receipt.Id, Guid.NewGuid(), seed.UserId, input));
        Assert.Equal(3, await db.PurchaseReturnOutbox.CountAsync()); Assert.Equal(3, await db.StockMovements.CountAsync(x => x.PurchaseReturnLineId != null));
        var statement = (await new PartyStatementQuery(db).ReadAsync(receipt.SupplierId))!;
        Assert.Equal(0, statement.ClosingBalance); Assert.Equal(3, statement.Entries.Count(x => x.Type == StatementEntryType.PurchaseReturn));
        Assert.All(statement.Entries.Where(x => x.Type == StatementEntryType.PurchaseReturn), x => { Assert.True(x.Amount >= 0); Assert.Equal(receipt.Number, x.RelatedReceiptNumber); Assert.Null(x.PaymentMethod); });
        var history = (await new StockMovementQuery(db).ReadAsync(seed.ProductId, Date, Date, offset: 1, limit: 2))!;
        Assert.Equal(4, history.TotalCount); Assert.Equal(3, history.OutgoingTotal); Assert.Equal(0, history.ClosingQuantity); Assert.Equal(2, history.Entries.Count);
        Assert.All(history.Entries, x => Assert.Equal(StockEntryType.PurchaseReturn, x.Type));
    }

    [PostgresFact]
    public async Task Moving_average_remains_valid_and_valuation_difference_is_reported_on_return_date()
    {
        var (seed, receipt) = await Seed(2, 240); await using var db = database.Context(seed.TenantId);
        await new SaleService(db).PostAsync(Guid.NewGuid(), seed.UserId, new(receipt.SupplierId, Date, null, [new(seed.ProductId, 1, 360, 20, PriceMode.TaxInclusive)]));
        await new GoodsReceiptService(db).PostAsync(Guid.NewGuid(), seed.UserId, new(receipt.SupplierId, Date, null, [new(seed.ProductId, 1, 0, 20, PriceMode.TaxInclusive)]));
        var posted = (await new PurchaseReturnService(db).PostAsync(receipt.Id, Guid.NewGuid(), seed.UserId, new(Date.AddDays(1), "İade", [new(receipt.Lines[0].Id, 2)]))).Return;
        Assert.Equal(400, posted.NetAmount); Assert.Equal(200, posted.NetCost);
        Assert.Equal(0, await db.StockMovements.SumAsync(x => x.Quantity)); Assert.Equal(0, await db.StockMovements.SumAsync(x => x.NetCost));
        var before = await new ProfitabilityQuery(db).ReadAsync(Date, Date); Assert.Equal(100, before.PeriodResult); Assert.Equal(0, before.PurchaseReturnAdjustment);
        var after = await new ProfitabilityQuery(db).ReadAsync(Date.AddDays(1), Date.AddDays(1)); Assert.Equal(200, after.PurchaseReturnAdjustment); Assert.Equal(200, after.PeriodResult); Assert.Equal(0, after.Sales.GrossProfit);
        Assert.Equal(100, (await new SalesReportQuery(db).ReadAsync()).Totals.GrossProfit);
        Assert.Equal(Date.AddDays(1), (await StockStateQuery.ReadAsync(db, seed.ProductId)).MinimumDate);
    }

    [PostgresFact]
    public async Task Returns_reduce_payment_limit_and_paid_receipts_show_refund_due_without_cash_entry()
    {
        var (seed, receipt) = await Seed(2); await using var db = database.Context(seed.TenantId); var bank = TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Bank);
        var pay = new SupplierPaymentService(db); var paymentKey = Guid.NewGuid(); var payment = new RecordSupplierPayment(100, PaymentMethod.Bank, Date, AccountId: bank);
        await pay.PostAsync(receipt.Id, paymentKey, seed.UserId, payment);
        var service = new PurchaseReturnService(db);
        await service.PostAsync(receipt.Id, Guid.NewGuid(), seed.UserId, new(Date, "Kısmi", [new(receipt.Lines[0].Id, 1)]));
        await Assert.ThrowsAsync<SupplierPaymentExceedsRemainingException>(() => pay.PostAsync(receipt.Id, Guid.NewGuid(), seed.UserId, payment with { Amount = 21 }));
        await pay.PostAsync(receipt.Id, Guid.NewGuid(), seed.UserId, payment with { Amount = 20 });
        await service.PostAsync(receipt.Id, Guid.NewGuid(), seed.UserId, new(Date, "Kalan", [new(receipt.Lines[0].Id, 1)]));
        var settlement = await ReceiptSettlementQuery.Read(db, [receipt.Id]).SingleAsync();
        Assert.Equal(0, settlement.RemainingAmount); Assert.Equal(0, settlement.AdjustedTotalAmount); Assert.Equal(240, settlement.ReturnedAmount); Assert.Equal(120, settlement.RefundDueAmount);
        Assert.Equal(120, await db.PartyMovements.SumAsync(x => x.Amount)); Assert.Equal(9880, await db.AccountMovements.Where(x => x.AccountId == bank).SumAsync(x => x.Amount));
        Assert.True((await pay.PostAsync(receipt.Id, paymentKey, seed.UserId, payment)).Replayed);
    }

    [PostgresFact]
    public async Task Repeated_product_lines_share_stock_and_dates_and_original_line_identity_are_enforced()
    {
        var (seed, receipt) = await Seed(twoLines: true); await using var db = database.Context(seed.TenantId); var lines = receipt.Lines.OrderBy(x => x.Position).ToArray();
        var sale = new SaleService(db); await sale.PostAsync(Guid.NewGuid(), seed.UserId, new(receipt.SupplierId, Date, null, [new(seed.ProductId, 1, 360, 20, PriceMode.TaxInclusive)]));
        var service = new PurchaseReturnService(db); var input = new PostPurchaseReturn(Date, "İade", [new(lines[0].Id, 1), new(lines[1].Id, 1)]);
        await Assert.ThrowsAsync<InsufficientStockException>(() => service.PostAsync(receipt.Id, Guid.NewGuid(), seed.UserId, input));
        Assert.Empty(await db.PurchaseReturns.ToListAsync());
        // Clear uncommitted tracked rows after the deliberately failed multi-line post.
        db.ChangeTracker.Clear();
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(receipt.Id, Guid.NewGuid(), seed.UserId, input with { Lines = [new(lines[0].Id, 0.5m), new(lines[0].Id, 0.5m)] }));
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(receipt.Id, Guid.NewGuid(), seed.UserId, input with { Lines = [new(Guid.NewGuid(), 1)] }));
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(receipt.Id, Guid.NewGuid(), seed.UserId, input with { Lines = [new(lines[0].Id, 0.00001m)] }));
        await new StockCountService(db).PostAsync(seed.ProductId, Guid.NewGuid(), seed.UserId, new(1, 3, 1, Date.AddDays(1), "Kontrol"));
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(receipt.Id, Guid.NewGuid(), seed.UserId, input with { Lines = [new(lines[1].Id, 1)] }));
        var last = await service.PostAsync(receipt.Id, Guid.NewGuid(), seed.UserId, input with { OperationDate = Date.AddDays(1), Lines = [new(lines[0].Id, 1)] });
        Assert.Equal(120, last.Return.TotalAmount); Assert.Equal(150, last.Return.NetCost);
        Assert.Equal(-50, (await new ProfitabilityQuery(db).ReadAsync(Date.AddDays(1))).PurchaseReturnAdjustment);
    }

    [PostgresFact]
    public async Task Concurrent_returns_cannot_exceed_quantity_and_identical_commands_post_once()
    {
        var (seed, receipt) = await Seed(2); var line = receipt.Lines[0];
        async Task<bool?> Return(Guid key, decimal quantity) {
            await using var db = ConcurrentContext(seed.TenantId);
            try { return (await new PurchaseReturnService(db).PostAsync(receipt.Id, key, seed.UserId, new(Date, "İade", [new(line.Id, quantity)]))).Replayed; }
            catch (PurchaseReturnExceedsQuantityException) { return null; }
            catch (InsufficientStockException) { return null; }
        }
        var first = await Task.WhenAll(Return(Guid.NewGuid(), 1.5m), Return(Guid.NewGuid(), 1.5m)); Assert.Single(first, x => x.HasValue); Assert.Single(first, x => !x.HasValue);
        var key = Guid.NewGuid(); var same = await Task.WhenAll(Return(key, 0.5m), Return(key, 0.5m)); Assert.Single(same, x => x == true); Assert.Single(same, x => x == false);
        await using var check = database.Context(seed.TenantId); Assert.Equal(0, await check.StockMovements.SumAsync(x => x.Quantity)); Assert.Equal(2, await check.PurchaseReturnOutbox.CountAsync());
    }

    [PostgresFact]
    public async Task Return_and_sale_share_stock_lock_and_return_and_payment_leave_valid_settlement()
    {
        var (seed, receipt) = await Seed(2);
        async Task Return() {
            await using var db = ConcurrentContext(seed.TenantId);
            try { await new PurchaseReturnService(db).PostAsync(receipt.Id, Guid.NewGuid(), seed.UserId, new(Date, "İade", [new(receipt.Lines[0].Id, 2)])); }
            catch (InsufficientStockException) { }
        }
        async Task Sell() {
            await using var db = ConcurrentContext(seed.TenantId);
            try { await new SaleService(db).PostAsync(Guid.NewGuid(), seed.UserId, new(receipt.SupplierId, Date, null, [new(seed.ProductId, 2, 120, 20, PriceMode.TaxInclusive)])); }
            catch (InsufficientStockException) { }
        }
        await Task.WhenAll(Return(), Sell());
        await using (var check = database.Context(seed.TenantId)) {
            Assert.Equal(0, await check.StockMovements.SumAsync(x => x.Quantity));
            Assert.Equal(1, await check.PurchaseReturns.CountAsync() + await check.Sales.CountAsync());
        }
        var (paidSeed, paidReceipt) = await Seed(2);
        async Task PaidReturn() { await using var db = ConcurrentContext(paidSeed.TenantId); await new PurchaseReturnService(db).PostAsync(paidReceipt.Id, Guid.NewGuid(), paidSeed.UserId, new(Date, "İade", [new(paidReceipt.Lines[0].Id, 1)])); }
        async Task Pay() {
            await using var db = ConcurrentContext(paidSeed.TenantId);
            try { await new SupplierPaymentService(db).PostAsync(paidReceipt.Id, Guid.NewGuid(), paidSeed.UserId, new(240, PaymentMethod.Bank, Date, AccountId: TestFinancialAccounts.Id(paidSeed.TenantId, PaymentMethod.Bank))); }
            catch (SupplierPaymentExceedsRemainingException) { }
        }
        await Task.WhenAll(PaidReturn(), Pay());
        await using var final = database.Context(paidSeed.TenantId); var settlement = await ReceiptSettlementQuery.Read(final, [paidReceipt.Id]).SingleAsync();
        Assert.Equal(120, settlement.ReturnedAmount); Assert.True(settlement.PaidAmount is 0 or 240);
        Assert.Equal(settlement.AdjustedTotalAmount - settlement.PaidAmount, settlement.RemainingAmount - settlement.RefundDueAmount);
    }

    [PostgresFact]
    public async Task Outbox_failure_rolls_back_document_stock_and_party_then_retry_has_no_sequence_gap()
    {
        var (seed, receipt) = await Seed(); var key = Guid.NewGuid(); var input = new PostPurchaseReturn(Date, "İade", [new(receipt.Lines[0].Id, 1)]);
        await using var admin = database.Context(seed.TenantId, admin: true);
        await admin.Database.ExecuteSqlRawAsync("CREATE FUNCTION islek.fail_purchase_return() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'injected'; END $$; CREATE TRIGGER fail_purchase_return BEFORE INSERT ON islek.purchase_return_outbox FOR EACH ROW EXECUTE FUNCTION islek.fail_purchase_return();");
        try {
            await using var db = database.Context(seed.TenantId); await Assert.ThrowsAsync<DbUpdateException>(() => new PurchaseReturnService(db).PostAsync(receipt.Id, key, seed.UserId, input));
            await using var check = database.Context(seed.TenantId); Assert.Empty(await check.PurchaseReturns.ToListAsync()); Assert.Empty(await check.PurchaseReturnLines.ToListAsync()); Assert.Empty(await check.PurchaseReturnOutbox.ToListAsync());
            Assert.Equal(10, await check.StockMovements.SumAsync(x => x.Quantity)); Assert.Equal(-1200, await check.PartyMovements.SumAsync(x => x.Amount));
        } finally { await admin.Database.ExecuteSqlRawAsync("DROP TRIGGER fail_purchase_return ON islek.purchase_return_outbox; DROP FUNCTION islek.fail_purchase_return();"); }
        await using var retry = database.Context(seed.TenantId); Assert.Equal(1, (await new PurchaseReturnService(retry).PostAsync(receipt.Id, key, seed.UserId, input)).Return.Sequence);
    }

    [PostgresFact]
    public async Task Tenant_rls_immutable_documents_and_composite_line_keys_protect_purchase_returns()
    {
        var (seed, receipt) = await Seed(); await using var db = database.Context(seed.TenantId); var input = new PostPurchaseReturn(Date, "İade", [new(receipt.Lines[0].Id, 1)]);
        var document = (await new PurchaseReturnService(db).PostAsync(receipt.Id, Guid.NewGuid(), seed.UserId, input)).Return;
        var other = await database.SeedTenantAsync(); await using var foreign = database.Context(other.TenantId);
        await Assert.ThrowsAsync<ReturnReceiptNotFoundException>(() => new PurchaseReturnService(foreign).PostAsync(receipt.Id, Guid.NewGuid(), other.UserId, input));
        Assert.Empty(await foreign.PurchaseReturns.IgnoreQueryFilters().ToListAsync()); Assert.Empty(await foreign.PurchaseReturnLines.IgnoreQueryFilters().ToListAsync()); Assert.Empty(await foreign.PurchaseReturnOutbox.IgnoreQueryFilters().ToListAsync());
        await using var noTenant = database.Context(null); Assert.Empty(await noTenant.PurchaseReturns.IgnoreQueryFilters().ToListAsync());
        var denied = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync("DELETE FROM islek.purchase_returns")); Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, denied.SqlState);
        db.ChangeTracker.Clear(); db.Remove(await db.PurchaseReturns.FirstAsync()); await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync()); db.ChangeTracker.Clear();
        var forged = new PurchaseReturn(Guid.NewGuid(), seed.TenantId, seed.UserId, receipt, Date, 2, "İade", new string('A', 64), "Kullanıcı");
        var wrongLine = forged.AddLine(receipt.Lines[0], 1, new(0, 0, 0, 0), 100);
        db.Entry(wrongLine).Property(x => x.ProductId).CurrentValue = Guid.NewGuid(); db.PurchaseReturns.Add(forged);
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync()); Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, ((PostgresException)error.InnerException!).SqlState);
    }

    [PostgresFact]
    public async Task Api_requires_owner_csrf_valid_fields_and_preserves_receipt_line_ids_and_replay()
    {
        using var app = new ApiHarness(database); using var owner = app.Client(); using var employee = app.Client(); using var anonymous = app.Client();
        await ApiHarness.RegisterAsync(owner); var user = await ApiHarness.RegisterAsync(employee); var tenant = await ApiHarness.CreateTenantAsync(owner); await ApiHarness.AddEmployeeAsync(owner, tenant, user);
        var root = $"/api/v1/tenants/{tenant}";
        using var productResponse = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/products", new { sku = "P", name = "Ürün", kind = "Stock", unit = "Adet", unitPrice = 1, taxRate = 20, priceMode = "TaxExclusive" });
        await ApiHarness.StatusAsync(productResponse, HttpStatusCode.Created); var product = (await productResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        using var partyResponse = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/parties", new { code = "S", name = "Tedarikçi", isSupplier = true, isCustomer = false });
        await ApiHarness.StatusAsync(partyResponse, HttpStatusCode.Created); var party = (await partyResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        using var receiptResponse = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/goods-receipts", new { supplierId = party, operationDate = "2026-10-20", lines = new[] { new { productId = product, quantity = 2, unitPrice = 120, taxRate = 20, priceMode = "TaxInclusive" } } }, Guid.NewGuid());
        await ApiHarness.StatusAsync(receiptResponse, HttpStatusCode.Created); var receipt = await receiptResponse.Content.ReadFromJsonAsync<JsonElement>(); var id = receipt.GetProperty("id").GetGuid(); var line = receipt.GetProperty("lines")[0].GetProperty("id").GetGuid();
        var path = root + $"/goods-receipts/{id}/returns"; var key = Guid.NewGuid(); var input = new { operationDate = "2026-10-20", reason = "Hasarlı", lines = new[] { new { receiptLineId = line, quantity = 2m } } };
        using var noAuth = await anonymous.GetAsync(path); await ApiHarness.StatusAsync(noAuth, HttpStatusCode.Unauthorized);
        using var forbidden = await employee.GetAsync(path); await ApiHarness.StatusAsync(forbidden, HttpStatusCode.Forbidden);
        using var noCsrf = await owner.PostAsJsonAsync(path, input); await ApiHarness.StatusAsync(noCsrf, HttpStatusCode.BadRequest);
        using var noKey = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input); await ApiHarness.StatusAsync(noKey, HttpStatusCode.BadRequest);
        foreach (var invalid in new object[] { input with { reason = " " }, input with { operationDate = "2026-10-19" }, input with { lines = new[] { new { receiptLineId = line, quantity = 0m } } }, input with { lines = new[] { new { receiptLineId = line, quantity = 0.00001m } } }, input with { lines = new[] { new { receiptLineId = Guid.NewGuid(), quantity = 1m } } }, new { input.operationDate, input.reason, lines = new object?[] { null } } }) {
            using var invalidResponse = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, invalid, Guid.NewGuid()); await ApiHarness.StatusAsync(invalidResponse, HttpStatusCode.BadRequest);
        }
        using var posted = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input, key); await ApiHarness.StatusAsync(posted, HttpStatusCode.Created);
        using var replay = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input, key); await ApiHarness.StatusAsync(replay, HttpStatusCode.OK); Assert.Equal(await posted.Content.ReadAsStringAsync(), await replay.Content.ReadAsStringAsync());
        var document = await posted.Content.ReadFromJsonAsync<JsonElement>(); Assert.Equal(240, document.GetProperty("totalAmount").GetDecimal()); Assert.Equal("Pilot kullanıcı", document.GetProperty("createdByName").GetString());
        using var get = await owner.GetAsync(path + "/" + key); await ApiHarness.StatusAsync(get, HttpStatusCode.OK); Assert.True(get.Headers.CacheControl!.NoStore);
        var list = await owner.GetFromJsonAsync<JsonElement>(path); Assert.Single(list.GetProperty("returns").EnumerateArray()); Assert.Equal(0, list.GetProperty("returnableLines")[0].GetProperty("returnableQuantity").GetDecimal());
        using var excess = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input, Guid.NewGuid()); await ApiHarness.StatusAsync(excess, HttpStatusCode.Conflict);
        Assert.Equal("purchase_return_exceeds_quantity", (await excess.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        var other = await ApiHarness.CreateTenantAsync(owner, "Diğer"); using var hidden = await owner.GetAsync($"/api/v1/tenants/{other}/goods-receipts/{id}/returns/{key}"); await ApiHarness.StatusAsync(hidden, HttpStatusCode.NotFound);
    }
}
