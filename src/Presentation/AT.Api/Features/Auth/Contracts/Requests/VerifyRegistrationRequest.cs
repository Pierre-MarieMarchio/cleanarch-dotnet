using AppTemplate.Application.Core.Common.Redaction;

namespace AppTemplate.Api.Features.Auth.Contracts.Requests;

/// <summary>
/// The identifier <c>POST /auth/register</c> answered and the code mailed to the address, sent in the
/// body so neither reaches a log or a URL.
/// </summary>
public sealed record VerifyRegistrationRequest(string RegistrationId, string Code)
{
    public override string ToString() =>
        RedactedMembers.Describe(
            nameof(VerifyRegistrationRequest),
            (nameof(RegistrationId), RedactedMembers.Mark),
            (nameof(Code), RedactedMembers.Mark));
}
