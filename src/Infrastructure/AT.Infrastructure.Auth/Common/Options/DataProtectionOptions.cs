using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace AppTemplate.Infrastructure.Auth.Common.Options;

public sealed class DataProtectionOptions
{
    public const string SectionName = "DataProtection";

    public string? CertificatePath { get; set; }

    public string? CertificatePassword { get; set; }

    public string? PreviousCertificatePath { get; set; }

    public string? PreviousCertificatePassword { get; set; }
}

internal sealed record DataProtectionCertificates(X509Certificate2 Current, X509Certificate2? Previous)
{
    internal static DataProtectionCertificates? Load(IConfiguration configuration)
    {
        var options = configuration.GetSection(DataProtectionOptions.SectionName).Get<DataProtectionOptions>()
            ?? new DataProtectionOptions();

        var current = LoadOne(
            nameof(DataProtectionOptions.CertificatePath),
            options.CertificatePath,
            nameof(DataProtectionOptions.CertificatePassword),
            options.CertificatePassword);
        var previous = LoadOne(
            nameof(DataProtectionOptions.PreviousCertificatePath),
            options.PreviousCertificatePath,
            nameof(DataProtectionOptions.PreviousCertificatePassword),
            options.PreviousCertificatePassword);

        if (current is not null)
        {
            return new DataProtectionCertificates(current, previous);
        }

        if (previous is not null)
        {
            previous.Dispose();

            throw Refused(
                nameof(DataProtectionOptions.PreviousCertificatePath),
                "only reads the keys a replaced certificate protected, and needs " +
                $"'{Key(nameof(DataProtectionOptions.CertificatePath))}' to protect the new ones.");
        }

        return null;
    }

    private static X509Certificate2? LoadOne(string pathKey, string? path, string passwordKey, string? password)
    {
        if (string.IsNullOrEmpty(path))
        {
            return string.IsNullOrEmpty(password)
                ? null
                : throw Refused(passwordKey, $"is set without '{Key(pathKey)}'.");
        }

        if (!Path.IsPathFullyQualified(path))
        {
            throw Refused(pathKey, "must be an absolute path.");
        }

        if (!File.Exists(path))
        {
            throw Refused(pathKey, $"names no file: '{path}'.");
        }

        var certificate = Open(path, passwordKey, password);

        using var privateKey = certificate.GetRSAPrivateKey();

        if (privateKey is null)
        {
            certificate.Dispose();

            throw Refused(
                pathKey,
                $"names '{path}', which holds no RSA private key: the key ring is encrypted with the " +
                "certificate's RSA key, so the file must carry it.");
        }

        return certificate;
    }

    private static X509Certificate2 Open(string path, string passwordKey, string? password)
    {
        try
        {
            return X509CertificateLoader.LoadPkcs12FromFile(path, password);
        }
        catch (CryptographicException exception)
        {
            throw Refused(
                passwordKey,
                $"does not open '{path}': the password is wrong, or the file is not a PKCS#12 (.pfx) " +
                $"file. {exception.Message}");
        }
    }

    private static string Key(string key) => $"{DataProtectionOptions.SectionName}:{key}";

    private static OptionsValidationException Refused(string key, string reason) =>
        new(Microsoft.Extensions.Options.Options.DefaultName, typeof(DataProtectionOptions), [$"'{Key(key)}' {reason}"]);
}
