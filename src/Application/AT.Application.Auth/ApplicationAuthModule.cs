using AppTemplate.Application.Auth.Common.Policies;
//#if (accessKeys)
using AppTemplate.Application.Auth.Features.AccessKeys.Configuration.Options;
//#endif
using AppTemplate.Application.Auth.Features.Sessions.UseCases.Commands.Login;
using AppTemplate.Application.Core;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
//#if (accessKeys)
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
//#endif

namespace AppTemplate.Application.Auth;

public static class ApplicationAuthModule
{
    public static IServiceCollection AddAuthApplication(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddValidatorsFromAssemblyContaining<LoginCommandValidator>(
            lifetime: ServiceLifetime.Scoped,
            includeInternalTypes: true);

        services.AddScoped<ReAuthenticationPolicy>();
        services.AddScoped<CredentialInvalidationPolicy>();
        services.AddScoped<AccountDeletionPolicy>();
        services.AddScoped<AccountEnrolmentPolicy>();
        services.AddScoped<SignInCompletionPolicy>();
        //#if (accessKeys)

        services.AddOptions<AccessKeysOptions>()
            .BindConfiguration(AccessKeysOptions.SectionName)
            .ValidateOnStart();
        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IValidateOptions<AccessKeysOptions>, AccessKeysOptionsValidator>());
        //#endif

        return services.AddUseCasePipeline();
    }
}
