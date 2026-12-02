using System.Text;
using AppTemplate.Application.Auth.Features.AccessKeys.Model.Errors;
using AppTemplate.Application.Auth.Features.AccessKeys.Model.Policies;
using AppTemplate.Application.Auth.Features.AccessKeys.Ports.AccessKeyGrants;
using AppTemplate.Application.Auth.Features.Accounts.Ports.Accounts;
using AppTemplate.Application.Core.Common.Redaction;
using AppTemplate.Application.Core.Common.Results;
using Mediator;

namespace AppTemplate.Application.Auth.Features.AccessKeys.UseCases.Commands.AuthenticateAccessKey;

public sealed record AuthenticateAccessKeyCommand(string Key) : ICommand<Result<AccessKeyCaller>>
{
    private bool PrintMembers(StringBuilder builder) =>
        RedactedMembers.Print(
            builder,
            (nameof(Key), RedactedMembers.Mark));
}

public sealed class AuthenticateAccessKeyCommandHandler(
    IAccessKeyGrants grants,
    IAccountsService accounts,
    TimeProvider timeProvider) : ICommandHandler<AuthenticateAccessKeyCommand, Result<AccessKeyCaller>>
{
    public async ValueTask<Result<AccessKeyCaller>> Handle(
        AuthenticateAccessKeyCommand request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!AccessKeyPolicy.IsWellFormed(request.Key))
        {
            return Result.Failure<AccessKeyCaller>(AccessKeysErrors.InvalidKey);
        }

        var now = timeProvider.GetUtcNow();
        var grant = await grants.FindAsync(request.Key, cancellationToken);

        if (grant is null
            || !grant.IsLiveAt(now)
            || !await accounts.CanSignInAsync(grant.UserId, cancellationToken))
        {
            return Result.Failure<AccessKeyCaller>(AccessKeysErrors.InvalidKey);
        }

        if (grant.LastUsedAt is not { } lastUsedAt || now - lastUsedAt >= AccessKeyPolicy.LastUseResolution)
        {
            await grants.RecordUseAsync(grant.AccessKeyId, now, cancellationToken);
        }

        return Result.Success(new AccessKeyCaller(grant.UserId, grant.AccessKeyId, grant.Scopes));
    }
}
