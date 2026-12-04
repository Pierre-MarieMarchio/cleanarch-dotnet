using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.Json;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace AppTemplate.Api.IntegrationTests.Infrastructure;

public sealed class UserSecretsTests(ApiFixture fixture) : IntegrationTestBase(fixture)
{
    [Fact]
    public void TheApiUnderTest_ReadsNoUserSecrets() =>
        ((IConfigurationRoot)Fixture.Factory.Services.GetRequiredService<IConfiguration>()).Providers
            .OfType<JsonConfigurationProvider>()
            .Where(provider => provider.Source.Path == "secrets.json")
            .ShouldBeEmpty("Under test, the host reads the settings its test gives, never the developer's own dotnet user-secrets, which would make the outcome depend on the machine.");
}
