namespace AppTemplate.Application.Auth.Features.Accounts.Ports.UnconfirmedAccounts;

public interface IUnconfirmedAccounts
{
    Task<IReadOnlyList<Guid>> ListAsync(CancellationToken cancellationToken = default);

    Task<bool> DeleteAsync(Guid userId, CancellationToken cancellationToken = default);
}
