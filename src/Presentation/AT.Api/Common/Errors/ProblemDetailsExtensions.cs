using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace AppTemplate.Api.Common.Errors;

internal static class ProblemDetailsExtensions
{
    public static IServiceCollection AddApiProblemDetails(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddOptions<ProblemTypeOptions>()
            .BindConfiguration(ProblemTypeOptions.SectionName)
            .ValidateOnStart();

        services.AddSingleton<IValidateOptions<ProblemTypeOptions>, ProblemTypeOptionsValidator>();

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
        var defaults = context.RequestServices.GetRequiredService<IOptions<ApiBehaviorOptions>>().Value.ClientErrorMapping;

        if (defaults.TryGetValue(status, out var error) && string.Equals(problem.Type, error.Link, StringComparison.Ordinal))
        {
            problem.Type = null;
        }
    }
}
