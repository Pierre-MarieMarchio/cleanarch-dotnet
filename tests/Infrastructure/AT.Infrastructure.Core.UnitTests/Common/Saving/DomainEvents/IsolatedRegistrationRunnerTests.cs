using AppTemplate.Infrastructure.Core.Common.Saving.DomainEvents;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Core.UnitTests.Common.Saving.DomainEvents;

public sealed class IsolatedRegistrationRunnerTests
{
    private static readonly Guid _poisonedOwner = Guid.CreateVersion7();
    private static readonly Guid _nextOwner = Guid.CreateVersion7();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ARunThatFailsAtItsSave_LeavesNothingStaged_ForTheNextOwnerNorTheNextRegistration()
    {
        await using var provider = Compose();
        var runner = RunnerOver(provider);

        await Should.ThrowAsync<DbUpdateConcurrencyException>(
            () => runner.RunAsync<IOwnerCleanup, int>(0, (cleanup, token) => cleanup.CleanAsync(_poisonedOwner, token), Token));

        int forTheNextOwner = await runner.RunAsync<IOwnerCleanup, int>(
            0, (cleanup, token) => cleanup.CleanAsync(_nextOwner, token), Token);
        int byTheNextRegistration = await runner.RunAsync<IOwnerCleanup, int>(
            1, (cleanup, token) => cleanup.CleanAsync(_poisonedOwner, token), Token);

        forTheNextOwner.ShouldBe(0, "the same registration, run again, saved on a context of its own");
        byTheNextRegistration.ShouldBe(0, "the next registration saved on a context of its own");
    }

    [Fact]
    public async Task RunAsync_ReachesTheRegistrationAtThatPosition()
    {
        await using var provider = Compose();

        string reached = await RunnerOver(provider).RunAsync<IOwnerCleanup, string>(
            1, (cleanup, _) => Task.FromResult(cleanup.GetType().Name), Token);

        reached.ShouldBe(nameof(CleanupThatOnlySaves));
    }

    [Fact]
    public async Task RunAsync_RefusesAPositionPastTheLastRegistration()
    {
        await using var provider = Compose();

        await Should.ThrowAsync<ArgumentOutOfRangeException>(
            () => RunnerOver(provider).RunAsync<IOwnerCleanup, int>(2, (_, _) => Task.FromResult(0), Token));
    }

    private static ServiceProvider Compose()
    {
        var services = new ServiceCollection();
        services.AddScoped<ConflictingContext>();
        services.AddScoped<IOwnerCleanup, CleanupThatStagesForThePoisonedOwner>();
        services.AddScoped<IOwnerCleanup, CleanupThatOnlySaves>();

        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }

    private static IsolatedRegistrationRunner RunnerOver(ServiceProvider provider) =>
        new(new ChildScopeFactory(provider.GetRequiredService<IServiceScopeFactory>()));

    private interface IOwnerCleanup
    {
        Task<int> CleanAsync(Guid owner, CancellationToken cancellationToken);
    }

    private sealed class CleanupThatStagesForThePoisonedOwner(ConflictingContext context) : IOwnerCleanup
    {
        public Task<int> CleanAsync(Guid owner, CancellationToken cancellationToken)
        {
            if (owner == _poisonedOwner)
            {
                context.Probes.Add(new ProbeRecord());
            }

            return context.SaveChangesAsync(cancellationToken);
        }
    }

    private sealed class CleanupThatOnlySaves(ConflictingContext context) : IOwnerCleanup
    {
        public Task<int> CleanAsync(Guid owner, CancellationToken cancellationToken) =>
            context.SaveChangesAsync(cancellationToken);
    }
}
