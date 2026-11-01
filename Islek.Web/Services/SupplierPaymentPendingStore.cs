using System.Text.Json;
using Islek.Web.Models;
using Microsoft.JSInterop;

namespace Islek.Web.Services;

public sealed class SupplierPaymentPendingStore(IJSRuntime js) : IAsyncDisposable
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private IJSObjectReference? module;
    public event Action? Changed;
    private async Task<IJSObjectReference> Module() => module ??= await js.InvokeAsync<IJSObjectReference>("import", "/js/ui.js");
    private static string Slot(Guid user, Guid tenant) => $"islek.pendingSupplierPayment.{user:D}.{tenant:D}";
    public async Task<PendingSupplierPayment?> ReadAsync(Guid user, Guid tenant)
    {
        var raw = await (await Module()).InvokeAsync<string?>("readPending", Slot(user, tenant));
        return raw is null ? null : Parse(raw);
    }
    public async Task<PendingSupplierPayment> ReserveAsync(Guid user, Guid tenant, PendingSupplierPayment candidate)
    {
        var proposed = JsonSerializer.Serialize(candidate, Json); _ = Parse(proposed);
        var raw = await (await Module()).InvokeAsync<string>("reservePending", Slot(user, tenant), proposed);
        var pending = Parse(raw); Changed?.Invoke(); return pending;
    }
    public async Task ClearAsync(Guid user, Guid tenant, PendingSupplierPayment pending)
    {
        if (!await (await Module()).InvokeAsync<bool>("clearPending", Slot(user, tenant), pending.Raw))
            throw new InvalidOperationException("Bekleyen tedarikçi ödemesi değişti. Sayfayı yenileyip sonucu kontrol edin.");
        Changed?.Invoke();
    }
    private static PendingSupplierPayment Parse(string raw)
    {
        try
        {
            var value = JsonSerializer.Deserialize<PendingSupplierPayment>(raw, Json);
            if (value is null || value.Key == Guid.Empty || value.ReceiptId == Guid.Empty) throw new JsonException();
            var body = value.Payload.Deserialize<SupplierPaymentRequest>(Json) ?? throw new JsonException();
            if (body.Amount is <= 0 or > 1000000000 || decimal.Round(body.Amount, 2) != body.Amount ||
                body.Method is not ("Cash" or "Card" or "Bank") || body.AccountId == Guid.Empty ||
                body.OperationDate < new DateOnly(2000, 1, 1) || body.OperationDate > new DateOnly(2100, 12, 31) || body.Reference?.Length > 200) throw new JsonException();
            return value with { Raw = raw };
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        { throw new InvalidOperationException("Bekleyen tedarikçi ödemesi okunamadı. Yeni ödeme göndermeden önce mevcut kaydı kontrol edin."); }
    }
    public static string StorageMessage(Exception ex) => ex is InvalidOperationException ? ex.Message : "Güvenli ödeme kaydı için tarayıcı oturum depolaması gerekli. Bekleyen kayıt silinmedi; depolamaya izin verip yeniden deneyin.";
    public async ValueTask DisposeAsync() { if (module is not null) await module.DisposeAsync(); }
}
