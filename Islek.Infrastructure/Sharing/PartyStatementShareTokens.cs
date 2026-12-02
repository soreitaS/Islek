using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.WebUtilities;

namespace Islek.Infrastructure.Sharing;

public sealed class PartyStatementShareTokens(IDataProtectionProvider provider)
{
    private readonly IDataProtector protector = provider.CreateProtector("Islek.PartyStatementShare.Link.v1");

    public string Create(Guid tenantId, Guid linkId)
    {
        var payload = RandomNumberGenerator.GetBytes(64);
        tenantId.TryWriteBytes(payload.AsSpan(0, 16));
        linkId.TryWriteBytes(payload.AsSpan(16, 16));
        return WebEncoders.Base64UrlEncode(protector.Protect(payload));
    }

    public (Guid TenantId, Guid LinkId)? Read(string token)
    {
        if (token.Length is < 43 or > 512) return null;
        try
        {
            var payload = protector.Unprotect(WebEncoders.Base64UrlDecode(token));
            if (payload.Length != 64) return null;
            var tenantId = new Guid(payload.AsSpan(0, 16));
            var linkId = new Guid(payload.AsSpan(16, 16));
            return tenantId == Guid.Empty || linkId == Guid.Empty ? null : (tenantId, linkId);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException or ArgumentException)
        {
            return null;
        }
    }

    public static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    public static bool Matches(string token, string hash) =>
        CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Hash(token)), Encoding.ASCII.GetBytes(hash));
}
