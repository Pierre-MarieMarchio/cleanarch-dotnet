using System.Net;
using AppTemplate.Presentation.Core.Http.Security;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Shouldly;
using Xunit;

namespace AppTemplate.PresentationAppPortal.UnitTests.Features.ExternalIdentity.Composition;

public sealed class ExternalSignInCompositionTests
{
    private const string _provider = "https://idp.example.com/realms/app";

    private static readonly IPAddress _proxy = IPAddress.Parse("172.30.0.5");

    [Fact]
    public async Task ASignInBehindATlsTerminatingProxy_SendsTheProviderBackToAnHttpsAddress()
    {
        await using var host = new PresentationHost(configure: services => services.PostConfigure<OpenIdConnectOptions>(
            OpenIdConnectDefaults.AuthenticationScheme,
            options => options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(
                new OpenIdConnectConfiguration
                {
                    Issuer = _provider,
                    AuthorizationEndpoint = $"{_provider}/authorize",
                    TokenEndpoint = $"{_provider}/token",
                })));
        await using var proxied = host.WithWebHostBuilder(builder => builder
            .UseSetting($"{ReverseProxyOptions.SectionName}:{nameof(ReverseProxyOptions.Enabled)}", "true")
            .UseSetting($"{ReverseProxyOptions.SectionName}:{nameof(ReverseProxyOptions.KnownProxies)}:0", _proxy.ToString()));

        var context = await proxied.Server.SendAsync(
            request =>
            {
                request.Request.Path = "/account/sign-in";
                request.Request.Headers["X-Forwarded-Proto"] = "https";
                request.Request.Headers["X-Forwarded-For"] = "203.0.113.7";
                request.Connection.RemoteIpAddress = _proxy;
            },
            TestContext.Current.CancellationToken);

        context.Response.StatusCode.ShouldBe((int)HttpStatusCode.Redirect);
        var challenge = new Uri(context.Response.Headers.Location.ToString());
        challenge.GetLeftPart(UriPartial.Path).ShouldBe($"{_provider}/authorize");
        Uri.UnescapeDataString(challenge.Query).ShouldContain(
            "redirect_uri=https://localhost/signin-oidc",
            Case.Sensitive,
            "The provider sends the browser back to the redirect URI the portal names, which has to be the https address the browser reached through the proxy.");
    }
}
