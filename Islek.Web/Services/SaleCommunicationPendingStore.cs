using System.Text.Json;
using Islek.Web.Models;
using Microsoft.JSInterop;

namespace Islek.Web.Services;

public sealed class SaleCommunicationPendingStore(IJSRuntime js) : IAsyncDisposable
{
    public static readonly string[] Kinds = ["due-date", "shares", "reminder"];
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private IJSObjectReference? module;
    public event Action? Changed;
    private async Task<IJSObjectReference> Module() => module ??= await js.InvokeAsync<IJSObjectReference>("import", "/js/ui.js");
    private static string Slot(Guid user, Guid tenant, string kind) => $"islek.{kind switch { "due-date" => "pendingSaleDueDate", "shares" => "pendingSaleShare", "reminder" => "pendingReminder", _ => throw new ArgumentException("Geçersiz işlem.") }}.{user:D}.{tenant:D}";
    public async Task<PendingSaleCommunication?> ReadAsync(Guid user, Guid tenant, string kind)
    {
        var raw = await (await Module()).InvokeAsync<string?>("readPending", Slot(user, tenant, kind));
        return raw is null ? null : Parse(raw, kind);
    }
    public async Task<PendingSaleCommunication> ReserveAsync(Guid user, Guid tenant, string kind, Guid key, Guid sale, string number, object payload)
    {
        var proposed = JsonSerializer.Serialize(new PendingSaleCommunication(key, sale, JsonSerializer.SerializeToElement(payload, Json), number), Json);
        _ = Parse(proposed, kind);
        var raw = await (await Module()).InvokeAsync<string>("reservePending", Slot(user, tenant, kind), proposed);
        var pending = Parse(raw, kind); Changed?.Invoke(); return pending;
    }
    public async Task ClearAsync(Guid user, Guid tenant, string kind, PendingSaleCommunication pending)
    {
        if (!await (await Module()).InvokeAsync<bool>("clearPending", Slot(user, tenant, kind), pending.Raw))
            throw new InvalidOperationException("Bekleyen işlem bilgisi değişti. Sayfayı yenileyip sonucu kontrol edin.");
        Changed?.Invoke();
    }
    private static PendingSaleCommunication Parse(string raw, string kind)
    {
        try
        {
            var value = JsonSerializer.Deserialize<PendingSaleCommunication>(raw, Json);
            if (value is null || value.Key == Guid.Empty || value.SaleId == Guid.Empty) throw new JsonException();
            if (kind == "due-date")
            {
                var command = value.Payload.Deserialize<SaleDueDateCommand>(Json) ?? throw new JsonException();
                if (command.ExpectedRevision < 0 || string.IsNullOrWhiteSpace(command.Reason) || command.Reason.Trim().Length > 500 ||
                    command.DueDate is { } date && (date < new DateOnly(2000, 1, 1) || date > new DateOnly(2100, 12, 31))) throw new JsonException();
            }
            else if (value.Payload.Deserialize<ShareDuration>(Json)?.Days is not (1 or 7 or 30)) throw new JsonException();
            return value with { Raw = raw };
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        { throw new InvalidOperationException("Bekleyen vade/paylaşım işlemi okunamadı. Yeni kayıt göndermeden önce mevcut kaydı kontrol edin."); }
    }
    public static string StorageMessage(Exception ex) => ex is InvalidOperationException ? ex.Message : "Güvenli kayıt için tarayıcı oturum depolaması gerekli. Bekleyen işlem silinmedi; depolamaya izin verip yeniden deneyin.";
    public async ValueTask DisposeAsync() { if (module is not null) await module.DisposeAsync(); }
}
