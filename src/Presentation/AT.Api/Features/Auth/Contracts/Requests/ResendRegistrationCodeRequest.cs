using AppTemplate.Application.Core.Common.Redaction;

namespace AppTemplate.Api.Features.Auth.Contracts.Requests;

/// <summary>The identifier <c>POST /auth/register</c> answered, for a fresh code.</summary>
public sealed record ResendRegistrationCodeRequest(string RegistrationId)
{
    public override string ToString() =>
        RedactedMembers.Describe(
            nameof(ResendRegistrationCodeRequest),
            (nameof(RegistrationId), RedactedMembers.Mark));
}
