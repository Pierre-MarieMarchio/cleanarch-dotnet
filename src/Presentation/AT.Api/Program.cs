using AppTemplate.Api;
using AppTemplate.Api.Common.Hosting;
using AppTemplate.Api.Common.Security;
/*#if (publicApi)
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
#endif*/
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);
/*#if (sqlite)

DevelopmentOnlyDatabase.RefuseOutsideDevelopment(builder.Environment);
#endif*/

builder.Logging.ClearProviders();

builder.Logging.AddJsonConsole(options => options.IncludeScopes = true);

builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);

ApiComposition.AddServices(builder.Services, builder.Configuration);

var app = builder.Build();

app.UseHttpPipeline(
    app.Environment.IsDevelopment() ? ApiReferenceContentSecurityPolicy.For : null);

//#if (!publicApi)
app.UseAuthentication();
//#endif
app.UseAuthorization();

app.MapControllers();

/*#if (publicApi)
var schemes = await app.Services.GetRequiredService<IAuthenticationSchemeProvider>()
    .GetAllSchemesAsync();

if (schemes.Any() is false)
{
    var unauthorized = app.Services.GetRequiredService<IActionDescriptorCollectionProvider>()
        .ActionDescriptors.Items
        .OfType<ControllerActionDescriptor>()
        .Where(action => action.EndpointMetadata.OfType<IAuthorizeData>().Any()
            && action.EndpointMetadata.OfType<IAllowAnonymous>().Any() is false)
        .Select(action => action.DisplayName)
        .Order(StringComparer.Ordinal)
        .ToList();

    if (unauthorized.Count > 0)
    {
        throw new InvalidOperationException(
            "This API authenticates nobody, so [Authorize] cannot be satisfied on: "
            + string.Join(", ", unauthorized)
            + ". Remove the attribute, or bring an authentication scheme back.");
    }
}
#endif*/

app.MapApiHealthEndpoints();

if (BuildTimeOpenApiDocument.IsBeingGenerated)
{
    return;
}

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();

    app.MapScalarApiReference(options => options.WithNonce()).AllowAnonymous();

    await app.MigrateAndSeedForDevelopmentAsync();
}

await app.RunAsync();
