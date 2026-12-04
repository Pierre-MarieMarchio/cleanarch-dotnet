using AppTemplate.Presentation.Core.Http.Security;
using AppTemplate.PresentationAppPortal;
using AppTemplate.PresentationAppPortal.Common.Hosting;
using AppTemplate.PresentationAppPortal.Common.Security;
using AppTemplate.PresentationAppPortal.Components;
//#if (localAuth)
using AppTemplate.PresentationAppPortal.Features.Auth.Composition;
//#endif
//#if (externalAuth)
using AppTemplate.PresentationAppPortal.Features.ExternalIdentity.Composition;
//#endif

var builder = WebApplication.CreateBuilder(args);

builder.Logging.ClearProviders();

builder.Logging.AddJsonConsole(options => options.IncludeScopes = true);

builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);

PresentationAppPortalComposition.AddServices(builder.Services, builder.Configuration);

var app = builder.Build();

app.UseTrustedForwardedHeaders();
app.UseCallerOrigin();
app.UseSecurityHeaders();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
}

app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
//#if (!publicApi)

app.UseAuthentication();
app.UseAuthorization();
//#endif

app.UseAntiforgery();

app.MapStaticAssets().AllowAnonymous();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode()
    .AllowAnonymousPages();
/*#if (localAuth)*/

app.MapCookieSessionEndpoints();
/*#elseif (externalAuth)

app.MapExternalSignInEndpoints();
#endif*/

app.MapHealthEndpoints();

await app.RunAsync();
