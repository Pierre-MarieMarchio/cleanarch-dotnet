using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AppTemplate.Infrastructure.Auth.Common.Options;

internal sealed class DataProtectionCertificateExpiryWarning(
    X509Certificate2 certificate,
    TimeProvider clock,
    ILogger<DataProtectionCertificateExpiryWarning> logger) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        var expiredOn = new DateTimeOffset(certificate.NotAfter);

        if (expiredOn <= clock.GetUtcNow())
        {
            logger.LogWarning(
                "'{Key}' names a certificate that expired on {ExpiredOn:O}. It still encrypts the Data " +
                "Protection key ring, whose strength does not depend on that date; replace it, keeping " +
                "this one as the previous certificate, as the deployment guide says.",
                $"{DataProtectionOptions.SectionName}:{nameof(DataProtectionOptions.CertificatePath)}",
                expiredOn.ToUniversalTime());
        }

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
