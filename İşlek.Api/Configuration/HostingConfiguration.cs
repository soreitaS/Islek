using System.Net;
using Microsoft.AspNetCore.HttpOverrides;

namespace Islek.Api.Configuration;

public static class HostingConfiguration
{
    public static IServiceCollection AddIslekHosting(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<ForwardedHeadersOptions>(options => {
            if (!configuration.GetValue<bool>("Hosting:ForwardedHeaders:Enabled")) return;
            var proxies = configuration.GetSection("Hosting:ForwardedHeaders:KnownProxies").Get<string[]>() ?? [];
            if (proxies.Length == 0) throw new InvalidOperationException("HTTPS proxy kullanımı için Hosting:ForwardedHeaders:KnownProxies tanımlayın.");
            options.KnownProxies.Clear(); options.KnownIPNetworks.Clear();
            foreach (var value in proxies) {
                if (!IPAddress.TryParse(value, out var address)) throw new InvalidOperationException("KnownProxies yalnızca geçerli IP adresleri içerebilir.");
                options.KnownProxies.Add(address);
                if (address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork) options.KnownProxies.Add(address.MapToIPv6());
            }
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.ForwardLimit = 1;
        });
        services.AddHsts(options => { options.MaxAge = TimeSpan.FromDays(30); options.IncludeSubDomains = false; options.Preload = false; });
        return services;
    }
}
