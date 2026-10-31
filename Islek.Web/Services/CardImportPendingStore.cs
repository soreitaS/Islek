using System.Text.Json;
using Islek.Web.Models;
using Microsoft.JSInterop;

namespace Islek.Web.Services;

public sealed class CardImportPendingStore(IJSRuntime js) : IAsyncDisposable
{
    private IJSObjectReference? module;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public event Action? Changed;
    private async Task<IJSObjectReference> Module() => module ??= await js.InvokeAsync<IJSObjectReference>("import", "/ui/js/ui.js");
    private static string Slot(Guid user, Guid tenant, string kind)
    {
        if (kind is not ("products" or "parties")) throw new ArgumentException("Geçerli aktarım türü gereklidir.");
        return $"islek.cardImport.{user:D}.{tenant:D}.{kind}";
    }
    public async Task<PendingCardImport?> ReadAsync(Guid user, Guid tenant, string kind)
    {
        var raw = await (await Module()).InvokeAsync<string?>("readPending", Slot(user, tenant, kind));
        return raw is null ? null : Parse(raw, kind);
    }
    public async Task<PendingCardImport> ReserveAsync(Guid user, Guid tenant, PendingCardImport candidate)
    {
        var proposed = JsonSerializer.Serialize(candidate, Json);
        _ = Parse(proposed, candidate.Kind);
        var raw = await (await Module()).InvokeAsync<string>("reservePending", Slot(user, tenant, candidate.Kind), proposed);
        var pending = Parse(raw, candidate.Kind); Changed?.Invoke(); return pending;
    }
    public async Task ClearAsync(Guid user, Guid tenant, PendingCardImport pending)
    {
        if (!await (await Module()).InvokeAsync<bool>("clearPending", Slot(user, tenant, pending.Kind), pending.Raw)) throw new InvalidOperationException("Bekleyen aktarım bilgisi değişti. Sayfayı yenileyip sonucu kontrol edin.");
        Changed?.Invoke();
    }
    private static PendingCardImport Parse(string raw, string kind)
    {
        try
        {
            var pending = JsonSerializer.Deserialize<PendingCardImport>(raw, Json);
            if (pending is null || pending.Key == Guid.Empty || pending.Kind != kind || string.IsNullOrWhiteSpace(pending.Token) || pending.Token.Length > 2000000 || pending.RowCount is < 1 or > 500) throw new JsonException();
            return pending with { Raw = raw };
        }
        catch (JsonException) { throw new InvalidOperationException("Bekleyen aktarım bilgisi okunamadı. Yeni aktarım başlatmadan önce mevcut kaydı kontrol edin."); }
    }
    public async ValueTask DisposeAsync() { if (module is not null) await module.DisposeAsync(); }
}
