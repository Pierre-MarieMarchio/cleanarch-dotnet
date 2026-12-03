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
    public async Task AnOwnerAProviderStillMaps_IsAnAccount_ReachedThroughItsMappedProfile()
    {
        var owner = UserId.Create(Guid.CreateVersion7());

        await using var scope = Fixture.Factory.Services.CreateAsyncScope();
        (await scope.ServiceProvider.GetRequiredService<IExternalIdentityStore>()
            .TryAddAsync(
                new("https://idp.example.com/realms/app", "subject-1", owner, "ada@example.com", "Ada", "fr", Clock.GetUtcNow()),
                TestToken))
            .ShouldBeTrue();
        var directory = scope.ServiceProvider.GetRequiredService<IUserAccountDirectory>();

        (await directory.ExistsAsync(owner, TestToken)).ShouldBeTrue();
        (await directory.FindContactAsync(owner, TestToken)).ShouldBe(new UserContact("ada@example.com", "Ada", "fr"));
        (await directory.FindMissingAsync([owner, UserId.Create(Guid.CreateVersion7())], TestToken)).ShouldNotContain(owner);
    }

    [Fact]
    public async Task AnOwnerNoMappingNames_IsNotAnAccount_AndHasNoContact()
    {
        var stranger = UserId.Create(Guid.CreateVersion7());
        await using var scope = Fixture.Factory.Services.CreateAsyncScope();
        var directory = scope.ServiceProvider.GetRequiredService<IUserAccountDirectory>();

        (await directory.ExistsAsync(stranger, TestToken)).ShouldBeFalse();
        (await directory.FindContactAsync(stranger, TestToken)).ShouldBeNull();
        (await directory.FindMissingAsync([stranger], TestToken)).ShouldBe([stranger]);
    }
}
#endif*/
