using System.Reflection;
using AppTemplate.Architecture.Tests.Fixtures;
using AppTemplate.Infrastructure.Core.Common.Contexts;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace AppTemplate.Architecture.Tests.Composition;

internal static class HostComposition
{
    //#if (localAuth)
    internal const string JwtKey = "architecture-tests-signing-key-0123456789-abcdefghij";

    //#endif
    internal static ServiceProviderOptions StrictValidation { get; } = new()
    {
        ValidateOnBuild = true,
        ValidateScopes = true,
    };

    internal static IReadOnlyDictionary<string, ComposedHost> Hosts { get; } =
        ProjectReferenceGraph.Hosts.ToDictionary(host => host.Name, ComposedHostOf, StringComparer.Ordinal);

    internal static TheoryData<string> HostNames => new(Hosts.Keys);

    internal static IReadOnlyDictionary<string, string?> ValidSettings { get; } =
        new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["ConnectionStrings:Default"] = DatabaseProvider.DesignTimeConnectionString,

            //#if (localAuth)
            ["Jwt:Key"] = JwtKey,
            ["Jwt:Issuer"] = "https://localhost/app-template",
            ["Jwt:Audience"] = "app-template-api",
            ["Jwt:AccessTokenLifetimeInMinutes"] = "15",

            ["RefreshToken:LifetimeInDays"] = "7",

            ["Identity:PasswordRequiredLength"] = "12",
            ["Identity:PasswordRequiredUniqueChars"] = "4",
            ["Identity:PasswordRequireDigit"] = "true",
            ["Identity:PasswordRequireLowercase"] = "true",
            ["Identity:PasswordRequireUppercase"] = "true",
            ["Identity:PasswordRequireNonAlphanumeric"] = "true",
            ["Identity:LockoutEnabled"] = "true",
            ["Identity:LockoutMaxFailedAccessAttempts"] = "5",
            ["Identity:LockoutDurationInMinutes"] = "15",
            ["Identity:RequireConfirmedEmail"] = "true",
            ["Identity:RequireUniqueEmail"] = "true",
            ["IdentitySeed:Enabled"] = "false",

            //#endif
            ["Localization:DefaultCulture"] = "en",
            /*#if (externalAuth && presentationBlazorServer)
            ["Authentication:External:Interactive:ClientId"] = "app-template-portal",
            #endif*/
            /*#if (presentationMcp)
            ["Mcp:Resource"] = "https://localhost/mcp",
            #endif*/

            //#if (localAuth)
            ["EmailConfirmation:ConfirmEmailUrl"] = "https://localhost:5001/confirm-email",

            ["EmailChange:ConfirmEmailChangeUrl"] = "https://localhost:5001/confirm-email-change",
            ["PasswordReset:ResetPasswordUrl"] = "https://localhost:5001/reset-password",

            //#endif
            /*#if (externalAuth)
            ["Authentication:External:Authority"] = "https://identity-provider.invalid/",
            ["Authentication:External:Audience"] = "app-template-api",

            #endif*/
            ["Email:Smtp:Host"] = "smtp.example.invalid",
            ["Email:Smtp:Port"] = "587",
            ["Email:FromAddress"] = "no-reply@example.invalid",
            ["Email:FromName"] = "AppTemplate",
            ["Email:Smtp:Security"] = "StartTls",
            //#if (files)

            ["Files:Storage:S3:BucketName"] = "app-template-architecture-tests",
            ["Files:Categories:document:AllowedMediaTypes:0"] = "application/pdf",
            ["Files:Categories:document:MaxSizeInBytes"] = "52428800",
            ["Files:Categories:document:UploadModes:0"] = "Direct",
            //#endif
        };

    internal static IConfiguration Configuration(params KeyValuePair<string, string?>[] overrides)
    {
        var settings = new Dictionary<string, string?>(ValidSettings, StringComparer.Ordinal);

        foreach (var (key, value) in overrides)
        {
            settings[key] = value;
        }

        return new ConfigurationBuilder()
            .AddInMemoryCollection(settings)
            .Build();
    }

    internal static IServiceCollection Compose(string host, IConfiguration configuration)
    {
        var composed = Hosts[host];
        IHostApplicationBuilder builder = composed.ServesHttp
            ? WebApplication.CreateEmptyBuilder(new() { EnvironmentName = Environments.Development, ContentRootPath = AppContext.BaseDirectory })
            : Microsoft.Extensions.Hosting.Host.CreateEmptyApplicationBuilder(new() { EnvironmentName = Environments.Development, ContentRootPath = AppContext.BaseDirectory });

        builder.Configuration.AddConfiguration(configuration);
        if (composed.ServesHttp)
        {
            AddTheRoutingWebApplicationCreateBuilderRegisters(builder.Services);
        }

        composed.AddServices(builder.Services, builder.Configuration);

        return builder.Services;
    }

    private static void AddTheRoutingWebApplicationCreateBuilderRegisters(IServiceCollection services) =>
        services.AddRouting();

    private static ComposedHost ComposedHostOf(ProjectNode host)
    {
        ArchitectureAssemblies.RequireDirectReference(host.Name, ProjectReferenceGraph.ArchitectureTestReferences);

        string composition = $"{host.Name}.{ProjectReferenceGraph.CompositionNameOf(host)}";
        var addServices = Assembly.Load(new AssemblyName(host.Name))
            .GetType(composition)?
            .GetMethod("AddServices", BindingFlags.Public | BindingFlags.Static, [typeof(IServiceCollection), typeof(IConfiguration)])
            ?? throw new InvalidOperationException(
                $"'{host.Name}' composes its services nowhere this test can call: each host declares " +
                $"public static void AddServices(IServiceCollection, IConfiguration) on {composition}, " +
                "and its Program.cs calls it, so that the container this test builds is the one the host builds.");

        return new(
            addServices.CreateDelegate<Action<IServiceCollection, IConfiguration>>(),
            ServesHttp: host.Sdk == "Microsoft.NET.Sdk.Web");
    }

    internal static IServiceCollection WithoutTheRegistrationsOf(this IServiceCollection services, Assembly module)
    {
        foreach (var descriptor in services.Where(descriptor => RegisteredBy(descriptor) == module).ToList())
        {
            services.Remove(descriptor);
        }

        return services;
    }

    private static Assembly? RegisteredBy(ServiceDescriptor descriptor) =>
        descriptor.IsKeyedService
            ? (descriptor.KeyedImplementationType ?? descriptor.KeyedImplementationFactory?.Method.DeclaringType ?? descriptor.KeyedImplementationInstance?.GetType())?.Assembly
            : (descriptor.ImplementationType ?? descriptor.ImplementationFactory?.Method.DeclaringType ?? descriptor.ImplementationInstance?.GetType())?.Assembly;
}

internal sealed record ComposedHost(Action<IServiceCollection, IConfiguration> AddServices, bool ServesHttp);
