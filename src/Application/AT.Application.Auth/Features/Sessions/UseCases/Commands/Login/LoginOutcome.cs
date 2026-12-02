using System.Text;
using System.Text.Json.Serialization;
using AppTemplate.Application.Core.Common.Redaction;

namespace AppTemplate.Application.Auth.Features.Sessions.UseCases.Commands.Login;

[JsonPolymorphic(TypeDiscriminatorPropertyName = "status")]
[JsonDerivedType(typeof(Authenticated), "authenticated")]
[JsonDerivedType(typeof(TwoFactorRequired), "twoFactorRequired")]
public abstract record LoginOutcome
{
    private LoginOutcome()
    {
    }

    public sealed record Authenticated(
        Guid UserId,
        string Email,
        string AccessToken,
        DateTimeOffset AccessTokenExpiresAt,
        string RefreshToken,
        DateTimeOffset RefreshTokenExpiresAt) : LoginOutcome
    {
        protected override bool PrintMembers(StringBuilder builder) =>
            RedactedMembers.Print(
                builder,
                (nameof(UserId), UserId),
                (nameof(Email), Email),
                (nameof(AccessToken), RedactedMembers.Mark),
                (nameof(AccessTokenExpiresAt), AccessTokenExpiresAt),
                (nameof(RefreshToken), RedactedMembers.Mark),
                (nameof(RefreshTokenExpiresAt), RefreshTokenExpiresAt));
    }

    public sealed record TwoFactorRequired(string ChallengeToken) : LoginOutcome
    {
        protected override bool PrintMembers(StringBuilder builder) =>
            RedactedMembers.Print(
                builder,
                (nameof(ChallengeToken), RedactedMembers.Mark));
    }
}
