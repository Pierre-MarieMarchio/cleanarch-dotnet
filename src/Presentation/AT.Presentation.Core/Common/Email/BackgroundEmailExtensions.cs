using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Presentation.Core.Common.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AppTemplate.Presentation.Core.Common.Email;

public static class BackgroundEmailExtensions
{
    public static IServiceCollection AddBackgroundEmailSender(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddBackgroundScope();
        services.TryAddSingleton<BackgroundEmailSender>();
        services.TryAddSingleton<IBackgroundEmailSender>(provider => provider.GetRequiredService<BackgroundEmailSender>());
        services.AddHostedService<EmailDelivery>();

        return services;
    }
}
