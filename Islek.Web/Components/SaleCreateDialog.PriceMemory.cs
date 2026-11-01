using Islek.Web.Models;

namespace Islek.Web.Components;

public partial class SaleCreateDialog
{
    private async Task ApplyLastPrice(SaleLineInput line, CustomerPriceMemory memory)
    {
        if (disposed || busy || barcodeBusy || !ready || pending is not null || !input.CanPrice ||
            !Guid.TryParse(input.Customer, out var customer) || customer != memory.CustomerId ||
            line.ProductId != memory.ProductId || memory.LastSale is not { CanApplyEffectiveUnitPrice: true } last) return;
        var index = input.Lines.IndexOf(line);
        if (index < 0) return;
        var quantity = await BarcodeField($"quantity-{line.Key}");
        index = input.Lines.IndexOf(line);
        if (disposed || busy || barcodeBusy || index < 0 || line.ProductId != memory.ProductId || input.Customer != customer.ToString()) return;
        input.Lines[index] = new()
        {
            ProductId = line.ProductId, Quantity = Number(quantity), UnitPrice = last.EffectiveUnitPrice,
            TaxRate = last.TaxRate, PriceMode = last.PriceMode, DiscountKind = "None", DiscountValue = null, DiscountReason = null,
            DraftCatalog = line.DraftCatalog, DraftValues = new() { ["quantity"] = quantity }
        };
        await InvokeAsync(StateHasChanged);
    }
}
