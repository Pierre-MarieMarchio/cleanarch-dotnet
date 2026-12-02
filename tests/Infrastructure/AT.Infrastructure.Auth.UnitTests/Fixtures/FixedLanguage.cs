using AppTemplate.Application.Core.Common.Localization;

namespace AppTemplate.Infrastructure.Auth.UnitTests.Fixtures;

internal sealed class FixedLanguage(string tag) : ICurrentLanguage
{
    public string Tag => tag;
}
