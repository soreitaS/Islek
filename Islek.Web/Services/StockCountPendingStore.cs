using System.Text.Json;
using Islek.Web.Models;
using Microsoft.JSInterop;

namespace Islek.Web.Services;

// Share the legacy UI's pending-count slot. The raw decimal JSON is stored unchanged.
public sealed class StockCountPendingStore(IJSRuntime js) : IAsyncDisposable
{
    private IJSObjectReference? module;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public event Action? Changed;
    private async Task<IJSObjectReference> Module() => module ??= await js.InvokeAsync<IJSObjectReference>("import", "/ui/js/ui.js");
    private static string Slot(Guid user, Guid tenant) => $"islek.pendingStockCount.{user:D}.{tenant:D}";
    public async Task<DateOnly> TodayAsync() => DateOnly.ParseExact(await (await Module()).InvokeAsync<string>("todayInIstanbul"), "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
    public async Task<PendingStockCount?> ReadAsync(Guid user, Guid tenant)
    {
        var raw = await (await Module()).InvokeAsync<string?>("readStockCount", Slot(user, tenant));
        return raw is null ? null : Parse(raw);
    }
    public async Task<PendingStockCount> ReserveAsync(Guid user, Guid tenant, PendingStockCount candidate)
    {
        var raw = await (await Module()).InvokeAsync<string>("reserveStockCount", Slot(user, tenant), JsonSerializer.Serialize(candidate, Json));
        var pending = Parse(raw); Changed?.Invoke(); return pending;
    }
    public async Task ClearAsync(Guid user, Guid tenant, PendingStockCount pending)
    {
        if (!await (await Module()).InvokeAsync<bool>("clearStockCount", Slot(user, tenant), pending.Raw))
            throw new InvalidOperationException("Kontrol bekleyen sayım kaydı değişti. Sayfayı yenileyip kaydı kontrol edin.");
        Changed?.Invoke();
    }
    private static PendingStockCount Parse(string raw)
    {
        try
        {
            var pending = JsonSerializer.Deserialize<PendingStockCount>(raw, Json);
            if (pending is null || pending.Key == Guid.Empty || pending.ProductId == Guid.Empty || pending.Payload is null || string.IsNullOrWhiteSpace(pending.Payload.Reason)) throw new JsonException();
            return pending with { Raw = raw, Name = pending.Name ?? pending.ProductName };
        }
        catch (JsonException) { throw new InvalidOperationException("Kontrol bekleyen sayım bilgisi okunamadı. Yeni sayım göndermeden önce mevcut kaydı kontrol edin."); }
    }
    public async ValueTask DisposeAsync() { if (module is not null) await module.DisposeAsync(); }
}
