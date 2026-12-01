using AppTemplate.Application.Auth.Features.Sessions.Ports.CurrentSession;
using AppTemplate.Application.Auth.Features.Sessions.Ports.SessionTokens;

namespace AppTemplate.Worker.Features.Auth.Composition;

internal sealed class NoCallerCurrentSession : ICurrentSession
{
    public Guid? SessionId => throw NoSession(nameof(SessionId));

    public DateTimeOffset? AuthenticatedAt => throw NoSession(nameof(AuthenticatedAt));

    public SessionClient Client => SessionClient.Unknown;

    private static NotSupportedException NoSession(string member) => new(
        "This host has no current session: it runs with no request and no principal. A use case " +
        $"that reads {nameof(ICurrentSession)}.{member} cannot run unmodified from here.");
}
