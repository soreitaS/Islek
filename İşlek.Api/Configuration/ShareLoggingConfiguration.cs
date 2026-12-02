using Microsoft.Extensions.Logging;

namespace Islek.Api.Configuration;

internal static class ShareLoggingConfiguration
{
    private static readonly (string Category, LogLevel MinimumLevel)[] RequestDiagnostics =
    [
        // Hosting scopes retain the original request path even if middleware masks it later.
        ("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.None),
        ("Microsoft.AspNetCore.HttpLogging", LogLevel.None),
        ("Microsoft.AspNetCore.Server.Kestrel", LogLevel.Warning),
        ("Microsoft.AspNetCore.HttpsPolicy.HttpsRedirectionMiddleware", LogLevel.Warning),
        ("Microsoft.AspNetCore.Routing", LogLevel.Warning),
        ("Microsoft.AspNetCore.Mvc", LogLevel.Warning)
    ];

    public static void ProtectShareLogs(this IServiceCollection services) => services.PostConfigure<LoggerFilterOptions>(options =>
    {
        // Provider-specific overrides take precedence over generic rules.
        var providers = options.Rules.Select(rule => rule.ProviderName).Append(null).Distinct().ToArray();
        foreach (var (category, minimum) in RequestDiagnostics)
        {
            for (var i = options.Rules.Count - 1; i >= 0; i--)
            {
                var configured = options.Rules[i].CategoryName;
                if (configured?.StartsWith(category, StringComparison.OrdinalIgnoreCase) == true)
                    options.Rules.RemoveAt(i);
            }
            foreach (var provider in providers)
                options.Rules.Add(new LoggerFilterRule(provider, category, minimum, null));
        }
    });
}
