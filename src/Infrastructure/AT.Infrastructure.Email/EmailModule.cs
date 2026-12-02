//#if (reminders)
using AppTemplate.Application.Features.Reminders.Ports.ReminderNotifier;
//#endif
using AppTemplate.Infrastructure.Email.Common.Options;
//#if (reminders)
using AppTemplate.Infrastructure.Email.Features.Reminders;
//#endif
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AppTemplate.Infrastructure.Email;

public static class EmailModule
{
    public static IServiceCollection AddEmailModule(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        RetiredSettings.Refuse(configuration);

        services.AddOptions<EmailOptions>()
            .Bind(configuration.GetSection(EmailOptions.SectionName))
            .ValidateOnStart();

        EmailTransports.Add(services, configuration);
        //#if (reminders)

        services.AddScoped<IReminderNotifier, EmailReminderNotifier>();
        //#endif

        return services;
    }
}
