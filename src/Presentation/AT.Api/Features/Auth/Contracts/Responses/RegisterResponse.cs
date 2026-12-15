using AppTemplate.Application.Core.Common.Redaction;

namespace AppTemplate.Api.Features.Auth.Contracts.Responses;

/// <summary>The one answer a well-formed registration gets, whatever the state of the address.</summary>
/// <param name="RegistrationId">
/// Identifies this registration for <c>POST /auth/register/verify</c> and
/// <c>POST /auth/register/resend</c>; only the client that started it holds it.
/// </param>
public sealed record RegisterResponse(string Status, string RegistrationId)
{
    public const string PendingStatus = "pending";

    public static RegisterResponse Pending(string registrationId) => new(PendingStatus, registrationId);

    public override string ToString() =>
        RedactedMembers.Describe(
            nameof(RegisterResponse),
            (nameof(Status), Status),
            (nameof(RegistrationId), RedactedMembers.Mark));
}
