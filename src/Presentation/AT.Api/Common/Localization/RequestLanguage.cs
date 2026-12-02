using AppTemplate.Application.Core.Common.Localization;
using AppTemplate.Presentation.Core.Common.Localization;
using Microsoft.Extensions.Options;

namespace AppTemplate.Api.Common.Localization;

internal sealed class RequestLanguage(
    IHttpContextAccessor httpContextAccessor,
    IOptions<LocalizationOptions> options) : ICurrentLanguage
{
    public string Tag => Preferred(httpContextAccessor.HttpContext?.Request) ?? options.Value.DefaultCulture;

    private static string? Preferred(HttpRequest? request) =>
        request?.GetTypedHeaders().AcceptLanguage
            .Where(language => language.Quality is not 0)
            .OrderByDescending(language => language.Quality ?? 1)
            .Select(language => language.Value.Value)
            .FirstOrDefault(CurrentLanguage.IsWellFormed);
}
