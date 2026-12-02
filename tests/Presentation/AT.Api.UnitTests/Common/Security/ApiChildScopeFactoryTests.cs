using System.Security.Claims;
using AppTemplate.Api.Common.Security;
//#if (localAuth)
using AppTemplate.Api.Features.Auth.Composition;
using AppTemplate.Application.Auth.Features.Sessions.Ports.CurrentSession;
//#endif
using AppTemplate.Application.Core;
using AppTemplate.Application.Core.Common.Events;
using AppTemplate.Domain.Core.Common.Events;
using AppTemplate.Infrastructure.Core;
using AppTemplate.Infrastructure.Core.Common.Saving.Auditing;
using AppTemplate.Infrastructure.Core.Common.Saving.DomainEvents;
using AppTemplate.Presentation.Core.Common.Jobs;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace AppTemplate.Api.UnitTests.Common.Security;

public sealed class ApiChildScopeFactoryTests
{
    private static readonly Guid _caller = Guid.CreateVersion7();
    //#if (localAuth)
    private static readonly Guid _session = Guid.CreateVersion7();
    //#endif
    private static readonly SomethingHappened _happened = new(DateTimeOffset.UnixEpoch);

    [Fact]
    public async Task InARequest_AConsumerSeesTheCaller()
    {
        await using var provider = Compose();
        SignIn(provider);

        await using (var request = provider.CreateAsyncScope())
        {
            await DispatchFromAsync(request);
        }

        var seen = provider.GetRequiredService<WhatTheConsumerSaw>();
        seen.Actor.ShouldBe(_caller, "the consumer's scope reads the request the event was raised in");
        //#if (localAuth)
        seen.Session!.SessionId.ShouldBe(_session);
        //#endif
    }

    [Fact]
    public async Task InAJob_AConsumerSeesTheBackgroundActorAndSession_WhateverRequestIsAmbient()
    {
        await using var provider = Compose();
        SignIn(provider);

        await using (var job = provider.GetRequiredService<IServiceScopeFactory>().CreateBackgroundScope())
        {
            await DispatchFromAsync(job);
        }

        var seen = provider.GetRequiredService<WhatTheConsumerSaw>();
        seen.Actor.ShouldBeNull("a consumer run from a job writes for nobody, as the job does");
        //#if (localAuth)
        Should.Throw<NotSupportedException>(() => seen.Session!.SessionId);
        //#endif
    }

    private static ServiceProvider Compose()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddApiCallerIdentity();
        //#if (localAuth)
        services.AddApiCurrentSession();
        //#endif
        services.AddSavingInterceptors();
        services.AddSingleton<WhatTheConsumerSaw>();
        services.AddDomainEventConsumer<SomethingHappened, CallerProbe>();

        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    private static void SignIn(ServiceProvider provider)
    {
        Claim[] claims =
        [
            new(ClaimTypes.NameIdentifier, _caller.ToString()),
            //#if (localAuth)
            new("sid", _session.ToString()),
            //#endif
        ];

        provider.GetRequiredService<IHttpContextAccessor>().HttpContext =
            new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test")) };
    }

    private static Task DispatchFromAsync(AsyncServiceScope scope) =>
        scope.ServiceProvider
            .GetRequiredService<IDomainEventDispatcher>()
            .DispatchAsync(_happened, TestContext.Current.CancellationToken);

    private sealed record SomethingHappened(DateTimeOffset OccurredOn) : IDomainEvent;

    private sealed class WhatTheConsumerSaw
    {
        internal Guid? Actor { get; set; }
        //#if (localAuth)

        internal ICurrentSession? Session { get; set; }
        //#endif
    }

    private sealed class CallerProbe(
        IAuditActor actor,
        //#if (localAuth)
        ICurrentSession session,
        //#endif
        WhatTheConsumerSaw seen) : IDomainEventConsumer<SomethingHappened>
    {
        public Task ConsumeAsync(SomethingHappened domainEvent, CancellationToken cancellationToken = default)
        {
            seen.Actor = actor.UserId;
            //#if (localAuth)
            seen.Session = session;
            //#endif

            return Task.CompletedTask;
        }
    }
}
