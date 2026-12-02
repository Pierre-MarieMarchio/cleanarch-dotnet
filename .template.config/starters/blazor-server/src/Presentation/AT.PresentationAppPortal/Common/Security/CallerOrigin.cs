using Microsoft.AspNetCore.Components;

namespace AppTemplate.PresentationAppPortal.Common.Security;

public sealed class CallerOrigin
{
    [PersistentState]
    public string? IpAddress { get; set; }

    [PersistentState]
    public string? UserAgent { get; set; }

    internal void CaptureFrom(HttpContext context)
    {
        IpAddress = context.Connection.RemoteIpAddress?.ToString();
        UserAgent = context.Request.Headers.UserAgent.ToString() is { Length: > 0 } userAgent ? userAgent : null;
    }

    internal void FlowTo(CallerOrigin child)
    {
        child.IpAddress = IpAddress;
        child.UserAgent = UserAgent;
    }
}
