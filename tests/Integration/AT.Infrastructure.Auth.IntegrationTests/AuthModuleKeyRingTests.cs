using AppTemplate.Infrastructure.Auth.Common.Contexts;
using AppTemplate.Infrastructure.Auth.IntegrationTests.Fixtures;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Auth.IntegrationTests;

public sealed class AuthModuleKeyRingTests(GrantTableFixture database, CertificateFolder certificates)
    : IClassFixture<GrantTableFixture>, IClassFixture<CertificateFolder>
{
    private const string _clearKeyWarning = "the key below is in an unencrypted form";

    [Fact]
    public async Task WithACertificate_AKeyWrittenToTheTable_IsEncrypted()
    {
        await using var provider = database.ComposeWith(Certificate("Certificate", certificates.Write("encrypting")));

        string xml = await StoredXmlAsync(provider, CreateKey(provider));

        xml.ShouldContain("encryptedSecret");
        xml.ShouldNotContain(
            _clearKeyWarning,
            customMessage: "whoever reads the table would hold the key that signs reset, confirmation and " +
            "email-change tokens and passkey ceremony states.");
    }

    [Fact]
    public async Task WithoutACertificate_AKeyIsWrittenToTheTableInClear_AsBefore()
    {
        var provider = database.Services;

        string xml = await StoredXmlAsync(provider, CreateKey(provider));

        xml.ShouldContain(_clearKeyWarning);
        xml.ShouldNotContain("encryptedSecret");
    }

    [Fact]
    public async Task AKeyTheReplacedCertificateProtected_IsReadWithItAsThePreviousCertificate()
    {
        var replaced = certificates.Write("replaced");
        Guid keyId;

        await using (var before = database.ComposeWith(Certificate("Certificate", replaced)))
        {
            keyId = CreateKey(before);
        }

        await using var after = database.ComposeWith(new Dictionary<string, string?>(
            Certificate("Certificate", certificates.Write("replacing"))
                .Concat(Certificate("PreviousCertificate", replaced)),
            StringComparer.Ordinal));

        after.GetRequiredService<IKeyManager>().GetAllKeys().Single(key => key.KeyId == keyId).Descriptor
            .ShouldNotBeNull(
                "the key in use when the certificate was replaced stays the default key until it expires: " +
                "a host that cannot decrypt it fails every mailed token and passkey ceremony.");
    }

    private static Dictionary<string, string?> Certificate(string key, (string Path, string Password) file) =>
        new(StringComparer.Ordinal)
        {
            [$"DataProtection:{key}Path"] = file.Path,
            [$"DataProtection:{key}Password"] = file.Password,
        };

    private static Guid CreateKey(IServiceProvider provider) =>
        provider.GetRequiredService<IKeyManager>()
            .CreateNewKey(DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(90))
            .KeyId;

    private static async Task<string> StoredXmlAsync(IServiceProvider provider, Guid keyId)
    {
        await using var scope = provider.CreateAsyncScope();

        var row = await scope.ServiceProvider.GetRequiredService<AuthDbContext>().DataProtectionKeys
            .AsNoTracking()
            .SingleAsync(key => key.FriendlyName == $"key-{keyId:D}", TestContext.Current.CancellationToken);

        return row.Xml ?? string.Empty;
    }
}
