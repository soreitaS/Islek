using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using System.Text.Json;
using Islek.Api.Security;
using Islek.Domain.Catalog;
using Islek.Domain.Tenancy;
using Islek.Domain.Sales;
using Islek.Infrastructure.Persistence;
using Islek.Infrastructure.Catalog;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Islek.Api.Modules.Catalog;

public sealed record CreateProductRequest(
    [Required, StringLength(64)] string Sku,
    [Required, StringLength(200)] string Name,
    [Required, Range(typeof(decimal), "0", "1000000000", ParseLimitsInInvariantCulture = true)] decimal? UnitPrice,
    [Required, Range(typeof(decimal), "0", "100", ParseLimitsInInvariantCulture = true)] decimal? TaxRate,
    [Required, EnumDataType(typeof(PriceMode))] PriceMode? PriceMode,
    [StringLength(128)] string? Barcode = null,
    [Required, StringLength(20)] string Unit = "Adet",
    [EnumDataType(typeof(ProductKind))] ProductKind Kind = ProductKind.Stock, decimal? MinimumStockQuantity = null,
    decimal? InitialStockQuantity = null, decimal? InitialUnitCost = null, DateOnly? InitialStockDate = null, [StringLength(100)] string? Category = null, [StringLength(100)] string? Brand = null);

public sealed record EditProductRequest([Required, StringLength(200)] string Name,
    [Required] decimal? UnitPrice, [Required] decimal? TaxRate, [Required, EnumDataType(typeof(PriceMode))] PriceMode? PriceMode,
    [Required] uint? Version, [Required, StringLength(500)] string Reason,
    [property: JsonRequired] [StringLength(100)] string? Category, [property: JsonRequired] [StringLength(100)] string? Brand);
public sealed record ProductStatusRequest([Required] bool? IsActive, [Required] uint? Version, [Required, StringLength(500)] string Reason);

public sealed record StockThresholdRequest([property: JsonRequired] decimal? MinimumStockQuantity, [Required] uint? Version);
public sealed record ProductBarcodeRequest([property: JsonRequired] [StringLength(128)] string? Barcode, [Required] uint? Version);

public sealed record ProductResponse(Guid Id, string Sku, string Name, string? Barcode, string Unit,
    ProductKind Kind, decimal UnitPrice, decimal TaxRate, PriceMode PriceMode, string CurrencyCode, uint Version,
    decimal? StockQuantity = null, decimal? MinimumStockQuantity = null, string? Category = null, string? Brand = null, bool IsActive = true)
{
    public StockStatus? StockStatus => Kind != ProductKind.Stock || StockQuantity is null ? null
        : StockQuantity <= 0 ? Islek.Domain.Catalog.StockStatus.OutOfStock
        : MinimumStockQuantity.HasValue && StockQuantity < MinimumStockQuantity ? Islek.Domain.Catalog.StockStatus.Low
        : Islek.Domain.Catalog.StockStatus.Healthy;
}

