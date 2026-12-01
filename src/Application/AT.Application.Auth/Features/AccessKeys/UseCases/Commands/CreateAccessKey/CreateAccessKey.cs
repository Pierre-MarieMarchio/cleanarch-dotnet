using AppTemplate.Application.Auth.Features.AccessKeys.Model.Errors;
using AppTemplate.Application.Auth.Features.AccessKeys.Model.Policies;
using AppTemplate.Application.Auth.Features.AccessKeys.Ports.AccessKeys;
using AppTemplate.Application.Auth.Features.Accounts.Model.Policies;
using AppTemplate.Application.Auth.Features.SecurityEvents.Ports.SecurityEventLog;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Application.Core.Common.Results;
using Mediator;

namespace AppTemplate.Application.Auth.Features.AccessKeys.UseCases.Commands.CreateAccessKey;

public sealed record CreateAccessKeyCommand(
    string Name,
    IReadOnlyList<string> Scopes,
    DateTimeOffset? ExpiresAt,
    string? CurrentPassword,
    string? TwoFactorCode) : ICommand<Result<CreateAccessKeyOutcome>>;

public sealed class CreateAccessKeyCommandHandler(
    IAccessKeysService accessKeys,
    ReAuthenticationPolicy reAuthentication,
    TimeProvider timeProvider,
    ISecurityEventLog securityEventLog,
    ICurrentUser currentUser) : ICommandHandler<CreateAccessKeyCommand, Result<CreateAccessKeyOutcome>>
{
    public async ValueTask<Result<CreateAccessKeyOutcome>> Handle(
        CreateAccessKeyCommand request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var callerId = currentUser.RequireUserId();

        if (callerId.IsFailure)
        {
            return callerId.To<CreateAccessKeyOutcome>();
        }

        var expiresAt = request.ExpiresAt?.ToUniversalTime();

        if (expiresAt <= timeProvider.GetUtcNow())
        {
            return Result.Failure<CreateAccessKeyOutcome>(AccessKeysErrors.ExpiryNotInTheFuture);
        }

        var userId = callerId.Value.Value;
        var proof = await reAuthentication.VerifyAsync(
            userId,
            request.CurrentPassword,
            request.TwoFactorCode,
            cancellationToken);

        if (proof.IsFailure)
        {
            return proof.To<CreateAccessKeyOutcome>();
        }

        if (await accessKeys.CountLiveAsync(userId, cancellationToken) >= AccessKeyPolicy.MaxActiveKeysPerAccount)
        {
            return Result.Failure<CreateAccessKeyOutcome>(AccessKeysErrors.TooManyAccessKeys);
        }

        var issued = await accessKeys.IssueAsync(
            userId,
            request.Name,
            request.Scopes,
            expiresAt,
            cancellationToken);

        await securityEventLog.RecordAsync(SecurityEvent.AccessKeyCreated(userId));

        return Result.Success(new CreateAccessKeyOutcome(
            issued.Id,
            request.Name,
            issued.Prefix,
            request.Scopes,
            issued.CreatedAt,
            expiresAt,
            issued.Key));
    }
}
