using Islek.Domain.Sales;
using Islek.Infrastructure.Sharing;

namespace Islek.Api.Sharing;

public sealed record SaleShareResponse(Guid Id, DateTimeOffset CreatedAtUtc, DateTimeOffset ExpiresAtUtc, DateTimeOffset? RevokedAtUtc,
    string CreatedByName, string Status, string? Path, string? Url);
public sealed class SaleShareUrls(IConfiguration configuration, SaleShareTokens tokens, TimeProvider clock)
{
    private Uri? PublicBase {
        get {
            var value = configuration["Sharing:PublicBaseUrl"];
            return Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == "https" && !uri.IsLoopback && string.IsNullOrEmpty(uri.UserInfo) && string.IsNullOrEmpty(uri.Query) && string.IsNullOrEmpty(uri.Fragment) ? uri : null;
        }
    }
    public bool PublicBaseConfigured => PublicBase is not null;
    public SaleShareResponse Response(SaleShareLink link) {
        var status = link.RevokedAtUtc is not null ? "Revoked" : link.ExpiresAtUtc <= clock.GetUtcNow() ? "Expired" : "Active";
        var path = status == "Active" ? "/s/" + tokens.Restore(link.TokenCiphertext) : null;
        return new(link.Id, link.CreatedAtUtc, link.ExpiresAtUtc, link.RevokedAtUtc, link.CreatedByName, status, path,
            path is not null && PublicBase is { } origin ? origin.AbsoluteUri.TrimEnd('/') + path : null);
    }
}
