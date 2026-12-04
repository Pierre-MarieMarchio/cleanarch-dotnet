using System.Security.Claims;
using AppTemplate.Application.Core;
using AppTemplate.Application.Core.Common.Events;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Domain.Core.Common.Events;
using AppTemplate.Infrastructure.Core.Common.Saving.Auditing;
using AppTemplate.Infrastructure.Core.Common.Saving.DomainEvents;
using AppTemplate.PresentationAppPortal.Common.Security;
//#if (!publicApi)
using Microsoft.AspNetCore.Authentication;
//#endif
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Shouldly;
using Xunit;

namespace AppTemplate.PresentationAppPortal.UnitTests;

public sealed class HostCompositionTests
{
    private static readonly Guid _caller = Guid.CreateVersion7();

    [Fact]
    public void TheHostContainer_BuildsUnderDevelopmentsStrictValidation()
    {
        using var host = new PresentationHost();
        using var circuit = host.Services.CreateScope();

        circuit.ServiceProvider.GetRequiredService<OperationScope>().ShouldNotBeNull();
    }

    [Fact]
    public void TheHostUnderTest_ReadsNoUserSecrets()
    {
        using var host = new PresentationHost();

        ((IConfigurationRoot)host.Services.GetRequiredService<IConfiguration>()).Providers
            .OfType<JsonConfigurationProvider>()
            .Where(provider => provider.Source.Path == "secrets.json")
            .ShouldBeEmpty("Under test, the host reads the settings its test gives, never the developer's own dotnet user-secrets, which would make the outcome depend on the machine.");
    }

    [Fact]
    public async Task EveryUseCaseTheHostComposes_ResolvesInAnOperationScope()
    {
        using var host = new PresentationHost(SignedIn(_caller));
        using var circuit = host.Services.CreateScope();
        var operations = circuit.ServiceProvider.GetRequiredService<OperationScope>();
        foreach (var useCase in host.UseCases)
        {
            (await operations.RunAsync<IServiceProvider, object?>(scope => Task.FromResult(scope.GetService(useCase))))
                .ShouldNotBeNull($"{useCase.Name} is registered and does not resolve.");
        }
    }

    [Fact]
    public async Task AnOperationScope_GivesItsUseCasesTheCircuitsCaller()
    {
        using var host = new PresentationHost(SignedIn(_caller));
        using var circuit = host.Services.CreateScope();

        var seen = await circuit.ServiceProvider.GetRequiredService<OperationScope>()
            .RunAsync<ICurrentUser, Guid?>(caller => Task.FromResult(caller.UserId?.Value));

        seen.ShouldBe(_caller);
    }

    [Fact]
    public async Task AConsumerOfAnEventRaisedInAnOperationScope_ActsForTheCircuitsCaller()
    {
        var seen = new WhatTheConsumerSaw();
        using var host = new PresentationHost(SignedIn(_caller), services =>
        {
            services.AddSingleton(seen);
            services.AddDomainEventConsumer<SomethingHappened, CallerProbe>();
        });
        using var circuit = host.Services.CreateScope();

        await circuit.ServiceProvider.GetRequiredService<OperationScope>()
            .RunAsync<IDomainEventDispatcher, bool>(async dispatcher =>
            {
                await dispatcher.DispatchAsync(new SomethingHappened(DateTimeOffset.UnixEpoch), TestContext.Current.CancellationToken);

                return true;
            });

        seen.Actor.ShouldBe(_caller, "a circuit has no request for the consumer's scope to read its caller from");
    }

    [Fact]
    public void AUseCaseResolvedOutsideARequestAndAnOperationScope_RefusesToGuessItsCaller()
    {
        using var host = new PresentationHost(SignedIn(_caller));
        using var scope = host.Services.CreateScope();

        Should.Throw<InvalidOperationException>(() => scope.ServiceProvider.GetRequiredService<ICurrentUser>().UserId)
            .Message.ShouldContain(nameof(OperationScope));
    }

    //#if (!publicApi)
    [Fact]
    public async Task TheHost_RegistersNoBearerScheme()
    {
        using var host = new PresentationHost();

        var schemes = await host.Services.GetRequiredService<IAuthenticationSchemeProvider>().GetAllSchemesAsync();

        schemes.Select(scheme => scheme.Name).ShouldNotContain(
            "Bearer",
            "The portal signs its callers in with a cookie: a bearer scheme would be one more way in that nothing guards.");
    }
    //#endif

    [Fact]
    public void TheHost_RunsNoJobOfItsOwn()
    {
        using var host = new PresentationHost();

        host.Services.GetServices<IHostedService>()
            .Select(service => service.GetType())
            .Where(type => type.Assembly.GetName().Name!.StartsWith("AppTemplate.", StringComparison.Ordinal))
            .Where(type => type.Namespace?.EndsWith(".Jobs", StringComparison.Ordinal) == true)
            .ShouldBeEmpty("Jobs, the hosted services under a Jobs folder, run in one host under a lease; a second host that ran them too would run every pass twice.");
    }

    private static ClaimsPrincipal SignedIn(Guid userId) =>
        new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId.ToString())], "test"));

    private sealed record SomethingHappened(DateTimeOffset OccurredOn) : IDomainEvent;

    private sealed class WhatTheConsumerSaw
    {
        internal Guid? Actor { get; set; }
    }

    private sealed class CallerProbe(IAuditActor actor, WhatTheConsumerSaw seen) : IDomainEventConsumer<SomethingHappened>
    {
        public Task ConsumeAsync(SomethingHappened domainEvent, CancellationToken cancellationToken = default)
        {
            seen.Actor = actor.UserId;

            return Task.CompletedTask;
        }
    }
}
