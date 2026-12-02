using AppTemplate.Application.Auth.Features.Accounts.Ports.Accounts;
using AppTemplate.Application.Auth.Features.Sessions.Ports.AccessTokens;
using AppTemplate.Infrastructure.Auth.Features.Sessions.Adapters.Services;
using AppTemplate.Infrastructure.Auth.Features.Sessions.Configuration.Options;
using AppTemplate.Infrastructure.Core.Common.Contexts;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Auth.UnitTests;

public sealed class AuthModuleHalvesTests
{
    private static readonly IConfiguration _configuration = new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["ConnectionStrings:Default"] = DatabaseProvider.DesignTimeConnectionString,
        })
        .Build();

    [Fact]
    public async Task TheAccountsHalf_ComposesNoSigningKey_AndRefusesToIssueASession()
    {
        var services = Compose(services => services.AddAccountsCore(_configuration));

        services.Where(descriptor => Mentions(descriptor, typeof(JwtOptions))).ShouldBeEmpty(
            "A host that issues no session must not need the key that signs one: holding it would let whoever " +
            "compromises that host forge tokens for the API.");

        await using var provider = services.BuildServiceProvider(validateScopes: true);
        await using var scope = provider.CreateAsyncScope();

        var refusal = await Should.ThrowAsync<NotSupportedException>(
            () => scope.ServiceProvider.GetRequiredService<IAccessTokenIssuer>().IssueAsync(Guid.NewGuid(), Guid.NewGuid()));
        refusal.Message.ShouldContain(nameof(AuthModule.AddSessionTokens));
        (await provider.GetRequiredService<IAuthenticationSchemeProvider>().GetAllSchemesAsync()).ShouldBeEmpty();
    }

    [Fact]
    public void TheSessionHalf_IssuesWithTheSigningKey_WhicheverHalfComesFirst()
    {
        var accountsFirst = Compose(services => services.AddAccountsCore(_configuration).AddSessionTokens(_configuration));
        var sessionsFirst = Compose(services => services.AddSessionTokens(_configuration).AddAccountsCore(_configuration));

        foreach (var services in new[] { accountsFirst, sessionsFirst })
        {
            services.Single(descriptor => descriptor.ServiceType == typeof(IAccessTokenIssuer))
                .ImplementationType.ShouldBe(typeof(AccessTokenIssuer));
        }
    }

    [Fact]
    public async Task TheBearerScheme_IsTheOnlyOne_AndComesWithTheSessionHalf()
    {
        await using var provider = Compose(services => services.AddAccountsCore(_configuration).AddSessionTokens(_configuration))
            .BuildServiceProvider(validateScopes: true);

        var schemes = await provider.GetRequiredService<IAuthenticationSchemeProvider>().GetAllSchemesAsync();

        schemes.Select(scheme => scheme.Name).ShouldBe(
            [JwtBearerDefaults.AuthenticationScheme],
            "A bearer API reads no cookie: each Identity cookie scheme is one more way in that nothing guards.");
    }

    [Fact]
    public void EachHalf_ComposesOnce_WhenAHostCallsItTwice()
    {
        var services = Compose(services => services
            .AddAccountsCore(_configuration)
            .AddSessionTokens(_configuration)
            .AddAccountsCore(_configuration)
            .AddSessionTokens(_configuration));

        services.Count(descriptor => descriptor.ServiceType == typeof(IAccountsService)).ShouldBe(1);
        services.Count(descriptor => descriptor.ServiceType == typeof(IValidateOptions<JwtOptions>)).ShouldBe(1);
        services.Count(descriptor => descriptor.ImplementationType == typeof(ConfigureJwtBearerOptions)).ShouldBe(1);
    }

    private static ServiceCollection Compose(Action<IServiceCollection> compose)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        compose(services);

        return services;
    }

    private static bool Mentions(ServiceDescriptor descriptor, Type type) =>
        descriptor.ServiceType == type
        || descriptor.ServiceType.GenericTypeArguments.Contains(type)
        || descriptor.ImplementationType == type;
}
