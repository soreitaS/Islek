using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Islek.Domain.Finance;
using Islek.Domain.Payments;
using Islek.Domain.Sales;
using Islek.Infrastructure.Finance;
using Islek.Infrastructure.Payments;
using Islek.Infrastructure.Persistence;
using Islek.Infrastructure.Purchasing;
using Islek.Infrastructure.Refunds;
using Islek.Infrastructure.Returns;
using Islek.Infrastructure.Sales;
using Islek.Tests.Identity;
using Islek.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;
using Npgsql;

namespace Islek.Tests.Finance;

public sealed class AccountPostingTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    private static readonly DateOnly Date = new(2026, 10, 19);
    private async Task<(SeededTenant Seed, Guid Party, Guid Receipt, Sale Sale)> Seed()
    {
        var seed = await database.SeedTenantAsync(); await using var db = database.Context(seed.TenantId);
        var party = await db.Parties.SingleAsync();
        var receipt = await new GoodsReceiptService(db).PostAsync(Guid.NewGuid(), seed.UserId, new(party.Id, Date.AddDays(-1), null, [new(seed.ProductId, 10, 120, 20, PriceMode.TaxInclusive)]));
        var sale = await new SaleService(db).PostAsync(Guid.NewGuid(), seed.UserId, new(party.Id, Date.AddDays(-1), null, [new(seed.ProductId, 2, 120, 20, PriceMode.TaxInclusive)]));
        return (seed, party.Id, receipt.Receipt.Id, sale.Sale);
    }
    private static async Task<Guid> Open(IslekDbContext db, SeededTenant seed, string code, FinancialAccountKind kind, decimal balance, DateOnly? date = null)
    {
        var key = Guid.NewGuid(); await new FinancialAccountService(db).OpenAsync(key, seed.UserId, new(code, code, kind, date ?? Date.AddDays(-1), balance, null)); return key;
    }
    [PostgresFact]
    public async Task Collections_refunds_and_supplier_payments_post_signed_linked_movements_once()
    {
        var (seed, _, receipt, sale) = await Seed(); await using var db = database.Context(seed.TenantId);
        var cash = await Open(db, seed, "C", FinancialAccountKind.Cash, 0); var bank = await Open(db, seed, "B", FinancialAccountKind.Bank, 1000); var pos = await Open(db, seed, "P", FinancialAccountKind.Pos, 0);
        var key = Guid.NewGuid(); var input = new ReceiveSalePayment(100, PaymentMethod.Cash, Date, AccountId: cash);
        await new SalePaymentService(db).PostAsync(sale.Id, key, seed.UserId, input);
        Assert.True((await new SalePaymentService(db).PostAsync(sale.Id, key, seed.UserId, input)).Replayed);
        await Assert.ThrowsAsync<PaymentConflictException>(() => new SalePaymentService(db).PostAsync(sale.Id, key, seed.UserId, input with { AccountId = bank }));
        await new SalePaymentService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, new(140, PaymentMethod.Card, Date, AccountId: pos));
        await new SaleReturnService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, new(Date, "İade", [new(sale.Lines[0].Id, 2)]));
        await new SaleRefundService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, new(60, PaymentMethod.Cash, Date, AccountId: cash));
        await new SaleRefundService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, new(180, PaymentMethod.Bank, Date, AccountId: bank));
        await new SupplierPaymentService(db).PostAsync(receipt, Guid.NewGuid(), seed.UserId, new(500, PaymentMethod.Bank, Date, AccountId: bank));
        var supplierKey = Guid.NewGuid(); var supplierInput = new RecordSupplierPayment(700, PaymentMethod.Card, Date, AccountId: bank);
        await new SupplierPaymentService(db).PostAsync(receipt, supplierKey, seed.UserId, supplierInput);
        Assert.True((await new SupplierPaymentService(db).PostAsync(receipt, supplierKey, seed.UserId, supplierInput)).Replayed);
        var accounts = new FinancialAccountService(db);
        Assert.Equal(40, (await accounts.GetAsync(cash))!.Account.Balance); Assert.Equal(-380, (await accounts.GetAsync(bank))!.Account.Balance); Assert.Equal(140, (await accounts.GetAsync(pos))!.Account.Balance);
        Assert.Equal(9, await db.AccountMovements.CountAsync()); Assert.Equal(2, await db.AccountMovements.CountAsync(x => x.PaymentId != null)); Assert.Equal(2, await db.AccountMovements.CountAsync(x => x.RefundId != null)); Assert.Equal(2, await db.AccountMovements.CountAsync(x => x.SupplierPaymentId != null));
        Assert.All(await db.SalePayments.ToListAsync(), x => { Assert.NotNull(x.AccountId); Assert.NotNull(x.AccountCode); Assert.NotNull(x.AccountName); });
        Assert.Equal(0, (await SaleSettlementQuery.Read(db, [sale.Id]).SingleAsync()).NetPaidAmount); Assert.Equal(0, (await ReceiptSettlementQuery.Read(db, [receipt]).SingleAsync()).RemainingAmount);
        Assert.Equal(10, await db.StockMovements.SumAsync(x => x.Quantity));
    }
    [PostgresFact]
    public async Task Account_is_required_same_tenant_compatible_and_open_on_operation_date_and_cash_never_goes_negative()
    {
        var (seed, _, receipt, sale) = await Seed(); var other = await database.SeedTenantAsync(); await using var db = database.Context(seed.TenantId);
        var cash = await Open(db, seed, "C", FinancialAccountKind.Cash, 0); var bank = await Open(db, seed, "B", FinancialAccountKind.Bank, 0);
        var future = await Open(db, seed, "F", FinancialAccountKind.Cash, 0, Date.AddDays(5));
        await using var foreign = database.Context(other.TenantId); var foreignCash = await Open(foreign, other, "C", FinancialAccountKind.Cash, 1000);
        var service = new SalePaymentService(db); var input = new ReceiveSalePayment(100, PaymentMethod.Cash, Date);
        await Assert.ThrowsAsync<AccountRequiredException>(() => service.PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, input));
        foreach (var id in new[] { Guid.NewGuid(), foreignCash, bank, future })
            await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, input with { AccountId = id }));
        await service.PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, input with { Amount = 240, OperationDate = Date.AddDays(1), AccountId = cash });
        // Current balance is 240, but cash did not exist on the earlier date.
        await Assert.ThrowsAsync<InsufficientCashException>(() => new SupplierPaymentService(db).PostAsync(receipt, Guid.NewGuid(), seed.UserId, new(100, PaymentMethod.Cash, Date, AccountId: cash)));
        await new SupplierPaymentService(db).PostAsync(receipt, Guid.NewGuid(), seed.UserId, new(100, PaymentMethod.Cash, Date.AddDays(1), AccountId: cash));
        await Assert.ThrowsAsync<InsufficientCashException>(() => new SupplierPaymentService(db).PostAsync(receipt, Guid.NewGuid(), seed.UserId, new(200, PaymentMethod.Cash, Date.AddDays(1), AccountId: cash)));
        Assert.Equal(140, (await new FinancialAccountService(db).GetAsync(cash))!.Account.Balance); Assert.Single(await db.SupplierPayments.ToListAsync());
    }
    [PostgresFact]
    public async Task Concurrent_cash_payments_on_different_documents_cannot_spend_same_money()
    {
        var (seed, party, receipt, _) = await Seed(); Guid cash; Guid second;
        await using (var db = database.Context(seed.TenantId)) {
            cash = await Open(db, seed, "C", FinancialAccountKind.Cash, 100);
            second = (await new GoodsReceiptService(db).PostAsync(Guid.NewGuid(), seed.UserId, new(party, Date, null, [new(seed.ProductId, 10, 120, 20, PriceMode.TaxInclusive)]))).Receipt.Id;
        }
        async Task<bool> Pay(Guid id) {
            await using var db = new IslekDbContext(new DbContextOptionsBuilder<IslekDbContext>().UseNpgsql(new NpgsqlConnectionStringBuilder(database.AppConnectionString) { MaxPoolSize = 10 }.ConnectionString).Options, new TestTenantContext(seed.TenantId));
            try { await new SupplierPaymentService(db).PostAsync(id, Guid.NewGuid(), seed.UserId, new(80, PaymentMethod.Cash, Date, AccountId: cash)); return true; }
            catch (InsufficientCashException) { return false; }
        }
        var result = await Task.WhenAll(Pay(receipt), Pay(second)); Assert.Single(result, x => x); Assert.Single(result, x => !x);
        await using var check = database.Context(seed.TenantId); Assert.Equal(20, (await new FinancialAccountService(check).GetAsync(cash))!.Account.Balance);
    }
    [PostgresFact]
    public async Task Ledger_failure_rolls_back_document_party_movement_and_outbox_for_all_three_flows()
    {
        var (seed, party, receipt, sale) = await Seed(); Guid bank; Guid unpaid;
        await using (var db = database.Context(seed.TenantId)) {
            bank = await Open(db, seed, "B", FinancialAccountKind.Bank, 1000);
            await new SalePaymentService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, new(240, PaymentMethod.Bank, Date, AccountId: bank));
            await new SaleReturnService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, new(Date, "İade", [new(sale.Lines[0].Id, 2)]));
            unpaid = (await new SaleService(db).PostAsync(Guid.NewGuid(), seed.UserId, new(party, Date, null, [new(seed.ProductId, 1, 120, 20, PriceMode.TaxInclusive)]))).Sale.Id;
        }
        await using (var admin = database.Context(seed.TenantId, admin: true)) await admin.Database.ExecuteSqlRawAsync("CREATE FUNCTION islek.fail_ledger() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'injected'; END $$; CREATE TRIGGER fail_ledger BEFORE INSERT ON islek.account_movements FOR EACH ROW EXECUTE FUNCTION islek.fail_ledger();");
        try {
            await using (var db = database.Context(seed.TenantId)) await Assert.ThrowsAsync<DbUpdateException>(() => new SalePaymentService(db).PostAsync(unpaid, Guid.NewGuid(), seed.UserId, new(10, PaymentMethod.Bank, Date, AccountId: bank)));
            await using (var db = database.Context(seed.TenantId)) await Assert.ThrowsAsync<DbUpdateException>(() => new SaleRefundService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, new(10, PaymentMethod.Bank, Date, AccountId: bank)));
            await using (var db = database.Context(seed.TenantId)) await Assert.ThrowsAsync<DbUpdateException>(() => new SupplierPaymentService(db).PostAsync(receipt, Guid.NewGuid(), seed.UserId, new(10, PaymentMethod.Bank, Date, AccountId: bank)));
            await using var verify = database.Context(seed.TenantId);
            Assert.Single(await verify.SalePayments.ToListAsync()); Assert.Single(await verify.PaymentOutbox.ToListAsync()); Assert.Empty(await verify.SaleRefunds.ToListAsync()); Assert.Empty(await verify.RefundOutbox.ToListAsync()); Assert.Empty(await verify.SupplierPayments.ToListAsync()); Assert.Empty(await verify.SupplierPaymentOutbox.ToListAsync());
            Assert.Equal(2, await verify.AccountMovements.CountAsync()); Assert.Equal(1240, (await new FinancialAccountService(verify).GetAsync(bank))!.Account.Balance);
            Assert.Equal(5, await verify.PartyMovements.CountAsync());
        } finally {
            await using var admin = database.Context(seed.TenantId, admin: true); await admin.Database.ExecuteSqlRawAsync("DROP TRIGGER fail_ledger ON islek.account_movements; DROP FUNCTION islek.fail_ledger();");
        }
    }
    [PostgresFact]
    public async Task Legacy_unassigned_payment_replays_without_backfill_but_new_unassigned_command_is_rejected()
    {
        var (seed, _, _, sale) = await Seed(); await using var db = database.Context(seed.TenantId); var key = Guid.NewGuid();
        var input = new ReceiveSalePayment(100, PaymentMethod.Cash, Date, "Eski kayıt");
        var canonical = JsonSerializer.Serialize(new { SaleId = sale.Id, Amount = input.Amount.ToString("G29", CultureInfo.InvariantCulture), input.Method, input.OperationDate, Reference = input.Reference?.Trim() ?? "" });
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
        var legacy = new SalePayment(key, seed.TenantId, seed.UserId, sale, 100, PaymentMethod.Cash, Date, 1, hash, input.Reference);
        db.SalePayments.Add(legacy); db.PartyMovements.Add(new(legacy)); db.PaymentOutbox.Add(new(legacy)); await db.SaveChangesAsync();
        var service = new SalePaymentService(db); Assert.True((await service.PostAsync(sale.Id, key, seed.UserId, input)).Replayed);
        Assert.Null((await db.SalePayments.SingleAsync()).AccountId); Assert.Empty(await db.AccountMovements.ToListAsync());
        await Assert.ThrowsAsync<AccountRequiredException>(() => service.PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, input));
    }
    [PostgresFact]
    public async Task Api_requires_account_and_returns_account_metadata_and_paged_account_history()
    {
        using var app = new ApiHarness(database); using var owner = app.Client(); await ApiHarness.RegisterAsync(owner); var tenant = await ApiHarness.CreateTenantAsync(owner); var root = $"/api/v1/tenants/{tenant}";
        using var created = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/products", new { sku = "S", name = "Hizmet", unitPrice = 1000, taxRate = 0, priceMode = "TaxExclusive", kind = "Service" });
        var product = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        using var partyResponse = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/parties", new { code = "C", name = "Cari", isCustomer = true, isSupplier = true }); var party = (await partyResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        using var saleResponse = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/sales", new { customerId = party, operationDate = "2026-10-19", lines = new[] { new { productId = product, quantity = 1, unitPrice = 1000, taxRate = 0, priceMode = "TaxExclusive" } } }, Guid.NewGuid());
        var sale = (await saleResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid(); var path = root + $"/sales/{sale}/payments";
        var key = Guid.NewGuid(); using var missing = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, new { amount = 1, method = "Cash", operationDate = "2026-10-19" }, key); await ApiHarness.StatusAsync(missing, HttpStatusCode.BadRequest);
        Assert.Equal("account_required", (await missing.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        var account = await TestFinancialAccounts.EnsureApiAsync(owner, tenant, "Cash");
        for (var i = 0; i < 101; i++) {
            using var payment = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, new { accountId = account, amount = 1, method = "Cash", operationDate = "2026-10-19" }, i == 0 ? key : Guid.NewGuid());
            await ApiHarness.StatusAsync(payment, HttpStatusCode.Created);
            var body = await payment.Content.ReadFromJsonAsync<JsonElement>(); Assert.Equal(account, body.GetProperty("accountId").GetGuid()); Assert.Equal("Test Cash", body.GetProperty("accountName").GetString());
        }
        var first = await owner.GetFromJsonAsync<JsonElement>(root + $"/financial-accounts/{account}?offset=0&limit=50"); var last = await owner.GetFromJsonAsync<JsonElement>(root + $"/financial-accounts/{account}?offset=100&limit=50");
        Assert.Equal(102, first.GetProperty("totalCount").GetInt32()); Assert.Equal(10101, first.GetProperty("account").GetProperty("balance").GetDecimal()); Assert.Equal(2, last.GetProperty("movements").GetArrayLength()); Assert.False(last.GetProperty("hasMore").GetBoolean());
        Assert.Equal(10101, last.GetProperty("account").GetProperty("balance").GetDecimal());
    }
}
