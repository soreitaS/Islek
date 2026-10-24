using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Islek.Domain.Catalog;
using Islek.Domain.Parties;
using Islek.Domain.Payments;
using Islek.Domain.Sales;
using Islek.Infrastructure.Payments;
using Islek.Infrastructure.Persistence;
using Islek.Infrastructure.Refunds;
using Islek.Infrastructure.Returns;
using Islek.Infrastructure.Sales;
using Islek.Infrastructure.Sharing;
using Islek.Tests.Identity;
using Islek.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Islek.Tests.Sales;

public sealed class SaleDueDateDomainTests
{
    [Fact]
    public void Due_date_is_optional_may_equal_sale_date_and_cannot_precede_it_or_exceed_supported_dates()
    {
        var tenant = Guid.NewGuid(); var party = new Party(Guid.NewGuid(), tenant, "C", "Cari", true, false); var date = new DateOnly(2026, 10, 20);
        Sale Create(DateOnly? due) => new(Guid.NewGuid(), tenant, Guid.NewGuid(), party, date, 1, new string('A', 64), null, due);
        Assert.Null(Create(null).DueDate); Assert.Equal(date, Create(date).DueDate); Assert.Equal(new DateOnly(2100, 12, 31), Create(new(2100, 12, 31)).DueDate);
        Assert.Throws<ArgumentException>(() => Create(date.AddDays(-1))); Assert.Throws<ArgumentException>(() => Create(new(2101, 1, 1)));
    }
}

