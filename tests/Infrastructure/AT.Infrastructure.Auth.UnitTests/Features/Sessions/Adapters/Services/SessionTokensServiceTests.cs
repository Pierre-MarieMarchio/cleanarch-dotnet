using AppTemplate.Application.Auth.Features.Accounts.Ports.Accounts;
using AppTemplate.Application.Auth.Features.Sessions.Ports.AccessTokens;
using AppTemplate.Application.Auth.Features.Sessions.Ports.SessionTokens;
using AppTemplate.Infrastructure.Auth.Common.Contexts;
using AppTemplate.Infrastructure.Auth.Common.Identity;
using AppTemplate.Infrastructure.Auth.Features.Sessions.Access.Tables;
using AppTemplate.Infrastructure.Auth.Features.Sessions.Adapters.Services;
using AppTemplate.Infrastructure.Auth.Features.Sessions.Configuration.Options;
using AppTemplate.Infrastructure.Auth.UnitTests.Fixtures;
using AppTemplate.Infrastructure.Core.Common.Contexts;
using AppTemplate.Infrastructure.Core.Common.Saving;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Auth.UnitTests.Features.Sessions.Adapters.Services;

public sealed class SessionTokensServiceTests
{
    private static readonly AccountIdentity _account = new(Guid.CreateVersion7(), "someone@example.com", TwoFactorEnabled: false);

    private readonly IRefreshTokenTable _table = Substitute.For<IRefreshTokenTable>();
    private readonly IRefreshTokenFamilyTable _families = Substitute.For<IRefreshTokenFamilyTable>();
    private readonly IContextUnitOfWork<AuthDbContext> _unitOfWork = Substitute.For<IContextUnitOfWork<AuthDbContext>>();
    private readonly FakeTimeProvider _clock = TheClock.Start();

    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AHostThatIssuesNoSession_RefusesToStartOne_BeforeStagingAnything()
    {
        await Should.ThrowAsync<NotSupportedException>(
            () => CreateService(new NoSessionAccessTokenIssuer()).StartSessionAsync(_account, SessionClient.Unknown, TestToken));

        _families.ReceivedCalls().ShouldBeEmpty("a family written before the refusal is a session GET /sessions would list");
        _table.ReceivedCalls().ShouldBeEmpty();
        _unitOfWork.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task TheFirstAccessToken_AndTheSession_ShareTheirIdAndSignInInstant()
    {
        Guid tokenSession = Guid.Empty;
        DateTimeOffset tokenSignedInAt = default;
        var issuer = Substitute.For<IFirstAccessTokenIssuer>();
        issuer.IssueFirstAsync(
                _account.UserId,
                Arg.Do<Guid>(sessionId => tokenSession = sessionId),
                Arg.Do<DateTimeOffset>(signedInAt => tokenSignedInAt = signedInAt),
                Arg.Any<CancellationToken>())
            .Returns(new IssuedAccessToken("an-access-token", _clock.GetUtcNow().AddMinutes(5)));

        await CreateService(issuer).StartSessionAsync(_account, SessionClient.Unknown, TestToken);

        tokenSignedInAt.ShouldBe(_clock.GetUtcNow());
        _families.Received(1).Start(tokenSession, _account.UserId, tokenSignedInAt, Arg.Any<string?>());
        _table.Received(1).Add(_account.UserId, tokenSession, Arg.Any<string>(), tokenSignedInAt, Arg.Any<DateTimeOffset>());
    }

    private SessionTokensService CreateService(IFirstAccessTokenIssuer accessTokens)
    {
        var options = Options.Create(new RefreshTokenOptions());
        var context = new AuthDbContext(new DbContextOptionsBuilder<AuthDbContext>().UseDatabase(DatabaseFaults.UnreachableConnectionString).Options);

        return new SessionTokensService(
            new RefreshTokenIssuer(
                _table,
                _families,
                accessTokens,
                new SignInLanguageService(Substitute.For<IAppUserDirectory>(), new FixedLanguage("en")),
                _unitOfWork,
                _clock,
                options),
            new RefreshTokenRotationService(_table, _families, _unitOfWork, context, _clock, options));
    }
}
