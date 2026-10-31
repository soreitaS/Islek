using Microsoft.JSInterop;

namespace Islek.Web.Services;

public sealed class CsvDownloads(ApiClient api, IJSRuntime js)
{
    public async Task DownloadAsync(string path, string fileName, CancellationToken ct = default)
    {
        var bytes = await api.DownloadCsvAsync(path, ct);
        using var stream = new MemoryStream(bytes, writable: false);
        using var reference = new DotNetStreamReference(stream);
        await using var module = await js.InvokeAsync<IJSObjectReference>("import", ct, "/ui/js/ui.js");
        await module.InvokeVoidAsync("downloadCsv", ct, fileName, reference);
    }
}
