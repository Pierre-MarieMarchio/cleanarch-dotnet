using System.Collections.Concurrent;
using System.Net;
using AppTemplate.Application.Core;
using AppTemplate.Application.Core.Common.Events;
using AppTemplate.Domain.Core.Common.Events;
using AppTemplate.Infrastructure.Core.Common.Saving.DomainEvents;
using AppTemplate.Presentation.Core.Http.Security;
using AppTemplate.PresentationAppPortal.Common.Security;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace AppTemplate.PresentationAppPortal.UnitTests.Common.Security;

public sealed class CallerOriginTests
{
    private const string _address = "203.0.113.7";
    private const string _userAgent = "Origin/1.0";

    [Fact]
    public async Task ARequest_RecordsTheAddressAndTheUserAgentItCameFrom_AfterTheForwardedHeaders()
    {
        var created = new ConcurrentQueue<CallerOrigin>();
        await using var host = new PresentationHost(configure: services => services.AddScoped(_ =>
        {
            var origin = new CallerOrigin();
            created.Enqueue(origin);

            return origin;
        }));
        await using var proxied = host.WithWebHostBuilder(builder => builder
            .UseSetting($"{ReverseProxyOptions.SectionName}:{nameof(ReverseProxyOptions.Enabled)}", "true")
            .UseSetting($"{ReverseProxyOptions.SectionName}:{nameof(ReverseProxyOptions.KnownProxies)}:0", "172.30.0.5"));

        await proxied.Server.SendAsync(
            context =>
            {
                context.Request.Path = "/health";
                context.Request.Headers["X-Forwarded-For"] = _address;
                context.Request.Headers.UserAgent = _userAgent;
                context.Connection.RemoteIpAddress = IPAddress.Parse("172.30.0.5");
            },
            TestContext.Current.CancellationToken);

        created.ShouldContain(
            origin => origin.IpAddress == _address && origin.UserAgent == _userAgent,
            "The request's scope keeps the caller's address and user agent, which a circuit prerendered by it is given.");
    }

    [Fact]
    public void TheCircuit_IsGivenTheOriginItsPrerenderingRequestRecorded()
    {
        using var host = new PresentationHost();

        host.Services.GetServices(PersistentServiceRegistration())
            .Select(registration => (Type?)registration!.GetType().GetProperty("ResolvedType")?.GetValue(registration)
                ?? registration!.GetType().GetGenericArguments().FirstOrDefault())
            .ShouldContain(
                typeof(CallerOrigin),
                "A circuit has no request to read an address from: it takes the origin the prerendering request recorded, which the framework restores into the circuit's scope.");
    }

    [Fact]
    public async Task AnOperationScope_GivesItsUseCasesTheCircuitsOrigin()
    {
        using var host = new PresentationHost();
        using var circuit = host.Services.CreateScope();
        Recorded(circuit.ServiceProvider);

        var seen = await circuit.ServiceProvider.GetRequiredService<OperationScope>()
            .RunAsync<CallerOrigin, (string?, string?)>(origin => Task.FromResult((origin.IpAddress, origin.UserAgent)));

        seen.ShouldBe((_address, _userAgent));
    }

    [Fact]
    public async Task AConsumerOfAnEventRaisedInAnOperationScope_SeesTheCircuitsOrigin()
    {
        var seen = new WhatTheConsumerSaw();
        using var host = new PresentationHost(configure: services =>
        {
            services.AddSingleton(seen);
            services.AddDomainEventConsumer<SomethingHappened, OriginProbe>();
        });
        using var circuit = host.Services.CreateScope();
        Recorded(circuit.ServiceProvider);

        await circuit.ServiceProvider.GetRequiredService<OperationScope>()
            .RunAsync<IDomainEventDispatcher, bool>(async dispatcher =>
            {
                await dispatcher.DispatchAsync(new SomethingHappened(DateTimeOffset.UnixEpoch), TestContext.Current.CancellationToken);

                return true;
            });

        seen.Address.ShouldBe(_address, "a security event a consumer writes names the address of the circuit that raised the event");
    }

    private static void Recorded(IServiceProvider circuit)
    {
        var origin = circuit.GetRequiredService<CallerOrigin>();
        origin.IpAddress = _address;
        origin.UserAgent = _userAgent;
    }

    private static Type PersistentServiceRegistration() =>
        typeof(Microsoft.AspNetCore.Components.PersistentStateAttribute).Assembly
            .GetType("Microsoft.AspNetCore.Components.IPersistentServiceRegistration", throwOnError: true)!;

    private sealed record SomethingHappened(DateTimeOffset OccurredOn) : IDomainEvent;

    private sealed class WhatTheConsumerSaw
    {
        internal string? Address { get; set; }
    }

    private sealed class OriginProbe(CallerOrigin origin, WhatTheConsumerSaw seen) : IDomainEventConsumer<SomethingHappened>
    {
        public Task ConsumeAsync(SomethingHappened domainEvent, CancellationToken cancellationToken = default)
        {
            seen.Address = origin.IpAddress;

            return Task.CompletedTask;
        }
    }
}
