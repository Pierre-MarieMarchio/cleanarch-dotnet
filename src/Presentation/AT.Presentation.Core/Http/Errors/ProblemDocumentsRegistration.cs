using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace AppTemplate.Presentation.Core.Http.Errors;

public static class ProblemDocumentsRegistration
{
    public static IServiceCollection AddProblemDocuments(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddOptions<ProblemTypesOptions>()
            .BindConfiguration(ProblemTypesOptions.SectionName)
            .ValidateOnStart();

        services.AddSingleton<IValidateOptions<ProblemTypesOptions>, ProblemTypesOptionsValidator>();

        services.AddProblemDetails(options => options.CustomizeProblemDetails = Customise);

        services.AddExceptionHandler<GlobalExceptionHandler>();

        return services;
    }

    internal static void Customise(ProblemDetailsContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        ForgetTheFrameworksDefaultType(context.ProblemDetails, context.HttpContext);
        ProblemDetailsNormaliser.Normalise(context.ProblemDetails, context.HttpContext);
    }

    private static void ForgetTheFrameworksDefaultType(ProblemDetails problem, HttpContext context)
    {
        int status = problem.Status ?? context.Response.StatusCode;

        if (problem.Type is not null
            && string.Equals(problem.Type, TypedResults.Problem(statusCode: status).ProblemDetails.Type, StringComparison.Ordinal))
        {
            problem.Type = null;
        }
    }
}
