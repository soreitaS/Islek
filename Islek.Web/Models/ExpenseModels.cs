using System.ComponentModel.DataAnnotations;

namespace Islek.Web.Models;

public static class ExpenseText
{
    public static readonly (string Key, string Title)[] Categories = [("Rent", "Kira"), ("Electricity", "Elektrik"), ("Water", "Su"),
        ("Internet", "İnternet"), ("Shipping", "Kargo"), ("Personnel", "Personel"), ("Maintenance", "Bakım"), ("Other", "Diğer")];
    public static string Category(string value) => Categories.FirstOrDefault(x => x.Key == value).Title ?? value;
    public static bool ValidCategory(string? value) => Categories.Any(x => x.Key == value);
}
public sealed record ExpenseBody(Guid AccountId, string Category, decimal Amount, DateOnly OperationDate, string Description, string? Reference = null);
public sealed record ExpensePage(decimal TotalAmount, int TotalCount, int Offset, int Limit, bool HasMore, List<AccountExpenseInfo> Entries);
public sealed class ExpenseInput : IValidatableObject
{
    public List<FinancialAccountInfo> Accounts { get; set; } = [];
    public Guid? AccountId { get; set; }
    public string Category { get; set; } = "Rent";
    [Required(ErrorMessage = "Gider açıklamasını girin."), StringLength(500, ErrorMessage = "Açıklama en fazla 500 karakter olabilir.")]
    public string Description { get; set; } = "";
    public decimal? Amount { get; set; }
    [Required(ErrorMessage = "Gider / ödeme tarihini girin.")] public DateOnly? OperationDate { get; set; }
    [StringLength(200, ErrorMessage = "Referans en fazla 200 karakter olabilir.")] public string? Reference { get; set; }
    public DateOnly MinimumDate => Accounts.FirstOrDefault(x => x.Id == AccountId)?.OpeningDate ?? new DateOnly(2000, 1, 1);
    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (!Accounts.Any(x => x.Id == AccountId && x.Kind is "Cash" or "Bank")) yield return new("Nakit kasa veya banka hesabı seçin.");
        if (!ExpenseText.ValidCategory(Category)) yield return new("Geçerli gider kategorisi seçin.");
        if (!FinanceText.Money(Amount) || Amount <= 0) yield return new("Gider pozitif, iki ondalıklı ve en fazla 1.000.000.000 TL olmalıdır.");
        if (!FinanceText.Date(OperationDate) || OperationDate < MinimumDate) yield return new("Gider tarihi hesap açılışından önce olamaz; 2000–2100 arasında olmalıdır.");
    }
    public ExpenseBody ToRequest() => new(AccountId!.Value, Category, Amount!.Value, OperationDate!.Value, Description.Trim(), PartyContactInput.Optional(Reference));
}
public sealed record ProfitSales(decimal NetDiscountAmount, decimal NetSales, decimal NetCost, decimal GrossProfit,
    decimal SalesNetAmount, decimal ReturnsNetAmount, decimal SalesCost, decimal ReturnsCost);
public sealed record ExpenseCategoryAmount(string Category, decimal Amount, int Count);
public sealed record ProfitabilityInfo(ProfitSales Sales, decimal BusinessExpenseAmount, int BusinessExpenseCount, decimal PosCommissionAmount,
    int PosCommissionCount, List<ExpenseCategoryAmount> ExpenseCategories, decimal PurchaseReturnAdjustment, decimal TotalExpenses,
    decimal PeriodResult, decimal? PeriodResultMarginPercent, string Status);
