using Islek.Domain.Catalog;
using Islek.Domain.Purchasing;

namespace Islek.Domain.Inventory;

public sealed class StockCount : PostedEntity
{
    public Guid ProductId { get; private set; }
    public string Sku { get; private set; } = null!;
    public string Name { get; private set; } = null!;
    public string Unit { get; private set; } = null!;
    public Guid CreatedByUserId { get; private set; }
    public string CreatedByName { get; private set; } = null!;
    public DateOnly OperationDate { get; private set; }
    public int Year { get; private set; }
    public int Sequence { get; private set; }
    public string Number { get; private set; } = null!;
    public string Reason { get; private set; } = null!;
    public string RequestHash { get; private set; } = null!;
    public long StockRevision { get; private set; }
    public decimal SystemQuantity { get; private set; }
    public decimal CountedQuantity { get; private set; }
    public decimal Difference { get; private set; }
    public decimal UnitCost { get; private set; }
    public decimal NetCost { get; private set; }
    private StockCount() { }
    public StockCount(Guid id, Guid tenantId, Guid userId, string userName, Product product, DateOnly date,
        DateOnly minimumDate, int sequence, string reason, string hash, long revision, decimal systemQuantity,
        decimal stockValue, decimal countedQuantity, decimal? initialUnitCost)
    {
        Id = RequireId(id); TenantId = RequireId(tenantId); CreatedByUserId = RequireId(userId);
        if (product.TenantId != tenantId || !product.IsActive || product.Kind != ProductKind.Stock)
            throw new ArgumentException("Aktif bir stok ürünü seçin.");
        if (countedQuantity is < 0 or > 1000000 || decimal.Round(countedQuantity, 4) != countedQuantity ||
            systemQuantity < 0 || stockValue < 0 || revision < 0 || (systemQuantity == 0 && stockValue != 0))
            throw new ArgumentException("Sayım miktarı 0–1.000.000 arasında ve en fazla dört ondalıklı olmalıdır.");
        if (date < minimumDate || date < new DateOnly(2000, 1, 1) || date > new DateOnly(2100, 12, 31) || sequence <= 0)
            throw new ArgumentException("Sayım tarihi ürünün son stok işleminden önce olamaz; tarih 2000–2100 arasında olmalıdır.");
        if (systemQuantity == 0 && countedQuantity > 0)
        {
            if (initialUnitCost is null or < 0 or > 1000000000 || decimal.Round(initialUnitCost.Value, 4) != initialUnitCost)
                throw new ArgumentException("Stoğu sıfır olan ürüne giriş için KDV hariç birim maliyeti girin (en fazla dört ondalık).");
        }
        else if (initialUnitCost is not null) throw new ArgumentException("Mevcut stokta maliyet otomatik hesaplanır; birim maliyet göndermeyin.");
        ProductId = product.Id; Sku = product.Sku; Name = product.Name; Unit = product.Unit;
        CreatedByName = RequireText(userName, 200); Reason = RequireText(reason, 500); RequestHash = RequireText(hash, 64);
        OperationDate = date; Year = date.Year; Sequence = sequence; Number = $"SS-{Year}-{sequence:D6}";
        StockRevision = revision; SystemQuantity = systemQuantity; CountedQuantity = countedQuantity; Difference = countedQuantity - systemQuantity;
        var average = systemQuantity > 0 ? stockValue / systemQuantity : initialUnitCost ?? 0;
        UnitCost = decimal.Round(average, 8, MidpointRounding.AwayFromZero);
        NetCost = countedQuantity == 0 ? -stockValue : decimal.Round(average * Difference, 2, MidpointRounding.AwayFromZero);
    }
}

public sealed class StockCountOutboxEvent : PostedEntity
{
    public Guid CountId { get; private set; }
    public string EventType { get; private set; } = "StockCountPosted.v1";
    private StockCountOutboxEvent() { }
    public StockCountOutboxEvent(StockCount count) { Id = Guid.NewGuid(); TenantId = count.TenantId; CountId = count.Id; }
}
