using Microsoft.Extensions.DependencyInjection;

namespace AppTemplate.Infrastructure.Core.Common.Saving.DomainEvents;

public interface IChildScopeFactory
{
    AsyncServiceScope CreateChildScope();
}
