using System.Text.Json.Serialization;
using AppTemplate.Application.Core.Common.Redaction;

namespace AppTemplate.Application.Auth.Features.ExternalLogins.UseCases.Commands.SignInWithExternalProvider;

[JsonPolymorphic(TypeDiscriminatorPropertyName = "status")]
[JsonDerivedType(typeof(Authenticated), "authenticated")]
[JsonDerivedType(typeof(TwoFactorRequired), "twoFactorRequired")]
public abstract record SignInWithExternalProviderOutcome
{
    private SignInWithExternalProviderOutcome()
    {
    }

    public sealed record Authenticated(
        Guid UserId,
        string Email,
        string AccessToken,
        DateTimeOffset AccessTokenExpiresAt,
        string RefreshToken,
        DateTimeOffset RefreshTokenExpiresAt,
        bool AccountCreated) : SignInWithExternalProviderOutcome
    {
        public override string ToString() =>
            RedactedMembers.Describe(
                nameof(Authenticated),
                (nameof(UserId), UserId),
                (nameof(Email), Email),
                (nameof(AccessToken), RedactedMembers.Mark),
                (nameof(AccessTokenExpiresAt), AccessTokenExpiresAt),
                (nameof(RefreshToken), RedactedMembers.Mark),
                (nameof(RefreshTokenExpiresAt), RefreshTokenExpiresAt),
                (nameof(AccountCreated), AccountCreated));
    }

    public sealed record TwoFactorRequired(string ChallengeToken) : SignInWithExternalProviderOutcome
    {
        public override string ToString() =>
            RedactedMembers.Describe(
                nameof(TwoFactorRequired),
                (nameof(ChallengeToken), RedactedMembers.Mark));
    }
}
