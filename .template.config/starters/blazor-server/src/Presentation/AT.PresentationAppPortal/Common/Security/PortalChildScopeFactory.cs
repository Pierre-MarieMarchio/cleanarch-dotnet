using AppTemplate.Infrastructure.Core.Common.Saving.DomainEvents;

namespace AppTemplate.PresentationAppPortal.Common.Security;

internal sealed class PortalChildScopeFactory(IServiceScopeFactory scopeFactory, CallerPrincipal caller) : IChildScopeFactory
{
    public AsyncServiceScope CreateChildScope()
    {
        var scope = scopeFactory.CreateAsyncScope();
        caller.FlowTo(scope.ServiceProvider.GetRequiredService<CallerPrincipal>());

        return scope;
    }
}
