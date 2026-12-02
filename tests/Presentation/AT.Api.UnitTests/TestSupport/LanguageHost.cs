using AppTemplate.Api.Common.Localization;
using AppTemplate.Application.Core.Common.Ports;
//#if (localAuth)
using AppTemplate.Infrastructure.Auth;
//#endif
using AppTemplate.Infrastructure.Core.Common.Contexts;
using AppTemplate.Infrastructure.Email;
using AppTemplate.Presentation.Core.Common.Jobs;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NSubstitute;

namespace AppTemplate.Api.UnitTests.TestSupport;

internal sealed class LanguageHost : IAsyncDisposable
{
    private readonly ServiceProvider _services;

    private LanguageHost(ServiceProvider services) => _services = services;

    public RecordingEmailSender Mails => _services.GetRequiredService<RecordingEmailSender>();

    public static LanguageHost Build(string defaultCulture)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                ["ConnectionStrings:Default"] = DatabaseProvider.DesignTimeConnectionString,
                ["Localization:DefaultCulture"] = defaultCulture,
            })
            .Build();

        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddLogging();
        services.AddSingleton(ProductionEnvironment());
        services.AddBackgroundScope();
        services.AddRequestLanguage();
        services.AddEmailModule(configuration);
        //#if (localAuth)
        services.AddAccountsCore(configuration);
        services.AddSessionTokens(configuration);
        //#endif
        services.AddSingleton<RecordingEmailSender>();
        services.AddSingleton<IEmailSender>(provider => provider.GetRequiredService<RecordingEmailSender>());

        return new LanguageHost(services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true }));
    }

    public AsyncServiceScope RequestScope(string? acceptLanguage)
    {
        var request = new DefaultHttpContext();

        if (acceptLanguage is not null)
        {
            request.Request.Headers.AcceptLanguage = acceptLanguage;
        }

        _services.GetRequiredService<IHttpContextAccessor>().HttpContext = request;

        return _services.CreateAsyncScope();
    }

    public AsyncServiceScope BackgroundScope()
    {
        _services.GetRequiredService<IHttpContextAccessor>().HttpContext = null;

        return _services.GetRequiredService<IServiceScopeFactory>().CreateBackgroundScope();
    }

    public ValueTask DisposeAsync() => _services.DisposeAsync();

    private static IHostEnvironment ProductionEnvironment()
    {
        var environment = Substitute.For<IHostEnvironment>();
        environment.EnvironmentName.Returns(Environments.Production);

        return environment;
    }
}

internal sealed class RecordingEmailSender : IEmailSender
{
    public List<string> Subjects { get; } = [];

    public Task SendAsync(string recipient, EmailMessage message, CancellationToken cancellationToken = default)
    {
        Subjects.Add(message.Subject);

        return Task.CompletedTask;
    }
}
