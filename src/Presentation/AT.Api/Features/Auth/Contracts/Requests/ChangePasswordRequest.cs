using System.Text;
using AppTemplate.Application.Core.Common.Redaction;

namespace AppTemplate.Api.Features.Auth.Contracts.Requests;

/// <summary>Carries no identity: the account is the authenticated caller's own.</summary>
public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword)
{
    private bool PrintMembers(StringBuilder builder) =>
        RedactedMembers.Print(
            builder,
            (nameof(CurrentPassword), RedactedMembers.Mark),
            (nameof(NewPassword), RedactedMembers.Mark));
}
