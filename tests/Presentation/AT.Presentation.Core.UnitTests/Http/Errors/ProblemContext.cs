using AppTemplate.Presentation.Core.Http.Errors;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace AppTemplate.Presentation.Core.UnitTests.Http.Errors;

internal static class ProblemContext
{
    internal static DefaultHttpContext Create(string? problemTypeBaseUri = null)
    {
        var problemTypes = new ProblemTypesOptions();

        if (problemTypeBaseUri is not null)
        {
            problemTypes.BaseUri = problemTypeBaseUri;
        }

        var services = new ServiceCollection();
        services.AddSingleton(Options.Create(problemTypes));

        return new DefaultHttpContext
        {
            RequestServices = services.BuildServiceProvider(),
            TraceIdentifier = $"trace-{Guid.NewGuid():N}",
        };
    }
}
