using AppTemplate.Application.Auth.Features.Sessions.Ports.Sessions;

namespace AppTemplate.Infrastructure.Auth.Features.Sessions.Access.Tables;

public interface IRefreshTokenFamilyTable
{
    void Start(Guid familyId, Guid userId, DateTimeOffset createdAt, string? userAgent);

    Task<DateTimeOffset?> FindCreatedAtAsync(Guid userId, Guid familyId, CancellationToken cancellationToken = default);

    Task<bool> IsLiveAsync(Guid userId, Guid familyId, CancellationToken cancellationToken = default);

    Task MarkUsedAsync(Guid familyId, string? userAgent, DateTimeOffset now, CancellationToken cancellationToken = default);

    Task<bool> EndAsync(
        Guid userId,
        Guid familyId,
        DateTimeOffset revokedAt,
        CancellationToken cancellationToken = default);

    Task RevokeAllForUserAsync(
        Guid userId,
        Guid? exceptFamilyId,
        DateTimeOffset revokedAt,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ActiveSession>> ListLiveAsync(Guid userId, DateTimeOffset asOf, CancellationToken cancellationToken = default);

    Task<int> PurgeChildlessAsync(CancellationToken cancellationToken = default);
}
