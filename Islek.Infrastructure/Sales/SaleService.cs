using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Islek.Domain.Catalog;
using Islek.Domain.Purchasing;
using Islek.Domain.Sales;
using Islek.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Islek.Infrastructure.Sales;

public sealed record PostSale(Guid CustomerId, DateOnly OperationDate, string? Reference, IReadOnlyList<SaleLineInput> Lines, DateOnly? DueDate = null);
public sealed class SaleConflictException : Exception;
public sealed class InsufficientStockException(string message) : Exception(message);

public sealed class SaleService(IslekDbContext db)
{
    public async Task<(Sale Sale, bool Replayed)> PostAsync(Guid key, Guid userId, PostSale input, CancellationToken ct = default)
    {
        if (key == Guid.Empty || userId == Guid.Empty || input.CustomerId == Guid.Empty || input.Lines is null || input.Lines.Count is < 1 or > 100)
            throw new ArgumentException("Müşteri ve 1–100 satış satırı gereklidir.");
        if (input.DueDate.HasValue && (input.DueDate < input.OperationDate || input.DueDate > new DateOnly(2100, 12, 31)))
            throw new ArgumentException("Vade tarihi satış tarihinden önce veya 2100 yılından sonra olamaz.");
        foreach (var line in input.Lines)
        {
            if (line.Quantity is <= 0 or > 1000000 || line.UnitPrice is < 0 or > 1000000000 ||
                decimal.Round(line.Quantity, 4) != line.Quantity || decimal.Round(line.UnitPrice, 4) != line.UnitPrice || decimal.Round(line.TaxRate, 2) != line.TaxRate)
                throw new ArgumentException("Miktar/fiyat en fazla dört, KDV en fazla iki ondalık içermelidir.");
            SaleCalculator.CalculateLine(line.Quantity, line.UnitPrice, line.TaxRate, line.PriceMode);
        }
        var tenant = db.CurrentTenantId ?? throw new InvalidOperationException("İşletme bağlamı gereklidir.");
        var hash = Hash(input);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await InventoryPostingLock.AcquireAsync(db, tenant, ct);
        var existing = await db.Sales.AsNoTracking().Include(x => x.Lines).SingleOrDefaultAsync(x => x.Id == key, ct);
        if (existing is not null)
        {
            if (existing.RequestHash != hash) throw new SaleConflictException();
            await transaction.CommitAsync(ct); return (existing, true);
        }
        var customer = await db.Parties.AsNoTracking().SingleOrDefaultAsync(x => x.Id == input.CustomerId, ct)
            ?? throw new ArgumentException("Bu işletmede müşteri bulunamadı.");
        var ids = input.Lines.Select(x => x.ProductId).Distinct().ToArray();
        var products = await db.Products.AsNoTracking().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
        if (products.Count != ids.Length) throw new ArgumentException("Bir veya daha fazla ürün bu işletmede bulunamadı.");
        var balances = await db.StockMovements.AsNoTracking().Where(x => ids.Contains(x.ProductId)).GroupBy(x => x.ProductId)
            .Select(x => new { ProductId = x.Key, Quantity = x.Sum(m => m.Quantity), Value = x.Sum(m => m.NetCost) }).ToListAsync(ct);
        var inventory = balances.ToDictionary(x => x.ProductId, x => (x.Quantity, x.Value));
        var sequence = (await db.Sales.Where(x => x.Year == input.OperationDate.Year).MaxAsync(x => (int?)x.Sequence, ct) ?? 0) + 1;
        var sale = new Sale(key, tenant, userId, customer, input.OperationDate, sequence, hash, input.Reference, input.DueDate);
        var movements = new List<StockMovement>();
        foreach (var inputLine in input.Lines)
        {
            var product = products[inputLine.ProductId]; decimal unitCost = 0, netCost = 0;
            if (product.Kind == ProductKind.Stock)
            {
                var available = inventory.GetValueOrDefault(product.Id);
                if (inputLine.Quantity > available.Quantity)
                    throw new InsufficientStockException($"{product.Sku} için stok yetersiz. Mevcut: {available.Quantity.ToString("G29", CultureInfo.GetCultureInfo("tr-TR"))} {product.Unit}.");
                var average = available.Value / available.Quantity;
                unitCost = decimal.Round(average, 8, MidpointRounding.AwayFromZero);
                // Consume the final residual exactly when depleting inventory; allocation is authoritative.
                netCost = inputLine.Quantity == available.Quantity ? available.Value
                    : decimal.Round(average * inputLine.Quantity, 2, MidpointRounding.AwayFromZero);
                inventory[product.Id] = (available.Quantity - inputLine.Quantity, available.Value - netCost);
            }
            var line = sale.AddLine(product, inputLine, unitCost, netCost);
            if (product.Kind == ProductKind.Stock) movements.Add(new StockMovement(line));
        }
        db.Sales.Add(sale); db.StockMovements.AddRange(movements);
        db.PartyMovements.Add(new PartyMovement(sale)); db.SaleOutbox.Add(new SaleOutboxEvent(sale));
        await db.SaveChangesAsync(ct);
        var persisted = await db.Sales.AsNoTracking().Include(x => x.Lines).SingleAsync(x => x.Id == sale.Id, ct);
        await transaction.CommitAsync(ct); return (persisted, false);
    }
    private static string Hash(PostSale input)
    {
        static string Decimal(decimal x) => x.ToString("G29", CultureInfo.InvariantCulture);
        var json = JsonSerializer.Serialize(new { input.CustomerId, input.OperationDate, Reference = input.Reference?.Trim() ?? "",
            Lines = input.Lines.Select(x => new { x.ProductId, Quantity = Decimal(x.Quantity), UnitPrice = Decimal(x.UnitPrice), TaxRate = Decimal(x.TaxRate), x.PriceMode }) });
        // Keep legacy hashes byte-for-byte for requests without a due date, including pending retries.
        if (input.DueDate.HasValue) json += "\nDueDate:" + input.DueDate.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json)));
    }
}
