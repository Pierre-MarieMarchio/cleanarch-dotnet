using AppTemplate.Application.Core.Common.Redaction;

namespace AppTemplate.Application.Auth.Features.AccessKeys.UseCases.Commands.CreateAccessKey;

public sealed record CreateAccessKeyOutcome(
    Guid Id,
    string Name,
    string Prefix,
    IReadOnlyList<string> Scopes,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    string Key)
{
    public override string ToString() =>
        RedactedMembers.Describe(
            nameof(CreateAccessKeyOutcome),
            (nameof(Id), Id),
            (nameof(Name), Name),
            (nameof(Prefix), Prefix),
            (nameof(Scopes), Scopes),
            (nameof(CreatedAt), CreatedAt),
            (nameof(ExpiresAt), ExpiresAt),
            (nameof(Key), RedactedMembers.Mark));
}
