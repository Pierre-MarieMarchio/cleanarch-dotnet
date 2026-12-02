using System.Net;
using AppTemplate.Presentation.Core.Http.Security;
using AppTemplate.PresentationAppMcp.UnitTests.TestSupport;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Shouldly;
using Xunit;

namespace AppTemplate.PresentationAppMcp.UnitTests;

public sealed class ForwardedHeadersTests
{
    private static readonly IPAddress _proxy = IPAddress.Parse("172.30.0.5");
    private static readonly IPAddress _caller = IPAddress.Parse("203.0.113.7");

    [Fact]
    public async Task BehindAKnownProxy_TheForwardedSchemeAndAddress_AreTheRequests()
    {
        await using var host = new McpHost();
        await using var proxied = Behind(host, _proxy);

        var context = await SendFromAsync(proxied, _proxy);

        context.Request.IsHttps.ShouldBeTrue("the proxy terminated TLS and said so in X-Forwarded-Proto.");
        context.Connection.RemoteIpAddress.ShouldBe(_caller, "X-Forwarded-For names the caller the proxy saw.");
    }

    [Fact]
    public async Task FromAnAddressNotListed_TheForwardedHeaders_AreIgnored()
    {
        await using var host = new McpHost();
        await using var proxied = Behind(host, _proxy);
        var stranger = IPAddress.Parse("172.30.0.6");

        var context = await SendFromAsync(proxied, stranger);

        context.Request.IsHttps.ShouldBeFalse("anyone can write X-Forwarded-Proto; only a listed proxy is believed.");
        context.Connection.RemoteIpAddress.ShouldBe(stranger);
    }

    private static WebApplicationFactory<Program> Behind(WebApplicationFactory<Program> host, IPAddress proxy) =>
        host.WithWebHostBuilder(builder => builder
            .UseSetting($"{ReverseProxyOptions.SectionName}:{nameof(ReverseProxyOptions.Enabled)}", "true")
            .UseSetting($"{ReverseProxyOptions.SectionName}:{nameof(ReverseProxyOptions.KnownProxies)}:0", proxy.ToString()));

    private static Task<HttpContext> SendFromAsync(WebApplicationFactory<Program> host, IPAddress from) =>
        host.Server.SendAsync(
            context =>
            {
                context.Request.Path = "/health";
                context.Request.Headers["X-Forwarded-Proto"] = "https";
                context.Request.Headers["X-Forwarded-For"] = _caller.ToString();
                context.Connection.RemoteIpAddress = from;
            },
            TestContext.Current.CancellationToken);
}
