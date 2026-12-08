using AppTemplate.Application.Core.Common.Redaction;

namespace AppTemplate.Application.Auth.Features.TwoFactor.Ports.TwoFactor;

public sealed record IssuedTwoFactorChallenge(string ChallengeToken, DateTimeOffset ExpiresAt)
{
    public override string ToString() =>
        RedactedMembers.Describe(
            nameof(IssuedTwoFactorChallenge),
            (nameof(ChallengeToken), RedactedMembers.Mark),
            (nameof(ExpiresAt), ExpiresAt));
}
