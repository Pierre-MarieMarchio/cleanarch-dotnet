/*#if (externalAuth && anyFeature)
using AppTemplate.Api.IntegrationTests.Infrastructure;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Application.Features.ExternalIdentity.Ports.ExternalIdentityStore;
using AppTemplate.Domain.Core.Common.Primitives;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace AppTemplate.Api.IntegrationTests.Features.ExternalIdentity;

public sealed class ExternalIdentityUserAccountDirectoryTests(ApiFixture fixture) : IntegrationTestBase(fixture)
{
    [Fact]
    public async Task AnOwnerAProviderStillMaps_IsAnAccount()
    {
        var owner = UserId.Create(Guid.CreateVersion7());

        await using var scope = Fixture.Factory.Services.CreateAsyncScope();
        (await scope.ServiceProvider.GetRequiredService<IExternalIdentityStore>()
            .TryAddAsync(new("https://idp.example.com/realms/app", "subject-1", owner, null, null, Clock.GetUtcNow()), TestToken))
            .ShouldBeTrue();

        (await scope.ServiceProvider.GetRequiredService<IUserAccountDirectory>().ExistsAsync(owner, TestToken)).ShouldBeTrue();
    }

    [Fact]
    public async Task AnOwnerNoMappingNames_IsNotAnAccount()
    {
        await using var scope = Fixture.Factory.Services.CreateAsyncScope();

        (await scope.ServiceProvider.GetRequiredService<IUserAccountDirectory>()
            .ExistsAsync(UserId.Create(Guid.CreateVersion7()), TestToken))
            .ShouldBeFalse();
    }
}
#endif*/
