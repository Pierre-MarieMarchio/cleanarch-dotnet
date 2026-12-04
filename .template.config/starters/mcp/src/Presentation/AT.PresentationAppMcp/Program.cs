using AppTemplate.Presentation.Core.Http.Security;
using AppTemplate.PresentationAppMcp;
using AppTemplate.PresentationAppMcp.Common.Hosting;

var builder = WebApplication.CreateBuilder(args);

builder.Logging.ClearProviders();

builder.Logging.AddJsonConsole(options => options.IncludeScopes = true);

builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);

PresentationAppMcpComposition.AddServices(builder.Services, builder.Configuration);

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
