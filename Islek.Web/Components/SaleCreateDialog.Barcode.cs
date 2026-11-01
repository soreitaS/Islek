using Islek.Web.Models;
using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.JSInterop;

namespace Islek.Web.Components;

public partial class SaleCreateDialog
{
    private async Task<string> AddBarcodeProduct(ProductInfo product)
    {
        if (disposed || busy || pending is not null || !ready || !product.IsActive || product.Id == Guid.Empty)
            throw new InvalidOperationException("Bu satışa ürün eklenemedi. Güncel formu kontrol edin.");
        var matching = input.Lines.Where(x => x.ProductId == product.Id).ToList();
        if (matching.Count == 1)
        {
            var line = matching[0];
            var raw = await BarcodeField($"quantity-{line.Key}");
            if (!Regex.IsMatch(raw, "^[0-9]+([.,][0-9]{1,4})?$") ||
                !decimal.TryParse(raw.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var quantity) || quantity is <= 0 or > 999999)
                throw new InvalidOperationException("Bu ürünün miktarını kontrol edin. Miktar artırılamadı.");
            line.Quantity = quantity + 1;
            line.PriceMemoryRevision++;
        }
        else
        {
            SaleLineInput? line = null;
            foreach (var empty in input.Lines.Where(x => x.ProductId is null && x.UnitPrice is null && x.Quantity == 1 &&
                x.DiscountKind == "None" && x.DiscountValue is null or 0 && string.IsNullOrWhiteSpace(x.DiscountReason)))
            {
                if (await BarcodeField($"quantity-{empty.Key}") == "1" && await BarcodeField($"price-{empty.Key}") == "") { line = empty; break; }
            }
            if (line is null)
            {
                if (input.Lines.Count >= 100) throw new InvalidOperationException("Bir satışta en fazla 100 ürün satırı olabilir.");
                line = new(); input.Lines.Add(line);
            }
            line.ProductId = product.Id; line.UnitPrice = product.UnitPrice; line.TaxRate = product.TaxRate;
            line.PriceMode = product.PriceMode; line.DraftCatalog = null;
        }
        var index = input.Products.FindIndex(x => x.Id == product.Id);
        if (index < 0) input.Products.Add(product); else input.Products[index] = product;
        await InvokeAsync(StateHasChanged);
        return $"{product.Sku} · {product.Name}: {(matching.Count == 1 ? "miktar 1 artırıldı" : $"1 {product.Unit} eklendi")}. Satışı kaydetmeden önce kontrol edin.";
    }
    private async Task<string> BarcodeField(string id) => draftModule is not null && draftToken is not null
        ? await draftModule.InvokeAsync<string>("fieldValue", draftToken, id) : throw new InvalidOperationException("Sepet henüz hazır değil. Yeniden deneyin.");
}
