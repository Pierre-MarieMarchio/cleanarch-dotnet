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

var builder = WebApplication.CreateBuilder(args);

builder.Logging.ClearProviders();

builder.Logging.AddJsonConsole(options => options.IncludeScopes = true);

builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);

builder.Services.AddOutboundHttp();

builder.Services.AddMediator(options =>
{
    options.ServiceLifetime = ServiceLifetime.Scoped;
    options.GenerateTypesAsInternal = true;
});
//#if (todoLists)
builder.Services.AddTodoLists();
//#endif
//#if (reminders)
builder.Services.AddReminders();
//#endif
//#if (files)
builder.Services.AddFiles(builder.Configuration);
//#endif
//#if (notes)
builder.Services.AddNotes();
//#endif

builder.Services.AddCacheStore();
builder.Services.AddPersistenceModule(builder.Configuration);
builder.Services.AddEmailModule(builder.Configuration);
builder.Services.AddLocalizationOptions();
//#if (files)
builder.Services.AddStorageModule(builder.Configuration);
//#endif

builder.Services.AddTrustedForwardedHeaders(builder.Configuration);
builder.Services.AddSecurityHeaderOptions(builder.Configuration);
builder.Services.AddProblemDocuments();
builder.Services.AddPerAddressRateLimiting(builder.Configuration);

builder.Services.AddCallerIdentity();
//#if (localAuth)
builder.Services.AddAccessKeyAuthentication(builder.Configuration);
//#endif
//#if (externalAuth)
builder.Services.AddExternalTokenAuthentication(builder.Configuration);
//#endif
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

builder.Services.AddObservability(
    builder.Configuration,
    typeof(Program).Assembly,
    tracer => tracer.AddAspNetCoreInstrumentation(),
    meter => meter.AddAspNetCoreInstrumentation());

builder.Services.AddHealthChecks()
    .AddDbContextCheck<AppDbContext>(name: "database", tags: [HealthEndpoints.ReadyTag]);

var server = builder.Services.AddMcpServer()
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

var app = builder.Build();

app.UseTrustedForwardedHeaders();
app.UseSecurityHeaders();

app.UseExceptionHandler();
app.UseStatusCodePages();

app.UseRateLimiter();

app.UseAuthentication();
app.UseAuthorization();

app.MapMcp(McpEndpoint.Path).RequireAuthorization();

app.MapHealthEndpoints();

await app.RunAsync();
