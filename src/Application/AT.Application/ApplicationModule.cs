using AppTemplate.Application.Core;
//#if (files)
using AppTemplate.Application.Features.Files.Configuration.Options;
//#endif
//#if (reminders)
using AppTemplate.Application.Features.Reminders.Configuration.Options;
//#endif
using FluentValidation;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
//#if (files || reminders)
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
//#endif

namespace AppTemplate.Application;

public static class ApplicationModule
{
    public static IServiceCollection AddApplicationModule(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        var assembly = typeof(ApplicationModule).Assembly;

        services.AddValidatorsFromAssembly(assembly, ServiceLifetime.Scoped, includeInternalTypes: true);
        services.AddUseCasePipeline();
        //#if (reminders)

        services.AddOptions<RemindersOptions>()
            .Bind(configuration.GetSection(RemindersOptions.SectionName))
            .ValidateOnStart();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<RemindersOptions>, RemindersOptionsValidator>());
        //#endif
        //#if (files)

        services.AddOptions<FilesOptions>()
            .Bind(configuration.GetSection(FilesOptions.SectionName))
            .ValidateOnStart();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<FilesOptions>, FilesOptionsValidator>());
        //#endif

        return services.AddFeatureServices(assembly);
    }
}
