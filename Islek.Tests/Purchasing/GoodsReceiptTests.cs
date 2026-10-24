using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Islek.Domain.Purchasing;
using Islek.Domain.Sales;
using Islek.Infrastructure.Persistence;
using Islek.Infrastructure.Purchasing;
using Islek.Tests.Identity;
using Islek.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace Islek.Tests.Purchasing;

public sealed class GoodsReceiptTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    private static ReceiveGoods Input(Guid supplier, Guid product, decimal quantity = 10, decimal price = 120) =>
        new(supplier, new DateOnly(2026, 10, 18), "IRS-001", [new(product, quantity, price, 20, PriceMode.TaxInclusive)]);

    [PostgresFact]
    public async Task Posting_freezes_snapshots_and_posts_stock_payable_and_outbox_once()
    {
        var seed = await database.SeedTenantAsync();
        await using var db = database.Context(seed.TenantId);
        var supplier = await db.Parties.SingleAsync();
        var key = Guid.NewGuid(); var input = Input(supplier.Id, seed.ProductId);
        var (receipt, replayed) = await new GoodsReceiptService(db).PostAsync(key, seed.UserId, input);
        Assert.False(replayed); Assert.Equal("MG-2026-000001", receipt.Number);
        Assert.Equal(1000, receipt.NetAmount); Assert.Equal(200, receipt.TaxAmount); Assert.Equal(1200, receipt.TotalAmount);
        var retry = await new GoodsReceiptService(db).PostAsync(key, seed.UserId, input with { Lines = [new(seed.ProductId, 10.0000m, 120.00m, 20.00m, PriceMode.TaxInclusive)] });
        Assert.True(retry.Replayed); Assert.Equal(key, retry.Receipt.Id);
        await Assert.ThrowsAsync<ReceiptConflictException>(() => new GoodsReceiptService(db).PostAsync(key, seed.UserId, input with { Reference = "DIFFERENT" }));
        Assert.Equal(1, await db.GoodsReceipts.CountAsync()); Assert.Equal(1, await db.GoodsReceiptLines.CountAsync());
        Assert.Equal(10, await db.StockMovements.SumAsync(x => x.Quantity));
        Assert.Equal(-1200, await db.PartyMovements.SumAsync(x => x.Amount)); Assert.Equal(1, await db.ReceiptOutbox.CountAsync());
        var product = await db.Products.SingleAsync(); product.Rename("Değişen ürün adı"); await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        Assert.Equal("Telefon kılıfı", (await db.GoodsReceiptLines.SingleAsync()).Name);
        db.ChangeTracker.Clear();
        var posted = await db.GoodsReceipts.SingleAsync(); db.Remove(posted);
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
    }

    [PostgresFact]
    public async Task Concurrent_requests_preserve_quantities_costs_numbers_and_idempotency()
    {
        var seed = await database.SeedTenantAsync();
        Guid supplier;
        await using (var db = database.Context(seed.TenantId)) supplier = (await db.Parties.SingleAsync()).Id;
        var connection = new NpgsqlConnectionStringBuilder(database.AppConnectionString) { MaxPoolSize = 10 }.ConnectionString;
        async Task<(GoodsReceipt Receipt, bool Replayed)> Post(Guid key, decimal price)
        {
            await using var db = new IslekDbContext(new DbContextOptionsBuilder<IslekDbContext>().UseNpgsql(connection).Options, new TestTenantContext(seed.TenantId));
            return await new GoodsReceiptService(db).PostAsync(key, seed.UserId, Input(supplier, seed.ProductId, 5, price));
        }
        var key = Guid.NewGuid();
        var results = await Task.WhenAll(Post(key, 120), Post(key, 120), Post(Guid.NewGuid(), 240));
        Assert.Single(results, x => x.Replayed);
        await using var check = database.Context(seed.TenantId);
        Assert.Equal(2, await check.GoodsReceipts.CountAsync());
        Assert.Equal(new[] { 1, 2 }, await check.GoodsReceipts.OrderBy(x => x.Sequence).Select(x => x.Sequence).ToArrayAsync());
        Assert.Equal(10, await check.StockMovements.SumAsync(x => x.Quantity));
        Assert.Equal(1500, await check.StockMovements.SumAsync(x => x.NetCost)); // weighted net purchase cost: 150/unit
        Assert.Equal(-1800, await check.PartyMovements.SumAsync(x => x.Amount));
        Assert.Equal(2, await check.ReceiptOutbox.CountAsync());
    }

    [PostgresFact]
    public async Task Failure_in_party_posting_rolls_back_document_stock_and_outbox_and_allows_retry()
    {
        var seed = await database.SeedTenantAsync();
        Guid supplier; await using (var db = database.Context(seed.TenantId)) supplier = (await db.Parties.SingleAsync()).Id;
        var key = Guid.NewGuid(); var input = Input(supplier, seed.ProductId);
        await using var admin = database.Context(seed.TenantId, admin: true);
        await admin.Database.ExecuteSqlRawAsync("""
            CREATE FUNCTION islek.fail_payable() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'injected failure'; END $$;
            CREATE TRIGGER fail_payable BEFORE INSERT ON islek.party_movements FOR EACH ROW EXECUTE FUNCTION islek.fail_payable();
            """);
        try
        {
            await using var db = database.Context(seed.TenantId);
            await Assert.ThrowsAsync<DbUpdateException>(() => new GoodsReceiptService(db).PostAsync(key, seed.UserId, input));
            await using var check = database.Context(seed.TenantId);
            Assert.Empty(await check.GoodsReceipts.ToArrayAsync()); Assert.Empty(await check.GoodsReceiptLines.ToArrayAsync());
            Assert.Empty(await check.StockMovements.ToArrayAsync()); Assert.Empty(await check.PartyMovements.ToArrayAsync()); Assert.Empty(await check.ReceiptOutbox.ToArrayAsync());
        }
        finally { await admin.Database.ExecuteSqlRawAsync("DROP TRIGGER fail_payable ON islek.party_movements; DROP FUNCTION islek.fail_payable();"); }
        await using var retry = database.Context(seed.TenantId);
        Assert.Equal(1, (await new GoodsReceiptService(retry).PostAsync(key, seed.UserId, input)).Receipt.Sequence);
    }

    [PostgresFact]
    public async Task Invalid_cross_tenant_and_precision_inputs_leave_no_movements_and_new_tables_enforce_rls()
    {
        var a = await database.SeedTenantAsync(); var b = await database.SeedTenantAsync();
        await using var db = database.Context(a.TenantId);
        var supplier = (await db.Parties.SingleAsync()).Id; var input = Input(supplier, a.ProductId);
        var service = new GoodsReceiptService(db);
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(Guid.NewGuid(), a.UserId, input with { Lines = [new(b.ProductId, 1, 10, 20, PriceMode.TaxExclusive)] }));
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(Guid.NewGuid(), a.UserId, input with { Lines = [new(a.ProductId, 0.00001m, 10, 20, PriceMode.TaxExclusive)] }));
        Assert.Empty(await db.GoodsReceipts.ToListAsync());
        await service.PostAsync(Guid.NewGuid(), a.UserId, input);
        await using var other = database.Context(b.TenantId);
        Assert.Empty(await other.GoodsReceipts.IgnoreQueryFilters().ToListAsync());
        Assert.Empty(await other.GoodsReceiptLines.IgnoreQueryFilters().ToListAsync());
        Assert.Empty(await other.StockMovements.IgnoreQueryFilters().ToListAsync());
        Assert.Empty(await other.PartyMovements.IgnoreQueryFilters().ToListAsync());
        Assert.Empty(await other.ReceiptOutbox.IgnoreQueryFilters().ToListAsync());
        var denied = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync("DELETE FROM islek.stock_movements"));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, denied.SqlState);
    }

    [PostgresFact]
    public async Task Owner_ui_contract_requires_csrf_key_membership_and_stock_products_and_hides_cost_from_employees()
    {
        using var app = new ApiHarness(database); using var owner = app.Client(); using var employee = app.Client();
        await ApiHarness.RegisterAsync(owner); var employeeId = await ApiHarness.RegisterAsync(employee);
        var tenant = await ApiHarness.CreateTenantAsync(owner); var path = $"/api/v1/tenants/{tenant}";
        await ApiHarness.AddEmployeeAsync(owner, tenant, employeeId);
        using var productResponse = await ApiHarness.SendAsync(owner, HttpMethod.Post, path + "/products", ApiHarness.Product());
        await ApiHarness.StatusAsync(productResponse, HttpStatusCode.Created);
        var product = (await productResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        using var supplierResponse = await ApiHarness.SendAsync(owner, HttpMethod.Post, path + "/parties", new { code = "TED-01", name = "Tedarikçi", isCustomer = false, isSupplier = true });
        var supplier = (await supplierResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var payload = new { supplierId = supplier, operationDate = "2026-10-18", lines = new[] { new { productId = product, quantity = 10, unitPrice = 100, taxRate = 20, priceMode = "TaxExclusive" } } };
        using var noCsrf = await owner.PostAsJsonAsync(path + "/goods-receipts", payload); await ApiHarness.StatusAsync(noCsrf, HttpStatusCode.BadRequest);
        using var noKey = await ApiHarness.SendAsync(owner, HttpMethod.Post, path + "/goods-receipts", payload); await ApiHarness.StatusAsync(noKey, HttpStatusCode.BadRequest);
        var key = Guid.NewGuid();
        async Task<HttpResponseMessage> Post(HttpClient client, object body)
        {
            var csrf = await client.GetFromJsonAsync<JsonElement>("/api/v1/auth/csrf");
            using var request = new HttpRequestMessage(HttpMethod.Post, path + "/goods-receipts") { Content = JsonContent.Create(body) };
            request.Headers.Add("X-CSRF-TOKEN", csrf.GetProperty("requestToken").GetString()); request.Headers.Add("Idempotency-Key", key.ToString());
            return await client.SendAsync(request);
        }
        using var posted = await Post(owner, payload); await ApiHarness.StatusAsync(posted, HttpStatusCode.Created);
        using var replay = await Post(owner, payload); await ApiHarness.StatusAsync(replay, HttpStatusCode.OK);
        var body = await posted.Content.ReadFromJsonAsync<JsonElement>(); Assert.Equal(1200, body.GetProperty("totalAmount").GetDecimal());
        Assert.Equal(await posted.Content.ReadAsStringAsync(), await replay.Content.ReadAsStringAsync());
        using var denied = await Post(employee, payload); await ApiHarness.StatusAsync(denied, HttpStatusCode.Forbidden);
        using var hidden = await employee.GetAsync(path + "/goods-receipts"); await ApiHarness.StatusAsync(hidden, HttpStatusCode.Forbidden);
        using var hiddenBalance = await employee.GetAsync(path + "/goods-receipts/supplier-balances"); await ApiHarness.StatusAsync(hiddenBalance, HttpStatusCode.Forbidden);
        var products = await employee.GetFromJsonAsync<JsonElement>(path + "/products"); Assert.Equal(10, products[0].GetProperty("stockQuantity").GetDecimal());
        Assert.False(products[0].TryGetProperty("netCost", out _));
        var balance = await owner.GetFromJsonAsync<JsonElement>(path + "/goods-receipts/supplier-balances"); Assert.Equal(1200, balance[0].GetProperty("payable").GetDecimal());
        var another = await ApiHarness.CreateTenantAsync(owner, "Diğer işletme");
        using var notFound = await owner.GetAsync($"/api/v1/tenants/{another}/goods-receipts/{key}"); await ApiHarness.StatusAsync(notFound, HttpStatusCode.NotFound);
    }
}
