using System.Net;
using System.Net.Http.Json;
using System.Data.Common;
using System.Text.Json;
using Islek.Domain.Catalog;
using Islek.Domain.Parties;
using Islek.Domain.Payments;
using Islek.Domain.Sales;
using Islek.Domain.Tenancy;
using Islek.Infrastructure.Parties;
using Islek.Infrastructure.Payments;
using Islek.Infrastructure.Purchasing;
using Islek.Infrastructure.Refunds;
using Islek.Infrastructure.Reports;
using Islek.Infrastructure.Returns;
using Islek.Infrastructure.Sales;
using Islek.Tests.Identity;
using Islek.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace Islek.Tests.Reports;

public sealed class CustomerReceivablesTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    private static readonly DateOnly Today = new(2026, 11, 4);
    private sealed class Clock : TimeProvider
    {
        public int Calls { get; private set; }
        public override DateTimeOffset GetUtcNow() { Calls++; return new(2026, 11, 3, 21, 30, 0, TimeSpan.Zero); }
    }

    [PostgresFact]
    public async Task Query_groups_boundaries_searches_literal_Turkish_names_and_pages_customers_on_server()
    {
        var seed = await database.SeedTenantAsync();
        await using var db = database.Context(seed.TenantId);
        var product = new Product(Guid.NewGuid(), seed.TenantId, "SERVICE", "Hizmet", kind: ProductKind.Service);
        db.Products.Add(product);
        var first = new Party(Guid.NewGuid(), seed.TenantId, "A", "İstanbul IĞDIR %_ Market", true, true);
        var second = new Party(Guid.NewGuid(), seed.TenantId, "B", "İstanbul Market", true, false);
        db.Parties.AddRange(first, second); await db.SaveChangesAsync();
        // Exactly 1,30,31,60,61,90,91 days plus today, future and no due date.
        foreach (var days in new int?[] { -1, 0, 1, 30, 31, 60, 61, 90, 91, null })
            await new SaleService(db).PostAsync(Guid.NewGuid(), seed.UserId,
                new(first.Id, Today.AddDays(-150), null, [new(product.Id, 1, 10, 0, PriceMode.TaxInclusive)],
                    days.HasValue ? Today.AddDays(-days.Value) : null));
        // Future operation dates are part of current posted debt.
        await new SaleService(db).PostAsync(Guid.NewGuid(), seed.UserId,
            new(second.Id, Today.AddDays(2), null, [new(product.Id, 1, 40, 0, PriceMode.TaxInclusive)]));
        var clock = new Clock(); var query = new CustomerReceivablesQuery(db, clock);
        var page = await query.ReadAsync(search: "istanbul", limit: 1);
        Assert.Equal(1, clock.Calls); Assert.Equal(Today, page.Today); Assert.Equal("Europe/Istanbul", page.TimeZone);
        Assert.Equal(2, page.TotalCount); Assert.Equal(140, page.Totals.Receivable); Assert.True(page.HasMore);
        var row = Assert.Single(page.Entries); Assert.Equal(first.Id, row.CustomerId);
        Assert.Equal(new decimal[] { 10, 10, 20, 20, 20, 10, 10 }, new[] {
            row.NotDue, row.DueToday, row.Overdue1To30, row.Overdue31To60, row.Overdue61To90, row.OverdueOver90, row.Unscheduled });
        var detailClock = new Clock();
        var details = new CustomerAgingDetailQuery(db, detailClock);
        var detail = (await details.ReadAsync(first.Id, limit: 3))!;
        Assert.Equal(1, detailClock.Calls); Assert.Equal(Today, detail.Today);
        Assert.Equal(10, detail.TotalCount); Assert.Equal(100, detail.OpenAmount);
        Assert.Equal(row.Receivable, detail.Customer.Receivable); Assert.True(detail.HasMore);
        Assert.Equal("OverdueOver90", detail.Entries[0].Status); Assert.Equal(91, detail.Entries[0].DaysOverdue);
        var allItems = (await details.ReadAsync(first.Id))!.Entries;
        Assert.Equal(100, allItems.Sum(x => x.RemainingAmount));
        Assert.Equal(new[] { "NotDue", "DueToday", "Overdue1To30", "Overdue31To60", "Overdue61To90", "OverdueOver90", "Unscheduled" }.Order(),
            allItems.Select(x => x.Status).Distinct().Order());
        var lastDetail = (await details.ReadAsync(first.Id, offset: 9, limit: 3))!;
        Assert.False(lastDetail.HasMore); Assert.Equal("Unscheduled", Assert.Single(lastDetail.Entries).Status);
        var outside = (await details.ReadAsync(first.Id, offset: 100))!;
        Assert.Empty(outside.Entries); Assert.Equal(100, outside.OpenAmount);
        var next = await query.ReadAsync(search: "istanbul", offset: 1, limit: 1);
        Assert.Equal(second.Id, Assert.Single(next.Entries).CustomerId); Assert.False(next.HasMore);
        Assert.Equal(page.Totals, next.Totals);
        var beyond = await query.ReadAsync(search: "istanbul", offset: int.MaxValue);
        Assert.Empty(beyond.Entries); Assert.Equal(page.Totals, beyond.Totals);
        Assert.Single((await query.ReadAsync(search: "%_")).Entries);
        Assert.Single((await query.ReadAsync(search: "ığdır")).Entries);
        Assert.Empty((await query.ReadAsync(search: "no such customer")).Entries);
        foreach (var filter in Enum.GetValues<CustomerAgingFilter>().Where(x => x != CustomerAgingFilter.All && x != CustomerAgingFilter.Unscheduled))
        {
            var filtered = await query.ReadAsync(filter: filter);
            Assert.Equal(first.Id, Assert.Single(filtered.Entries).CustomerId);
            Assert.Equal(100, filtered.Totals.Receivable); // Full customer debt, not only matching bucket.
        }
        foreach (var sort in Enum.GetValues<CustomerAgingSort>())
        {
            var ascending = await query.ReadAsync(sort: sort, descending: false);
            var descending = await query.ReadAsync(sort: sort, descending: true);
            if (sort != CustomerAgingSort.Name) Assert.NotEqual(ascending.Entries[0].CustomerId, descending.Entries[0].CustomerId);
        }
        await using var none = database.Context(null);
        Assert.Equal(0, (await new CustomerReceivablesQuery(none, new Clock()).ReadAsync()).TotalCount);
        var foreign = await database.SeedTenantAsync();
        await using var other = database.Context(foreign.TenantId);
        Assert.Empty((await new CustomerReceivablesQuery(other, new Clock()).ReadAsync()).Entries);
    }

    [PostgresFact]
    public async Task Query_uses_latest_opening_and_due_revisions_counts_bulk_payments_once_and_keeps_reverse_balances()
    {
        var seed = await database.SeedTenantAsync(withFinancialAccounts: true);
        await using var db = database.Context(seed.TenantId);
        var customer = (await db.Parties.SingleAsync()).Id;
        var bank = TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Bank);
        var product = new Product(Guid.NewGuid(), seed.TenantId, "SERVICE", "Hizmet", kind: ProductKind.Service);
        db.Products.Add(product); await db.SaveChangesAsync();
        var openings = new PartyOpeningService(db, new Clock());
        var opening = (await openings.PostAsync(customer, Guid.NewGuid(), seed.UserId,
            new(PartyBalanceSide.Customer, 100, Today.AddDays(-200), 0, "Devir")))!.Value.Entry;
        await openings.PostAsync(customer, Guid.NewGuid(), seed.UserId,
            new(PartyBalanceSide.Customer, 150, Today.AddDays(-200), 1, "Düzeltme"));
        await openings.PostAsync(customer, Guid.NewGuid(), seed.UserId,
            new(PartyBalanceSide.Supplier, 80, Today.AddDays(-200), 0, "Tedarikçi devri"));
        var sale = (await new SaleService(db).PostAsync(Guid.NewGuid(), seed.UserId,
            new(customer, Today.AddDays(-100), null, [new(product.Id, 2, 50, 0, PriceMode.TaxInclusive)], Today.AddDays(-1)))).Sale;
        await new CustomerCollectionService(db).PostAsync(customer, Guid.NewGuid(), seed.UserId,
            new(bank, 60, PaymentMethod.Bank, Today, [new(CollectionTarget.Sale, sale.Id, 40), new(CollectionTarget.Opening, opening.Id, 20)]));
        await new SaleDueDateService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, new(Today.AddDays(10), 0, "Vade uzat"));
        await new SaleDueDateService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, new(null, 1, "Vade kaldır"));
        await new SaleReturnService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId,
            new(Today, "İade", [new(sale.Lines[0].Id, 1)]));
        var row = Assert.Single((await new CustomerReceivablesQuery(db, new Clock()).ReadAsync()).Entries);
        Assert.Equal(140, row.Receivable); Assert.Equal(140, row.Unscheduled); Assert.Equal(80, row.SupplierPayable);
        Assert.Equal(await db.PartyMovements.SumAsync(x => x.Amount), row.Receivable - row.CustomerCredit - row.SupplierPayable + row.SupplierReceivable);
        // Returning the rest makes the sale a customer credit; it cannot cancel the opening debt.
        await new SaleReturnService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId,
            new(Today, "Kalan iade", [new(sale.Lines[0].Id, 1)]));
        row = Assert.Single((await new CustomerReceivablesQuery(db, new Clock()).ReadAsync()).Entries);
        Assert.Equal(130, row.Receivable); Assert.Equal(40, row.CustomerCredit);
        await new SaleRefundService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId,
            new(15, PaymentMethod.Bank, Today, AccountId: bank));
        row = Assert.Single((await new CustomerReceivablesQuery(db, new Clock()).ReadAsync()).Entries);
        Assert.Equal(130, row.Receivable); Assert.Equal(25, row.CustomerCredit);
        var detail = (await new CustomerAgingDetailQuery(db, new Clock()).ReadAsync(customer))!;
        var open = Assert.Single(detail.Entries);
        Assert.Equal("Opening", open.Kind); Assert.Equal(opening.Id, open.Id); Assert.Equal(opening.Number, open.Number);
        Assert.Equal(2, open.Revision); Assert.Equal(150, open.Amount); Assert.Equal(20, open.PaidAmount);
        Assert.Equal(130, open.RemainingAmount); Assert.Equal("Unscheduled", open.Status); Assert.Null(open.DueDate);
        Assert.Equal(detail.Customer.Receivable, detail.OpenAmount); Assert.Equal(25, detail.Customer.CustomerCredit);
        Assert.Equal(await db.PartyMovements.SumAsync(x => x.Amount), row.Receivable - row.CustomerCredit - row.SupplierPayable + row.SupplierReceivable);
        var reverse = new Party(Guid.NewGuid(), seed.TenantId, "REVERSE", "Ters bakiye", true, true);
        var supplierOnly = new Party(Guid.NewGuid(), seed.TenantId, "SUPPLIER", "Yalnız tedarikçi", false, true);
        db.Parties.AddRange(reverse, supplierOnly); await db.SaveChangesAsync();
        await openings.PostAsync(reverse.Id, Guid.NewGuid(), seed.UserId,
            new(PartyBalanceSide.Customer, -25, Today.AddDays(-200), 0, "Ters devir"));
        await openings.PostAsync(reverse.Id, Guid.NewGuid(), seed.UserId,
            new(PartyBalanceSide.Supplier, -15, Today.AddDays(-200), 0, "Tedarikçiden alacak"));
        await openings.PostAsync(supplierOnly.Id, Guid.NewGuid(), seed.UserId,
            new(PartyBalanceSide.Supplier, 50, Today.AddDays(-200), 0, "Borç"));
        var other = Assert.Single((await new CustomerReceivablesQuery(db, new Clock()).ReadAsync(view: CustomerAgingView.OtherBalances)).Entries);
        Assert.Equal(reverse.Id, other.CustomerId); Assert.Equal(25, other.CustomerCredit); Assert.Equal(15, other.SupplierReceivable);
    }

    [PostgresFact]
    public async Task Receipt_payments_returns_and_refunds_keep_supplier_directions_separate_and_reconcile_to_ledger()
    {
        var seed = await database.SeedTenantAsync(withFinancialAccounts: true);
        await using var db = database.Context(seed.TenantId);
        var customer = (await db.Parties.SingleAsync()).Id;
        var bank = TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Bank);
        var openings = new PartyOpeningService(db, new Clock());
        await openings.PostAsync(customer, Guid.NewGuid(), seed.UserId,
            new(PartyBalanceSide.Customer, 10, Today.AddDays(-200), 0, "Müşteri devri"));
        await openings.PostAsync(customer, Guid.NewGuid(), seed.UserId,
            new(PartyBalanceSide.Supplier, 30, Today.AddDays(-200), 0, "Tedarikçi devri"));
        var receipt = (await new GoodsReceiptService(db).PostAsync(Guid.NewGuid(), seed.UserId,
            new(customer, Today, null, [new(seed.ProductId, 2, 60, 0, PriceMode.TaxInclusive)]))).Receipt;
        await new SupplierPaymentService(db).PostAsync(receipt.Id, Guid.NewGuid(), seed.UserId,
            new(100, PaymentMethod.Bank, Today, AccountId: bank));
        await new PurchaseReturnService(db).PostAsync(receipt.Id, Guid.NewGuid(), seed.UserId,
            new(Today, "Tedarikçi iadesi", [new(receipt.Lines[0].Id, 1)]));
        await new SupplierRefundService(db).PostAsync(receipt.Id, Guid.NewGuid(), seed.UserId,
            new(20, PaymentMethod.Bank, Today, AccountId: bank));
        await new GoodsReceiptService(db).PostAsync(Guid.NewGuid(), seed.UserId,
            new(customer, Today, null, [new(seed.ProductId, 1, 50, 0, PriceMode.TaxInclusive)]));
        var row = Assert.Single((await new CustomerReceivablesQuery(db, new Clock()).ReadAsync()).Entries);
        Assert.Equal(10, row.Receivable); Assert.Equal(80, row.SupplierPayable); Assert.Equal(20, row.SupplierReceivable);
        Assert.Equal(await db.PartyMovements.SumAsync(x => x.Amount), row.Receivable - row.CustomerCredit - row.SupplierPayable + row.SupplierReceivable);
    }

    [PostgresFact]
    public async Task Api_validates_query_and_enforces_owner_tenant_and_no_store()
    {
        using var app = new ApiHarness(database);
        using var owner = app.Client(); using var employee = app.Client(); using var anonymous = app.Client();
        await ApiHarness.RegisterAsync(owner); var worker = await ApiHarness.RegisterAsync(employee);
        var tenant = await ApiHarness.CreateTenantAsync(owner);
        var membership = await ApiHarness.AddEmployeeAsync(owner, tenant, worker);
        var path = $"/api/v1/tenants/{tenant}/reports/customer-receivables";
        using (var ok = await owner.GetAsync(path))
        {
            await ApiHarness.StatusAsync(ok, HttpStatusCode.OK); Assert.True(ok.Headers.CacheControl!.NoStore);
            Assert.Equal(0, (await ok.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("totalCount").GetInt32());
        }
        foreach (var query in new[] { "limit=0", "limit=101", "offset=-1", "filter=999", "sort=unknown", "view=unknown",
            "descending=maybe", "filter=All&filter=Overdue", "view=OtherBalances&filter=Overdue", "search=" + new string('x', 201) })
        {
            using var bad = await owner.GetAsync(path + "?" + query);
            await ApiHarness.StatusAsync(bad, HttpStatusCode.BadRequest); Assert.True(bad.Headers.CacheControl!.NoStore);
        }
        foreach (var (client, status) in new[] { (employee, HttpStatusCode.Forbidden), (anonymous, HttpStatusCode.Unauthorized) })
        {
            using var denied = await client.GetAsync(path);
            await ApiHarness.StatusAsync(denied, status); Assert.True(denied.Headers.CacheControl!.NoStore);
        }
        await using (var db = database.Context(tenant))
        {
            var member = await db.Memberships.SingleAsync(x => x.Id == membership);
            member.ConfigureSalesAccess(MembershipRole.Cashier, true, true, true, true, true, 100);
            await db.SaveChangesAsync();
        }
        using (var cashier = await employee.GetAsync(path))
        { await ApiHarness.StatusAsync(cashier, HttpStatusCode.Forbidden); Assert.True(cashier.Headers.CacheControl!.NoStore); }
        var foreign = await ApiHarness.CreateTenantAsync(employee, "Diğer işletme");
        using var foreignResponse = await owner.GetAsync($"/api/v1/tenants/{foreign}/reports/customer-receivables");
        await ApiHarness.StatusAsync(foreignResponse, HttpStatusCode.Forbidden);
        var id = Guid.NewGuid(); var foreignId = Guid.NewGuid();
        await using (var db = database.Context(tenant))
        { db.Parties.Add(new Party(id, tenant, "EMPTY", "Borcu olmayan müşteri", true, false)); await db.SaveChangesAsync(); }
        await using (var db = database.Context(foreign))
        { db.Parties.Add(new Party(foreignId, foreign, "FOREIGN", "Diğer müşteri", true, false)); await db.SaveChangesAsync(); }
        var itemsPath = path + $"/{id}/items";
        using (var detail = await owner.GetAsync(itemsPath))
        {
            await ApiHarness.StatusAsync(detail, HttpStatusCode.OK); Assert.True(detail.Headers.CacheControl!.NoStore);
            var body = await detail.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(0, body.GetProperty("openAmount").GetDecimal());
            Assert.Equal(id, body.GetProperty("customer").GetProperty("customerId").GetGuid());
        }
        foreach (var invalid in new[] { "limit=101", "offset=-1", "limit=1&limit=2" })
        { using var bad = await owner.GetAsync(itemsPath + "?" + invalid); await ApiHarness.StatusAsync(bad, HttpStatusCode.BadRequest); }
        foreach (var missing in new[] { Guid.NewGuid(), foreignId })
        { using var noCustomer = await owner.GetAsync(path + $"/{missing}/items"); await ApiHarness.StatusAsync(noCustomer, HttpStatusCode.NotFound); }
        using (var forbidden = await employee.GetAsync(itemsPath))
        { await ApiHarness.StatusAsync(forbidden, HttpStatusCode.Forbidden); Assert.True(forbidden.Headers.CacheControl!.NoStore); }
        using (var unauthenticated = await anonymous.GetAsync(itemsPath))
            await ApiHarness.StatusAsync(unauthenticated, HttpStatusCode.Unauthorized);
    }

    [PostgresFact]
    public async Task More_than_100_customers_have_stable_pages_full_totals_and_one_snapshot_when_balance_changes()
    {
        var seed = await database.SeedTenantAsync();
        var ids = new List<Guid>();
        await using (var db = database.Context(seed.TenantId))
        {
            for (var i = 0; i < 101; i++)
            {
                var party = new Party(Guid.NewGuid(), seed.TenantId, $"P-{i:D3}", "Müşteri", true, false);
                ids.Add(party.Id); db.Parties.Add(party);
                db.PartyOpeningBalances.Add(new PartyOpeningBalance(Guid.NewGuid(), party, PartyBalanceSide.Customer,
                    10, 0, Today.AddDays(-200), 1, i + 1, "Devir", "hash", seed.UserId, "Owner"));
                if (i == 0) db.Entry(party).Property(p => p.IsActive).CurrentValue = false;
            }
            await db.SaveChangesAsync();
            var query = new CustomerReceivablesQuery(db, new Clock());
            var first = await query.ReadAsync(limit: 100);
            var last = await query.ReadAsync(offset: 100, limit: 100);
            Assert.Equal(101, first.TotalCount); Assert.Equal(1010, first.Totals.Receivable);
            Assert.Equal(first.Totals, last.Totals); Assert.True(first.HasMore); Assert.False(last.HasMore);
            Assert.Equal(ids, first.Entries.Concat(last.Entries).Select(x => x.CustomerId));
            Assert.False(first.Entries[0].IsActive); // Passive cards retain existing debt.
        }
        var interceptor = new BeforePage(async () =>
        {
            await using var writer = database.Context(seed.TenantId, admin: true);
            await new PartyOpeningService(writer, new Clock()).PostAsync(ids[1], Guid.NewGuid(), seed.UserId,
                new(PartyBalanceSide.Customer, 25, Today.AddDays(-200), 1, "Eşzamanlı düzeltme"));
        });
        await using var reader = new Islek.Infrastructure.Persistence.IslekDbContext(
            new DbContextOptionsBuilder<Islek.Infrastructure.Persistence.IslekDbContext>()
                .UseNpgsql(database.AppConnectionString).AddInterceptors(interceptor).Options, new TestTenantContext(seed.TenantId));
        var snapshot = await new CustomerReceivablesQuery(reader, new Clock()).ReadAsync(limit: 100);
        Assert.True(interceptor.Called); Assert.Equal(1010, snapshot.Totals.Receivable);
        Assert.Equal(10, snapshot.Entries.Single(x => x.CustomerId == ids[1]).Receivable);
        var fresh = await new CustomerReceivablesQuery(reader, new Clock()).ReadAsync();
        Assert.Equal(1025, fresh.Totals.Receivable); Assert.Equal(25, fresh.Entries.Single(x => x.CustomerId == ids[1]).Receivable);
    }

    private sealed class BeforePage(Func<Task> write) : DbCommandInterceptor
    {
        public bool Called { get; private set; }
        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (!Called && command.CommandText.Contains("OFFSET", StringComparison.Ordinal))
            { Called = true; await write(); }
            return result;
        }
    }

    [PostgresFact]
    public async Task Lifecycle_reconciles_positive_items_buckets_collection_open_items_and_full_statement_at_every_stage()
    {
        var seed = await database.SeedTenantAsync(withFinancialAccounts: true);
        await using var db = database.Context(seed.TenantId);
        var customer = (await db.Parties.SingleAsync()).Id;
        var bank = TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Bank);
        var product = new Product(Guid.NewGuid(), seed.TenantId, "ACCEPTANCE", "Hizmet", kind: ProductKind.Service);
        db.Products.Add(product); await db.SaveChangesAsync();
        var openings = new PartyOpeningService(db, new Clock());
        var opening = (await openings.PostAsync(customer, Guid.NewGuid(), seed.UserId,
            new(PartyBalanceSide.Customer, -50, Today.AddDays(-200), 0, "Negatif ilk devir")))!.Value.Entry;

        async Task<CustomerAgingDetail> Check(decimal receivable, decimal credit = 0, decimal payable = 0, decimal supplierCredit = 0)
        {
            // No concurrent writer in this lifecycle: all separately read endpoints must describe the same posted state.
            var detail = (await new CustomerAgingDetailQuery(db, new Clock()).ReadAsync(customer))!;
            var row = Assert.Single((await new CustomerReceivablesQuery(db, new Clock()).ReadAsync(
                view: receivable > 0 ? CustomerAgingView.OpenReceivables : CustomerAgingView.OtherBalances)).Entries);
            Assert.Equal(customer, row.CustomerId);
            Assert.Equal(new[] { receivable, credit, payable, supplierCredit },
                new[] { row.Receivable, row.CustomerCredit, row.SupplierPayable, row.SupplierReceivable });
            Assert.Equal(receivable, row.NotDue + row.DueToday + row.Overdue1To30 + row.Overdue31To60 + row.Overdue61To90 + row.OverdueOver90 + row.Unscheduled);
            Assert.Equal(receivable, detail.OpenAmount); Assert.Equal(receivable, detail.Customer.Receivable);
            Assert.Equal(receivable, detail.Entries.Sum(x => x.RemainingAmount));
            var collectible = (await new CustomerCollectionService(db).OpenAsync(customer))!;
            Assert.Equal(detail.TotalCount, collectible.TotalCount); Assert.Equal(receivable, collectible.TotalAmount);
            Assert.Equal(detail.Entries.Select(x => (x.Kind, x.Id, x.RemainingAmount)).OrderBy(x => x.Id),
                collectible.Entries.Select(x => (x.Kind.ToString(), x.Id, x.RemainingAmount)).OrderBy(x => x.Id));
            var statement = (await new PartyStatementQuery(db).ReadAsync(customer, limit: 1))!;
            var lastPage = (await new PartyStatementQuery(db).ReadAsync(customer, offset: statement.TotalCount - 1, limit: 1))!;
            Assert.Null(statement.From); Assert.Null(statement.To);
            Assert.Equal(receivable - credit - payable + supplierCredit, statement.ClosingBalance);
            Assert.Equal(statement.ClosingBalance, lastPage.ClosingBalance);
            Assert.Equal(statement.ClosingBalance, await db.PartyMovements.Where(x => x.PartyId == customer).SumAsync(x => x.Amount));
            return detail;
        }

        await Check(0, credit: 50);
        await openings.PostAsync(customer, Guid.NewGuid(), seed.UserId,
            new(PartyBalanceSide.Customer, 150, Today.AddDays(-200), 1, "Pozitif devir düzeltmesi"));
        var current = await Check(150);
        Assert.Equal(opening.Id, Assert.Single(current.Entries).Id); Assert.Equal(2, current.Entries[0].Revision);
        await openings.PostAsync(customer, Guid.NewGuid(), seed.UserId,
            new(PartyBalanceSide.Supplier, 80, Today.AddDays(-200), 0, "Tedarikçi devri"));
        await openings.PostAsync(customer, Guid.NewGuid(), seed.UserId,
            new(PartyBalanceSide.Supplier, 20, Today.AddDays(-200), 1, "Tedarikçi düzeltmesi"));
        var sale = (await new SaleService(db).PostAsync(Guid.NewGuid(), seed.UserId,
            new(customer, Today.AddDays(-100), null, [new(product.Id, 2, 100, 0, PriceMode.TaxInclusive)], Today.AddDays(-30)))).Sale;
        var unscheduled = (await new SaleService(db).PostAsync(Guid.NewGuid(), seed.UserId,
            new(customer, Today.AddDays(-100), null, [new(product.Id, 1, 100, 0, PriceMode.TaxInclusive)]))).Sale;
        current = await Check(450, payable: 20);
        Assert.Equal(200, current.Customer.Overdue1To30); Assert.Equal(250, current.Customer.Unscheduled);
        // A future operation date must still reduce current debt and appear in the unfiltered statement.
        await new SalePaymentService(db).PostAsync(unscheduled.Id, Guid.NewGuid(), seed.UserId,
            new(30, PaymentMethod.Bank, Today.AddDays(2), AccountId: bank));
        await Check(420, payable: 20);
        await new CustomerCollectionService(db).PostAsync(customer, Guid.NewGuid(), seed.UserId,
            new(bank, 70, PaymentMethod.Bank, Today, [new(CollectionTarget.Opening, opening.Id, 20), new(CollectionTarget.Sale, sale.Id, 50)]));
        await Check(350, payable: 20);
        await new SaleReturnService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId,
            new(Today, "Kısmi ürün iadesi", [new(sale.Lines[0].Id, 1)]));
        await Check(250, payable: 20);
        await new SaleDueDateService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, new(Today, 0, "Bugüne taşı"));
        current = await Check(250, payable: 20);
        Assert.Equal(50, current.Customer.DueToday); Assert.Equal(0, current.Customer.Overdue1To30);
        Assert.Equal(200, current.Customer.Unscheduled);
        await new SalePaymentService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId,
            new(50, PaymentMethod.Bank, Today, AccountId: bank));
        current = await Check(200, payable: 20);
        Assert.DoesNotContain(current.Entries, x => x.Id == sale.Id); // Fully paid adjusted sale.
        await new SaleReturnService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId,
            new(Today, "Kalan ürün iadesi", [new(sale.Lines[0].Id, 1)]));
        await Check(200, credit: 100, payable: 20);
        await new SaleRefundService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId,
            new(40, PaymentMethod.Bank, Today, AccountId: bank));
        await Check(200, credit: 60, payable: 20);
        await new SaleReturnService(db).PostAsync(unscheduled.Id, Guid.NewGuid(), seed.UserId,
            new(Today.AddDays(2), "Vadesiz satış iadesi", [new(unscheduled.Lines[0].Id, 1)]));
        await Check(130, credit: 90, payable: 20);
        await openings.PostAsync(customer, Guid.NewGuid(), seed.UserId,
            new(PartyBalanceSide.Customer, 30, Today.AddDays(-200), 2, "Tahsilattan sonra düzeltme"));
        current = await Check(10, credit: 90, payable: 20);
        Assert.Equal(opening.Id, Assert.Single(current.Entries).Id); Assert.Equal(3, current.Entries[0].Revision);
        await new CustomerCollectionService(db).PostAsync(customer, Guid.NewGuid(), seed.UserId,
            new(bank, 10, PaymentMethod.Bank, Today, [new(CollectionTarget.Opening, opening.Id, 10)]));
        current = await Check(0, credit: 90, payable: 20); Assert.Empty(current.Entries);
        Assert.Empty((await new CustomerReceivablesQuery(db, new Clock()).ReadAsync()).Entries);
        await openings.PostAsync(customer, Guid.NewGuid(), seed.UserId,
            new(PartyBalanceSide.Supplier, -15, Today.AddDays(-200), 2, "Tedarikçiden alacak düzeltmesi"));
        await Check(0, credit: 90, supplierCredit: 15);
    }

    private sealed class AtClock(DateTimeOffset instant) : TimeProvider
    {
        public int Calls { get; private set; }
        public override DateTimeOffset GetUtcNow() { Calls++; return instant.AddDays(Calls - 1); }
    }

    [PostgresFact]
    public async Task Istanbul_midnight_reclassifies_due_today_without_changing_debt_and_each_response_reads_clock_once()
    {
        var seed = await database.SeedTenantAsync();
        await using var db = database.Context(seed.TenantId);
        var customer = (await db.Parties.SingleAsync()).Id;
        var product = new Product(Guid.NewGuid(), seed.TenantId, "MIDNIGHT", "Hizmet", kind: ProductKind.Service);
        db.Products.Add(product); await db.SaveChangesAsync();
        await new SaleService(db).PostAsync(Guid.NewGuid(), seed.UserId,
            new(customer, Today.AddDays(-2), null, [new(product.Id, 1, 12.34m, 0, PriceMode.TaxInclusive)], Today));
        foreach (var (instant, day, status) in new[] {
            (new DateTimeOffset(2026, 11, 3, 20, 59, 59, TimeSpan.Zero), Today.AddDays(-1), "NotDue"),
            (new DateTimeOffset(2026, 11, 3, 21, 0, 0, TimeSpan.Zero), Today, "DueToday"),
            (new DateTimeOffset(2026, 11, 4, 21, 0, 0, TimeSpan.Zero), Today.AddDays(1), "Overdue1To30") })
        {
            var clock = new AtClock(instant);
            var report = await new CustomerReceivablesQuery(db, clock).ReadAsync();
            Assert.Equal(1, clock.Calls); Assert.Equal(day, report.Today); Assert.Equal(instant, report.RequestedAtUtc);
            Assert.Equal(12.34m, report.Totals.Receivable);
            var detailClock = new AtClock(instant);
            var detail = (await new CustomerAgingDetailQuery(db, detailClock).ReadAsync(customer))!;
            Assert.Equal(1, detailClock.Calls); Assert.Equal(day, detail.Today); Assert.Equal(12.34m, detail.OpenAmount);
            Assert.Equal(status, Assert.Single(detail.Entries).Status);
            Assert.Equal(12.34m, status switch { "NotDue" => report.Totals.NotDue, "DueToday" => report.Totals.DueToday, _ => report.Totals.Overdue1To30 });
        }
    }

    [PostgresFact]
    public async Task Detail_summary_total_and_item_page_share_one_snapshot_during_concurrent_opening_revision()
    {
        var seed = await database.SeedTenantAsync(); Guid customer;
        await using (var db = database.Context(seed.TenantId))
        {
            customer = (await db.Parties.SingleAsync()).Id;
            await new PartyOpeningService(db, new Clock()).PostAsync(customer, Guid.NewGuid(), seed.UserId,
                new(PartyBalanceSide.Customer, 10, Today.AddDays(-200), 0, "Devir"));
        }
        var interceptor = new BeforePage(async () => {
            await using var writer = database.Context(seed.TenantId, admin: true);
            await new PartyOpeningService(writer, new Clock()).PostAsync(customer, Guid.NewGuid(), seed.UserId,
                new(PartyBalanceSide.Customer, 25, Today.AddDays(-200), 1, "Eşzamanlı düzeltme"));
        });
        await using var reader = new Islek.Infrastructure.Persistence.IslekDbContext(
            new DbContextOptionsBuilder<Islek.Infrastructure.Persistence.IslekDbContext>().UseNpgsql(database.AppConnectionString)
                .AddInterceptors(interceptor).Options, new TestTenantContext(seed.TenantId));
        var detail = (await new CustomerAgingDetailQuery(reader, new Clock()).ReadAsync(customer))!;
        Assert.True(interceptor.Called); Assert.Equal(10, detail.Customer.Receivable); Assert.Equal(10, detail.OpenAmount);
        Assert.Equal(10, Assert.Single(detail.Entries).RemainingAmount); Assert.Equal(1, detail.Entries[0].Revision);
        var next = (await new CustomerAgingDetailQuery(reader, new Clock()).ReadAsync(customer))!;
        Assert.Equal(25, next.OpenAmount); Assert.Equal(25, next.Customer.Receivable);
        Assert.Equal(25, Assert.Single(next.Entries).RemainingAmount); Assert.Equal(2, next.Entries[0].Revision);
    }

    [PostgresFact]
    public async Task Existing_owner_cookie_loses_both_aging_endpoints_after_role_or_membership_revocation()
    {
        using var app = new ApiHarness(database); using var owner = app.Client();
        var user = await ApiHarness.RegisterAsync(owner); var tenant = await ApiHarness.CreateTenantAsync(owner);
        var customer = Guid.NewGuid();
        await using var db = database.Context(tenant, admin: true);
        db.Parties.Add(new Party(customer, tenant, "OWNER-CHECK", "Müşteri", true, false)); await db.SaveChangesAsync();
        var paths = new[] { $"/api/v1/tenants/{tenant}/reports/customer-receivables",
            $"/api/v1/tenants/{tenant}/reports/customer-receivables/{customer}/items" };
        async Task Expect(HttpStatusCode status)
        {
            foreach (var path in paths)
            {
                using var response = await owner.GetAsync(path); await ApiHarness.StatusAsync(response, status);
                Assert.True(response.Headers.CacheControl!.NoStore); Assert.True(response.Headers.CacheControl.NoCache);
                if (status != HttpStatusCode.OK) Assert.DoesNotContain("receivable", await response.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
            }
        }
        await Expect(HttpStatusCode.OK);
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE islek.memberships SET role = 'Employee' WHERE tenant_id = {tenant} AND user_id = {user}");
        await Expect(HttpStatusCode.Forbidden);
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE islek.memberships SET role = 'Owner', is_active = false WHERE tenant_id = {tenant} AND user_id = {user}");
        await Expect(HttpStatusCode.Forbidden);
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE islek.memberships SET is_active = true WHERE tenant_id = {tenant} AND user_id = {user}");
        await Expect(HttpStatusCode.OK);
    }
}
