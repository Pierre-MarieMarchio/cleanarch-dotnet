using System.Text;
using AppTemplate.Application.Core.Common.Redaction;

namespace AppTemplate.Application.Auth.Features.Sessions.Ports.SessionTokens;

public sealed record IssuedRefreshToken(string Value, DateTimeOffset ExpiresAt, Guid SessionId)
{
    private bool PrintMembers(StringBuilder builder) =>
        RedactedMembers.Print(
            builder,
            (nameof(Value), RedactedMembers.Mark),
            (nameof(ExpiresAt), ExpiresAt),
            (nameof(SessionId), SessionId));
}
