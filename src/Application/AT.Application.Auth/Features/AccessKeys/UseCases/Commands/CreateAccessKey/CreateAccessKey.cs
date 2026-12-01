using System.Text;
using AppTemplate.Application.Auth.Features.AccessKeys.Configuration.Options;
using AppTemplate.Application.Auth.Features.AccessKeys.Model.Errors;
using AppTemplate.Application.Auth.Features.AccessKeys.Model.Policies;
using AppTemplate.Application.Auth.Features.AccessKeys.Ports.AccessKeys;
using AppTemplate.Application.Auth.Features.Accounts.Model.Policies;
using AppTemplate.Application.Auth.Features.SecurityEvents.Ports.SecurityEventLog;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Application.Core.Common.Redaction;
using AppTemplate.Application.Core.Common.Results;
using Mediator;
using Microsoft.Extensions.Options;

namespace AppTemplate.Application.Auth.Features.AccessKeys.UseCases.Commands.CreateAccessKey;

public sealed record CreateAccessKeyCommand(
    string Name,
    IReadOnlyList<string> Scopes,
    DateTimeOffset? ExpiresAt,
    string? CurrentPassword,
    string? TwoFactorCode) : ICommand<Result<CreateAccessKeyOutcome>>
{
    private bool PrintMembers(StringBuilder builder) =>
        RedactedMembers.Print(
            builder,
            (nameof(Name), Name),
            (nameof(Scopes), Scopes),
            (nameof(ExpiresAt), ExpiresAt),
            (nameof(CurrentPassword), RedactedMembers.Mark),
            (nameof(TwoFactorCode), RedactedMembers.Mark));
}

public sealed class CreateAccessKeyCommandHandler(
    IAccessKeysService accessKeys,
    ReAuthenticationPolicy reAuthentication,
    TimeProvider timeProvider,
    IOptions<AccessKeysOptions> options,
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

        var expiresAt = ExpiryOf(request.ExpiresAt);

        if (expiresAt.IsFailure)
        {
            return expiresAt.To<CreateAccessKeyOutcome>();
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
            expiresAt.Value,
            cancellationToken);

        await securityEventLog.RecordAsync(SecurityEvent.AccessKeyCreated(userId));

        return Result.Success(new CreateAccessKeyOutcome(
            issued.Id,
            request.Name,
            issued.Prefix,
            request.Scopes,
            issued.CreatedAt,
            expiresAt.Value,
            issued.Key));
    }

    private Result<DateTimeOffset> ExpiryOf(DateTimeOffset? requested)
    {
        var now = timeProvider.GetUtcNow();
        var latest = now + options.Value.MaximumLifetime;

        if (requested?.ToUniversalTime() is not { } expiresAt)
        {
            return Result.Success(latest);
        }

        if (expiresAt <= now)
        {
            return Result.Failure<DateTimeOffset>(AccessKeysErrors.ExpiryNotInTheFuture);
        }

        return expiresAt > latest
            ? Result.Failure<DateTimeOffset>(AccessKeysErrors.ExpiryBeyondMaximum(options.Value.MaximumLifetimeInDays))
            : Result.Success(expiresAt);
    }
}
