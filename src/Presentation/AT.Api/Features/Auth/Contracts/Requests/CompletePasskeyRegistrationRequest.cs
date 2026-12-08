using AppTemplate.Application.Core.Common.Redaction;

namespace AppTemplate.Api.Features.Auth.Contracts.Requests;

/// <summary>
/// The created credential, the state its options came with, an optional label and the proof of a
/// recent sign-in.
/// </summary>
/// <param name="Credential">The JSON-serialised result of <c>navigator.credentials.create()</c>.</param>
/// <param name="RegistrationState">The opaque state string the registration options returned.</param>
/// <param name="Name">An optional label for the credential, shown in the passkey list.</param>
/// <param name="CurrentPassword">The account's password, when it has one.</param>
/// <param name="TwoFactorCode">A two-factor or recovery code, when the account has armed the second factor.</param>
public sealed record CompletePasskeyRegistrationRequest(
    string Credential,
    string RegistrationState,
    string? Name,
    string? CurrentPassword,
    string? TwoFactorCode)
{
    public override string ToString() =>
        RedactedMembers.Describe(
            nameof(CompletePasskeyRegistrationRequest),
            (nameof(Credential), Credential),
            (nameof(RegistrationState), RegistrationState),
            (nameof(Name), Name),
            (nameof(CurrentPassword), RedactedMembers.Mark),
            (nameof(TwoFactorCode), RedactedMembers.Mark));
}
