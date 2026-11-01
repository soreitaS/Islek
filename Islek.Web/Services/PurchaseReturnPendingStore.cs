using System.Text.Json;
using Islek.Web.Models;
using Microsoft.JSInterop;

namespace Islek.Web.Services;

public sealed class PurchaseReturnPendingStore(IJSRuntime js) : IAsyncDisposable
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private IJSObjectReference? module;
    public event Action? Changed;
    private async Task<IJSObjectReference> Module() => module ??= await js.InvokeAsync<IJSObjectReference>("import", "/js/ui.js");
    private static string Slot(Guid user, Guid tenant) => $"islek.pendingPurchaseReturn.{user:D}.{tenant:D}";
    public async Task<PendingPurchaseReturn?> ReadAsync(Guid user, Guid tenant)
    {
        var raw = await (await Module()).InvokeAsync<string?>("readPending", Slot(user, tenant));
        return raw is null ? null : Parse(raw);
    }
    public async Task<PendingPurchaseReturn> ReserveAsync(Guid user, Guid tenant, PendingPurchaseReturn candidate)
    {
        var proposed = JsonSerializer.Serialize(candidate, Json); _ = Parse(proposed);
        var raw = await (await Module()).InvokeAsync<string>("reservePending", Slot(user, tenant), proposed);
        var pending = Parse(raw); Changed?.Invoke(); return pending;
    }
    public async Task ClearAsync(Guid user, Guid tenant, PendingPurchaseReturn pending)
    {
        if (!await (await Module()).InvokeAsync<bool>("clearPending", Slot(user, tenant), pending.Raw))
            throw new InvalidOperationException("Bekleyen alış iadesi bilgisi değişti. Sayfayı yenileyip sonucu kontrol edin.");
        Changed?.Invoke();
    }
    private static PendingPurchaseReturn Parse(string raw)
    {
        try
        {
            var value = JsonSerializer.Deserialize<PendingPurchaseReturn>(raw, Json);
            if (value is null || value.Key == Guid.Empty || value.ReceiptId == Guid.Empty || value.Labels is not null && (value.Labels.Count > 100 || value.Labels.Any(x => x is null))) throw new JsonException();
            var body = value.Payload.Deserialize<PurchaseReturnRequest>(Json) ?? throw new JsonException();
            if (body.OperationDate < new DateOnly(2000, 1, 1) || body.OperationDate > new DateOnly(2100, 12, 31) || string.IsNullOrWhiteSpace(body.Reason) || body.Reason.Trim().Length > 500 ||
                body.Lines is null || body.Lines.Count is < 1 or > 100 || body.Lines.Any(x => x is null || x.ReceiptLineId == Guid.Empty || x.Quantity is <= 0 or > 1000000 || decimal.Round(x.Quantity, 4) != x.Quantity) ||
                body.Lines.Select(x => x.ReceiptLineId).Distinct().Count() != body.Lines.Count) throw new JsonException();
            return value with { Raw = raw };
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        { throw new InvalidOperationException("Bekleyen alış iadesi okunamadı. Yeni iade göndermeden önce mevcut kaydı kontrol edin."); }
    }
    public static string StorageMessage(Exception ex) => ex is InvalidOperationException ? ex.Message : "Güvenli iade kaydı için tarayıcı oturum depolaması gerekli. Bekleyen kayıt silinmedi; depolamaya izin verip yeniden deneyin.";
    public async ValueTask DisposeAsync() { if (module is not null) await module.DisposeAsync(); }
}
