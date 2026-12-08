using AppTemplate.Application.Core.Common.Redaction;

namespace AppTemplate.Application.Auth.Features.Sessions.Ports.SessionTokens;

public sealed record IssuedRefreshToken(string Value, DateTimeOffset ExpiresAt, Guid SessionId)
{
    public override string ToString() =>
        RedactedMembers.Describe(
            nameof(IssuedRefreshToken),
            (nameof(Value), RedactedMembers.Mark),
            (nameof(ExpiresAt), ExpiresAt),
            (nameof(SessionId), SessionId));
}
