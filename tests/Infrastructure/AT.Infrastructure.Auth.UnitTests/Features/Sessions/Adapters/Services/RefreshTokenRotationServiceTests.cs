using AppTemplate.Application.Auth.Features.Sessions.Ports.SessionTokens;
using AppTemplate.Infrastructure.Auth.Common.Contexts;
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

public sealed class RefreshTokenRotationServiceTests
{
    private const string _presented = "a-presented-refresh-token";

    private static readonly Guid _userId = Guid.CreateVersion7();

    private static readonly Guid _sessionId = Guid.CreateVersion7();

    private readonly IRefreshTokenTable _table = Substitute.For<IRefreshTokenTable>();
    private readonly IRefreshTokenFamilyTable _families = Substitute.For<IRefreshTokenFamilyTable>();
    private readonly IContextUnitOfWork<AuthDbContext> _unitOfWork = Substitute.For<IContextUnitOfWork<AuthDbContext>>();
    private readonly FakeTimeProvider _clock = TheClock.Start();

    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ASessionPastItsMaximumLifetime_IsRejectedBeforeAnythingIsWritten()
    {
        var options = new RefreshTokenOptions { LifetimeInDays = 7, MaximumSessionLifetimeInDays = 10 };
        GrantLiveFor(TimeSpan.FromDays(3));
        _families.FindCreatedAtAsync(_userId, _sessionId, Arg.Any<CancellationToken>())
            .Returns(_clock.GetUtcNow().AddDays(-10));

        var rotation = await CreateService(options).RotateAsync(_presented, SessionClient.Unknown, TestToken);

        rotation.ShouldBe(RefreshTokenRotation.Rejected);
        CalledMethods(_table).ShouldBe([nameof(IRefreshTokenTable.FindAsync)]);
        CalledMethods(_families).ShouldBe(
            [nameof(IRefreshTokenFamilyTable.FindCreatedAtAsync)],
            "an ended session is refused as an expired grant is: no session is revoked, as a replay would.");
        _unitOfWork.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task ASessionWhoseFamilyIsGone_IsRejectedWhenABoundIsSet()
    {
        var options = new RefreshTokenOptions { LifetimeInDays = 7, MaximumSessionLifetimeInDays = 10 };
        GrantLiveFor(TimeSpan.FromDays(3));
        _families.FindCreatedAtAsync(_userId, _sessionId, Arg.Any<CancellationToken>())
            .Returns((DateTimeOffset?)null);

        var rotation = await CreateService(options).RotateAsync(_presented, SessionClient.Unknown, TestToken);

        rotation.ShouldBe(RefreshTokenRotation.Rejected);
        CalledMethods(_table).ShouldBe([nameof(IRefreshTokenTable.FindAsync)]);
    }

    private static string[] CalledMethods(object substitute) =>
        [.. substitute.ReceivedCalls().Select(call => call.GetMethodInfo().Name)];

    private void GrantLiveFor(TimeSpan remaining) =>
        _table.FindAsync(RefreshTokenIssuer.ComputeHash(_presented), Arg.Any<CancellationToken>())
            .Returns(new RefreshTokenGrant(_userId, _sessionId, _clock.GetUtcNow().Add(remaining), RevokedAt: null, FamilyRevokedAt: null));

    private RefreshTokenRotationService CreateService(RefreshTokenOptions options)
    {
        var context = new AuthDbContext(new DbContextOptionsBuilder<AuthDbContext>().UseDatabase(DatabaseFaults.UnreachableConnectionString).Options);

        return new RefreshTokenRotationService(_table, _families, _unitOfWork, context, _clock, Options.Create(options));
    }
}
