using System.Text.Json;
using Islek.Web.Models;
using Microsoft.JSInterop;

namespace Islek.Web.Services;

public sealed class PartyOpeningPendingStore(IJSRuntime js) : IAsyncDisposable
{
    private IJSObjectReference? module;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public event Action? Changed;
    private async Task<IJSObjectReference> Module() => module ??= await js.InvokeAsync<IJSObjectReference>("import", "/ui/js/ui.js");
    private static string Slot(Guid user, Guid tenant) => $"islek.pendingPartyOpening.{user:D}.{tenant:D}";
    public async Task<DateOnly> TodayAsync() => DateOnly.ParseExact(await (await Module()).InvokeAsync<string>("todayInIstanbul"), "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
    public async Task<PendingPartyOpening?> ReadAsync(Guid user, Guid tenant)
    {
        var raw = await (await Module()).InvokeAsync<string?>("readPending", Slot(user, tenant));
        return raw is null ? null : Parse(raw);
    }
    public async Task<PendingPartyOpening> ReserveAsync(Guid user, Guid tenant, PendingPartyOpening candidate)
    {
        var proposed = JsonSerializer.Serialize(candidate, Json);
        _ = Parse(proposed);
        var raw = await (await Module()).InvokeAsync<string>("reservePending", Slot(user, tenant), proposed);
        var pending = Parse(raw); Changed?.Invoke(); return pending;
    }
    public async Task ClearAsync(Guid user, Guid tenant, PendingPartyOpening pending)
    {
        if (!await (await Module()).InvokeAsync<bool>("clearPending", Slot(user, tenant), pending.Raw))
            throw new InvalidOperationException("Bekleyen devir bilgisi değişti. Sayfayı yenileyip sonucu kontrol edin.");
        Changed?.Invoke();
    }
    private static PendingPartyOpening Parse(string raw)
    {
        try
        {
            var pending = JsonSerializer.Deserialize<PendingPartyOpening>(raw, Json);
            if (pending is null || pending.Key == Guid.Empty || pending.PartyId == Guid.Empty || pending.Payload is not { } payload ||
                payload.Side is not ("Customer" or "Supplier") || payload.ExpectedRevision < 0 ||
                string.IsNullOrWhiteSpace(payload.Reason) || payload.Reason.Length > 500 ||
                payload.Balance is < -1000000000 or > 1000000000 || decimal.Round(payload.Balance, 2) != payload.Balance)
                throw new JsonException();
            return pending with { Raw = raw };
        }
        catch (JsonException) { throw new InvalidOperationException("Bekleyen devir bilgisi okunamadı. Yeni devir göndermeden önce mevcut kaydı kontrol edin."); }
    }
    public async ValueTask DisposeAsync() { if (module is not null) await module.DisposeAsync(); }
}
