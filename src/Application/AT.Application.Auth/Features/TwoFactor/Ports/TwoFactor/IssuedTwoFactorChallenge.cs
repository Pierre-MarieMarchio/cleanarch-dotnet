using System.Text;
using AppTemplate.Application.Core.Common.Redaction;

namespace AppTemplate.Application.Auth.Features.TwoFactor.Ports.TwoFactor;

public sealed record IssuedTwoFactorChallenge(string ChallengeToken, DateTimeOffset ExpiresAt)
{
    private bool PrintMembers(StringBuilder builder) =>
        RedactedMembers.Print(
            builder,
            (nameof(ChallengeToken), RedactedMembers.Mark),
            (nameof(ExpiresAt), ExpiresAt));
}