public sealed class SaleDueDateTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    private sealed class Clock : TimeProvider { public DateTimeOffset Now = new(2026, 10, 21, 9, 0, 0, TimeSpan.Zero); public override DateTimeOffset GetUtcNow() => Now; }
    private static readonly DateOnly Date = new(2026, 10, 20);
    private static async Task<(Guid Party, Guid Product)> Cards(IslekDbContext db, Guid tenant)
    {
        var party = new Party(Guid.NewGuid(), tenant, "DUE-" + Guid.NewGuid().ToString("N"), "Vade <img src=x onerror=alert(1)>", true, false);
        var product = new Product(Guid.NewGuid(), tenant, "DUE-" + Guid.NewGuid().ToString("N"), "Hizmet", kind: ProductKind.Service);
        db.Parties.Add(party); db.Products.Add(product); await db.SaveChangesAsync(); return (party.Id, product.Id);
    }
    private static async Task<Sale> Post(IslekDbContext db, Guid user, (Guid Party, Guid Product) cards, DateOnly? due, decimal price = 50) =>
        (await new SaleService(db).PostAsync(Guid.NewGuid(), user, new(cards.Party, Date, null, [new(cards.Product, 2, price, 0, PriceMode.TaxInclusive)], due))).Sale;

    [PostgresFact]
    public async Task Legacy_null_due_hash_replays_and_due_date_participates_in_idempotency_and_summary_snapshot()
    {
        var seed = await database.SeedTenantAsync(); await using var db = database.Context(seed.TenantId); var cards = await Cards(db, seed.TenantId); var service = new SaleService(db); var key = Guid.NewGuid();
        var input = new PostSale(cards.Party, Date, null, [new(cards.Product, 2, 50, 0, PriceMode.TaxInclusive)]);
        var first = await service.PostAsync(key, seed.UserId, input);
        // The literal legacy wire shape is a compatibility fixture, including enum numeric values.
        var legacyJson = $"{{\"CustomerId\":\"{cards.Party:D}\",\"OperationDate\":\"2026-10-20\",\"Reference\":\"\",\"Lines\":[{{\"ProductId\":\"{cards.Product:D}\",\"Quantity\":\"2\",\"UnitPrice\":\"50\",\"TaxRate\":\"0\",\"PriceMode\":{(int)PriceMode.TaxInclusive}}}]}}";
        Assert.Equal(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(legacyJson))), first.Sale.RequestHash);
        Assert.True((await service.PostAsync(key, seed.UserId, input with { DueDate = null })).Replayed);
        await Assert.ThrowsAsync<SaleConflictException>(() => service.PostAsync(key, seed.UserId, input with { DueDate = Date.AddDays(1) }));
        var datedKey = Guid.NewGuid(); var dated = input with { DueDate = Date.AddDays(7) };
        var posted = await service.PostAsync(datedKey, seed.UserId, dated); Assert.True((await service.PostAsync(datedKey, seed.UserId, dated)).Replayed);
        await Assert.ThrowsAsync<SaleConflictException>(() => service.PostAsync(datedKey, seed.UserId, dated with { DueDate = Date.AddDays(8) }));
        var summary = (await new CustomerSaleSummaryQuery(db).ReadAsync(posted.Sale.Id))!; Assert.Equal(dated.DueDate, summary.DueDate);
        var legacySnapshot = JsonSerializer.SerializeToNode(summary, SaleShareTokens.JsonOptions)!.AsObject(); legacySnapshot.Remove("dueDate");
        Assert.Null(JsonSerializer.Deserialize<CustomerSaleSummary>(legacySnapshot.ToJsonString(), SaleShareTokens.JsonOptions)!.DueDate);
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(Guid.NewGuid(), seed.UserId, dated with { DueDate = Date.AddDays(-1) }));
        Assert.Equal(2, await db.Sales.CountAsync()); Assert.Empty(await db.StockMovements.ToArrayAsync());
        db.ChangeTracker.Clear(); var immutable = await db.Sales.SingleAsync(x => x.Id == datedKey); db.Entry(immutable).Property(x => x.DueDate).CurrentValue = Date.AddDays(8); await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
    }

    [PostgresFact]
    public async Task Open_receivables_bucket_current_remaining_after_payment_returns_and_refunds_and_exclude_closed_sales()
    {
        var seed = await database.SeedTenantAsync(withFinancialAccounts: true); await using var db = database.Context(seed.TenantId); var cards = await Cards(db, seed.TenantId); var clock = new Clock();
        var overdue = await Post(db, seed.UserId, cards, Date); var today = await Post(db, seed.UserId, cards, Date.AddDays(1));
        await Post(db, seed.UserId, cards, Date.AddDays(2)); await Post(db, seed.UserId, cards, Date.AddDays(8)); await Post(db, seed.UserId, cards, Date.AddDays(9)); await Post(db, seed.UserId, cards, null);
        var paid = await Post(db, seed.UserId, cards, Date); var returned = await Post(db, seed.UserId, cards, Date); await Post(db, seed.UserId, cards, Date, 0);
        var payments = new SalePaymentService(db); var returns = new SaleReturnService(db);
        var account = TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Cash);
        await payments.PostAsync(overdue.Id, Guid.NewGuid(), seed.UserId, new(20, PaymentMethod.Cash, Date, AccountId: account));
        await returns.PostAsync(today.Id, Guid.NewGuid(), seed.UserId, new(Date, "Kısmi iade", [new(today.Lines.Single().Id, 1)]));
        await payments.PostAsync(paid.Id, Guid.NewGuid(), seed.UserId, new(100, PaymentMethod.Cash, Date, AccountId: account));
        await returns.PostAsync(paid.Id, Guid.NewGuid(), seed.UserId, new(Date, "Ödenmiş iade", [new(paid.Lines.Single().Id, 1)]));
        await new SaleRefundService(db).PostAsync(paid.Id, Guid.NewGuid(), seed.UserId, new(50, PaymentMethod.Cash, Date, AccountId: account));
        await returns.PostAsync(returned.Id, Guid.NewGuid(), seed.UserId, new(Date, "Tam iade", [new(returned.Lines.Single().Id, 2)]));
        var query = new SaleReceivablesQuery(db, clock); var report = await query.ReadAsync(limit: 2);
        Assert.Equal(new DateOnly(2026, 10, 21), report.Today); Assert.Equal(new DateOnly(2026, 10, 28), report.UpcomingThrough);
        Assert.Equal(6, report.TotalCount); Assert.Equal(530, report.SelectedAmount); Assert.Equal(6, report.Summary.Count); Assert.Equal(530, report.Summary.Amount); Assert.True(report.HasMore);
        Assert.Equal(new(1, 80), report.Summary.Overdue); Assert.Equal(new(1, 50), report.Summary.DueToday); Assert.Equal(new(2, 200), report.Summary.Upcoming); Assert.Equal(new(1, 100), report.Summary.Future); Assert.Equal(new(1, 100), report.Summary.Unscheduled);
        Assert.Equal(ReceivableDueStatus.Overdue, report.Entries[0].Status); Assert.Equal(-1, report.Entries[0].DaysUntilDue);
        foreach (var filter in Enum.GetValues<ReceivableDueFilter>()) {
            var page = await query.ReadAsync(filter); Assert.Equal(report.Summary, page.Summary); Assert.Equal(page.TotalCount, page.Entries.Count);
            if (filter != ReceivableDueFilter.All) Assert.All(page.Entries, x => Assert.Equal(filter.ToString(), x.Status.ToString()));
        }
        Assert.Empty(await db.StockMovements.ToArrayAsync());
        await payments.PostAsync(overdue.Id, Guid.NewGuid(), seed.UserId, new(80, PaymentMethod.Cash, Date, AccountId: account));
        var closed = await query.ReadAsync(ReceivableDueFilter.Overdue); Assert.Empty(closed.Entries); Assert.Equal(450, closed.Summary.Amount);
    }

    [PostgresFact]
    public async Task Turkey_midnight_moves_upcoming_to_today_then_overdue_and_pagination_covers_all_tenant_sales()
    {
        var seed = await database.SeedTenantAsync(); await using var db = database.Context(seed.TenantId); var cards = await Cards(db, seed.TenantId); await Post(db, seed.UserId, cards, Date.AddDays(1));
        var clock = new Clock { Now = new(2026, 10, 20, 20, 59, 59, TimeSpan.Zero) }; var query = new SaleReceivablesQuery(db, clock);
        Assert.Equal(1, (await query.ReadAsync()).Summary.Upcoming.Count);
        clock.Now = clock.Now.AddSeconds(1); Assert.Equal(1, (await query.ReadAsync()).Summary.DueToday.Count);
        clock.Now = clock.Now.AddDays(1); Assert.Equal(1, (await query.ReadAsync()).Summary.Overdue.Count);
        for (var i = 0; i < 104; i++) await Post(db, seed.UserId, cards, Date.AddDays(1), 1);
        var ids = new List<Guid>();
        for (var offset = 0; offset < 105; offset += 50) { var page = await query.ReadAsync(ReceivableDueFilter.Overdue, offset); Assert.Equal(105, page.TotalCount); Assert.Equal(308, page.SelectedAmount); ids.AddRange(page.Entries.Select(x => x.SaleId)); }
        Assert.Equal(105, ids.Distinct().Count()); Assert.Equal(105, ids.Count);
        var other = await database.SeedTenantAsync(); await using var foreign = database.Context(other.TenantId); Assert.Empty((await new SaleReceivablesQuery(foreign, clock).ReadAsync()).Entries);
        await using var unresolved = database.Context(null); Assert.Equal(0, (await new SaleReceivablesQuery(unresolved, clock).ReadAsync()).Summary.Count);
        await Assert.ThrowsAsync<ArgumentException>(() => query.ReadAsync((ReceivableDueFilter)99)); await Assert.ThrowsAsync<ArgumentException>(() => query.ReadAsync(offset: -1));
    }

    [PostgresFact]
    public async Task Api_accepts_due_dates_requires_owner_and_shows_due_date_on_customer_summary_and_print()
    {
        using var app = new ApiHarness(database); using var owner = app.Client(); using var employee = app.Client(); using var anonymous = app.Client();
        await ApiHarness.RegisterAsync(owner); var employeeId = await ApiHarness.RegisterAsync(employee); var tenant = await ApiHarness.CreateTenantAsync(owner); await ApiHarness.AddEmployeeAsync(owner, tenant, employeeId);
        (Guid Party, Guid Product) cards; await using (var db = database.Context(tenant)) cards = await Cards(db, tenant);
        var path = $"/api/v1/tenants/{tenant}/sales";
        object Body(string? due) => new { customerId = cards.Party, operationDate = "2026-10-20", dueDate = due, lines = new[] { new { productId = cards.Product, quantity = 2, unitPrice = 50, taxRate = 0, priceMode = "TaxInclusive" } } };
        foreach (var due in new[] { "2026-10-19", "2101-01-01" }) { using var invalid = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, Body(due), Guid.NewGuid()); await ApiHarness.StatusAsync(invalid, HttpStatusCode.BadRequest); }
        var key = Guid.NewGuid(); using var created = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, Body("2026-10-21"), key); await ApiHarness.StatusAsync(created, HttpStatusCode.Created); var sale = await created.Content.ReadFromJsonAsync<JsonElement>(); Assert.Equal("2026-10-21", sale.GetProperty("dueDate").GetString()); var id = sale.GetProperty("id").GetGuid();
        using var replay = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, Body("2026-10-21"), key); await ApiHarness.StatusAsync(replay, HttpStatusCode.OK);
        using var conflict = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, Body("2026-10-22"), key); await ApiHarness.StatusAsync(conflict, HttpStatusCode.Conflict);
        using var summary = await owner.GetAsync(path + $"/{id}/summary"); await ApiHarness.StatusAsync(summary, HttpStatusCode.OK); Assert.Equal("2026-10-21", (await summary.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("dueDate").GetString());
        using var print = await owner.GetAsync(path + $"/{id}/summary/print"); await ApiHarness.StatusAsync(print, HttpStatusCode.OK); Assert.Contains("21.10.2026", await print.Content.ReadAsStringAsync());
        using var noLogin = await anonymous.GetAsync(path + "/receivables"); await ApiHarness.StatusAsync(noLogin, HttpStatusCode.Unauthorized);
        using var forbidden = await employee.GetAsync(path + "/receivables"); await ApiHarness.StatusAsync(forbidden, HttpStatusCode.Forbidden);
        using var report = await owner.GetAsync(path + "/receivables"); await ApiHarness.StatusAsync(report, HttpStatusCode.OK); Assert.True(report.Headers.CacheControl!.NoStore); var json = await report.Content.ReadAsStringAsync(); Assert.DoesNotContain("unitCost", json); Assert.DoesNotContain("profit", json); Assert.DoesNotContain("requestHash", json);
        foreach (var query in new[] { "filter=Unknown", "filter=99", "offset=-1", "limit=101" }) { using var invalid = await owner.GetAsync(path + "/receivables?" + query); await ApiHarness.StatusAsync(invalid, HttpStatusCode.BadRequest); }
        var other = await ApiHarness.CreateTenantAsync(owner, "Diğer"); using var isolated = await owner.GetAsync(path.Replace(tenant.ToString(), other.ToString()) + "/receivables"); await ApiHarness.StatusAsync(isolated, HttpStatusCode.OK); Assert.Empty((await isolated.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("entries").EnumerateArray());
    }
}
