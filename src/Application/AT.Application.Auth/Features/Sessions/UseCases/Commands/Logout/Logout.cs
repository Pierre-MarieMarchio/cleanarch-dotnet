using System.Text;
using AppTemplate.Application.Auth.Features.SecurityEvents.Ports.SecurityEventLog;
using AppTemplate.Application.Auth.Features.Sessions.Ports.SessionTokens;
using AppTemplate.Application.Core.Common.Redaction;
using AppTemplate.Application.Core.Common.Results;
using Mediator;

namespace AppTemplate.Application.Auth.Features.Sessions.UseCases.Commands.Logout;

public sealed record LogoutCommand(string RefreshToken) : ICommand<Result>
{
    private bool PrintMembers(StringBuilder builder) =>
        RedactedMembers.Print(
            builder,
            (nameof(RefreshToken), RedactedMembers.Mark));
}

public sealed class LogoutCommandHandler(
    ISessionTokensService sessionTokens,
    ISecurityEventLog securityEventLog) : ICommandHandler<LogoutCommand, Result>
{
    public async ValueTask<Result> Handle(LogoutCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var userId = await sessionTokens.RevokeRefreshTokenAsync(request.RefreshToken, cancellationToken);

        if (userId is { } id)
        {
            await securityEventLog.RecordAsync(SecurityEvent.LoggedOut(id));
        }

        return Result.Success();
    }
}
