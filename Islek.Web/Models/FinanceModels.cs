using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Islek.Web.Models;

public sealed record FinancialAccountInfo(Guid Id, string Code, string Name, string Kind, string CurrencyCode, DateOnly OpeningDate,
    decimal Balance, string CreatedByName, DateTimeOffset RecordedAt);
public sealed record FinancialAccountPage(int TotalCount, int Offset, int Limit, bool HasMore, List<FinancialAccountInfo> Entries);
public sealed record FinancialMovement(Guid Id, DateOnly OperationDate, string Source, decimal Amount, string Description, DateTimeOffset RecordedAt, Guid? TransferId, Guid? ExpenseId);
public sealed record FinancialAccountDetails(FinancialAccountInfo Account, List<FinancialMovement> Movements, int TotalCount, int Offset, int Limit, bool HasMore);
public sealed record OpenAccountBody(string Code, string Name, string Kind, DateOnly OpeningDate, [property: JsonRequired] decimal OpeningBalance, string? Description);
public sealed record TransferBody(Guid SourceAccountId, Guid TargetAccountId, decimal Amount, DateOnly OperationDate, string? Description, decimal CommissionAmount = 0);
public sealed record TransferInfo(Guid Id, string Number, Guid SourceAccountId, string SourceCode, string SourceName, Guid TargetAccountId,
    string TargetCode, string TargetName, decimal Amount, DateOnly OperationDate, string Description, string CreatedByName,
    DateTimeOffset RecordedAt, decimal CommissionAmount, decimal NetAmount);
public sealed record FinancePendingCommand(Guid Key, JsonElement Payload, Guid? AccountId = null, string? AccountCode = null, string? SourceCode = null, string? TargetCode = null)
{
    [JsonIgnore] public string Raw { get; init; } = "";
}
public static class FinanceText
{
    public static string Kind(string value) => value switch { "Cash" => "Nakit kasa", "Bank" => "Banka", "Pos" => "POS", _ => value };
    public static bool Money(decimal? amount) => amount is >= -1000000000 and <= 1000000000 && decimal.Round(amount.Value, 2) == amount;
    public static bool Date(DateOnly? date) => date is { } d && d >= new DateOnly(2000, 1, 1) && d <= new DateOnly(2100, 12, 31);
    public static string Source(string source) => source switch {
        "Opening" => "Açılış", "SalePayment" => "Tahsilat", "SaleRefund" => "Para iadesi", "SupplierPayment" => "Tedarikçi ödemesi",
        "SupplierRefund" => "Tedarikçiden para iadesi", "TransferOut" => "Transfer çıkışı", "TransferIn" => "Transfer girişi",
        "BusinessExpense" => "İşletme gideri", "CustomerCollection" => "Toplu tahsilat", _ => source };
}
public sealed class FinanceEntryInput : IValidatableObject
{
    public bool IsTransfer { get; init; }
    public List<FinancialAccountInfo> Accounts { get; init; } = [];
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Kind { get; set; } = "Cash";
    public Guid? SourceAccountId { get; set; }
    public Guid? TargetAccountId { get; set; }
    public decimal? Amount { get; set; } = 0;
    public decimal? CommissionAmount { get; set; } = 0;
    [Required(ErrorMessage = "İşlem tarihini girin.")] public DateOnly? OperationDate { get; set; }
    [StringLength(500, ErrorMessage = "Açıklama en fazla 500 karakter olabilir.")] public string? Description { get; set; }
    public FinancialAccountInfo? Source => Accounts.FirstOrDefault(x => x.Id == SourceAccountId);
    public FinancialAccountInfo? Target => Accounts.FirstOrDefault(x => x.Id == TargetAccountId);
    public bool CanCommission => Source?.Kind == "Pos" && Target?.Kind == "Bank";
    public DateOnly MinimumDate => new[] { Source?.OpeningDate, Target?.OpeningDate, new DateOnly(2000, 1, 1) }.Max()!.Value;
    public decimal? NetAmount => FinanceText.Money(Amount) && FinanceText.Money(CommissionAmount) && Amount > 0 && CommissionAmount >= 0 && CommissionAmount < Amount ? Amount - CommissionAmount : null;
    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (!FinanceText.Date(OperationDate)) yield return new("Tarih 2000–2100 arasında olmalıdır.");
        if (IsTransfer)
        {
            if (Source is null || Target is null || SourceAccountId == TargetAccountId) yield return new("İki farklı hesap seçin.");
            if (!FinanceText.Money(Amount) || Amount <= 0) yield return new("Transfer pozitif, iki ondalıklı ve en fazla 1.000.000.000 TL olmalıdır.");
            if (!FinanceText.Money(CommissionAmount) || CommissionAmount < 0 || CommissionAmount >= Amount || !CanCommission && CommissionAmount != 0)
                yield return new("Komisyon yalnız POS → banka için, sıfır veya pozitif, iki ondalıklı ve transferden küçük olabilir.");
            if (OperationDate < MinimumDate) yield return new("Transfer tarihi hesap açılışlarından önce olamaz.");
        }
        else
        {
            if (string.IsNullOrWhiteSpace(Code) || Code.Trim().Length > 64 || string.IsNullOrWhiteSpace(Name) || Name.Trim().Length > 200)
                yield return new("Hesap kodu (en fazla 64) ve adı (en fazla 200 karakter) gereklidir.");
            if (Kind is not ("Cash" or "Bank" or "Pos")) yield return new("Geçerli hesap türü seçin.");
            if (!FinanceText.Money(Amount) || Kind == "Cash" && Amount < 0) yield return new("Açılış bakiyesi iki ondalıklı, ±1.000.000.000 TL arasında olmalıdır; nakit kasa eksi açılamaz.");
        }
    }
    public object ToRequest() => IsTransfer
        ? new TransferBody(SourceAccountId!.Value, TargetAccountId!.Value, Amount!.Value, OperationDate!.Value, PartyContactInput.Optional(Description), CommissionAmount!.Value)
        : new OpenAccountBody(Code.Trim(), Name.Trim(), Kind, OperationDate!.Value, Amount!.Value, PartyContactInput.Optional(Description));
}
public sealed record CashActor(string Name, decimal Inflow, decimal Outflow);
public sealed record CashCountInfo(Guid Id, Guid AccountId, DateOnly OperationDate, int Revision, decimal ExpectedAmount, decimal CountedAmount,
    decimal Difference, string? Reason, string CreatedByName, DateTimeOffset RecordedAt);
