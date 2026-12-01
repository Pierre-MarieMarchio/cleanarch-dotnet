using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace AppTemplate.Infrastructure.Auth.IntegrationTests.Fixtures;

public sealed class CertificateFolder : IDisposable
{
    private const string _password = "data-protection-tests";

    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("data-protection-certificates-");

    internal (string Path, string Password) Write(string name)
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest($"CN={name}", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1));

        string path = Path.Combine(_folder.FullName, $"{name}.pfx");
        File.WriteAllBytes(path, certificate.ExportPkcs12(Pkcs12ExportPbeParameters.Pbes2Aes256Sha256, _password));

        return (path, _password);
    }

    public void Dispose() => _folder.Delete(recursive: true);
}
