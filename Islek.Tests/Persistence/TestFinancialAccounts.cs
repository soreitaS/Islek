using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Islek.Domain.Finance;
using Islek.Domain.Payments;
using Islek.Infrastructure.Finance;
using Islek.Infrastructure.Persistence;
using Islek.Tests.Identity;

namespace Islek.Tests.Persistence;

internal static class TestFinancialAccounts
{
    public static FinancialAccountKind Kind(PaymentMethod method, bool supplier = false) => method == PaymentMethod.Cash ? FinancialAccountKind.Cash : method == PaymentMethod.Bank || supplier ? FinancialAccountKind.Bank : FinancialAccountKind.Pos;
    public static Guid Id(Guid tenant, PaymentMethod method, bool supplier = false) => Key(tenant, Kind(method, supplier));
    private static Guid Key(Guid tenant, FinancialAccountKind kind) => new(SHA256.HashData(Encoding.UTF8.GetBytes($"{tenant:D}:payment-tests:{kind}"))[..16]);
    public static async Task SeedAsync(IslekDbContext db, Guid tenant, Guid user)
    {
        foreach (var kind in Enum.GetValues<FinancialAccountKind>()) await new FinancialAccountService(db).OpenAsync(Key(tenant, kind), user,
            new($"TEST-{kind}", $"Test {kind}", kind, new(2000, 1, 1), 10000, "Test açılışı"));
    }
    public static async Task<Guid> EnsureApiAsync(HttpClient owner, Guid tenant, string method, bool supplier = false)
    {
        var kind = Kind(Enum.TryParse<PaymentMethod>(method, out var parsed) ? parsed : PaymentMethod.Cash, supplier); var key = Key(tenant, kind);
        using var response = await ApiHarness.SendAsync(owner, HttpMethod.Post, $"/api/v1/tenants/{tenant}/financial-accounts",
            new { code = $"TEST-{kind}", name = $"Test {kind}", kind = kind.ToString(), openingDate = "2000-01-01", openingBalance = 10000 }, key);
        await ApiHarness.StatusAsync(response, response.StatusCode == HttpStatusCode.OK ? HttpStatusCode.OK : HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("account").GetProperty("id").GetGuid();
    }
}
