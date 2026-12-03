using AppTemplate.Application.Auth.Common.Policies;
using AppTemplate.Application.Auth.Features.SecurityEvents.Ports.SecurityEventLog;
using AppTemplate.Application.Auth.Features.Sessions.Ports.SessionTokens;
using AppTemplate.Application.Auth.Features.TwoFactor.Model.Errors;
using AppTemplate.Application.Auth.Features.TwoFactor.Ports.TwoFactor;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Application.Core.Common.Results;
using Mediator;

namespace AppTemplate.Application.Auth.Features.TwoFactor.UseCases.Commands.DisableAccountTwoFactor;

public sealed record DisableAccountTwoFactorCommand(Guid UserId) : ICommand<Result>;

public sealed class DisableAccountTwoFactorCommandHandler(
    ITwoFactorService twoFactor,
    ISessionTokensService sessionTokens,
    ISecurityEventLog securityEventLog,
    ICurrentUser currentUser) : ICommandHandler<DisableAccountTwoFactorCommand, Result>
{
    public async ValueTask<Result> Handle(
        DisableAccountTwoFactorCommand request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var callerId = currentUser.RequireUserId();

        if (callerId.IsFailure)
        {
            return callerId;
        }

        var guard = SelfAdministrationPolicy.EnsureNotSelf(
            callerId.Value.Value,
            request.UserId,
            TwoFactorErrors.CannotDisableOwnTwoFactor);

        if (guard.IsFailure)
        {
            return guard;
        }

        var disabled = await twoFactor.DisableAsync(request.UserId, cancellationToken);

        if (disabled is not TwoFactorDisableStatus.Disabled)
        {
            return Result.Failure(ToError(disabled));
        }

        await CredentialInvalidationPolicy.InvalidateAsync(sessionTokens, securityEventLog, request.UserId, cancellationToken);
        await securityEventLog.RecordAsync(SecurityEvent.TwoFactorDisabledByAdministrator(request.UserId));

        return Result.Success();
    }

    private static Error ToError(TwoFactorDisableStatus status) => status switch
    {
        TwoFactorDisableStatus.NoSuchAccount => TwoFactorErrors.NoSuchAccount,
        _ => TwoFactorErrors.TwoFactorAdministrativeDisableRejected,
    };
}
