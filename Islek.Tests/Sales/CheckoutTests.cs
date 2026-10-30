using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Islek.Domain.Parties;
using Islek.Domain.Payments;
using Islek.Domain.Sales;
using Islek.Infrastructure.Catalog;
using Islek.Infrastructure.Payments;
using Islek.Infrastructure.Persistence;
using Islek.Infrastructure.Purchasing;
using Islek.Infrastructure.Refunds;
using Islek.Infrastructure.Returns;
using Islek.Infrastructure.Sales;
using Islek.Tests.Identity;
using Islek.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace Islek.Tests.Sales;

public sealed class CheckoutTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    private static readonly DateOnly Date = new(2026, 10, 24);
    private async Task<(SeededTenant Seed, Guid Party)> Seed()
    {
        var seed = await database.SeedTenantAsync(withFinancialAccounts: true);
        await using var db = database.Context(seed.TenantId);
        var party = (await db.Parties.SingleAsync()).Id;
        await new GoodsReceiptService(db).PostAsync(Guid.NewGuid(), seed.UserId, new(party, Date, null, [new(seed.ProductId, 10, 12, 20, PriceMode.TaxInclusive)]));
        return (seed, party);
    }
    private static PostSale Input(SeededTenant seed, Guid customer = default, PaymentMethod method = PaymentMethod.Cash) =>
        new(customer, Date, "Tezgâh satışı", [new(seed.ProductId, 2, 120, 20, PriceMode.TaxInclusive)], UseGeneralCustomer: customer == Guid.Empty,
            ImmediatePayment: new(TestFinancialAccounts.Id(seed.TenantId, method), method));

    [PostgresFact]
    public async Task General_checkout_posts_sale_stock_payment_accounts_and_outboxes_once_and_supports_refund()
    {
        var (seed, _) = await Seed(); var key = Guid.NewGuid();
        await using var db = database.Context(seed.TenantId);
        // A manually named card with the usual code must not be silently reused as the system customer.
        db.Parties.Add(new Party(Guid.NewGuid(), seed.TenantId, "GENEL-MUSTERI", "Genel Müşteri", true, false)); await db.SaveChangesAsync();
        var input = Input(seed);
        var (sale, replayed) = await new SaleService(db).PostAsync(key, seed.UserId, input);
        Assert.False(replayed); Assert.True(sale.PaidAtCheckout); Assert.Null(sale.DueDate);
        var general = await db.Parties.SingleAsync(x => x.IsGeneralCustomer);
        Assert.Equal(general.Id, sale.CustomerId); Assert.NotEqual("GENEL-MUSTERI", general.Code); Assert.Null(general.Phone);
        Assert.True((await new SaleService(db).PostAsync(key, seed.UserId, input)).Replayed);
        var payment = await db.SalePayments.SingleAsync(); Assert.Equal(240, payment.Amount);
        Assert.Equal(sale.Id, payment.SaleId); Assert.Equal(seed.UserId, payment.CreatedByUserId); Assert.Equal(Date, payment.OperationDate);
        Assert.Equal(input.ImmediatePayment!.AccountId, payment.AccountId);
        Assert.Equal(0, await db.PartyMovements.Where(x => x.PartyId == general.Id).SumAsync(x => x.Amount));
        Assert.Equal(8, await db.StockMovements.SumAsync(x => x.Quantity)); Assert.Equal(80, await db.StockMovements.SumAsync(x => x.NetCost));
        Assert.Single(await db.SaleOutbox.ToListAsync()); Assert.Single(await db.PaymentOutbox.ToListAsync());
        Assert.Single(await db.AccountMovements.Where(x => x.PaymentId != null).ToListAsync());
        Assert.Equal(0, (await SaleSettlementQuery.Read(db, [sale.Id]).SingleAsync()).RemainingAmount);
        await Assert.ThrowsAsync<SaleConflictException>(() => new SaleService(db).PostAsync(key, seed.UserId, input with { ImmediatePayment = new(TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Bank), PaymentMethod.Bank) }));
        await Assert.ThrowsAsync<SaleConflictException>(() => new SaleService(db).PostAsync(key, seed.UserId, input with { UseGeneralCustomer = false, CustomerId = general.Id }));
        await new SaleReturnService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, new(Date, "Ürün iadesi", [new(sale.Lines[0].Id, 1)]));
        Assert.Equal(120, (await SaleSettlementQuery.Read(db, [sale.Id]).SingleAsync()).RefundDueAmount);
        await new SaleRefundService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId,
            new(120, PaymentMethod.Cash, Date, AccountId: payment.AccountId));
        var settled = await SaleSettlementQuery.Read(db, [sale.Id]).SingleAsync();
        Assert.Equal(0, settled.RefundDueAmount); Assert.Equal(0, settled.RemainingAmount);
        Assert.Equal(9, await db.StockMovements.SumAsync(x => x.Quantity));
        Assert.Equal(0, await db.PartyMovements.Where(x => x.PartyId == general.Id).SumAsync(x => x.Amount));
        await Assert.ThrowsAsync<ArgumentException>(() => new SaleService(db).PostAsync(Guid.NewGuid(), seed.UserId, input with { CustomerId = general.Id, UseGeneralCustomer = false, ImmediatePayment = null }));
        await Assert.ThrowsAsync<ArgumentException>(() => new SaleDueDateService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, new(Date.AddDays(1), 0, "Vade")));
    }

    [PostgresTheory]
    [InlineData(PaymentMethod.Cash)]
    [InlineData(PaymentMethod.Card)]
    [InlineData(PaymentMethod.Bank)]
    public async Task Named_customer_checkout_uses_the_selected_account_and_server_rounded_total(PaymentMethod method)
    {
        var (seed, party) = await Seed(); await using var db = database.Context(seed.TenantId);
        var input = Input(seed, party, method) with { Lines = [new(seed.ProductId, 0.1234m, 12.3456m, 18.25m, PriceMode.TaxExclusive), new(seed.ProductId, 1, 1.1111m, 20, PriceMode.TaxInclusive)] };
        var (sale, _) = await new SaleService(db).PostAsync(Guid.NewGuid(), seed.UserId, input);
        var payment = await db.SalePayments.SingleAsync();
        Assert.Equal(sale.TotalAmount, payment.Amount); Assert.Equal(method, payment.Method);
        Assert.Equal(TestFinancialAccounts.Id(seed.TenantId, method), payment.AccountId);
        Assert.Empty(await db.Parties.Where(x => x.IsGeneralCustomer).ToListAsync());
        Assert.Equal(0, (await SaleSettlementQuery.Read(db, [sale.Id]).SingleAsync()).RemainingAmount);
    }

    [PostgresFact]
    public async Task Invalid_accounts_and_checkout_inputs_leave_no_sale_payment_or_general_customer()
    {
        var (seed, party) = await Seed(); var other = await database.SeedTenantAsync(withFinancialAccounts: true);
        var lateAccount = Guid.NewGuid();
        await using (var setup = database.Context(seed.TenantId))
            await new Islek.Infrastructure.Finance.FinancialAccountService(setup).OpenAsync(lateAccount, seed.UserId,
                new("LATE", "İleri tarihli kasa", Islek.Domain.Finance.FinancialAccountKind.Cash, Date.AddDays(1), 0, null));
        var input = Input(seed);
        foreach (var invalid in new[] {
            input with { ImmediatePayment = null }, input with { CustomerId = party }, input with { DueDate = Date.AddDays(1) },
            input with { ImmediatePayment = new(lateAccount, PaymentMethod.Cash) }, input with { ImmediatePayment = new(Guid.Empty, PaymentMethod.Cash) }, input with { ImmediatePayment = new(Guid.NewGuid(), PaymentMethod.Cash) },
            input with { ImmediatePayment = new(TestFinancialAccounts.Id(other.TenantId, PaymentMethod.Cash), PaymentMethod.Cash) },
            input with { ImmediatePayment = new(TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Bank), PaymentMethod.Cash) },
            input with { ImmediatePayment = new(TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Cash), (PaymentMethod)99) },
            input with { Lines = [new(seed.ProductId, 1, 0, 0, PriceMode.TaxInclusive)] },
            input with { Lines = [new(seed.ProductId, 1, 0.0001m, 0, PriceMode.TaxInclusive)] }
        }) {
            await using var db = database.Context(seed.TenantId);
            await Assert.ThrowsAnyAsync<ArgumentException>(() => new SaleService(db).PostAsync(Guid.NewGuid(), seed.UserId, invalid));
            await using var read = database.Context(seed.TenantId);
            Assert.Empty(await read.Sales.ToListAsync()); Assert.Empty(await read.SalePayments.ToListAsync());
            Assert.Empty(await read.Parties.Where(x => x.IsGeneralCustomer).ToListAsync());
            Assert.Empty(await read.AccountMovements.Where(x => x.PaymentId != null).ToListAsync());
            Assert.Equal(10, await read.StockMovements.SumAsync(x => x.Quantity));
        }
    }

    [PostgresTheory]
    [InlineData("payment_outbox")]
    [InlineData("account_movements")]
    [InlineData("sale_outbox")]
    public async Task Failure_in_any_posting_rolls_back_every_record_including_lazy_general_customer(string table)
    {
        var (seed, _) = await Seed(); await using var admin = database.Context(seed.TenantId, admin: true);
        if (table is not ("payment_outbox" or "account_movements" or "sale_outbox")) throw new ArgumentException("Unsupported test table.");
        // Identifiers cannot be SQL parameters; the fixed test table allowlist is enforced above.
#pragma warning disable EF1002
        await admin.Database.ExecuteSqlRawAsync($"""
            CREATE FUNCTION islek.fail_checkout() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'injected'; END $$;
            CREATE TRIGGER fail_checkout BEFORE INSERT ON islek.{table} FOR EACH ROW EXECUTE FUNCTION islek.fail_checkout();
            """);
        try {
            await using var db = database.Context(seed.TenantId);
            await Assert.ThrowsAsync<DbUpdateException>(() => new SaleService(db).PostAsync(Guid.NewGuid(), seed.UserId, Input(seed)));
            await using var read = database.Context(seed.TenantId);
            Assert.Empty(await read.Sales.ToListAsync()); Assert.Empty(await read.SalePayments.ToListAsync());
            Assert.Empty(await read.Parties.Where(x => x.IsGeneralCustomer).ToListAsync());
            Assert.Empty(await read.SaleOutbox.ToListAsync()); Assert.Empty(await read.PaymentOutbox.ToListAsync());
            Assert.Empty(await read.AccountMovements.Where(x => x.PaymentId != null).ToListAsync());
            Assert.Equal(10, await read.StockMovements.SumAsync(x => x.Quantity)); Assert.Equal(100, await read.StockMovements.SumAsync(x => x.NetCost));
        }
        finally { await admin.Database.ExecuteSqlRawAsync($"DROP TRIGGER fail_checkout ON islek.{table}; DROP FUNCTION islek.fail_checkout();"); }
    }

