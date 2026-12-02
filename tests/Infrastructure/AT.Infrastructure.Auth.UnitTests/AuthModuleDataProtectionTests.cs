using System.Globalization;
using System.Security.Cryptography.X509Certificates;
using AppTemplate.Infrastructure.Auth.Common.Options;
using AppTemplate.Infrastructure.Auth.UnitTests.Fixtures;
using AppTemplate.Infrastructure.Core.Common.Contexts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Auth.UnitTests;

public sealed class AuthModuleDataProtectionTests(CertificateFolder certificates) : IClassFixture<CertificateFolder>
{
    [Theory]
    [InlineData("a relative path", "CertificatePath")]
    [InlineData("an absent file", "CertificatePath")]
    [InlineData("a wrong password", "CertificatePassword")]
    [InlineData("a certificate without its private key", "CertificatePath")]
    [InlineData("a password without a certificate", "CertificatePassword")]
    [InlineData("a previous certificate without a current one", "PreviousCertificatePath")]
    public void AnUnusableCertificateSetting_StopsTheComposition_NamingItsKey(string setting, string key)
    {
        var exception = Should.Throw<OptionsValidationException>(() => Compose(Settings(setting)));

        exception.Message.ShouldStartWith(
            $"'DataProtection:{key}'",
            customMessage: "a host that composed with this setting would write keys it cannot read, or " +
            "write them in clear while the operator believes them encrypted.");
    }

    [Fact]
    public async Task AnExpiredCertificate_StillComposes_AndIsWarnedAboutAtStart()
    {
        string path = certificates.Write("expired", DateTimeOffset.UtcNow.AddDays(-1));
        var logger = Substitute.For<ILogger<DataProtectionCertificateExpiryWarning>>();

        using var provider = Compose(
            Current(path),
            services => services.AddSingleton(logger));
        await provider.GetServices<IHostedService>().OfType<DataProtectionCertificateExpiryWarning>().Single()
            .StartAsync(TestContext.Current.CancellationToken);

        using var certificate = X509CertificateLoader.LoadPkcs12FromFile(path, CertificateFolder.Password);
        string expiredOn = new DateTimeOffset(certificate.NotAfter).ToUniversalTime()
            .ToString("O", CultureInfo.InvariantCulture);
        var warning = logger.ReceivedCalls().Single(call => call.GetMethodInfo().Name == nameof(ILogger.Log))
            .GetArguments();

        warning[0].ShouldBe(LogLevel.Warning);
        warning[2]!.ToString().ShouldStartWith(
            $"'DataProtection:CertificatePath' names a certificate that expired on {expiredOn}.");
    }

    private Dictionary<string, string?> Settings(string setting) => setting switch
    {
        "a relative path" => Current("keys/data-protection.pfx"),
        "an absent file" => Current(certificates.PathOf("absent")),
        "a wrong password" => new(Current(Valid("wrong-password")), StringComparer.Ordinal)
        {
            ["DataProtection:CertificatePassword"] = "not-the-password",
        },
        "a certificate without its private key" => Current(
            certificates.Write("public-only", DateTimeOffset.UtcNow.AddYears(1), withPrivateKey: false)),
        "a password without a certificate" => new(StringComparer.Ordinal)
        {
            ["DataProtection:CertificatePassword"] = CertificateFolder.Password,
        },
        "a previous certificate without a current one" => new(StringComparer.Ordinal)
        {
            ["DataProtection:PreviousCertificatePath"] = Valid("previous-alone"),
            ["DataProtection:PreviousCertificatePassword"] = CertificateFolder.Password,
        },
        _ => throw new ArgumentOutOfRangeException(nameof(setting), setting, "No such setting case."),
    };

    private string Valid(string name) => certificates.Write(name, DateTimeOffset.UtcNow.AddYears(1));

    private static Dictionary<string, string?> Current(string path) => new(StringComparer.Ordinal)
    {
        ["DataProtection:CertificatePath"] = path,
        ["DataProtection:CertificatePassword"] = CertificateFolder.Password,
    };

    private static ServiceProvider Compose(
        Dictionary<string, string?> settings,
        Action<IServiceCollection>? adjust = null)
    {
        settings["ConnectionStrings:Default"] = DatabaseProvider.DesignTimeConnectionString;

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAccountsCore(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
        adjust?.Invoke(services);

        return services.BuildServiceProvider(validateScopes: true);
    }
}
