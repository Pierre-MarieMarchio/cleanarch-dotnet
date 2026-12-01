using AppTemplate.Application.Core.Common.Localization;
using AppTemplate.Presentation.Core;

namespace AppTemplate.Api.Common.Localization;

internal static class RequestLanguageExtensions
{
    public static IServiceCollection AddRequestLanguage(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentLanguage, RequestLanguage>();

        return services.AddLocalizationOptions();
    }
}
