using AppTemplate.Api.Features.Auth.Composition;
using AppTemplate.Application.Auth.Features.Sessions.Ports.CurrentSession;
using Shouldly;
using Xunit;

namespace AppTemplate.Api.UnitTests.Features.Auth.Composition;

public sealed class NoCallerCurrentSessionTests
{
    private readonly NoCallerCurrentSession _sut = new();

    [Fact]
    public void SessionId_Throws_RatherThanReturningNull()
    {
        var exception = Should.Throw<NotSupportedException>(() => _sut.SessionId);

        exception.Message.ShouldContain($"{nameof(ICurrentSession)}.{nameof(ICurrentSession.SessionId)}");
    }

    [Fact]
    public void AuthenticatedAt_Throws_RatherThanReturningNull()
    {
        var exception = Should.Throw<NotSupportedException>(() => _sut.AuthenticatedAt);

        exception.Message.ShouldContain($"{nameof(ICurrentSession)}.{nameof(ICurrentSession.AuthenticatedAt)}");
    }
}
