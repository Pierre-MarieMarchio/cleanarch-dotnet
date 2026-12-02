using System.Text;
using AppTemplate.Application.Core.Common.Redaction;

namespace AppTemplate.Api.Features.Auth.Contracts.Requests;

public sealed record RefreshAccessTokenRequest(string RefreshToken)
{
    private bool PrintMembers(StringBuilder builder) =>
        RedactedMembers.Print(
            builder,
            (nameof(RefreshToken), RedactedMembers.Mark));
}
