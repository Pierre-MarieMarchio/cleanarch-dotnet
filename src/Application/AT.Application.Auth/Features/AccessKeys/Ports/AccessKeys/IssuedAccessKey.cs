using AppTemplate.Application.Core.Common.Redaction;

namespace AppTemplate.Application.Auth.Features.AccessKeys.Ports.AccessKeys;

public sealed record IssuedAccessKey(Guid Id, string Key, string Prefix, DateTimeOffset CreatedAt)
{
    public override string ToString() =>
        RedactedMembers.Describe(
            nameof(IssuedAccessKey),
            (nameof(Id), Id),
            (nameof(Key), RedactedMembers.Mark),
            (nameof(Prefix), Prefix),
            (nameof(CreatedAt), CreatedAt));
}
