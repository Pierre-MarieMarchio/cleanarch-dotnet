namespace AppTemplate.Application.Core.Common.Ports;

public interface IIsolatedRegistrationRunner
{
    Task<TResult> RunAsync<TService, TResult>(
        int position,
        Func<TService, CancellationToken, Task<TResult>> work,
        CancellationToken cancellationToken = default)
        where TService : notnull;
}
