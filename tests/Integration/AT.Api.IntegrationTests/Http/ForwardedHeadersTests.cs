using System.Net;
using AppTemplate.Api.IntegrationTests.Infrastructure;
using AppTemplate.Presentation.Core.Http.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Shouldly;
using Xunit;

namespace AppTemplate.Api.IntegrationTests.Http;

public sealed class ForwardedHeadersTests(ApiFixture fixture) : IntegrationTestBase(fixture)
{
    private static readonly IPAddress _proxy = IPAddress.Parse("10.250.9.1");
    private static readonly IPAddress _caller = IPAddress.Parse("203.0.113.7");

    [Fact]
    public async Task BehindAKnownProxy_TheForwardedSchemeAndAddress_AreTheRequests()
    {
        using var host = HostBehind(_proxy);

        var context = await SendThroughAsync(host, _proxy);

        context.Request.IsHttps.ShouldBeTrue("the proxy terminated TLS and said so in X-Forwarded-Proto.");
        context.Connection.RemoteIpAddress.ShouldBe(_caller, "X-Forwarded-For names the caller the proxy saw.");
    }

    [Fact]
    public async Task FromAnAddressNotListed_TheForwardedHeaders_AreIgnored()
    {
        using var host = HostBehind(_proxy);
        var stranger = IPAddress.Parse("10.250.9.2");

        var context = await SendThroughAsync(host, stranger);

        context.Request.IsHttps.ShouldBeFalse("anyone can write X-Forwarded-Proto; only a listed proxy is believed.");
        context.Connection.RemoteIpAddress.ShouldBe(stranger);
    }

    private WebApplicationFactory<Program> HostBehind(IPAddress proxy) =>
        Fixture.Factory.WithWebHostBuilder(builder => builder
            .UseSetting($"{ReverseProxyOptions.SectionName}:{nameof(ReverseProxyOptions.Enabled)}", "true")
            .UseSetting($"{ReverseProxyOptions.SectionName}:{nameof(ReverseProxyOptions.KnownProxies)}:0", proxy.ToString()));

    private static Task<HttpContext> SendThroughAsync(WebApplicationFactory<Program> host, IPAddress from) =>
        host.Server.SendAsync(
            context =>
            {
                context.Request.Path = "/health";
                context.Request.Headers["X-Forwarded-Proto"] = "https";
                context.Request.Headers["X-Forwarded-For"] = _caller.ToString();
                context.Connection.RemoteIpAddress = from;
            },
            TestToken);
}
