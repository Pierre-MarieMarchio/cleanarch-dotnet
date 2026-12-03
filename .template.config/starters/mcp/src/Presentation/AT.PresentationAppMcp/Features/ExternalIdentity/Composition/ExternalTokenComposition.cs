using AppTemplate.Application;
using AppTemplate.Infrastructure.Persistence;
using AppTemplate.Presentation.Core;
using AppTemplate.PresentationAppMcp.Common.Hosting;
using AppTemplate.PresentationAppMcp.Common.Security;
using AppTemplate.PresentationAppMcp.Features.ExternalIdentity.Configuration.Options;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using ModelContextProtocol.AspNetCore.Authentication;

namespace AppTemplate.PresentationAppMcp.Features.ExternalIdentity.Composition;

internal static class ExternalTokenComposition
{
    internal static IServiceCollection AddExternalTokenAuthentication(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddExternalIdentity();
        services.AddExternalIdentityPersistence(configuration);

        services.AddAuthenticationExternalOptions();
        services.AddMcpOptions(configuration);

        services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
                options.DefaultChallengeScheme = McpAuthenticationDefaults.AuthenticationScheme;
            })
            .AddJwtBearer()
            .AddMcp();

        services.AddHttpClient(ConfigureMcpJwtBearerOptions.BackchannelClientName);
        services.AddSingleton<IConfigureOptions<JwtBearerOptions>, ConfigureMcpJwtBearerOptions>();
        services.AddSingleton<IConfigureOptions<McpAuthenticationOptions>, ConfigureMcpAuthenticationOptions>();
        services.AddScoped<ExternalPrincipalMapper>();

        services.AddAuthorization();
        services.AddOptions<AuthorizationOptions>().Configure<IOptions<McpOptions>>((options, mcp) =>
        {
            options.AddPolicy(ToolPolicies.Read, policy => policy.RequireScope(mcp.Value.ReadScope));
            options.AddPolicy(ToolPolicies.Write, policy => policy.RequireScope(mcp.Value.WriteScope));
        });

        return services;
    }
}
