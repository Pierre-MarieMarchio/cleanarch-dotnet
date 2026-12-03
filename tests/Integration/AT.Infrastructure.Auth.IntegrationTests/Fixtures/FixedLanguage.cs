using AppTemplate.Application.Core.Common.Localization;

namespace AppTemplate.Infrastructure.Auth.IntegrationTests.Fixtures;

internal sealed class FixedLanguage(string tag) : ICurrentLanguage
{
    public string Tag => tag;
}
