using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Islek.Web.Models;

public sealed record PurchaseReturnableLine(Guid ReceiptLineId, decimal ReturnedQuantity, decimal ReturnableQuantity, decimal StockQuantity, DateOnly MinimumDate);
public sealed record PurchaseReturnPart(Guid ReceiptLineId, decimal Quantity);
public sealed record PurchaseReturnRequest(DateOnly OperationDate, string Reason, List<PurchaseReturnPart> Lines);
public sealed record PurchaseReturnResult(Guid Id, Guid ReceiptId);
public sealed record PurchaseReturnLabel(Guid ReceiptLineId, string Sku, string Name, string Unit, int Position);
public sealed record PendingPurchaseReturn(Guid Key, Guid ReceiptId, JsonElement Payload, string? ReceiptNumber = null,
    string? SupplierName = null, List<PurchaseReturnLabel>? Labels = null)
{
    [JsonIgnore] public string Raw { get; init; } = "";
}
public sealed class PurchaseReturnInputLine(ReceiptLineInfo line, PurchaseReturnableLine state)
{
    public ReceiptLineInfo Line { get; } = line;
    public PurchaseReturnableLine State { get; } = state;
    public decimal? Quantity { get; set; } = 0;
}
public sealed class PurchaseReturnInput : IValidatableObject
{
    public DateOnly ReceiptDate { get; init; }
    public List<PurchaseReturnInputLine> Lines { get; init; } = [];
    [Required(ErrorMessage = "İade tarihini girin.")] public DateOnly? OperationDate { get; set; }
    [Required(ErrorMessage = "İade nedenini girin."), StringLength(500, ErrorMessage = "İade nedeni en fazla 500 karakter olabilir.")] public string Reason { get; set; } = "";
    private IEnumerable<PurchaseReturnInputLine> Selected => Lines.Where(x => x.Quantity is > 0 and <= 1000000);
    public DateOnly MinimumDate => Selected.Select(x => x.State.MinimumDate).Append(ReceiptDate).Max();
    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (!Selected.Any()) yield return new("En az bir satırda pozitif iade miktarı girin.");
        if (Lines.Count > 100 || Lines.Any(x => x.Quantity is null or < 0 or > 1000000 || x.Quantity > x.State.ReturnableQuantity || decimal.Round(x.Quantity ?? 0, 4) != x.Quantity))
            yield return new("İade miktarı sıfır ile kalan iade edilebilir miktar arasında, en fazla dört ondalıklı olmalıdır.");
        foreach (var group in Selected.GroupBy(x => x.Line.ProductId))
            if (group.Sum(x => x.Quantity!.Value) > group.Min(x => x.State.StockQuantity))
                yield return new($"{group.First().Line.Sku} için toplam iade miktarı mevcut stoğu aşıyor. Aynı ürünün tüm satırlarını birlikte kontrol edin.");
        if (OperationDate < MinimumDate || OperationDate > new DateOnly(2100, 12, 31)) yield return new("İade tarihi mal girişinden/seçilen ürünlerin son stok işleminden önce veya 2100 yılından sonra olamaz.");
    }
    public PurchaseReturnRequest ToRequest() => new(OperationDate!.Value, Reason.Trim(), Selected.Select(x => new PurchaseReturnPart(x.Line.Id, x.Quantity!.Value)).ToList());
}
