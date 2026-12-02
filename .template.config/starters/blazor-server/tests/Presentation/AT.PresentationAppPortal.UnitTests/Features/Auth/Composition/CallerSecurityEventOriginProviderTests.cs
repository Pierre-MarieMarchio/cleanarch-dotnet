using System.Net;
using AppTemplate.Infrastructure.Auth.Features.SecurityEvents.Adapters.Providers;
using AppTemplate.PresentationAppPortal.Common.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace AppTemplate.PresentationAppPortal.UnitTests.Features.Auth.Composition;

public sealed class CallerSecurityEventOriginProviderTests
{
    [Fact]
    public void ASecurityEventInACircuit_NamesTheCircuitsOrigin_NotWhatTheHttpContextAccessorStillHolds()
    {
        using var host = new PresentationHost();
        using var circuit = host.Services.CreateScope();
        var origin = circuit.ServiceProvider.GetRequiredService<CallerOrigin>();
        origin.IpAddress = "203.0.113.7";
        origin.UserAgent = "Origin/1.0";
        var stale = new DefaultHttpContext();
        stale.Connection.RemoteIpAddress = IPAddress.Parse("172.30.0.5");
        stale.Request.Headers.UserAgent = "Stale/1.0";
        circuit.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext = stale;

        try
        {
            var provider = circuit.ServiceProvider.GetRequiredService<ISecurityEventOriginProvider>();

            provider.IpAddress.ShouldBe("203.0.113.7", "inside a circuit the accessor holds no request, or a stale one; the origin is the one the circuit was given.");
            provider.UserAgent.ShouldBe("Origin/1.0");
        }
        finally
        {
            circuit.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext = null;
        }
    }
}
