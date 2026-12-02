using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace AppTemplate.Infrastructure.Auth.UnitTests.Fixtures;

public sealed class CertificateFolder : IDisposable
{
    internal const string Password = "data-protection-tests";

    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("data-protection-certificates-");

    internal string PathOf(string name) => Path.Combine(_folder.FullName, $"{name}.pfx");

    internal string Write(string name, DateTimeOffset notAfter, bool withPrivateKey = true)
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest($"CN={name}", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var certificate = request.CreateSelfSigned(notAfter.AddYears(-1), notAfter);
        using var exported = withPrivateKey ? certificate : X509CertificateLoader.LoadCertificate(certificate.RawData);

        string path = PathOf(name);
        File.WriteAllBytes(path, exported.ExportPkcs12(Pkcs12ExportPbeParameters.Pbes2Aes256Sha256, Password));

        return path;
    }

    public void Dispose() => _folder.Delete(recursive: true);
}
