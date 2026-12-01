using System.Text;
using AppTemplate.Application.Core.Common.Redaction;

namespace AppTemplate.Api.Features.Auth.Contracts.Requests;

/// <param name="Code">Either the authenticator app's current six digits or one of the recovery codes.</param>
public sealed record VerifyTwoFactorRequest(string ChallengeToken, string Code)
{
    private bool PrintMembers(StringBuilder builder) =>
        RedactedMembers.Print(
            builder,
            (nameof(ChallengeToken), RedactedMembers.Mark),
            (nameof(Code), RedactedMembers.Mark));
}
