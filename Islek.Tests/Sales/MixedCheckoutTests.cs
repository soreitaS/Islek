using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Islek.Domain.Payments;
using Islek.Domain.Sales;
using Islek.Infrastructure.Payments;
using Islek.Infrastructure.Purchasing;
using Islek.Infrastructure.Refunds;
using Islek.Infrastructure.Returns;
using Islek.Infrastructure.Sales;
using Islek.Infrastructure.Persistence;
using Islek.Tests.Identity;
using Islek.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace Islek.Tests.Sales;

public sealed class MixedCheckoutTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    private static readonly DateOnly Date = new(2026, 10, 24);
    private async Task<SeededTenant> Seed()
    {
        var seed = await database.SeedTenantAsync(withFinancialAccounts: true);
        await using var db = database.Context(seed.TenantId); var party = (await db.Parties.SingleAsync()).Id;
        await new GoodsReceiptService(db).PostAsync(Guid.NewGuid(), seed.UserId, new(party, Date, null, [new(seed.ProductId, 10, 12, 20, PriceMode.TaxInclusive)]));
        return seed;
    }
    private static CheckoutPaymentPart Part(SeededTenant seed, PaymentMethod method, decimal amount) => new(TestFinancialAccounts.Id(seed.TenantId, method), method, amount);
    private static PostSale Input(SeededTenant seed) => new(Guid.Empty, Date, "Karma ödeme", [new(seed.ProductId, 2, 600, 20, PriceMode.TaxInclusive, DiscountKind.Amount, 200, "Kampanya")],
        UseGeneralCustomer: true, ImmediatePayments: [Part(seed, PaymentMethod.Cash, 300), Part(seed, PaymentMethod.Card, 500), Part(seed, PaymentMethod.Bank, 200)]);

    [PostgresFact]
    public async Task Discounted_sale_posts_each_account_once_and_return_and_refund_remain_correct()
    {
        var seed = await Seed(); await using var db = database.Context(seed.TenantId); var key = Guid.NewGuid(); var input = Input(seed);
        var sale = (await new SaleService(db).PostAsync(key, seed.UserId, input)).Sale;
        Assert.True(sale.PaidAtCheckout); Assert.Equal(1000, sale.TotalAmount);
        var payments = await db.SalePayments.OrderBy(x => x.Sequence).ToListAsync(); Assert.Equal(3, payments.Count);
        Assert.Equal(new[] { 300m, 500m, 200m }, payments.Select(x => x.Amount));
        Assert.Equal(input.ImmediatePayments!.Select(x => x.AccountId), payments.Select(x => x.AccountId!.Value));
        Assert.Equal(8, await db.StockMovements.SumAsync(x => x.Quantity)); Assert.Equal(80, await db.StockMovements.SumAsync(x => x.NetCost));
        Assert.Equal(3, await db.PaymentOutbox.CountAsync()); Assert.Single(await db.SaleOutbox.ToListAsync());
        Assert.Equal(3, await db.AccountMovements.CountAsync(x => x.PaymentId != null));
        Assert.Equal(0, await db.PartyMovements.Where(x => x.PartyId == sale.CustomerId).SumAsync(x => x.Amount));
        Assert.True((await new SaleService(db).PostAsync(key, seed.UserId, input)).Replayed);
        await Assert.ThrowsAsync<SaleConflictException>(() => new SaleService(db).PostAsync(key, seed.UserId,
            input with { ImmediatePayments = [Part(seed, PaymentMethod.Cash, 400), Part(seed, PaymentMethod.Card, 400), Part(seed, PaymentMethod.Bank, 200)] }));
        await Assert.ThrowsAsync<SaleConflictException>(() => new SaleService(db).PostAsync(key, seed.UserId, input with { ImmediatePayments = input.ImmediatePayments!.Reverse().ToArray() }));
        await new SaleReturnService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, new(Date, "Bir ürün iadesi", [new(sale.Lines[0].Id, 1)]));
        Assert.Equal(500.01m, (await SaleSettlementQuery.Read(db, [sale.Id]).SingleAsync()).RefundDueAmount);
        await new SaleRefundService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, new(300, PaymentMethod.Cash, Date, AccountId: Part(seed, PaymentMethod.Cash, 0).AccountId));
        await new SaleRefundService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, new(200.01m, PaymentMethod.Bank, Date, AccountId: Part(seed, PaymentMethod.Bank, 0).AccountId));
        var settlement = await SaleSettlementQuery.Read(db, [sale.Id]).SingleAsync(); Assert.Equal(0, settlement.RemainingAmount); Assert.Equal(0, settlement.RefundDueAmount);
        Assert.Equal(9, await db.StockMovements.SumAsync(x => x.Quantity));
        var summary = await new CustomerSaleSummaryQuery(db).ReadAsync(sale.Id); Assert.Equal(3, summary!.Payments.Count); Assert.Equal(1000, summary.Payments.Sum(x => x.Amount));
        await new SaleReturnService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, new(Date, "Kalan ürün iadesi", [new(sale.Lines[0].Id, 1)]));
        var finalReturn = await SaleSettlementQuery.Read(db, [sale.Id]).SingleAsync(); Assert.Equal(1000, finalReturn.ReturnedAmount); Assert.Equal(499.99m, finalReturn.RefundDueAmount);
        await new SaleRefundService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, new(499.99m, PaymentMethod.Card, Date, AccountId: Part(seed, PaymentMethod.Card, 0).AccountId));
        var closed = await SaleSettlementQuery.Read(db, [sale.Id]).SingleAsync(); Assert.Equal(1000, closed.RefundedAmount); Assert.Equal(0, closed.RefundDueAmount); Assert.Equal(0, closed.RemainingAmount);
        Assert.Equal(10, await db.StockMovements.SumAsync(x => x.Quantity));
    }

    [PostgresFact]
    public async Task Invalid_totals_bounds_and_conflicting_modes_do_not_create_any_sale_or_general_customer()
    {
        var seed = await Seed(); var input = Input(seed);
        var invalid = new[] {
            input with { ImmediatePayments = [] }, input with { ImmediatePayments = Enumerable.Repeat(Part(seed, PaymentMethod.Cash, 100), 11).ToArray() },
            input with { ImmediatePayments = [null!] }, input with { ImmediatePayments = [Part(seed, PaymentMethod.Cash, 0)] },
            input with { ImmediatePayments = [Part(seed, PaymentMethod.Cash, -1)] }, input with { ImmediatePayments = [Part(seed, PaymentMethod.Cash, 1000.001m)] },
            input with { ImmediatePayments = [Part(seed, PaymentMethod.Cash, 1000000001)] },
            input with { ImmediatePayments = [Part(seed, (PaymentMethod)99, 1000)] },
            input with { ImmediatePayments = [new(Guid.Empty, PaymentMethod.Cash, 1000)] },
            input with { ImmediatePayments = [Part(seed, PaymentMethod.Cash, 999.99m)] }, input with { ImmediatePayments = [Part(seed, PaymentMethod.Cash, 1000.01m)] },
            input with { ImmediatePayment = new(Part(seed, PaymentMethod.Cash, 0).AccountId, PaymentMethod.Cash) }, input with { DueDate = Date.AddDays(1) }
        };
        foreach (var body in invalid) {
            await using var db = database.Context(seed.TenantId);
            await Assert.ThrowsAnyAsync<ArgumentException>(() => new SaleService(db).PostAsync(Guid.NewGuid(), seed.UserId, body));
        }
        await using var check = database.Context(seed.TenantId); Assert.Empty(await check.Sales.ToListAsync()); Assert.Empty(await check.SalePayments.ToListAsync());
        Assert.Empty(await check.Parties.Where(x => x.IsGeneralCustomer).ToListAsync()); Assert.Equal(10, await check.StockMovements.SumAsync(x => x.Quantity));
    }

    [PostgresFact]
    public async Task Later_payment_failure_rolls_back_prior_payments_stock_and_outboxes()
    {
        var seed = await Seed(); var other = await database.SeedTenantAsync(withFinancialAccounts: true);
        foreach (var second in new[] { Part(other, PaymentMethod.Card, 700), new CheckoutPaymentPart(Guid.NewGuid(), PaymentMethod.Card, 700), Part(seed, PaymentMethod.Bank, 700) with { Method = PaymentMethod.Card } }) {
            await using var db = database.Context(seed.TenantId);
            await Assert.ThrowsAnyAsync<ArgumentException>(() => new SaleService(db).PostAsync(Guid.NewGuid(), seed.UserId,
                Input(seed) with { ImmediatePayments = [Part(seed, PaymentMethod.Cash, 300), second] }));
            await using var read = database.Context(seed.TenantId);
            Assert.Empty(await read.SalePayments.ToListAsync()); Assert.Empty(await read.Sales.ToListAsync());
            Assert.Empty(await read.PaymentOutbox.ToListAsync()); Assert.Empty(await read.SaleOutbox.ToListAsync());
            Assert.Empty(await read.AccountMovements.Where(x => x.PaymentId != null).ToListAsync()); Assert.Equal(10, await read.StockMovements.SumAsync(x => x.Quantity));
            Assert.Empty(await read.Parties.Where(x => x.IsGeneralCustomer).ToListAsync());
        }
    }

    [PostgresFact]
    public async Task Failure_on_second_payment_outbox_rolls_back_the_complete_checkout()
    {
        var seed = await Seed(); await using var admin = database.Context(seed.TenantId, admin: true);
        await admin.Database.ExecuteSqlRawAsync("""
            CREATE FUNCTION islek.fail_second_payment() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN IF (SELECT count(*) FROM islek.payment_outbox WHERE tenant_id = NEW.tenant_id) >= 1 THEN RAISE EXCEPTION 'injected'; END IF; RETURN NEW; END $$;
            CREATE TRIGGER fail_second_payment BEFORE INSERT ON islek.payment_outbox FOR EACH ROW EXECUTE FUNCTION islek.fail_second_payment();
            """);
        try {
            await using var db = database.Context(seed.TenantId);
            await Assert.ThrowsAsync<DbUpdateException>(() => new SaleService(db).PostAsync(Guid.NewGuid(), seed.UserId, Input(seed)));
            await using var read = database.Context(seed.TenantId);
            Assert.Empty(await read.Sales.ToListAsync()); Assert.Empty(await read.SalePayments.ToListAsync()); Assert.Empty(await read.PaymentOutbox.ToListAsync());
            Assert.Empty(await read.Parties.Where(x => x.IsGeneralCustomer).ToListAsync()); Assert.Equal(10, await read.StockMovements.SumAsync(x => x.Quantity));
        }
        finally { await admin.Database.ExecuteSqlRawAsync("DROP TRIGGER fail_second_payment ON islek.payment_outbox; DROP FUNCTION islek.fail_second_payment();"); }
    }

    [PostgresFact]
    public async Task Concurrent_duplicate_checkout_charges_all_parts_once_and_rounding_uses_server_cents()
    {
        var seed = await Seed(); var key = Guid.NewGuid();
        var body = Input(seed) with { Lines = [new(seed.ProductId, 1, 1.005m, 0, PriceMode.TaxExclusive)], ImmediatePayments = [Part(seed, PaymentMethod.Cash, 0.50m), Part(seed, PaymentMethod.Card, 0.51m)] };
        async Task<bool> Post() {
            await using var db = new IslekDbContext(new DbContextOptionsBuilder<IslekDbContext>().UseNpgsql(
                new NpgsqlConnectionStringBuilder(database.AppConnectionString) { MaxPoolSize = 10 }.ConnectionString).Options, new TestTenantContext(seed.TenantId));
            return (await new SaleService(db).PostAsync(key, seed.UserId, body)).Replayed;
        }
        Assert.Single(await Task.WhenAll(Post(), Post()), x => x);
        await using var read = database.Context(seed.TenantId); Assert.Single(await read.Sales.ToListAsync()); Assert.Equal(2, await read.SalePayments.CountAsync());
        Assert.Equal(1.01m, await read.SalePayments.SumAsync(x => x.Amount)); Assert.Equal(9, await read.StockMovements.SumAsync(x => x.Quantity));
    }

    [PostgresFact]
    public async Task Api_enforces_amounts_roles_csrf_and_retries_without_duplicate_payments()
    {
        using var app = new ApiHarness(database); using var owner = app.Client(); using var employee = app.Client();
        await ApiHarness.RegisterAsync(owner); var employeeId = await ApiHarness.RegisterAsync(employee);
        var tenant = await ApiHarness.CreateTenantAsync(owner); await ApiHarness.AddEmployeeAsync(owner, tenant, employeeId); var root = $"/api/v1/tenants/{tenant}";
        using var product = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/products", new { sku = "SPLIT", name = "Karma hizmet", kind = "Service", unitPrice = 1000, taxRate = 20, priceMode = "TaxInclusive" });
        var id = (await product.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var cash = await TestFinancialAccounts.EnsureApiAsync(owner, tenant, "Cash"); var pos = await TestFinancialAccounts.EnsureApiAsync(owner, tenant, "Card");
        object Body(decimal cardAmount) => new { useGeneralCustomer = true, operationDate = "2026-10-24", lines = new[] { new { productId = id, quantity = 1, unitPrice = 1000, taxRate = 20, priceMode = "TaxInclusive" } },
            immediatePayments = new[] { new { accountId = cash, method = "Cash", amount = 300m }, new { accountId = pos, method = "Card", amount = cardAmount } } };
        using var wrong = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/sales", Body(699.99m), Guid.NewGuid()); await ApiHarness.StatusAsync(wrong, HttpStatusCode.BadRequest);
        Assert.Equal("checkout_total_mismatch", (await wrong.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        using var denied = await ApiHarness.SendAsync(employee, HttpMethod.Post, root + "/sales", Body(700), Guid.NewGuid()); await ApiHarness.StatusAsync(denied, HttpStatusCode.Forbidden);
        using var noCsrf = await owner.PostAsJsonAsync(root + "/sales", Body(700)); await ApiHarness.StatusAsync(noCsrf, HttpStatusCode.BadRequest);
        var key = Guid.NewGuid(); using var posted = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/sales", Body(700), key); await ApiHarness.StatusAsync(posted, HttpStatusCode.Created);
        var sale = await posted.Content.ReadFromJsonAsync<JsonElement>(); Assert.Equal(1000, sale.GetProperty("paidAmount").GetDecimal()); Assert.Equal(0, sale.GetProperty("remainingAmount").GetDecimal());
        using var replay = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/sales", Body(700), key); await ApiHarness.StatusAsync(replay, HttpStatusCode.OK);
        var payments = await owner.GetFromJsonAsync<JsonElement>(root + $"/sales/{sale.GetProperty("id").GetGuid()}/payments"); Assert.Equal(2, payments.GetProperty("payments").GetArrayLength());
    }
}
