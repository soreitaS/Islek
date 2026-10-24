using System.Text.Json;
using Islek.Domain.Purchasing;
using Islek.Domain.Sales;

namespace Islek.Domain.Catalog;

public sealed record ProductCardSnapshot(string Name, string? Category, string? Brand, decimal UnitPrice,
    decimal TaxRate, PriceMode PriceMode, bool IsActive)
{
    public static ProductCardSnapshot From(Product p) => new(p.Name, p.Category, p.Brand, p.UnitPrice, p.TaxRate, p.PriceMode, p.IsActive);
}

public sealed class ProductCardChange : PostedEntity
{
    public Guid ProductId { get; private set; }
    public Guid CreatedByUserId { get; private set; }
    public string CreatedByName { get; private set; } = null!;
    public string Reason { get; private set; } = null!;
    public string BeforeJson { get; private set; } = null!;
    public string AfterJson { get; private set; } = null!;
    private ProductCardChange() { }
    public ProductCardChange(Product product, Guid userId, string userName, string reason, ProductCardSnapshot before)
    {
        Id = Guid.NewGuid(); TenantId = product.TenantId; ProductId = product.Id;
        CreatedByUserId = RequireId(userId); CreatedByName = RequireText(userName, 200);
        Reason = RequireText(reason, 500);
        BeforeJson = JsonSerializer.Serialize(before);
        AfterJson = JsonSerializer.Serialize(ProductCardSnapshot.From(product));
    }
}
