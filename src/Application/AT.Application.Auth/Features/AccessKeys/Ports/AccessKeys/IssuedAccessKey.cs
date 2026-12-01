using System.Text;
using AppTemplate.Application.Core.Common.Redaction;

namespace AppTemplate.Application.Auth.Features.AccessKeys.Ports.AccessKeys;

public sealed record IssuedAccessKey(Guid Id, string Key, string Prefix, DateTimeOffset CreatedAt)
{
    private bool PrintMembers(StringBuilder builder) =>
        RedactedMembers.Print(
            builder,
            (nameof(Id), Id),
            (nameof(Key), RedactedMembers.Mark),
            (nameof(Prefix), Prefix),
            (nameof(CreatedAt), CreatedAt));
}
