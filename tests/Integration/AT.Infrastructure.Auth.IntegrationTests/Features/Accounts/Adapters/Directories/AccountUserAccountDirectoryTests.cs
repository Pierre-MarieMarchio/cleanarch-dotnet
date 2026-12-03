using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Domain.Core.Common.Primitives;
using AppTemplate.Infrastructure.Auth.IntegrationTests.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Auth.IntegrationTests.Features.Accounts.Adapters.Directories;

public sealed class AccountUserAccountDirectoryTests(GrantTableFixture fixture) : IClassFixture<GrantTableFixture>
{
    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task OfAPageOfOwners_OnlyThoseWithNoAccountAreMissing()
    {
        var first = UserId.Create((await fixture.CreateUserAsync(TestToken)).Id);
        var second = UserId.Create((await fixture.CreateUserAsync(TestToken)).Id);
        var gone = UserId.Create(Guid.CreateVersion7());
        await using var scope = fixture.Services.CreateAsyncScope();
        var directory = scope.ServiceProvider.GetRequiredService<IUserAccountDirectory>();

        var missing = await directory.FindMissingAsync([first, gone, second], TestToken);

        missing.ShouldBe([gone]);
    }
}
