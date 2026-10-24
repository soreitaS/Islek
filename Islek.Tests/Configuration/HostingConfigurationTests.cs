using System.Net;
using Islek.Api.Configuration;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace Islek.Tests.Configuration;

public sealed class HostingConfigurationTests
{
    private static ServiceProvider Services(bool enabled = true, params string[] proxies)
    {
        var values = new Dictionary<string, string?> { ["Hosting:ForwardedHeaders:Enabled"] = enabled.ToString() };
        for (var i = 0; i < proxies.Length; i++) values[$"Hosting:ForwardedHeaders:KnownProxies:{i}"] = proxies[i];
        return new ServiceCollection().AddLogging().AddIslekHosting(new ConfigurationBuilder().AddInMemoryCollection(values).Build()).BuildServiceProvider();
    }
    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("::ffff:127.0.0.1")]
    [InlineData("::1")]
    public async Task Trusted_proxy_supplies_https_and_client_ip_before_hsts(string remote)
    {
        using var services = Services(true, "127.0.0.1", "::1");
        var app = new ApplicationBuilder(services); app.UseForwardedHeaders(); app.UseHsts();
        app.Run(context => { Assert.Equal("https", context.Request.Scheme); Assert.Equal("203.0.113.42", context.Connection.RemoteIpAddress!.ToString()); Assert.Equal("app.example.test", context.Request.Host.Host); return Task.CompletedTask; });
        var ctx = Context(services, remote); await app.Build()(ctx);
        Assert.Contains("max-age=2592000", ctx.Response.Headers["Strict-Transport-Security"].ToString());
    }
    [Fact]
    public async Task Unknown_proxy_cannot_spoof_scheme_or_ip()
    {
        using var services = Services(true, "127.0.0.1");
        var app = new ApplicationBuilder(services); app.UseForwardedHeaders(); app.UseHsts();
        app.Run(context => { Assert.Equal("http", context.Request.Scheme); Assert.Equal("198.51.100.10", context.Connection.RemoteIpAddress!.ToString()); return Task.CompletedTask; });
        var ctx = Context(services, "198.51.100.10"); await app.Build()(ctx); Assert.False(ctx.Response.Headers.ContainsKey("Strict-Transport-Security"));
    }
    [Fact]
    public async Task Disabled_forwarding_ignores_headers_even_from_loopback()
    {
        using var services = Services(false); var app = new ApplicationBuilder(services); app.UseForwardedHeaders();
        app.Run(context => { Assert.Equal("http", context.Request.Scheme); Assert.Equal(IPAddress.Loopback, context.Connection.RemoteIpAddress); return Task.CompletedTask; });
        await app.Build()(Context(services, "127.0.0.1"));
    }
    [Fact]
    public void Enabled_forwarding_requires_explicit_valid_proxy_addresses()
    {
        using var empty = Services();
        Assert.Throws<InvalidOperationException>(() => empty.GetRequiredService<IOptions<ForwardedHeadersOptions>>().Value);
        using var invalid = Services(true, "0.0.0.0/0");
        Assert.Throws<InvalidOperationException>(() => invalid.GetRequiredService<IOptions<ForwardedHeadersOptions>>().Value);
    }
    private static DefaultHttpContext Context(IServiceProvider services, string remote)
    {
        var ctx = new DefaultHttpContext { RequestServices = services };
        ctx.Request.Scheme = "http"; ctx.Request.Host = new HostString("app.example.test");
        ctx.Connection.RemoteIpAddress = IPAddress.Parse(remote);
        ctx.Request.Headers["X-Forwarded-Proto"] = "https";
        ctx.Request.Headers["X-Forwarded-For"] = "203.0.113.42";
        ctx.Request.Headers["X-Forwarded-Host"] = "attacker.example.test";
        return ctx;
    }
}
