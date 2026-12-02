using AppTemplate.Application.Core.Common.Localization;
using Microsoft.Extensions.Options;

namespace AppTemplate.Presentation.Core.Common.Localization;

internal sealed class ConfiguredLanguage(IOptions<LocalizationOptions> options) : ICurrentLanguage
{
    public string Tag => options.Value.DefaultCulture;
}
