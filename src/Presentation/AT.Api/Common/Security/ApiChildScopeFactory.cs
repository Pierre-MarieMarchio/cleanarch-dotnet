using AppTemplate.Infrastructure.Core.Common.Saving.DomainEvents;
using AppTemplate.Presentation.Core.Common.Jobs;

namespace AppTemplate.Api.Common.Security;

internal sealed class ApiChildScopeFactory(
    IServiceScopeFactory scopeFactory,
    BackgroundScope backgroundScope) : IChildScopeFactory
{
    public AsyncServiceScope CreateChildScope() =>
        backgroundScope.IsActive
            ? scopeFactory.CreateBackgroundScope()
            : scopeFactory.CreateAsyncScope();
}
