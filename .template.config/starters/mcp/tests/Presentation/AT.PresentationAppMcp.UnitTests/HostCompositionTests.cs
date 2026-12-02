using System.Reflection;
//#if (localAuth)
using AppTemplate.Application.Auth.Features.Sessions.Ports.AccessTokens;
//#endif
using AppTemplate.Application.Core.Common.Ports;
//#if (localAuth)
using AppTemplate.Infrastructure.Auth;
using AppTemplate.Infrastructure.Auth.Features.Sessions.Configuration.Options;
//#endif
using AppTemplate.PresentationAppMcp.UnitTests.TestSupport;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
//#if (localAuth)
using Microsoft.Extensions.Options;
//#endif
using ModelContextProtocol.Server;
using Shouldly;
using Xunit;

namespace AppTemplate.PresentationAppMcp.UnitTests;

public sealed class HostCompositionTests
{
    [Fact]
    public async Task TheHostContainer_BuildsUnderDevelopmentsStrictValidation()
    {
        await using var host = new McpHost();
        using var request = host.Services.CreateScope();

        request.ServiceProvider.GetRequiredService<ICurrentUser>().UserId.ShouldBeNull(
            "Outside a request there is no caller, and a use case refuses to guess one.");
    }

    //#if (localAuth)
    [Fact]
    public async Task TheHost_StartsWithoutASigningKey_AndRefusesToIssueASession()
    {
        await using var host = new McpHost(overrides: new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["Jwt:Key"] = string.Empty,
            ["Jwt:Issuer"] = string.Empty,
            ["Jwt:Audience"] = string.Empty,
        });
        await using var request = host.Services.CreateAsyncScope();

        host.Services.GetServices<IValidateOptions<JwtOptions>>().ShouldBeEmpty(
            "The server checks access keys and issues no session: the key that signs one would let whoever " +
            "compromises it forge tokens for the API.");
        var refusal = await Should.ThrowAsync<NotSupportedException>(() => request.ServiceProvider
            .GetRequiredService<IAccessTokenIssuer>()
            .IssueAsync(Guid.NewGuid(), Guid.NewGuid(), TestContext.Current.CancellationToken));
        refusal.Message.ShouldContain(nameof(AuthModule.AddSessionTokens));
    }

    //#endif
    [Fact]
    public async Task EveryUseCaseTheHostComposes_ResolvesInARequestScope()
    {
        await using var host = new McpHost();
        using var request = host.Services.CreateScope();

        foreach (var useCase in host.UseCases)
        {
            request.ServiceProvider.GetService(useCase).ShouldNotBeNull($"{useCase.Name} is registered and does not resolve.");
        }
    }

    [Fact]
    public async Task EveryToolType_ResolvesTheUseCasesItCalls()
    {
        await using var host = new McpHost();
        using var request = host.Services.CreateScope();
        Type[] toolTypes = [.. typeof(Program).Assembly.GetTypes().Where(type => type.GetCustomAttribute<McpServerToolTypeAttribute>() is not null)];

        foreach (var toolType in toolTypes)
        {
            ActivatorUtilities.CreateInstance(request.ServiceProvider, toolType).ShouldNotBeNull(
                $"{toolType.Name} declares tools whose use cases this host does not compose.");
        }

        toolTypes
            .SelectMany(type => type.GetMethods())
            .Select(method => method.GetCustomAttribute<McpServerToolAttribute>()?.Name)
            .OfType<string>()
            .ShouldBe(ToolCatalogue.Names, ignoreOrder: true, "Each tool is declared by hand, and the catalogue the tests read lists it.");
    }

    [Fact]
    public async Task TheHost_RunsNoJobOfItsOwn()
    {
        await using var host = new McpHost();

        host.Services.GetServices<IHostedService>()
            .Select(service => service.GetType())
            .Where(type => type.Assembly.GetName().Name!.StartsWith("AppTemplate.", StringComparison.Ordinal))
            .Where(type => type.Namespace?.EndsWith(".Jobs", StringComparison.Ordinal) == true)
            .ShouldBeEmpty("Jobs, the hosted services under a Jobs folder, run in one host under a lease; a second host that ran them too would run every pass twice.");
    }
}
