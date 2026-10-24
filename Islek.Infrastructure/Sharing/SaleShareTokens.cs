using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.WebUtilities;

namespace Islek.Infrastructure.Sharing;

public sealed class SaleShareTokens(IDataProtectionProvider provider)
{
    private readonly IDataProtector _links = provider.CreateProtector("Islek.SaleShare.Link.v1");
    private readonly IDataProtector _storage = provider.CreateProtector("Islek.SaleShare.Storage.v1");
    public static JsonSerializerOptions JsonOptions { get; } = CreateOptions();
    private static JsonSerializerOptions CreateOptions() { var options = new JsonSerializerOptions(JsonSerializerDefaults.Web); options.Converters.Add(new JsonStringEnumConverter()); return options; }
    public string Create(Guid tenant, Guid id) => _links.Protect($"{tenant:N}.{id:N}.{WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32))}");
    public string Store(string token) => _storage.Protect(token);
    public string Restore(string ciphertext) => _storage.Unprotect(ciphertext);
    public static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    public (Guid Tenant, Guid Id)? Read(string token)
    {
        if (token.Length is < 20 or > 2048) return null;
        try {
            var parts = _links.Unprotect(token).Split('.');
            if (parts.Length != 3 || !Guid.TryParseExact(parts[0], "N", out var tenant) || tenant == Guid.Empty || !Guid.TryParseExact(parts[1], "N", out var id) || id == Guid.Empty || parts[2].Length != 43) return null;
            return (tenant, id);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException or ArgumentException) { return null; }
    }
    public static bool Matches(string token, string hash) => CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Hash(token)), Encoding.ASCII.GetBytes(hash));
}
