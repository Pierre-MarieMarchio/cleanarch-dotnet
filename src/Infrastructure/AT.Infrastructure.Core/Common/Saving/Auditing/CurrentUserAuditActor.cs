using AppTemplate.Application.Core.Common.Ports;

namespace AppTemplate.Infrastructure.Core.Common.Saving.Auditing;

public sealed class CurrentUserAuditActor(ICurrentUser currentUser) : IAuditActor
{
    public Guid? UserId => currentUser.UserId?.Value;
}
