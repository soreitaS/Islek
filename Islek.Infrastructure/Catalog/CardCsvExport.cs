using System.Globalization;
using System.Text;
using Islek.Domain.Catalog;
using Islek.Domain.Sales;
using Islek.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Islek.Infrastructure.Catalog;

public static class CardCsvExport
{
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    public static string Cell(string value, bool text = true)
    {
        // Quote separators/newlines and guard formula-like text. A leading tab also keeps
        // numeric card codes/barcodes as text in Excel; CardCsv.Read trims this on import.
        var first = value.AsSpan().TrimStart();
        if (text && first.Length > 0 && ("=+-@＝＋－＠".Contains(first[0]) || char.IsDigit(first[0]) || value[0] is '\t' or '\r' or '\n'))
            value = "\t" + value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }

    public static async Task<MemoryStream> ReadAsync(IslekDbContext db, string kind, CancellationToken ct = default)
    {
        var headers = CardCsv.Headers(kind);
        var stream = new MemoryStream();
        try {
            await using (var writer = new StreamWriter(stream, new UTF8Encoding(true), 16384, leaveOpen: true) { NewLine = "\r\n" }) {
                await writer.WriteLineAsync(string.Join(';', headers).AsMemory(), ct);
                if (kind == "products") {
                    // A single query includes the whole catalog in one PostgreSQL snapshot.
                    var query = db.Products.AsNoTracking().OrderBy(x => x.Sku).ThenBy(x => x.Id)
                        .Select(x => new { x.Sku, x.Name, x.Barcode, x.Unit, x.Kind, x.UnitPrice, x.TaxRate, x.PriceMode, x.MinimumStockQuantity, x.Category, x.Brand, x.IsActive });
                    await foreach (var p in query.AsAsyncEnumerable().WithCancellation(ct)) {
                        string[] cells = [Cell(p.Sku), Cell(p.Name), Cell(p.Barcode ?? ""), Cell(p.Unit), Cell(p.Kind == ProductKind.Stock ? "Stok" : "Hizmet"),
                            Cell(p.UnitPrice.ToString("0.####", Turkish), false), Cell(p.TaxRate.ToString("0.##", Turkish), false),
                            Cell(p.PriceMode == PriceMode.TaxInclusive ? "Dahil" : "Haric"), Cell(p.MinimumStockQuantity?.ToString("0.####", Turkish) ?? "", false), Cell(p.Category ?? ""), Cell(p.Brand ?? ""), Cell(p.IsActive ? "Evet" : "Hayir")];
                        await writer.WriteLineAsync(string.Join(';', cells).AsMemory(), ct);
                    }
                }
                else {
                    var query = db.Parties.AsNoTracking().Where(x => !x.IsGeneralCustomer).OrderBy(x => x.Code).ThenBy(x => x.Id)
                        .Select(x => new { x.Code, x.Name, x.IsCustomer, x.IsSupplier, x.Phone, x.Email });
                    await foreach (var p in query.AsAsyncEnumerable().WithCancellation(ct))
                        await writer.WriteLineAsync(string.Join(';', Cell(p.Code), Cell(p.Name), Cell(p.IsCustomer ? "Evet" : "Hayir"), Cell(p.IsSupplier ? "Evet" : "Hayir"), Cell(p.Phone ?? ""), Cell(p.Email ?? "")).AsMemory(), ct);
                }
                await writer.FlushAsync(ct);
            }
            stream.Position = 0;
            return stream;
        }
        catch { await stream.DisposeAsync(); throw; }
    }
}
