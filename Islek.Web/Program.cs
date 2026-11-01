using Islek.Web;
using Islek.Web.Services;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");
// The UI and the API share an origin. Existing HttpOnly cookies remain in the browser.
builder.Services.AddScoped(_ => new HttpClient { BaseAddress = new Uri(new Uri(builder.HostEnvironment.BaseAddress), "/") });
builder.Services.AddScoped<ApiClient>();
builder.Services.AddScoped<FinancePendingStore>();
builder.Services.AddScoped<WorkspaceSession>();
builder.Services.AddScoped<StockCountPendingStore>();
builder.Services.AddScoped<CardImportPendingStore>();
builder.Services.AddScoped<PartyOpeningPendingStore>();
builder.Services.AddScoped<CollectionPendingStore>();
builder.Services.AddScoped<SalePendingStore>();
builder.Services.AddScoped<ReceiptPendingStore>();
builder.Services.AddScoped<SupplierPaymentPendingStore>();
builder.Services.AddScoped<SupplierRefundPendingStore>();
builder.Services.AddScoped<PurchaseReturnPendingStore>();
builder.Services.AddScoped<SaleOperationPendingStore>();
builder.Services.AddScoped<SaleCommunicationPendingStore>();
builder.Services.AddScoped<CsvDownloads>();
await builder.Build().RunAsync();
