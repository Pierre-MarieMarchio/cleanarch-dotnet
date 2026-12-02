using AppTemplate.Infrastructure.Auth.Features.SecurityEvents.Adapters.Providers;
using AppTemplate.PresentationAppPortal.Common.Security;

namespace AppTemplate.PresentationAppPortal.Features.Auth.Composition;

internal sealed class CallerSecurityEventOriginProvider(CallerOrigin origin) : ISecurityEventOriginProvider
{
    public string? IpAddress => origin.IpAddress;

    public string? UserAgent => origin.UserAgent;
}