public sealed record CashPreview(Guid AccountId, string Code, string Name, DateOnly Date, DateOnly Today, decimal OpeningBalance, decimal Inflow,
    decimal Outflow, decimal ExpectedAmount, string MovementRevision, int CountRevision, CashCountInfo? LatestCount, bool NeedsReview, List<CashActor> Activity);
public sealed record CashHistory(int TotalCount, int Offset, int Limit, bool HasMore, List<CashCountInfo> Entries);
public sealed record CashCountBody(DateOnly OperationDate, [property: JsonRequired] decimal CountedAmount, string? Reason, string MovementRevision, [property: JsonRequired] int ExpectedCountRevision);
public sealed class CashCountInput : IValidatableObject
{
    public required CashPreview Preview { get; init; }
    public decimal? CountedAmount { get; set; }
    [StringLength(500, ErrorMessage = "Açıklama en fazla 500 karakter olabilir.")] public string? Reason { get; set; }
    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (!FinanceText.Money(CountedAmount) || CountedAmount < 0) yield return new("Sayılan nakit 0–1.000.000.000 TL arasında ve iki ondalıklı olmalıdır.");
        if (CountedAmount != Preview.ExpectedAmount && string.IsNullOrWhiteSpace(Reason)) yield return new("Kasa farkı için açıklama gereklidir.");
    }
    public CashCountBody ToRequest() => new(Preview.Date, CountedAmount!.Value, PartyContactInput.Optional(Reason), Preview.MovementRevision, Preview.CountRevision);
}
public sealed record CommissionEntry(Guid TransferId, string TransferNumber, DateOnly OperationDate, string SourceCode, string TargetCode,
    decimal TransferAmount, decimal NetAmount, decimal Amount);
public sealed record CommissionPage(decimal TotalAmount, int TotalCount, int Offset, int Limit, bool HasMore, List<CommissionEntry> Entries);

public sealed record AccountExpenseInfo(Guid Id, Guid AccountId, string Number, string AccountCode, string AccountName, string Category, decimal Amount, DateOnly OperationDate,
    string Description, string? Reference, string CreatedByName, DateTimeOffset RecordedAt);
