namespace AppTemplate.Application.Auth.Features.AccessKeys.Ports.AccessKeyGrants;

public interface IAccessKeyGrants
{
    Task<AccessKeyGrant?> FindAsync(string key, CancellationToken cancellationToken = default);

    Task RecordUseAsync(Guid accessKeyId, DateTimeOffset usedAt, CancellationToken cancellationToken = default);
}
