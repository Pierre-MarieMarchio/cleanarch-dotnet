/*#if (externalAuth)
using AppTemplate.Api.IntegrationTests.Infrastructure;
using AppTemplate.Application.Features.ExternalIdentity.Model.Dtos;
using AppTemplate.Application.Features.ExternalIdentity.Ports.ExternalIdentityStore;
using AppTemplate.Application.Features.ExternalIdentity.Services;
using AppTemplate.Domain.Core.Common.Primitives;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace AppTemplate.Api.IntegrationTests.Features.ExternalIdentity;

public sealed class ExternalIdentityStoreTests(ApiFixture fixture) : IntegrationTestBase(fixture)
{
    private const string _issuer = "https://idp.example.com/realms/app";

    private const string _subject = "subject-1";

    [Fact]
    public async Task AnInsertForAnExistingPair_IsRefusedByTheIndex_AndReportedAsLost()
    {
        var link = ALink(UserId.Create(Guid.CreateVersion7()));
        var rival = link with { UserId = UserId.Create(Guid.CreateVersion7()) };

        await using var scope = Fixture.Factory.Services.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IExternalIdentityStore>();

        (await store.TryAddAsync(link, TestToken)).ShouldBeTrue();
        (await store.TryAddAsync(rival, TestToken)).ShouldBeFalse();

        (await store.FindAsync(_issuer, _subject, TestToken)).ShouldNotBeNull().UserId.ShouldBe(link.UserId);
    }

    [Fact]
    public async Task ALostFirstRequestRace_AnswersTheWinnersOwner()
    {
        var winner = UserId.Create(Guid.CreateVersion7());

        using var racing = Fixture.Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(
            services => RivalInsertsFirst.Decorate(services, ALink(winner))));
        await using var scope = racing.Services.CreateAsyncScope();

        var owner = await scope.ServiceProvider.GetRequiredService<IExternalIdentityService>()
            .ResolveAsync(new ExternalCallerDto(_issuer, _subject, null, null), TestToken);

        owner.ShouldBe(winner);
    }

    private ExternalIdentityLink ALink(UserId owner) => new(_issuer, _subject, owner, null, null, null, Clock.GetUtcNow());

    private sealed class RivalInsertsFirst(IExternalIdentityStore inner, ExternalIdentityLink rival) : IExternalIdentityStore
    {
        private bool _lookedUp;

        public static void Decorate(IServiceCollection services, ExternalIdentityLink rival)
        {
            var real = services.Single(descriptor => descriptor.ServiceType == typeof(IExternalIdentityStore));
            services.Remove(real);
            services.AddScoped<IExternalIdentityStore>(provider => new RivalInsertsFirst(
                (IExternalIdentityStore)ActivatorUtilities.CreateInstance(provider, real.ImplementationType!),
                rival));
        }

        public Task<ExternalIdentityLink?> FindAsync(string issuer, string subject, CancellationToken cancellationToken = default)
        {
            if (!_lookedUp)
            {
                _lookedUp = true;

                return Task.FromResult<ExternalIdentityLink?>(null);
            }

            return inner.FindAsync(issuer, subject, cancellationToken);
        }

        public async Task<bool> TryAddAsync(ExternalIdentityLink link, CancellationToken cancellationToken = default)
        {
            (await inner.TryAddAsync(rival, cancellationToken)).ShouldBeTrue();

            return await inner.TryAddAsync(link, cancellationToken);
        }

        public Task RefreshAsync(ExternalIdentityLink link, CancellationToken cancellationToken = default) =>
            inner.RefreshAsync(link, cancellationToken);

        public Task<int> RemoveAsync(UserId userId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("No store test deletes an account.");
    }
}
#endif*/