[ApiController]
[Authorize]
[TenantAccess]
[Route("api/v1/tenants/{tenantId:guid}/products")]
public sealed class ProductsController(IslekDbContext db, VerifiedTenantContext tenant, IUserContext user) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<List<ProductResponse>>> List(
        [FromQuery, Range(1, 100)] int limit = 50, [FromQuery, Range(0, int.MaxValue)] int offset = 0, CancellationToken cancellationToken = default) =>
        Ok(await db.Products.AsNoTracking().OrderBy(x => x.Sku).ThenBy(x => x.Id).Skip(offset).Take(limit)
            .Select(x => new ProductResponse(x.Id, x.Sku, x.Name, x.Barcode, x.Unit, x.Kind,
                x.UnitPrice, x.TaxRate, x.PriceMode, x.CurrencyCode, x.Version,
                x.Kind == ProductKind.Stock ? db.StockMovements.Where(m => m.ProductId == x.Id).Sum(m => (decimal?)m.Quantity) ?? 0 : null,
                x.MinimumStockQuantity, x.Category, x.Brand, x.IsActive)).ToListAsync(cancellationToken));

    [HttpGet("stock-alerts")]
    public async Task<IActionResult> StockAlerts([FromQuery, EnumDataType(typeof(StockAlertFilter))] StockAlertFilter filter = StockAlertFilter.All,
        [FromQuery, Range(0, int.MaxValue)] int offset = 0, [FromQuery, Range(1, 100)] int limit = 50, CancellationToken ct = default) =>
        Ok(await new StockAlertsQuery(db).ReadAsync(filter, offset, limit, ct));

    [HttpGet("by-barcode")]
    [Authorize(Policy = "SalesAccess")]
    public async Task<ActionResult<ProductResponse>> ByBarcode([FromQuery, Required, StringLength(128)] string barcode, CancellationToken ct)
    {
        barcode = barcode.Trim();
        var product = await db.Products.AsNoTracking().Where(x => x.IsActive && x.Barcode == barcode)
            .Select(x => new ProductResponse(x.Id, x.Sku, x.Name, x.Barcode, x.Unit, x.Kind,
                x.UnitPrice, x.TaxRate, x.PriceMode, x.CurrencyCode, x.Version,
                x.Kind == ProductKind.Stock ? db.StockMovements.Where(m => m.ProductId == x.Id).Sum(m => (decimal?)m.Quantity) ?? 0 : null,
                x.MinimumStockQuantity, x.Category, x.Brand, x.IsActive)).SingleOrDefaultAsync(ct);
        return product is null ? NotFound() : Ok(product);
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ProductResponse>> Get(Guid id, CancellationToken cancellationToken)
    {
        var product = await db.Products.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (product is null) return NotFound();
        var quantity = product.Kind == ProductKind.Stock
            ? await db.StockMovements.Where(x => x.ProductId == id).SumAsync(x => (decimal?)x.Quantity, cancellationToken) ?? 0 : (decimal?)null;
        return Ok(ToResponse(product) with { StockQuantity = quantity });
    }

    [HttpGet("{id:guid}/stock-movements")]
    [Authorize(Policy = "TenantOwner")]
    public async Task<IActionResult> StockMovements(Guid id, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to,
        [FromQuery, Range(0, int.MaxValue)] int offset = 0, [FromQuery, Range(1, 100)] int limit = 50, CancellationToken ct = default)
    {
        try
        {
            var history = await new StockMovementQuery(db).ReadAsync(id, from, to, offset, limit, ct);
            return history is null ? NotFound() : Ok(history);
        }
        catch (ArgumentException ex) { return Problem(statusCode: 400, title: ex.Message); }
    }

    [HttpPost]
    [Authorize(Policy = "TenantOwner")]
    public async Task<ActionResult<ProductResponse>> Create(CreateProductRequest request, CancellationToken cancellationToken)
    {
        Product product;
        var quantity = request.InitialStockQuantity ?? 0;
        if (quantity is < 0 or > 1000000 || decimal.Round(quantity, 4) != quantity ||
            (request.Kind != ProductKind.Stock && (request.InitialStockQuantity is not null || request.InitialUnitCost is not null || request.InitialStockDate is not null)) ||
            (quantity == 0 && (request.InitialUnitCost is not null || request.InitialStockDate is not null)))
            return Problem(statusCode: 400, title: "Başlangıç stoğu yalnız ürünlerde, 0–1.000.000 arasında ve en fazla dört ondalıklı olabilir. Maliyet ve tarih yalnız pozitif stokla girilir.");
        if (quantity > 0 && (request.InitialUnitCost is null or < 0 or > 1000000000 ||
            decimal.Round(request.InitialUnitCost.Value, 4) != request.InitialUnitCost ||
            request.InitialStockDate is null || request.InitialStockDate < new DateOnly(2000, 1, 1) || request.InitialStockDate > new DateOnly(2100, 12, 31)))
            return Problem(statusCode: 400, title: "Başlangıç stoğu için tarih ve KDV hariç birim maliyet gereklidir. Maliyet 0–1.000.000.000 arasında, en fazla dört ondalıklı olmalıdır.");
        try
        {
            product = new Product(Guid.NewGuid(), tenant.TenantId!.Value, request.Sku, request.Name,
                request.Barcode, request.Unit, request.Kind);
            product.SetSellingPrice(request.UnitPrice!.Value, request.TaxRate!.Value, request.PriceMode!.Value);
            product.SetMinimumStockQuantity(request.MinimumStockQuantity);
            product.SetClassification(request.Category, request.Brand);
        }
        catch (ArgumentException)
        {
            return Problem(statusCode: 400, title: "Ürün bilgileri veya fiyat/vergi hassasiyeti geçersiz.");
        }
        await new ProductCreationService(db).CreateAsync(product, user.UserId!.Value, quantity,
            request.InitialUnitCost, request.InitialStockDate, cancellationToken);
        return CreatedAtAction(nameof(Get), new { tenantId = tenant.TenantId, id = product.Id },
            ToResponse(product) with { StockQuantity = product.Kind == ProductKind.Stock ? quantity : null });
    }

    [HttpPut("{id:guid}")]
    [Authorize(Policy = "TenantOwner")]
    public Task<IActionResult> Edit(Guid id, EditProductRequest request, CancellationToken ct) =>
        Change(id, request.Version!.Value, request.Reason, p => {
            p.Rename(request.Name); p.SetClassification(request.Category, request.Brand);
            p.SetSellingPrice(request.UnitPrice!.Value, request.TaxRate!.Value, request.PriceMode!.Value);
        }, ct);

    [HttpPut("{id:guid}/status")]
    [Authorize(Policy = "TenantOwner")]
    public Task<IActionResult> SetStatus(Guid id, ProductStatusRequest request, CancellationToken ct) =>
        Change(id, request.Version!.Value, request.Reason, p => p.SetActive(request.IsActive!.Value), ct);

    private async Task<IActionResult> Change(Guid id, uint version, string reason, Action<Product> edit, CancellationToken ct)
    {
        try {
            var product = await new ProductEditingService(db).UpdateAsync(id, version, user.UserId!.Value, reason, edit, ct);
            if (product is null) return NotFound();
            var quantity = product.Kind == ProductKind.Stock
                ? await db.StockMovements.Where(x => x.ProductId == id).SumAsync(x => (decimal?)x.Quantity, ct) ?? 0 : (decimal?)null;
            return Ok(ToResponse(product) with { StockQuantity = quantity });
        }
        catch (ProductChangedException) { return Changed(); }
        catch (ArgumentException) { return Problem(statusCode: 400, title: "Ürün adı, kategori/marka, açıklama veya fiyat/KDV bilgileri geçersiz. Fiyat en fazla dört, KDV iki ondalıklı olmalıdır."); }
    }

    [HttpGet("{id:guid}/changes")]
    [Authorize(Policy = "TenantOwner")]
    public async Task<IActionResult> Changes(Guid id, [FromQuery, Range(0, int.MaxValue)] int offset = 0,
        [FromQuery, Range(1, 100)] int limit = 25, CancellationToken ct = default)
    {
        if (!await db.Products.AnyAsync(x => x.Id == id, ct)) return NotFound();
        var query = db.ProductCardChanges.AsNoTracking().Where(x => x.ProductId == id);
        var count = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(x => x.CreatedAtUtc).ThenByDescending(x => x.Id).Skip(offset).Take(limit).ToListAsync(ct);
        return Ok(new { TotalCount = count, Offset = offset, Limit = limit, HasMore = (long)offset + rows.Count < count,
            Entries = rows.Select(x => new { x.Id, x.CreatedAtUtc, x.CreatedByUserId, x.CreatedByName, x.Reason,
                Before = JsonSerializer.Deserialize<ProductCardSnapshot>(x.BeforeJson), After = JsonSerializer.Deserialize<ProductCardSnapshot>(x.AfterJson) }) });
    }

    [HttpPut("{id:guid}/stock-threshold")]
    [Authorize(Policy = "TenantOwner")]
    public async Task<IActionResult> SetStockThreshold(Guid id, StockThresholdRequest request, CancellationToken ct)
    {
        var product = await db.Products.SingleOrDefaultAsync(x => x.Id == id, ct);
        if (product is null) return NotFound();
        if (product.Kind != ProductKind.Stock || !product.IsActive) return Problem(statusCode: 400, title: "Aktif bir stok ürünü seçin.");
        if (product.Version != request.Version!.Value) return Changed();
        try
        {
            product.SetMinimumStockQuantity(request.MinimumStockQuantity);
            db.Entry(product).Property(x => x.Version).OriginalValue = request.Version.Value;
            await db.SaveChangesAsync(ct);
        }
        catch (ArgumentException ex) { return Problem(statusCode: 400, title: ex.Message); }
        catch (DbUpdateConcurrencyException) { return Changed(); }
        var quantity = await db.StockMovements.Where(x => x.ProductId == id).SumAsync(x => (decimal?)x.Quantity, ct) ?? 0;
        return Ok(ToResponse(product) with { StockQuantity = quantity });
    }

    [HttpPut("{id:guid}/barcode")]
    [Authorize(Policy = "TenantOwner")]
    public async Task<IActionResult> SetBarcode(Guid id, ProductBarcodeRequest request, CancellationToken ct)
    {
        var product = await db.Products.SingleOrDefaultAsync(x => x.Id == id, ct);
        if (product is null) return NotFound();
        if (!product.IsActive) return Problem(statusCode: 400, title: "Aktif bir ürün seçin.");
        if (product.Version != request.Version!.Value) return Changed();
        try {
            product.SetBarcode(request.Barcode);
            db.Entry(product).Property(x => x.Version).OriginalValue = request.Version.Value;
            await db.SaveChangesAsync(ct);
        }
        catch (ArgumentException) { return Problem(statusCode: 400, title: "Barkod en fazla 128 karakter olabilir."); }
        catch (DbUpdateConcurrencyException) { return Changed(); }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation }) {
            return Problem(statusCode: 409, title: "Bu barkod işletmede başka bir üründe kullanılıyor.", extensions: new Dictionary<string, object?> { ["code"] = "barcode_exists" });
        }
        var quantity = product.Kind == ProductKind.Stock ? await db.StockMovements.Where(x => x.ProductId == id).SumAsync(x => (decimal?)x.Quantity, ct) ?? 0 : (decimal?)null;
        return Ok(ToResponse(product) with { StockQuantity = quantity });
    }

    private ObjectResult Changed() => Problem(statusCode: 409, title: "Ürün başka bir oturumda değişti. Güncel kartı kontrol edip tekrar kaydedin.",
        extensions: new Dictionary<string, object?> { ["code"] = "product_changed" });

    private static ProductResponse ToResponse(Product product) => new(product.Id, product.Sku, product.Name,
        product.Barcode, product.Unit, product.Kind, product.UnitPrice, product.TaxRate,
        product.PriceMode, product.CurrencyCode, product.Version, MinimumStockQuantity: product.MinimumStockQuantity, Category: product.Category, Brand: product.Brand, IsActive: product.IsActive);
}
