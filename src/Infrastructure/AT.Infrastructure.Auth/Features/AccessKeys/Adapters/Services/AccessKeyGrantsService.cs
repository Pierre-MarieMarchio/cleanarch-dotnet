using AppTemplate.Application.Auth.Features.AccessKeys.Model.Policies;
using AppTemplate.Application.Auth.Features.AccessKeys.Ports.AccessKeyGrants;
using AppTemplate.Infrastructure.Auth.Features.AccessKeys.Access.Tables;

namespace AppTemplate.Infrastructure.Auth.Features.AccessKeys.Adapters.Services;

internal sealed class AccessKeyGrantsService(IAccessKeyTable table) : IAccessKeyGrants
{
    public async Task<AccessKeyGrant?> FindAsync(string key, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        return await table.FindAsync(AccessKeysService.ComputeHash(key), cancellationToken);
    }

    public async Task RecordUseAsync(
        Guid accessKeyId,
        DateTimeOffset usedAt,
        CancellationToken cancellationToken = default) =>
        await table.MarkUsedAsync(
            accessKeyId,
            usedAt,
            usedAt - AccessKeyPolicy.LastUseResolution,
            cancellationToken);
}
