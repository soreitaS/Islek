using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Islek.Tests.Identity;
using Islek.Tests.Persistence;
using Xunit;

namespace Islek.Tests.Purchasing;

public sealed class SupplierPaymentsApiTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    [PostgresFact]
    public async Task Payment_contract_protects_access_updates_receipt_supplier_balance_and_statement()
    {
        using var app = new ApiHarness(database); using var owner = app.Client(); using var employee = app.Client(); using var anonymous = app.Client();
        await ApiHarness.RegisterAsync(owner); var user = await ApiHarness.RegisterAsync(employee);
        var tenant = await ApiHarness.CreateTenantAsync(owner); var root = $"/api/v1/tenants/{tenant}";
        await ApiHarness.AddEmployeeAsync(owner, tenant, user);
        using var productResponse = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/products", new { sku = "PRODUCT", name = "Ürün", unitPrice = 120, taxRate = 20, priceMode = "TaxInclusive" });
        var product = (await productResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        using var partyResponse = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/parties", new { code = "C-1", name = "Tedarikçi", isCustomer = true, isSupplier = true });
        var party = (await partyResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var receiptInput = new { supplierId = party, operationDate = "2026-10-19", lines = new[] { new { productId = product, quantity = 10, unitPrice = 120, taxRate = 20, priceMode = "TaxInclusive" } } }; var receiptKey = Guid.NewGuid();
        using var receiptResponse = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/goods-receipts", receiptInput, receiptKey);
        await ApiHarness.StatusAsync(receiptResponse, HttpStatusCode.Created);
        var original = await receiptResponse.Content.ReadFromJsonAsync<JsonElement>(); var receipt = original.GetProperty("id").GetGuid();
        using var saleResponse = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/sales", new { customerId = party, operationDate = "2026-10-19", lines = new[] { new { productId = product, quantity = 2, unitPrice = 120, taxRate = 20, priceMode = "TaxInclusive" } } }, Guid.NewGuid());
        await ApiHarness.StatusAsync(saleResponse, HttpStatusCode.Created);
        var path = root + $"/goods-receipts/{receipt}/payments"; var input = new { amount = 500, method = "Bank", accountId = await TestFinancialAccounts.EnsureApiAsync(owner, tenant, "Bank", true), operationDate = "2026-10-19", reference = "İlk ödeme" }; var key = Guid.NewGuid();
        using var noAuth = await anonymous.GetAsync(path); await ApiHarness.StatusAsync(noAuth, HttpStatusCode.Unauthorized);
        using var noCsrf = await owner.PostAsJsonAsync(path, input); await ApiHarness.StatusAsync(noCsrf, HttpStatusCode.BadRequest);
        using var noKey = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input); await ApiHarness.StatusAsync(noKey, HttpStatusCode.BadRequest);
        using var forbidden = await ApiHarness.SendAsync(employee, HttpMethod.Post, path, input, Guid.NewGuid()); await ApiHarness.StatusAsync(forbidden, HttpStatusCode.Forbidden);
        using var hidden = await employee.GetAsync(path); await ApiHarness.StatusAsync(hidden, HttpStatusCode.Forbidden);
        using var posted = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input, key); await ApiHarness.StatusAsync(posted, HttpStatusCode.Created);
        using var replay = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input, key); await ApiHarness.StatusAsync(replay, HttpStatusCode.OK);
        Assert.Equal(await posted.Content.ReadAsStringAsync(), await replay.Content.ReadAsStringAsync());
        using var get = await owner.GetAsync(posted.Headers.Location); await ApiHarness.StatusAsync(get, HttpStatusCode.OK);
        var payment = await posted.Content.ReadFromJsonAsync<JsonElement>(); Assert.False(payment.TryGetProperty("requestHash", out _));
        using var wrongReceipt = await owner.GetAsync(root + $"/goods-receipts/{Guid.NewGuid()}/payments/{payment.GetProperty("id").GetGuid()}"); await ApiHarness.StatusAsync(wrongReceipt, HttpStatusCode.NotFound);
        var history = await owner.GetFromJsonAsync<JsonElement>(path);
        Assert.Equal(1, history.GetProperty("payments").GetArrayLength()); Assert.Equal(500, history.GetProperty("paidAmount").GetDecimal()); Assert.Equal(700, history.GetProperty("remainingAmount").GetDecimal());
        var detail = await owner.GetFromJsonAsync<JsonElement>(root + $"/goods-receipts/{receipt}"); Assert.Equal(700, detail.GetProperty("remainingAmount").GetDecimal());
        var list = await owner.GetFromJsonAsync<JsonElement>(root + "/goods-receipts"); Assert.Equal(500, list[0].GetProperty("paidAmount").GetDecimal());
        using var receiptReplay = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/goods-receipts", receiptInput, receiptKey); await ApiHarness.StatusAsync(receiptReplay, HttpStatusCode.OK);
        Assert.Equal(700, (await receiptReplay.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("remainingAmount").GetDecimal());
        var suppliers = await owner.GetFromJsonAsync<JsonElement>(root + "/goods-receipts/supplier-balances"); Assert.Equal(700, suppliers[0].GetProperty("payable").GetDecimal());
        var customers = await owner.GetFromJsonAsync<JsonElement>(root + "/sales/customer-balances"); Assert.Equal(240, customers[0].GetProperty("receivable").GetDecimal());
        var statement = await owner.GetFromJsonAsync<JsonElement>(root + $"/parties/{party}/statement"); Assert.Equal(-460, statement.GetProperty("closingBalance").GetDecimal());
        var entry = Assert.Single(statement.GetProperty("entries").EnumerateArray(), x => x.GetProperty("type").GetString() == "SupplierPayment");
        Assert.Equal(500, entry.GetProperty("debit").GetDecimal()); Assert.Equal("Bank", entry.GetProperty("paymentMethod").GetString()); Assert.Equal(original.GetProperty("number").GetString(), entry.GetProperty("relatedReceiptNumber").GetString());
        using var tooMuch = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input with { amount = 701 }, Guid.NewGuid());
        await ApiHarness.StatusAsync(tooMuch, HttpStatusCode.Conflict); Assert.Equal("supplier_payment_exceeds_remaining", (await tooMuch.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        using var conflict = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input with { amount = 499 }, key); await ApiHarness.StatusAsync(conflict, HttpStatusCode.Conflict);
        using var invalid = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input with { operationDate = "2026-10-18" }, Guid.NewGuid()); await ApiHarness.StatusAsync(invalid, HttpStatusCode.BadRequest);
        using var invalidMethod = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input with { method = "Unknown" }, Guid.NewGuid()); await ApiHarness.StatusAsync(invalidMethod, HttpStatusCode.BadRequest);
        using var missing = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, new { amount = 1 }, Guid.NewGuid()); await ApiHarness.StatusAsync(missing, HttpStatusCode.BadRequest);
        using var tampered = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, new { amount = 1, method = "Cash", accountId = await TestFinancialAccounts.EnsureApiAsync(owner, tenant, "Cash", true), operationDate = "2026-10-19", supplierId = Guid.NewGuid() }, Guid.NewGuid()); await ApiHarness.StatusAsync(tampered, HttpStatusCode.BadRequest);
        var other = await ApiHarness.CreateTenantAsync(owner, "Diğer");
        using var foreign = await ApiHarness.SendAsync(owner, HttpMethod.Post, $"/api/v1/tenants/{other}/goods-receipts/{receipt}/payments", input, Guid.NewGuid()); await ApiHarness.StatusAsync(foreign, HttpStatusCode.NotFound);
        using var full = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input with { amount = 700, method = "Card" }, Guid.NewGuid()); await ApiHarness.StatusAsync(full, HttpStatusCode.Created);
        using var again = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input, key); await ApiHarness.StatusAsync(again, HttpStatusCode.OK);
        var closed = await owner.GetFromJsonAsync<JsonElement>(path); Assert.Equal(0, closed.GetProperty("remainingAmount").GetDecimal()); Assert.Equal(1200, closed.GetProperty("paidAmount").GetDecimal());
        var closedStatement = await owner.GetFromJsonAsync<JsonElement>(root + $"/parties/{party}/statement"); Assert.Equal(240, closedStatement.GetProperty("closingBalance").GetDecimal());
        var stock = await owner.GetFromJsonAsync<JsonElement>(root + "/products"); Assert.Equal(8, stock[0].GetProperty("stockQuantity").GetDecimal());
    }
}
