using System.Text.Json;
using Islek.Web.Models;
using Microsoft.JSInterop;

namespace Islek.Web.Services;

public sealed class FinancePendingStore(IJSRuntime js) : IAsyncDisposable
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private IJSObjectReference? module;
    public event Action? Changed;
    private async Task<IJSObjectReference> Module() => module ??= await js.InvokeAsync<IJSObjectReference>("import", "/js/ui.js");
    private static string Slot(Guid user, Guid tenant, string kind) => $"islek.{kind switch { "account" => "pendingAccount", "transfer" => "pendingTransfer", "cash-count" => "pendingCashCount", "expense" => "pendingExpense", _ => throw new InvalidOperationException("İşlem türü geçersiz.") }}.{user:D}.{tenant:D}";
    public async Task<FinancePendingCommand?> ReadAsync(Guid user, Guid tenant, string kind)
    {
        var raw = await (await Module()).InvokeAsync<string?>("readPending", Slot(user, tenant, kind));
        return raw is null ? null : Parse(raw, kind);
    }
    public async Task<FinancePendingCommand> ReserveAsync(Guid user, Guid tenant, string kind, FinancePendingCommand candidate)
    {
        var proposed = JsonSerializer.Serialize(candidate, Json); _ = Parse(proposed, kind);
        var raw = await (await Module()).InvokeAsync<string>("reservePending", Slot(user, tenant, kind), proposed);
        var result = Parse(raw, kind); Changed?.Invoke(); return result;
    }
    public async Task ClearAsync(Guid user, Guid tenant, string kind, FinancePendingCommand pending)
    {
        if (!await (await Module()).InvokeAsync<bool>("clearPending", Slot(user, tenant, kind), pending.Raw))
            throw new InvalidOperationException("Bekleyen hesap işlemi değişti. Sayfayı yenileyip sonucu kontrol edin.");
        Changed?.Invoke();
    }
    private static FinancePendingCommand Parse(string raw, string kind)
    {
        try
        {
            var value = JsonSerializer.Deserialize<FinancePendingCommand>(raw, Json);
            if (value is null || value.Key == Guid.Empty) throw new JsonException();
            var valid = kind switch {
                "expense" => ValidExpense(value.Payload.Deserialize<ExpenseBody>(Json)),
                "account" => ValidAccount(value.Payload.Deserialize<OpenAccountBody>(Json)!),
                "transfer" => ValidTransfer(value.Payload.Deserialize<TransferBody>(Json)!),
                "cash-count" => value.AccountId is { } id && id != Guid.Empty && ValidCount(value.Payload.Deserialize<CashCountBody>(Json)!),
                _ => false };
            if (!valid) throw new JsonException();
            return value with { Raw = raw };
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or NullReferenceException)
        { throw new InvalidOperationException(kind == "expense" ? "Bekleyen gider kaydı okunamadı. Yeni gider göndermeden önce mevcut kaydı kontrol edin." : "Bekleyen hesap işlemi okunamadı. Yeni kayıt göndermeden önce mevcut işlemi kontrol edin."); }
    }
    private static bool ValidExpense(ExpenseBody? x) => x is not null && x.AccountId != Guid.Empty && ExpenseText.ValidCategory(x.Category) &&
        FinanceText.Money(x.Amount) && x.Amount > 0 && FinanceText.Date(x.OperationDate) && !string.IsNullOrWhiteSpace(x.Description) &&
        x.Description.Length <= 500 && x.Reference?.Length is not > 200;
    private static bool ValidAccount(OpenAccountBody? x) => x is not null && !string.IsNullOrWhiteSpace(x.Code) && x.Code.Trim().Length <= 64 &&
        !string.IsNullOrWhiteSpace(x.Name) && x.Name.Trim().Length <= 200 && x.Kind is "Cash" or "Bank" or "Pos" &&
        FinanceText.Date(x.OpeningDate) && FinanceText.Money(x.OpeningBalance) && (x.Kind != "Cash" || x.OpeningBalance >= 0) && x.Description?.Length is not > 500;
    private static bool ValidTransfer(TransferBody? x) => x is not null && x.SourceAccountId != Guid.Empty && x.TargetAccountId != Guid.Empty && x.SourceAccountId != x.TargetAccountId &&
        FinanceText.Money(x.Amount) && x.Amount > 0 && FinanceText.Money(x.CommissionAmount) && x.CommissionAmount >= 0 && x.CommissionAmount < x.Amount &&
        FinanceText.Date(x.OperationDate) && x.Description?.Length is not > 500;
    private static bool ValidCount(CashCountBody? x) => x is not null && FinanceText.Date(x.OperationDate) && FinanceText.Money(x.CountedAmount) && x.CountedAmount >= 0 &&
        x.ExpectedCountRevision >= 0 && x.MovementRevision?.Length == 64 && x.Reason?.Length is not > 500;
    public static string StorageMessage(Exception ex) => ex is InvalidOperationException ? ex.Message : "Güvenli kayıt için tarayıcı oturum depolaması gerekli. Bekleyen kayıt silinmedi; depolamaya izin verip yeniden deneyin.";
    public async ValueTask DisposeAsync() { if (module is not null) await module.DisposeAsync(); }
}
