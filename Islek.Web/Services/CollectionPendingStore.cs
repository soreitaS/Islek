using System.Text.Json;
using Islek.Web.Models;
using Microsoft.JSInterop;

namespace Islek.Web.Services;

public sealed class CollectionPendingStore(IJSRuntime js) : IAsyncDisposable
{
    private IJSObjectReference? module;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public event Action? Changed;
    private async Task<IJSObjectReference> Module() => module ??= await js.InvokeAsync<IJSObjectReference>("import", "/ui/js/ui.js");
    private static string Slot(Guid user, Guid tenant) => $"islek.pendingCollection.{user:D}.{tenant:D}";
    public async Task<DateOnly> TodayAsync() => DateOnly.ParseExact(await (await Module()).InvokeAsync<string>("todayInIstanbul"), "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
    public async Task<PendingCollection?> ReadAsync(Guid user, Guid tenant)
    {
        var raw = await (await Module()).InvokeAsync<string?>("readPending", Slot(user, tenant));
        return raw is null ? null : Parse(raw);
    }
    public async Task<PendingCollection> ReserveAsync(Guid user, Guid tenant, PendingCollection candidate)
    {
        var proposed = JsonSerializer.Serialize(candidate, Json);
        _ = Parse(proposed);
        var raw = await (await Module()).InvokeAsync<string>("reservePending", Slot(user, tenant), proposed);
        var pending = Parse(raw); Changed?.Invoke(); return pending;
    }
    public async Task ClearAsync(Guid user, Guid tenant, PendingCollection pending)
    {
        if (!await (await Module()).InvokeAsync<bool>("clearPending", Slot(user, tenant), pending.Raw))
            throw new InvalidOperationException("Bekleyen tahsilat bilgisi değişti. Sayfayı yenileyip sonucu kontrol edin.");
        Changed?.Invoke();
    }
    private static PendingCollection Parse(string raw)
    {
        try
        {
            var pending = JsonSerializer.Deserialize<PendingCollection>(raw, Json);
            if (pending is null || pending.Key == Guid.Empty || pending.CustomerId == Guid.Empty || pending.Payload is not { } payload ||
                payload.AccountId == Guid.Empty || payload.Method is not ("Cash" or "Card" or "Bank") ||
                payload.Amount is <= 0 or > 1000000000 || decimal.Round(payload.Amount, 2) != payload.Amount ||
                payload.Allocations is null || payload.Allocations.Count is < 1 or > 100 ||
                payload.Allocations.Any(x => x is null || x.Id == Guid.Empty || x.Kind is not ("Sale" or "Opening") || x.Amount is <= 0 or > 1000000000 || decimal.Round(x.Amount, 2) != x.Amount) ||
                payload.Allocations.Select(x => (x.Kind, x.Id)).Distinct().Count() != payload.Allocations.Count ||
                payload.Allocations.Sum(x => x.Amount) != payload.Amount || payload.Reference?.Length > 200)
                throw new JsonException();
            return pending with { Raw = raw };
        }
        catch (JsonException) { throw new InvalidOperationException("Bekleyen tahsilat bilgisi okunamadı. Yeni tahsilat göndermeden önce mevcut kaydı kontrol edin."); }
    }
    public async ValueTask DisposeAsync() { if (module is not null) await module.DisposeAsync(); }
}
