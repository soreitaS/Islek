using System.Text.Json;
using Islek.Web.Models;
using Microsoft.JSInterop;

namespace Islek.Web.Services;

// Shares the legacy UI's per-user/tenant session slots, including the exact command on retry.
public sealed class SaleOperationPendingStore(IJSRuntime js) : IAsyncDisposable
{
    public static readonly string[] Kinds = ["payments", "returns", "refunds"];
    private IJSObjectReference? module;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public event Action? Changed;
    private async Task<IJSObjectReference> Module() => module ??= await js.InvokeAsync<IJSObjectReference>("import", "/js/ui.js");
    private static string Slot(Guid user, Guid tenant, string kind) => $"islek.{kind switch { "payments" => "pendingPayment", "returns" => "pendingReturn", "refunds" => "pendingRefund", _ => throw new ArgumentException("Geçersiz işlem.") }}.{user:D}.{tenant:D}";
    public async Task<PendingSaleOperation?> ReadAsync(Guid user, Guid tenant, string kind)
    {
        var raw = await (await Module()).InvokeAsync<string?>("readPending", Slot(user, tenant, kind));
        return raw is null ? null : Parse(raw, kind);
    }
    public async Task<PendingSaleOperation> ReserveAsync(Guid user, Guid tenant, string kind, Guid key, Guid sale, object payload, string number, string customer, string? account)
    {
        var candidate = new PendingSaleOperation(key, sale, JsonSerializer.SerializeToElement(payload, Json), number, customer, account);
        var proposed = JsonSerializer.Serialize(candidate, Json); _ = Parse(proposed, kind);
        var raw = await (await Module()).InvokeAsync<string>("reservePending", Slot(user, tenant, kind), proposed);
        var pending = Parse(raw, kind); Changed?.Invoke(); return pending;
    }
    public async Task ClearAsync(Guid user, Guid tenant, string kind, PendingSaleOperation pending)
    {
        if (!await (await Module()).InvokeAsync<bool>("clearPending", Slot(user, tenant, kind), pending.Raw))
            throw new InvalidOperationException("Bekleyen işlem bilgisi değişti. Sayfayı yenileyip sonucu kontrol edin.");
        Changed?.Invoke();
    }
    private static PendingSaleOperation Parse(string raw, string kind)
    {
        try
        {
            var pending = JsonSerializer.Deserialize<PendingSaleOperation>(raw, Json);
            if (pending is null || pending.Key == Guid.Empty || pending.SaleId == Guid.Empty) throw new JsonException();
            DateOnly date;
            if (kind == "returns")
            {
                var value = pending.Payload.Deserialize<SaleReturnRequest>(Json) ?? throw new JsonException(); date = value.OperationDate;
                if (string.IsNullOrWhiteSpace(value.Reason) || value.Reason.Trim().Length > 500 || value.Lines is null || value.Lines.Count is < 1 or > 100 ||
                    value.Lines.Any(x => x is null || x.SaleLineId == Guid.Empty || x.Quantity is <= 0 or > 1000000 || decimal.Round(x.Quantity, 4) != x.Quantity) ||
                    value.Lines.Select(x => x.SaleLineId).Distinct().Count() != value.Lines.Count) throw new JsonException();
            }
            else
            {
                var value = pending.Payload.Deserialize<SaleMoneyRequest>(Json) ?? throw new JsonException(); date = value.OperationDate;
                if (value.Amount is <= 0 or > 1000000000 || decimal.Round(value.Amount, 2) != value.Amount ||
                    value.Method is not ("Cash" or "Card" or "Bank") || value.AccountId == Guid.Empty || value.Reference?.Length > 200) throw new JsonException();
            }
            if (date < new DateOnly(2000, 1, 1) || date > new DateOnly(2100, 12, 31)) throw new JsonException();
            return pending with { Raw = raw };
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        { throw new InvalidOperationException("Bekleyen satış işlemi okunamadı. Yeni kayıt göndermeden önce mevcut kaydı kontrol edin."); }
    }
    public async ValueTask DisposeAsync() { if (module is not null) await module.DisposeAsync(); }
}
