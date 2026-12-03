using AppTemplate.Application.Auth.Common.Policies;
using AppTemplate.Application.Auth.Features.Accounts.Ports.Accounts;
using AppTemplate.Application.Auth.Features.Accounts.Ports.ReAuthentication;
using AppTemplate.Application.Auth.Features.SecurityEvents.Ports.SecurityEventLog;
using AppTemplate.Application.Auth.Features.Sessions.Ports.CurrentSession;
using AppTemplate.Application.Auth.Features.TwoFactor.Ports.TwoFactor;
using NSubstitute;

namespace AppTemplate.Application.Auth.UnitTests.TestDoubles;

internal static class TheReAuthenticationPolicy
{
    public const string Password = "the password";

    public static ReAuthenticationPolicy OverAPasswordAccount(Guid userId, IAccountsService? accounts = null)
    {
        accounts ??= Substitute.For<IAccountsService>();
        accounts.FindProfileAsync(userId, Arg.Any<CancellationToken>())
            .Returns(new UserProfile(
                userId,
                "someone@example.com",
                EmailConfirmed: true,
                [],
                TheClock.DefaultInstant,
                TwoFactorEnabled: false,
                HasPassword: true));

        var reAuthentication = Substitute.For<IReAuthenticationService>();
        reAuthentication.VerifyPasswordAsync(userId, Password, Arg.Any<CancellationToken>())
            .Returns(ReAuthenticationStatus.Verified);

        return new ReAuthenticationPolicy(
            accounts,
            reAuthentication,
            Substitute.For<ITwoFactorService>(),
            Substitute.For<ISecurityEventLog>(),
            Substitute.For<ICurrentSession>(),
            TheClock.Start());
    }
}
