using AppTemplate.Application.Core.Common.Ports;
using Microsoft.Extensions.DependencyInjection;

namespace AppTemplate.Infrastructure.Core.Common.Saving.DomainEvents;

internal sealed class IsolatedRegistrationRunner(IChildScopeFactory childScopes) : IIsolatedRegistrationRunner
{
    public async Task<TResult> RunAsync<TService, TResult>(
        int position,
        Func<TService, CancellationToken, Task<TResult>> work,
        CancellationToken cancellationToken = default)
        where TService : notnull
    {
        ArgumentNullException.ThrowIfNull(work);

        TResult result = default!;

        await RunAsync(
            typeof(TService),
            position,
            async (service, token) => result = await work((TService)service, token),
            cancellationToken);

        return result;
    }

    internal async Task RunAsync(
        Type serviceType,
        int position,
        Func<object, CancellationToken, Task> work,
        CancellationToken cancellationToken)
    {
        await using var scope = childScopes.CreateChildScope();

        await work(RegistrationAt(scope.ServiceProvider, serviceType, position), cancellationToken);
    }

    private static object RegistrationAt(IServiceProvider provider, Type serviceType, int position)
    {
        object?[] registrations = [.. provider.GetServices(serviceType)];

        ArgumentOutOfRangeException.ThrowIfNegative(position);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(position, registrations.Length);

        return registrations[position]
            ?? throw new InvalidOperationException($"The registration of {serviceType.Name} at {position} resolved to null.");
    }
}
