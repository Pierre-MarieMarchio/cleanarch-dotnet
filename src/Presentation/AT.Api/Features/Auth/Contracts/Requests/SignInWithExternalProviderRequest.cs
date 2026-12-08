using AppTemplate.Application.Core.Common.Redaction;

namespace AppTemplate.Api.Features.Auth.Contracts.Requests;

/// <summary>
/// What the client sends after running the provider's authorisation-code-with-PKCE flow itself.
/// </summary>
/// <param name="Provider">The provider's name as the operator wrote it in configuration.</param>
/// <param name="IdToken">The OpenID Connect <c>id_token</c> the provider issued to the client.</param>
/// <param name="Nonce">The value whose SHA-256, in lowercase hex, the client gave the provider as <c>nonce</c>; null only for a provider whose <c>RequireNonce</c> is false.</param>
public sealed record SignInWithExternalProviderRequest(string Provider, string IdToken, string? Nonce)
{
    public override string ToString() =>
        RedactedMembers.Describe(
            nameof(SignInWithExternalProviderRequest),
            (nameof(Provider), Provider),
            (nameof(IdToken), RedactedMembers.Mark),
            (nameof(Nonce), RedactedMembers.Mark));
}
