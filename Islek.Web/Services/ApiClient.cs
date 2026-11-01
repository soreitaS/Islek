using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Components.WebAssembly.Http;

namespace Islek.Web.Services;

public sealed class ApiException(HttpStatusCode status, string message, string? code = null) : Exception(message)
{
    public HttpStatusCode Status { get; } = status;
    public string? Code { get; } = code;
}

public sealed class ApiClient(HttpClient http)
{
    public event Action<HttpStatusCode>? AccessDenied;
    public Task<T> GetAsync<T>(string path, CancellationToken ct = default) => SendAsync<T>(HttpMethod.Get, path, null, ct);
    public Task<T> PostAsync<T>(string path, object body, CancellationToken ct = default) => SendAsync<T>(HttpMethod.Post, path, body, ct);
    public Task<T> PutAsync<T>(string path, object body, CancellationToken ct = default) => SendAsync<T>(HttpMethod.Put, path, body, ct);
    public Task<T> PostWithKeyAsync<T>(string path, object body, Guid key) => SendAsync<T>(HttpMethod.Post, path, body, default, key);
    public async Task DeleteAsync(string path) => _ = await SendAsync<JsonElement>(HttpMethod.Delete, path, null, default);
    public async Task<byte[]> DownloadFileAsync(string path, string mime, CancellationToken ct = default)
    {
        using var response = await SendResponseAsync(HttpMethod.Get, path, null, ct, accept: mime);
        if (response.Content.Headers.ContentType?.MediaType != mime) throw new ApiException(0, "Geçerli dosya alınamadı. Yeniden deneyin.");
        return await response.Content.ReadAsByteArrayAsync(ct);
    }

    public async Task<byte[]> DownloadCsvAsync(string path, CancellationToken ct = default)
    {
        using var response = await SendResponseAsync(HttpMethod.Get, path, null, ct, accept: "text/csv");
        if (response.Content.Headers.ContentType?.MediaType != "text/csv") throw new ApiException(0, "CSV dosyası alınamadı. Yeniden deneyin.");
        return await response.Content.ReadAsByteArrayAsync(ct);
    }

    private async Task<T> SendAsync<T>(HttpMethod method, string path, object? body, CancellationToken ct, Guid? key = null)
    {
        using var response = await SendResponseAsync(method, path, body, ct, key);
        if (response.StatusCode == HttpStatusCode.NoContent) return default!;
        try { return await response.Content.ReadFromJsonAsync<T>(ct) ?? throw new ApiException(0, "Sunucudan geçersiz yanıt alındı."); }
        catch (JsonException) { throw new ApiException(0, "Sunucudan geçersiz yanıt alındı."); }
    }

    private async Task<HttpResponseMessage> SendResponseAsync(HttpMethod method, string path, object? body, CancellationToken ct, Guid? key = null, string accept = "application/json")
    {
        try
        {
            using var request = new HttpRequestMessage(method, path);
            request.SetBrowserRequestCredentials(BrowserRequestCredentials.SameOrigin);
            request.SetBrowserRequestCache(BrowserRequestCache.NoStore);
            request.Headers.Accept.ParseAdd(accept);
            if (key is { } id) request.Headers.Add("Idempotency-Key", id.ToString("D"));
            if (method != HttpMethod.Get)
            {
                // Fetch a fresh token after login/logout; tokens are bound to the current user.
                var csrf = await GetAsync<CsrfToken>("api/v1/auth/csrf", ct);
                request.Headers.Add("X-CSRF-TOKEN", csrf.RequestToken);
                request.Content = JsonContent.Create(body);
            }
            var response = await http.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
            {
                using (response)
                {
                    if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                        AccessDenied?.Invoke(response.StatusCode);
                    var message = response.StatusCode switch
                    {
                        HttpStatusCode.Unauthorized => "Oturumunuz sona erdi. Yeniden giriş yapın.",
                        HttpStatusCode.Forbidden => "Bu işlem için yetkiniz bulunmuyor. İşletmenizi yeniden seçin.",
                        HttpStatusCode.RequestEntityTooLarge => "Dosya veya önizleme çok büyük. Daha küçük bir CSV ile yeniden deneyin.",
                        HttpStatusCode.TooManyRequests => "Çok fazla deneme yaptınız. Bir dakika bekleyip tekrar deneyin.",
                        HttpStatusCode.Conflict => "Bu bilgilerle bir kayıt zaten bulunuyor veya kayıt değiştirildi.",
                        _ => "İşlem tamamlanamadı. Lütfen tekrar deneyin."
                    };
                    string? code = null;
                    if ((int)response.StatusCode is >= 400 and < 500)
                    {
                        try
                        {
                            var problem = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
                            if (problem.TryGetProperty("code", out var errorCode)) code = errorCode.GetString();
                            if (problem.TryGetProperty("errors", out _)) message = "Lütfen zorunlu alanları ve girdiğiniz değerleri kontrol edin.";
                            else if (problem.TryGetProperty("title", out var title) && title.GetString() is { } text &&
                                !text.StartsWith("Unauthorized", StringComparison.Ordinal) && !text.StartsWith("Forbidden", StringComparison.Ordinal) &&
                                !text.StartsWith("Bad Request", StringComparison.Ordinal) && !text.StartsWith("Not Found", StringComparison.Ordinal)) message = text;
                        }
                        catch (JsonException) { }
                    }
                    var status = response.StatusCode;
                    throw new ApiException(status, message, code);
                }
            }
            return response;
        }
        catch (HttpRequestException) { throw new ApiException(0, "Sunucuya ulaşılamadı. Bağlantınızı kontrol edip tekrar deneyin."); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new ApiException(0, "Sunucunun yanıtı zamanında alınamadı. İşlemin sonucunu kontrol edin."); }
        catch (JsonException) { throw new ApiException(0, "Sunucudan geçersiz yanıt alındı."); }
    }

    private sealed record CsrfToken(string RequestToken);
}
