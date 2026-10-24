using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Islek.Tests.Identity;
using Islek.Tests.Persistence;
using Xunit;

namespace Islek.Tests.Refunds;

public sealed class SaleRefundsApiTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    [PostgresFact]
    public async Task Refund_contract_protects_access_and_updates_sale_customer_balance_and_statement()
    {
        using var app = new ApiHarness(database); using var owner = app.Client(); using var employee = app.Client(); using var anonymous = app.Client();
        await ApiHarness.RegisterAsync(owner); var user = await ApiHarness.RegisterAsync(employee);
        var tenant = await ApiHarness.CreateTenantAsync(owner); var root = $"/api/v1/tenants/{tenant}";
        await ApiHarness.AddEmployeeAsync(owner, tenant, user);
        using var productResponse = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/products", new { sku = "SERVICE", name = "Hizmet", unitPrice = 120, taxRate = 20, priceMode = "TaxInclusive", kind = "Service" });
        var product = (await productResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        using var partyResponse = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/parties", new { code = "C-1", name = "Müşteri", isCustomer = true, isSupplier = false });
        var party = (await partyResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        using var saleResponse = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/sales", new { customerId = party, operationDate = "2026-10-19", lines = new[] { new { productId = product, quantity = 2, unitPrice = 120, taxRate = 20, priceMode = "TaxInclusive" } } }, Guid.NewGuid());
        await ApiHarness.StatusAsync(saleResponse, HttpStatusCode.Created);
        var original = await saleResponse.Content.ReadFromJsonAsync<JsonElement>(); var sale = original.GetProperty("id").GetGuid(); var line = original.GetProperty("lines")[0].GetProperty("id").GetGuid();
        using var payment = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + $"/sales/{sale}/payments", new { amount = 240, method = "Cash", accountId = await TestFinancialAccounts.EnsureApiAsync(owner, tenant, "Cash"), operationDate = "2026-10-19" }, Guid.NewGuid());
        await ApiHarness.StatusAsync(payment, HttpStatusCode.Created);
        using var returned = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + $"/sales/{sale}/returns", new { operationDate = "2026-10-20", reason = "Hizmet iptali", lines = new[] { new { saleLineId = line, quantity = 2 } } }, Guid.NewGuid());
        await ApiHarness.StatusAsync(returned, HttpStatusCode.Created);
        var path = root + $"/sales/{sale}/refunds"; var input = new { amount = 100, method = "Bank", accountId = await TestFinancialAccounts.EnsureApiAsync(owner, tenant, "Bank"), operationDate = "2026-10-20", reference = "İlk geri ödeme" }; var key = Guid.NewGuid();
        using var noAuth = await anonymous.GetAsync(path); await ApiHarness.StatusAsync(noAuth, HttpStatusCode.Unauthorized);
        using var noCsrf = await owner.PostAsJsonAsync(path, input); await ApiHarness.StatusAsync(noCsrf, HttpStatusCode.BadRequest);
        using var noKey = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input); await ApiHarness.StatusAsync(noKey, HttpStatusCode.BadRequest);
        using var forbidden = await ApiHarness.SendAsync(employee, HttpMethod.Post, path, input, Guid.NewGuid()); await ApiHarness.StatusAsync(forbidden, HttpStatusCode.Forbidden);
        using var hidden = await employee.GetAsync(path); await ApiHarness.StatusAsync(hidden, HttpStatusCode.Forbidden);
        using var posted = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input, key); await ApiHarness.StatusAsync(posted, HttpStatusCode.Created);
        using var replay = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input, key); await ApiHarness.StatusAsync(replay, HttpStatusCode.OK);
        Assert.Equal(await posted.Content.ReadAsStringAsync(), await replay.Content.ReadAsStringAsync());
        using var get = await owner.GetAsync(posted.Headers.Location); await ApiHarness.StatusAsync(get, HttpStatusCode.OK);
        var refund = await posted.Content.ReadFromJsonAsync<JsonElement>(); Assert.False(refund.TryGetProperty("requestHash", out _));
        Assert.False(refund.TryGetProperty("unitCost", out _)); Assert.Equal(100, refund.GetProperty("amount").GetDecimal());
        using var wrongSale = await owner.GetAsync(root + $"/sales/{Guid.NewGuid()}/refunds/{refund.GetProperty("id").GetGuid()}"); await ApiHarness.StatusAsync(wrongSale, HttpStatusCode.NotFound);
        var history = await owner.GetFromJsonAsync<JsonElement>(path);
        Assert.Equal(1, history.GetProperty("refunds").GetArrayLength()); Assert.Equal(140, history.GetProperty("refundDueAmount").GetDecimal());
        Assert.Equal("2026-10-20", history.GetProperty("minimumRefundDate").GetString());
        var detail = await owner.GetFromJsonAsync<JsonElement>(root + $"/sales/{sale}"); Assert.Equal(140, detail.GetProperty("refundDueAmount").GetDecimal()); Assert.Equal(100, detail.GetProperty("refundedAmount").GetDecimal());
        var list = await owner.GetFromJsonAsync<JsonElement>(root + "/sales"); Assert.Equal(100, list[0].GetProperty("refundedAmount").GetDecimal());
        var balances = await owner.GetFromJsonAsync<JsonElement>(root + "/sales/customer-balances"); Assert.Equal(-140, balances[0].GetProperty("receivable").GetDecimal());
        var statement = await owner.GetFromJsonAsync<JsonElement>(root + $"/parties/{party}/statement"); Assert.Equal(-140, statement.GetProperty("closingBalance").GetDecimal());
        var entry = Assert.Single(statement.GetProperty("entries").EnumerateArray(), x => x.GetProperty("type").GetString() == "SaleRefund");
        Assert.Equal(100, entry.GetProperty("debit").GetDecimal()); Assert.Equal("Bank", entry.GetProperty("paymentMethod").GetString());
        using var tooMuch = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input with { amount = 141 }, Guid.NewGuid());
        await ApiHarness.StatusAsync(tooMuch, HttpStatusCode.Conflict); Assert.Equal("refund_exceeds_due", (await tooMuch.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        using var conflict = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input with { amount = 99 }, key); await ApiHarness.StatusAsync(conflict, HttpStatusCode.Conflict);
        using var invalid = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input with { amount = 1, operationDate = "2026-10-19" }, Guid.NewGuid()); await ApiHarness.StatusAsync(invalid, HttpStatusCode.BadRequest);
        using var invalidMethod = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input with { method = "Unknown" }, Guid.NewGuid()); await ApiHarness.StatusAsync(invalidMethod, HttpStatusCode.BadRequest);
        using var missing = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, new { amount = 1 }, Guid.NewGuid()); await ApiHarness.StatusAsync(missing, HttpStatusCode.BadRequest);
        using var tampered = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, new { amount = 1, method = "Cash", accountId = await TestFinancialAccounts.EnsureApiAsync(owner, tenant, "Cash"), operationDate = "2026-10-20", customerId = Guid.NewGuid() }, Guid.NewGuid()); await ApiHarness.StatusAsync(tampered, HttpStatusCode.BadRequest);
        var other = await ApiHarness.CreateTenantAsync(owner, "Diğer");
        using var foreign = await ApiHarness.SendAsync(owner, HttpMethod.Post, $"/api/v1/tenants/{other}/sales/{sale}/refunds", input, Guid.NewGuid()); await ApiHarness.StatusAsync(foreign, HttpStatusCode.NotFound);
        using var full = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input with { amount = 140, method = "Card", accountId = await TestFinancialAccounts.EnsureApiAsync(owner, tenant, "Card") }, Guid.NewGuid()); await ApiHarness.StatusAsync(full, HttpStatusCode.Created);
        using var again = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input, key); await ApiHarness.StatusAsync(again, HttpStatusCode.OK);
        var closed = await owner.GetFromJsonAsync<JsonElement>(root + $"/sales/{sale}/payments");
        Assert.Equal(0, closed.GetProperty("refundDueAmount").GetDecimal()); Assert.Equal(0, closed.GetProperty("remainingAmount").GetDecimal());
        Assert.Equal(240, closed.GetProperty("paidAmount").GetDecimal()); Assert.Equal(240, closed.GetProperty("refundedAmount").GetDecimal()); Assert.Equal(0, closed.GetProperty("netPaidAmount").GetDecimal());
        var closedStatement = await owner.GetFromJsonAsync<JsonElement>(root + $"/parties/{party}/statement"); Assert.Equal(0, closedStatement.GetProperty("closingBalance").GetDecimal());
    }
}
