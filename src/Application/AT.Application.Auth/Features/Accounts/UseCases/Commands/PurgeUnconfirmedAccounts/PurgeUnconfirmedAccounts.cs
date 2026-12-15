using AppTemplate.Application.Auth.Common.Policies;
using AppTemplate.Application.Auth.Features.Accounts.Ports.UnconfirmedAccounts;
using AppTemplate.Application.Core.Common.Results;
using Mediator;

namespace AppTemplate.Application.Auth.Features.Accounts.UseCases.Commands.PurgeUnconfirmedAccounts;

public sealed record PurgeUnconfirmedAccountsCommand : ICommand<Result<int>>;

public sealed class PurgeUnconfirmedAccountsCommandHandler(
    IUnconfirmedAccounts unconfirmedAccounts,
    AccountDeletionPolicy deletion) : ICommandHandler<PurgeUnconfirmedAccountsCommand, Result<int>>
{
    public async ValueTask<Result<int>> Handle(PurgeUnconfirmedAccountsCommand command, CancellationToken cancellationToken)
    {
        int deleted = 0;

        foreach (var userId in await unconfirmedAccounts.ListAsync(cancellationToken))
        {
            if (!await unconfirmedAccounts.DeleteAsync(userId, cancellationToken))
            {
                continue;
            }

            await deletion.AnnounceAsync(userId, cancellationToken);

            deleted++;
        }

        return deleted;
    }
}
