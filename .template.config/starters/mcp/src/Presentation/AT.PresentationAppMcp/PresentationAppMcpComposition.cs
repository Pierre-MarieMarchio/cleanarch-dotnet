//#if (anyFeature)
using AppTemplate.Application;
//#endif
using AppTemplate.Infrastructure.Core;
using AppTemplate.Infrastructure.Email;
using AppTemplate.Infrastructure.Persistence;
using AppTemplate.Infrastructure.Persistence.Common.Contexts;
//#if (files)
using AppTemplate.Infrastructure.Storage;
//#endif
using AppTemplate.Presentation.Core;
using AppTemplate.Presentation.Core.Common.Observability;
using AppTemplate.Presentation.Core.Common.Outbound;
using AppTemplate.Presentation.Core.Http.Errors;
using AppTemplate.Presentation.Core.Http.Security;
using AppTemplate.PresentationAppMcp.Common.Hosting;
using AppTemplate.PresentationAppMcp.Common.Security;
using AppTemplate.PresentationAppMcp.Common.Tools;
//#if (localAuth)
using AppTemplate.PresentationAppMcp.Features.Auth.Composition;
//#endif
//#if (externalAuth)
using AppTemplate.PresentationAppMcp.Features.ExternalIdentity.Composition;
//#endif
//#if (files)
using AppTemplate.PresentationAppMcp.Features.Files.Tools;
//#endif
//#if (notes)
using AppTemplate.PresentationAppMcp.Features.Notes.Tools;
//#endif
//#if (reminders)
using AppTemplate.PresentationAppMcp.Features.Reminders.Tools;
//#endif
//#if (todoLists)
using AppTemplate.PresentationAppMcp.Features.TodoLists.Tools;
//#endif
using Microsoft.AspNetCore.Authorization;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace AppTemplate.PresentationAppMcp;

public static class PresentationAppMcpComposition
{
    public static void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOutboundHttp();

        services.AddMediator(options =>
        {
            options.ServiceLifetime = ServiceLifetime.Scoped;
            options.GenerateTypesAsInternal = true;
        });
        //#if (todoLists)
        services.AddTodoLists();
        //#endif
        //#if (reminders)
        services.AddReminders();
        //#endif
        //#if (files)
        services.AddFiles(configuration);
        //#endif
        //#if (notes)
        services.AddNotes();
        //#endif

        services.AddCacheStore();
        services.AddPersistenceModule(configuration);
        services.AddEmailModule(configuration);
        services.AddLocalizationOptions();
        //#if (files)
        services.AddStorageModule(configuration);
        //#endif

        services.AddTrustedForwardedHeaders(configuration);
        services.AddSecurityHeaderOptions(configuration);
        services.AddProblemDocuments();
        services.AddPerAddressRateLimiting(configuration);

        services.AddCallerIdentity();
        //#if (localAuth)
        services.AddAccessKeyAuthentication(configuration);
        //#endif
        //#if (externalAuth)
        services.AddExternalTokenAuthentication(configuration);
        //#endif
        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

        services.AddObservability(
            configuration,
            typeof(PresentationAppMcpComposition).Assembly,
            tracer => tracer.AddAspNetCoreInstrumentation(),
            meter => meter.AddAspNetCoreInstrumentation());

        services.AddHealthChecks()
            .AddDbContextCheck<AppDbContext>(name: "database", tags: [HealthEndpoints.ReadyTag]);

        var server = services.AddMcpServer()
            .WithHttpTransport(options => options.Stateless = true)
            .AddAuthorizationFilters()
            .AnswerToolExceptionsAsProblems()
            .WithToolsListedEvenWhenNone();
        //#if (todoLists)
        server.WithTools<TodoListTools>();
        //#endif
        //#if (reminders)
        server.WithTools<ReminderTools>();
        //#endif
        //#if (files)
        server.WithTools<FileTools>();
        //#endif
        //#if (notes)
        server.WithTools<NoteTools>();
        //#endif
    }
}
