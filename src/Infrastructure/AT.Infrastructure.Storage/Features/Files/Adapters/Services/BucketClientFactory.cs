using Amazon;
using Amazon.Runtime;
using Amazon.S3;
using AppTemplate.Infrastructure.Storage.Common.Budgets;
using AppTemplate.Infrastructure.Storage.Features.Files.Configuration.Options;

namespace AppTemplate.Infrastructure.Storage.Features.Files.Adapters.Services;

internal static class BucketClientFactory
{
    internal const string SigningClientKey = "AppTemplate.Storage.Signing";

    internal const string WritingClientKey = "AppTemplate.Storage.Writing";

    internal static IAmazonS3 Create(FilesStorageS3Options options)
    {
        ArgumentNullException.ThrowIfNull(options);

        return ClientFor(options, options.Endpoint);
    }

    internal static IAmazonS3 CreateForSigning(FilesStorageS3Options options)
    {
        ArgumentNullException.ThrowIfNull(options);

        return ClientFor(options, options.SigningEndpoint);
    }

    internal static IAmazonS3 CreateForWriting(FilesStorageS3Options options)
    {
        ArgumentNullException.ThrowIfNull(options);

        return ClientFor(options, options.Endpoint, Timeout.InfiniteTimeSpan);
    }

    private static AmazonS3Client ClientFor(
        FilesStorageS3Options options,
        string endpoint,
        TimeSpan? attemptTimeout = null)
    {
        var configuration = new AmazonS3Config
        {
            ForcePathStyle = options.ForcePathStyle,
            Timeout = attemptTimeout ?? BucketBudget.AttemptTimeout,
            MaxErrorRetry = BucketBudget.MaxRetryAttempts,

            RetryMode = RequestRetryMode.Standard,
        };

        if (string.IsNullOrWhiteSpace(endpoint))
        {
            configuration.RegionEndpoint = RegionEndpoint.GetBySystemName(options.Region);
        }
        else
        {
            configuration.ServiceURL = endpoint;
            configuration.AuthenticationRegion = options.Region;
        }

        return string.IsNullOrWhiteSpace(options.AccessKeyId)
            ? new AmazonS3Client(configuration)
            : new AmazonS3Client(
                new BasicAWSCredentials(options.AccessKeyId, options.SecretAccessKey),
                configuration);
    }
}
