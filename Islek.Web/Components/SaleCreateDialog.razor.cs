using System.Globalization;
using System.Text.Json;
using Islek.Web.Models;
using Islek.Web.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace Islek.Web.Components;

public partial class SaleCreateDialog
{
    private SaleBarcode? barcodeControl;
    private bool barcodeBusy;
    private IJSObjectReference? draftModule;
    private DotNetObjectReference<SaleCreateDialog>? draftReference;
    private ElementReference formHost;
    private SaleDraftDocument? draftDocument;
    private string? draftToken;
    private string draftTitle = "", draftMessage = "Bu tarayıcıda otomatik saklanır; stok ayırmaz.";
    private bool restored, reviewed, draftBlocked, attaching;
    private SaleDraftReview review = new([], []);
    private string reviewSignature = "";
    private async Task<bool> LoadDraft(CancellationToken ct)
    {
        if (draftToken is not null && draftModule is not null) { await draftModule.InvokeVoidAsync("detach", draftToken); draftToken = null; }
        draftModule ??= await JS.InvokeAsync<IJSObjectReference>("import", "/ui/js/sale-drafts.js");
        var choice = await draftModule.InvokeAsync<SaleDraftChoice>("choose", userId, TenantId, DraftId ?? draftDocument?.Id, Fresh && draftDocument is null);
        draftDocument = choice.Draft; restored = choice.Restored; draftTitle = choice.Draft.Title;
        if (restored)
        {
            try
            {
                var posted = await Api.GetAsync<SaleInfo>($"api/v1/tenants/{TenantId}/sales/{draftDocument.Id}", ct);
                await draftModule.InvokeVoidAsync("complete", userId, TenantId, draftDocument.Id);
                if (!disposed) await Saved.InvokeAsync(posted); return false;
            }
            catch (ApiException ex) when (ex.Status == System.Net.HttpStatusCode.NotFound) { }
            if (draftDocument.Revision < 0) throw new InvalidOperationException("Sepet silinmiş veya kapatılmış. Sepetler listesinden güncel kaydı açın.");
            RestoreContent(draftDocument.Content);
        }
        return true;
    }
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (disposed || loading || !ready || pending is not null || draftModule is null || draftDocument is null || attaching) return;
        attaching = true;
        try
        {
            if (draftToken is null)
            {
                draftReference ??= DotNetObjectReference.Create(this);
                draftToken = await draftModule.InvokeAsync<string>("attach", formHost, userId, TenantId, draftDocument, input.Products, customers, draftReference);
                await RefreshReview();
                StateHasChanged();
            }
            await draftModule.InvokeVoidAsync("captureChanges", draftToken);
            var before = JsonSerializer.Serialize(review);
            await RefreshReview();
            if (before != JsonSerializer.Serialize(review)) StateHasChanged();
        }
        catch (JSException ex) { draftMessage = ex.Message; draftBlocked = true; }
        finally { attaching = false; }
    }
    [JSInvokable] public Task DraftStatus(SaleDraftState state)
    {
        if (disposed) return Task.CompletedTask;
        if (draftMessage == state.Message && draftBlocked == state.Blocked) return Task.CompletedTask;
        draftMessage = state.Message; draftBlocked = state.Blocked;
        return InvokeAsync(StateHasChanged);
    }
    private void TitleChanged(ChangeEventArgs args) => draftTitle = args.Value?.ToString() ?? "";
    private async Task<SaleDraftDocument> FlushDraft()
    {
        if (draftModule is null || draftToken is null) throw new InvalidOperationException("Sepet henüz hazır değil. Yeniden deneyin.");
        return await draftModule.InvokeAsync<SaleDraftDocument>("flush", draftToken);
    }
    private async Task RefreshReview()
    {
        if (!restored || draftModule is null || draftToken is null) return;
        review = await draftModule.InvokeAsync<SaleDraftReview>("review", draftToken);
        var signature = JsonSerializer.Serialize(review.Changes);
        if (signature != reviewSignature) { reviewSignature = signature; reviewed = false; }
    }
    private async Task ApplyCurrentPrices()
    {
        foreach (var line in input.Lines) ProductChanged(line);
        reviewed = false;
        await InvokeAsync(StateHasChanged);
    }
    private async Task CloseKeeping()
    {
        if (busy) return;
        try { if (barcodeControl is not null) await barcodeControl.StopAsync(); if (ready && pending is null) await FlushDraft(); await Closed.InvokeAsync(); }
        catch (Exception ex) when (ex is JSException or InvalidOperationException) { error = StorageMessage(ex); }
    }
    private async Task ShowDrafts()
    {
        if (busy) return;
        try { if (barcodeControl is not null) await barcodeControl.StopAsync(); if (ready && pending is null && !draftBlocked) await FlushDraft(); await DraftsRequested.InvokeAsync(); }
        catch (Exception ex) when (ex is JSException or InvalidOperationException) { error = StorageMessage(ex); }
    }
    private async Task Hold()
    {
        if (busy || draftModule is null || draftToken is null) return;
        busy = true;
        try { if (barcodeControl is not null) await barcodeControl.StopAsync(); await draftModule.InvokeVoidAsync("hold", draftToken); await Held.InvokeAsync(); }
        catch (JSException ex) { error = StorageMessage(ex); }
        finally { busy = false; }
    }
    private async Task Discard()
    {
        if (busy || draftModule is null || draftToken is null) return;
        busy = true;
        try { if (barcodeControl is not null) await barcodeControl.StopAsync(); await draftModule.InvokeVoidAsync("discard", draftToken); await Closed.InvokeAsync(); }
        catch (JSException ex) { error = StorageMessage(ex); }
        finally { busy = false; }
    }
    private static string Text(JsonElement element, string key) => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(key, out var value)
        ? value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : value.ToString() : "";
    private static decimal? Number(string value) => !value.EndsWith(',') && !value.EndsWith('.') && decimal.TryParse(value.Replace(',', '.'), NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number) ? number : null;
    private static Guid? Id(string value) => Guid.TryParse(value, out var id) && id != Guid.Empty ? id : null;
    private void RestoreContent(JsonElement content)
    {
        input.Customer = Text(content, "customerId"); input.Settlement = Text(content, "settlement");
        input.OperationDate = DateOnly.TryParse(Text(content, "operationDate"), CultureInfo.InvariantCulture, out var date) ? date : null;
        input.DueDate = DateOnly.TryParse(Text(content, "dueDate"), CultureInfo.InvariantCulture, out date) ? date : null;
        input.Reference = Text(content, "reference"); input.Split = Text(content, "splitPayment").Equals("true", StringComparison.OrdinalIgnoreCase);
        input.Lines.Clear();
        if (!content.TryGetProperty("lines", out var lines) || lines.ValueKind != JsonValueKind.Array || lines.GetArrayLength() is < 1 or > 100) throw new InvalidOperationException("Sepet satırları okunamadı. Mevcut taslak korundu.");
        foreach (var line in lines.EnumerateArray())
        {
            input.Lines.Add(new() { ProductId = Id(Text(line, "productId")), Quantity = Number(Text(line, "quantity")), UnitPrice = Number(Text(line, "unitPrice")), TaxRate = Number(Text(line, "taxRate")), PriceMode = Text(line, "priceMode"),
                DiscountKind = string.IsNullOrEmpty(Text(line, "discountKind")) ? "None" : Text(line, "discountKind"), DiscountValue = Number(Text(line, "discountValue")), DiscountReason = Text(line, "discountReason"),
                DraftCatalog = line.TryGetProperty("catalog", out var catalog) && catalog.ValueKind == JsonValueKind.Object ? catalog.GetRawText() : null,
                DraftValues = new[] { "quantity", "unitPrice", "taxRate", "discountValue" }.ToDictionary(x => x, x => Text(line, x)) });
        }
        input.Payments.Clear();
        if (input.Split && content.TryGetProperty("payments", out var payments) && payments.ValueKind == JsonValueKind.Array)
        {
            if (payments.GetArrayLength() > 10) throw new InvalidOperationException("Sepette en fazla 10 ödeme satırı olabilir.");
            foreach (var part in payments.EnumerateArray()) input.Payments.Add(new() { Method = Text(part, "method"), AccountId = Id(Text(part, "accountId")), Amount = Number(Text(part, "amount")), DraftAmount = Text(part, "amount") });
        }
        else input.Payments.Add(new() { Method = string.IsNullOrEmpty(Text(content, "method")) ? "Cash" : Text(content, "method"), AccountId = Id(Text(content, "accountId")) });
    }
    public async ValueTask DisposeAsync()
    {
        disposed = true; lifetime.Cancel(); lifetime.Dispose();
        try { if (draftModule is not null) { if (draftToken is not null) await draftModule.InvokeVoidAsync("detach", draftToken); await draftModule.DisposeAsync(); } }
        catch (JSException) { }
        draftReference?.Dispose();
    }
}
