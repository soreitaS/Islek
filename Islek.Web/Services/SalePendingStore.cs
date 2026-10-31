using System.Text.Json;
using Islek.Web.Models;
using Microsoft.JSInterop;

namespace Islek.Web.Services;

public sealed class SalePendingStore(IJSRuntime js) : IAsyncDisposable
{
    private IJSObjectReference? module;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public event Action? Changed;
    private async Task<IJSObjectReference> Module() => module ??= await js.InvokeAsync<IJSObjectReference>("import", "/ui/js/ui.js");
    private static string Slot(Guid user, Guid tenant) => $"islek.pendingSale.{user:D}.{tenant:D}";
    public async Task<DateOnly> TodayAsync() => DateOnly.ParseExact(await (await Module()).InvokeAsync<string>("todayInIstanbul"), "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
    public async Task<PendingSale?> ReadAsync(Guid user, Guid tenant)
    {
        var raw = await (await Module()).InvokeAsync<string?>("readPending", Slot(user, tenant));
        return raw is null ? null : Parse(raw);
    }
    public async Task<PendingSale> ReserveAsync(Guid user, Guid tenant, PendingSale candidate)
    {
        var proposed = JsonSerializer.Serialize(candidate, Json);
        _ = Parse(proposed);
        var raw = await (await Module()).InvokeAsync<string>("reservePending", Slot(user, tenant), proposed);
        var pending = Parse(raw); Changed?.Invoke(); return pending;
    }
    public async Task ClearAsync(Guid user, Guid tenant, PendingSale pending)
    {
        if (!await (await Module()).InvokeAsync<bool>("clearPending", Slot(user, tenant), pending.Raw))
            throw new InvalidOperationException("Bekleyen satış bilgisi değişti. Sayfayı yenileyip sonucu kontrol edin.");
        Changed?.Invoke();
    }
    public async Task CompleteDraftAsync(Guid user, Guid tenant, PendingSale pending)
    {
        if (pending.DraftId is { } id) await (await Module()).InvokeVoidAsync("completeLegacySaleDraft", user, tenant, id);
    }
    private static PendingSale Parse(string raw)
    {
        try
        {
            var pending = JsonSerializer.Deserialize<PendingSale>(raw, Json);
            if (pending is null || pending.Key == Guid.Empty || pending.Payload is not { } payload ||
                (!payload.UseGeneralCustomer && payload.CustomerId == Guid.Empty) ||
                payload.Lines is null || payload.Lines.Count is < 1 or > 100 ||
                payload.Lines.Any(x => x is null || x.ProductId == Guid.Empty ||
                    new SaleLineInput { Quantity = x.Quantity, UnitPrice = x.UnitPrice, TaxRate = x.TaxRate, PriceMode = x.PriceMode,
                        DiscountKind = x.DiscountKind, DiscountValue = x.DiscountValue }.Preview() is null))
                throw new JsonException();
            return pending with { Raw = raw };
        }
        catch (JsonException) { throw new InvalidOperationException("Bekleyen satış bilgisi okunamadı. Yeni satış göndermeden önce mevcut kaydı kontrol edin."); }
    }
    public async ValueTask DisposeAsync() { if (module is not null) await module.DisposeAsync(); }
}
