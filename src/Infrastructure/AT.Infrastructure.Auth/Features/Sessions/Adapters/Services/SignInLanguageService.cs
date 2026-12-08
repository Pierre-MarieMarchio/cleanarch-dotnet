using AppTemplate.Application.Core.Common.Localization;
using AppTemplate.Infrastructure.Auth.Common.Identity;

namespace AppTemplate.Infrastructure.Auth.Features.Sessions.Adapters.Services;

internal sealed class SignInLanguageService(IAppUserDirectory directory, ICurrentLanguage currentLanguage)
{
    internal async Task RememberAsync(Guid userId, CancellationToken cancellationToken)
    {
        if (await directory.FindByIdAsync(userId, cancellationToken) is { } user)
        {
            user.Language = currentLanguage.Tag;
        }
    }
}
