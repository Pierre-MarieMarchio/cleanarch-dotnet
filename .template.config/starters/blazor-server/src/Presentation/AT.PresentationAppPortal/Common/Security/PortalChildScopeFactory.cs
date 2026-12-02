using AppTemplate.Infrastructure.Core.Common.Saving.DomainEvents;

namespace AppTemplate.PresentationAppPortal.Common.Security;

internal sealed class PortalChildScopeFactory(IServiceScopeFactory scopeFactory, CallerPrincipal caller, CallerOrigin origin)
    : IChildScopeFactory
{
    public AsyncServiceScope CreateChildScope()
    {
        var scope = scopeFactory.CreateAsyncScope();
        caller.FlowTo(scope.ServiceProvider.GetRequiredService<CallerPrincipal>());
        origin.FlowTo(scope.ServiceProvider.GetRequiredService<CallerOrigin>());

        return scope;
    }
}
