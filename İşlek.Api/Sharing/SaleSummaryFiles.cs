using System.Globalization;
using Islek.Infrastructure.Sales;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewEngines;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Playwright;

namespace Islek.Api.Sharing;

public sealed class SummaryImageTooLongException : Exception;
public sealed class SummaryExportUnavailableException(Exception inner) : Exception("Dosya oluşturma servisi hazır değil.", inner);

public sealed class SaleSummaryFiles(ICompositeViewEngine views, ITempDataProvider tempData, IWebHostEnvironment environment, IConfiguration configuration)
{
    private static readonly SemaphoreSlim Slots = new(2);
    public async Task<byte[]> RenderAsync(ControllerContext context, CustomerSaleSummary summary, bool png, CancellationToken ct)
    {
        var view = views.GetView(null, "~/Views/Sales/Summary.cshtml", true);
        if (!view.Success) throw new InvalidOperationException("Satış özeti görünümü bulunamadı.");
        using var writer = new StringWriter(CultureInfo.InvariantCulture);
        var data = new ViewDataDictionary<CustomerSaleSummary>(new Microsoft.AspNetCore.Mvc.ModelBinding.EmptyModelMetadataProvider(), context.ModelState) { Model = summary };
        data["FileExport"] = true;
        await view.View.RenderAsync(new ViewContext(context, view.View, data, new TempDataDictionary(context.HttpContext, tempData), writer, new HtmlHelperOptions()));
        var css = await File.ReadAllTextAsync(Path.Combine(environment.WebRootPath, "assets", "sale-summary.css"), ct);
        await Slots.WaitAsync(ct);
        try
        {
            using var playwright = await Playwright.CreateAsync();
            var executable = configuration["Sharing:BrowserExecutable"];
            if (string.IsNullOrWhiteSpace(executable) && OperatingSystem.IsMacOS() && File.Exists("/Applications/Google Chrome.app/Contents/MacOS/Google Chrome")) executable = "/Applications/Google Chrome.app/Contents/MacOS/Google Chrome";
            await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true, ExecutablePath = string.IsNullOrWhiteSpace(executable) ? null : executable, Timeout = 30000 });
            await using var isolated = await browser.NewContextAsync(new() { JavaScriptEnabled = false, ServiceWorkers = ServiceWorkerPolicy.Block, ViewportSize = new() { Width = 1080, Height = 900 }, DeviceScaleFactor = 1 });
            // Render only the customer DTO. No URLs, cookies, app pages or outside resources enter this browser.
            await isolated.RouteAsync("**/*", route => route.AbortAsync());
            var page = await isolated.NewPageAsync(); page.SetDefaultTimeout(30000);
            await page.SetContentAsync(writer.ToString().Replace("</head>", "<style>" + css + "</style></head>", StringComparison.Ordinal), new() { WaitUntil = WaitUntilState.DOMContentLoaded, Timeout = 30000 });
            ct.ThrowIfCancellationRequested();
            byte[] result;
            if (png)
            {
                if (await page.EvaluateAsync<int>("document.documentElement.scrollHeight") > 20000) throw new SummaryImageTooLongException();
                result = await page.Locator("main.sale-summary").ScreenshotAsync(new() { Type = ScreenshotType.Png, Timeout = 30000 });
            }
            else result = await page.PdfAsync(new() { Format = "A4", PreferCSSPageSize = true, DisplayHeaderFooter = false, PrintBackground = true });
            ct.ThrowIfCancellationRequested();
            return result;
        }
        catch (PlaywrightException ex) { throw new SummaryExportUnavailableException(ex); }
        finally { Slots.Release(); }
    }
}