#pragma warning restore EF1002

    [PostgresFact]
    public async Task Concurrent_checkouts_create_one_system_customer_and_charge_each_sale_only_once()
    {
        var (seed, _) = await Seed(); var duplicateKey = Guid.NewGuid();
        async Task<bool> Post(Guid key) {
            await using var db = new IslekDbContext(new DbContextOptionsBuilder<IslekDbContext>().UseNpgsql(
                new NpgsqlConnectionStringBuilder(database.AppConnectionString) { MaxPoolSize = 10 }.ConnectionString).Options, new TestTenantContext(seed.TenantId));
            return (await new SaleService(db).PostAsync(key, seed.UserId, Input(seed))).Replayed;
        }
        var results = await Task.WhenAll(Post(duplicateKey), Post(duplicateKey), Post(Guid.NewGuid()), Post(Guid.NewGuid()));
        Assert.Single(results, x => x);
        await using var read = database.Context(seed.TenantId);
        Assert.Single(await read.Parties.Where(x => x.IsGeneralCustomer).ToListAsync());
        Assert.Equal(3, await read.Sales.CountAsync()); Assert.Equal(3, await read.SalePayments.CountAsync());
        Assert.Equal(4, await read.StockMovements.SumAsync(x => x.Quantity));
        Assert.Equal(720, await read.AccountMovements.Where(x => x.PaymentId != null).SumAsync(x => x.Amount));
        Assert.Equal(0, await read.PartyMovements.Where(x => x.ReceiptId == null).SumAsync(x => x.Amount));
        Assert.Equal(new[] { 1, 2, 3 }, await read.SalePayments.OrderBy(x => x.Sequence).Select(x => x.Sequence).ToArrayAsync());
    }

    [PostgresFact]
    public async Task Checkout_api_protects_roles_csrf_tenant_data_general_contact_and_csv_and_replays_after_depletion()
    {
        using var app = new ApiHarness(database); using var owner = app.Client(); using var employee = app.Client(); using var anonymous = app.Client();
        await ApiHarness.RegisterAsync(owner); var employeeId = await ApiHarness.RegisterAsync(employee);
        var tenant = await ApiHarness.CreateTenantAsync(owner); await ApiHarness.AddEmployeeAsync(owner, tenant, employeeId);
        var root = $"/api/v1/tenants/{tenant}";
        using var card = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/products", new { sku = "CHECKOUT", name = "Peşin ürün", unitPrice = 20, taxRate = 20, priceMode = "TaxInclusive", initialStockQuantity = 1, initialUnitCost = 5, initialStockDate = "2026-10-24" });
        var product = (await card.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var account = await TestFinancialAccounts.EnsureApiAsync(owner, tenant, "Cash");
        var body = new { useGeneralCustomer = true, operationDate = "2026-10-24", lines = new[] { new { productId = product, quantity = 1, unitPrice = 20, taxRate = 20, priceMode = "TaxInclusive" } }, immediatePayment = new { accountId = account, method = "Cash" } };
        using var unauth = await anonymous.PostAsJsonAsync(root + "/sales", body); await ApiHarness.StatusAsync(unauth, HttpStatusCode.Unauthorized);
        using var noCsrf = await owner.PostAsJsonAsync(root + "/sales", body); await ApiHarness.StatusAsync(noCsrf, HttpStatusCode.BadRequest);
        using var noKey = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/sales", body); await ApiHarness.StatusAsync(noKey, HttpStatusCode.BadRequest);
        using var denied = await ApiHarness.SendAsync(employee, HttpMethod.Post, root + "/sales", body, Guid.NewGuid()); await ApiHarness.StatusAsync(denied, HttpStatusCode.Forbidden);
        using var tampered = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/sales", new {
            body.useGeneralCustomer, body.operationDate, body.lines, immediatePayment = new { accountId = account, method = "Cash", amount = 0.01m }
        }, Guid.NewGuid()); await ApiHarness.StatusAsync(tampered, HttpStatusCode.BadRequest);
        var key = Guid.NewGuid(); using var posted = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/sales", body, key); await ApiHarness.StatusAsync(posted, HttpStatusCode.Created);
        var sale = await posted.Content.ReadFromJsonAsync<JsonElement>(); Assert.Equal(0, sale.GetProperty("remainingAmount").GetDecimal()); Assert.Equal(20, sale.GetProperty("paidAmount").GetDecimal()); Assert.True(sale.GetProperty("paidAtCheckout").GetBoolean());
        using var replay = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/sales", body, key); await ApiHarness.StatusAsync(replay, HttpStatusCode.OK);
        var general = Assert.Single((await owner.GetFromJsonAsync<JsonElement>(root + "/parties")).EnumerateArray()); Assert.True(general.GetProperty("isGeneralCustomer").GetBoolean());
        var generalId = general.GetProperty("id").GetGuid();
        using var contact = await ApiHarness.SendAsync(owner, HttpMethod.Put, root + $"/parties/{generalId}/contact", new { phone = "+905321234567", email = (string?)null, version = general.GetProperty("version").GetUInt32() }); await ApiHarness.StatusAsync(contact, HttpStatusCode.BadRequest);
        using var csv = await owner.GetAsync(root + "/card-exports/parties");
        Assert.Single(CardCsv.Read(await csv.Content.ReadAsStringAsync()));
        var other = await ApiHarness.CreateTenantAsync(owner);
        using var hidden = await owner.GetAsync($"/api/v1/tenants/{other}/sales/{sale.GetProperty("id").GetGuid()}"); await ApiHarness.StatusAsync(hidden, HttpStatusCode.NotFound);
        await using var otherDb = database.Context(other);
        Assert.Empty(await otherDb.Parties.IgnoreQueryFilters().Where(x => x.IsGeneralCustomer).ToListAsync());
    }
}
