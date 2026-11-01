using System.Text.Json;
using Islek.Web.Models;
using Microsoft.JSInterop;

namespace Islek.Web.Services;

public sealed class ReceiptPendingStore(IJSRuntime js) : IAsyncDisposable
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private IJSObjectReference? module;
    public event Action? Changed;
    private async Task<IJSObjectReference> Module() => module ??= await js.InvokeAsync<IJSObjectReference>("import", "/js/ui.js");
    private static string Slot(Guid user, Guid tenant) => $"islek.pendingReceipt.{user:D}.{tenant:D}";
    public async Task<PendingReceipt?> ReadAsync(Guid user, Guid tenant)
    {
        var raw = await (await Module()).InvokeAsync<string?>("readPending", Slot(user, tenant));
        return raw is null ? null : Parse(raw);
    }
    public async Task<PendingReceipt> ReserveAsync(Guid user, Guid tenant, PendingReceipt candidate)
    {
        var proposed = JsonSerializer.Serialize(candidate, Json); _ = Parse(proposed);
        var raw = await (await Module()).InvokeAsync<string>("reservePending", Slot(user, tenant), proposed);
        var pending = Parse(raw); Changed?.Invoke(); return pending;
    }
    public async Task ClearAsync(Guid user, Guid tenant, PendingReceipt pending)
    {
        if (!await (await Module()).InvokeAsync<bool>("clearPending", Slot(user, tenant), pending.Raw))
            throw new InvalidOperationException("Bekleyen mal girişi bilgisi değişti. Sayfayı yenileyip sonucu kontrol edin.");
        Changed?.Invoke();
    }
    private static PendingReceipt Parse(string raw)
    {
        try
        {
            var pending = JsonSerializer.Deserialize<PendingReceipt>(raw, Json);
            if (pending is null || pending.Key == Guid.Empty || pending.Labels is not null && (pending.Labels.Count > 100 || pending.Labels.Any(x => x is null))) throw new JsonException();
            var value = pending.Payload.Deserialize<ReceiptRequest>(Json) ?? throw new JsonException();
            if (value.SupplierId == Guid.Empty || value.OperationDate < new DateOnly(2000, 1, 1) || value.OperationDate > new DateOnly(2100, 12, 31) ||
                value.Reference?.Length > 200 || value.Lines is null || value.Lines.Count is < 1 or > 100 ||
                value.Lines.Any(x => x is null || x.ProductId == Guid.Empty || new ReceiptLineInput { Quantity = x.Quantity, UnitPrice = x.UnitPrice, TaxRate = x.TaxRate, PriceMode = x.PriceMode }.Preview() is null)) throw new JsonException();
            return pending with { Raw = raw };
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        { throw new InvalidOperationException("Bekleyen mal girişi okunamadı. Yeni mal girişi göndermeden önce mevcut kaydı kontrol edin."); }
    }
    public static string StorageMessage(Exception ex) => ex is InvalidOperationException ? ex.Message : "Güvenli mal girişi kaydı için tarayıcı oturum depolaması gerekli. Bekleyen kayıt silinmedi; depolamaya izin verip yeniden deneyin.";
    public async ValueTask DisposeAsync() { if (module is not null) await module.DisposeAsync(); }
}
