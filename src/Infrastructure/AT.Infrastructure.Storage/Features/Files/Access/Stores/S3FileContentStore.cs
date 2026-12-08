using System.Net;
using Amazon.S3;
using Amazon.S3.Model;
using AppTemplate.Application.Features.Files.Ports.FileContentStore;
using AppTemplate.Infrastructure.Storage.Common.Budgets;
using AppTemplate.Infrastructure.Storage.Features.Files.Adapters.Services;
using AppTemplate.Infrastructure.Storage.Features.Files.Configuration.Options;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace AppTemplate.Infrastructure.Storage.Features.Files.Access.Stores;

internal sealed class S3FileContentStore(
    IAmazonS3 client,
    [FromKeyedServices(BucketClientFactory.WritingClientKey)] IAmazonS3 writer,
    IOptions<FilesStorageS3Options> options) : IFileContentStore
{
    internal const int MaxKeysPerDeletion = 1000;

    private const int _sha256DigestLength = 32;

    private const string _missingKeyCode = "NoSuchKey";

    private static readonly HashSet<string> _contentMismatchCodes = new(StringComparer.Ordinal)
    {
        "BadDigest",
        "IncompleteBody",
        "InvalidDigest",
        "XAmzContentChecksumMismatch",
        "XAmzContentSHA256Mismatch",
    };

    public async Task<ContentWriteOutcome> WriteAsync(
        string objectKey,
        Stream content,
        string declaredMediaType,
        long sizeInBytes,
        string sha256Hex,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(objectKey);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentException.ThrowIfNullOrWhiteSpace(declaredMediaType);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sizeInBytes);
        string checksum = Base64DigestOf(sha256Hex);

        if (content.CanSeek && content.Length - content.Position != sizeInBytes)
        {
            return ContentWriteOutcome.ContentMismatch;
        }

        var request = new PutObjectRequest
        {
            BucketName = options.Value.BucketName,
            Key = objectKey,
            InputStream = content,
            AutoCloseStream = false,
            ContentType = declaredMediaType,
            ChecksumSHA256 = checksum,
        };
        request.Headers.ContentLength = sizeInBytes;

        using var budget = BucketBudget.StartWrite(sizeInBytes, cancellationToken);

        try
        {
            await writer.PutObjectAsync(request, budget.Token);
        }
        catch (AmazonS3Exception exception) when (exception.ErrorCode is { } code && _contentMismatchCodes.Contains(code))
        {
            return ContentWriteOutcome.ContentMismatch;
        }

        return ContentWriteOutcome.Written;
    }

    public async Task<Stream?> OpenReadAsync(string objectKey, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(objectKey);

        using var budget = BucketBudget.Start(cancellationToken);

        try
        {
            var response = await client.GetObjectAsync(
                new GetObjectRequest { BucketName = options.Value.BucketName, Key = objectKey },
                budget.Token);

            return response.ResponseStream;
        }
        catch (AmazonS3Exception exception) when (IsMissingKey(exception))
        {
            return null;
        }
    }

    public async Task<byte[]?> ReadHeadAsync(string objectKey, int length, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(objectKey);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(length);

        using var budget = BucketBudget.Start(cancellationToken);

        try
        {
            using var response = await client.GetObjectAsync(
                new GetObjectRequest
                {
                    BucketName = options.Value.BucketName,
                    Key = objectKey,
                    ByteRange = new ByteRange(0, length - 1),
                },
                budget.Token);

            byte[] head = new byte[length];
            int read = await response.ResponseStream.ReadAtLeastAsync(
                head, length, throwOnEndOfStream: false, budget.Token);

            return head[..read];
        }
        catch (AmazonS3Exception exception) when (IsMissingKey(exception))
        {
            return null;
        }
    }

    public async Task<StoredObjectDescription?> DescribeAsync(
        string objectKey,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(objectKey);

        using var budget = BucketBudget.Start(cancellationToken);

        GetObjectMetadataResponse metadata;

        try
        {
            metadata = await client.GetObjectMetadataAsync(
                new GetObjectMetadataRequest
                {
                    BucketName = options.Value.BucketName,
                    Key = objectKey,

                    ChecksumMode = ChecksumMode.ENABLED,
                },
                budget.Token);
        }
        catch (AmazonS3Exception exception) when (exception.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        return new StoredObjectDescription(metadata.ContentLength, HexChecksumOf(metadata, objectKey));
    }

    public async Task DeleteAsync(string objectKey, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(objectKey);

        using var budget = BucketBudget.Start(cancellationToken);

        try
        {
            await client.DeleteObjectAsync(
                new DeleteObjectRequest { BucketName = options.Value.BucketName, Key = objectKey },
                budget.Token);
        }
        catch (AmazonS3Exception exception) when (IsMissingKey(exception))
        {
            // An object the bucket does not hold is already deleted.
        }
    }

    public async Task DeleteManyAsync(
        IReadOnlyCollection<string> objectKeys,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(objectKeys);

        List<Exception> failures = [];
        string[][] batches = [.. objectKeys.Chunk(MaxKeysPerDeletion)];

        foreach (string[] batch in batches)
        {
            try
            {
                await DeleteBatchAsync(batch, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException
                || !cancellationToken.IsCancellationRequested)
            {
                failures.Add(exception);
            }
        }

        if (failures.Count > 0)
        {
            throw new AggregateException(
                $"{failures.Count} of the {batches.Length} deletion batches failed; the others were sent.",
                failures);
        }
    }

    internal static string Base64DigestOf(string sha256Hex)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sha256Hex);

        if (sha256Hex.Length != _sha256DigestLength * 2)
        {
            throw new ArgumentException(
                $"A SHA-256 is {_sha256DigestLength * 2} hexadecimal characters; this one is {sha256Hex.Length}.",
                nameof(sha256Hex));
        }

        return Convert.ToBase64String(Convert.FromHexString(sha256Hex));
    }

    private async Task DeleteBatchAsync(string[] objectKeys, CancellationToken cancellationToken)
    {
        using var budget = BucketBudget.Start(cancellationToken);

        try
        {
            await client.DeleteObjectsAsync(
                new DeleteObjectsRequest
                {
                    BucketName = options.Value.BucketName,
                    Objects = [.. objectKeys.Select(objectKey => new KeyVersion { Key = objectKey })],
                    Quiet = true,
                },
                budget.Token);
        }
        catch (DeleteObjectsException exception) when (exception.Response?.DeleteErrors is { Count: > 0 } errors)
        {
            throw new InvalidOperationException(
                $"The store refused to delete {errors.Count} of {objectKeys.Length} objects, the first " +
                $"'{errors[0].Key}' with '{errors[0].Code}': {errors[0].Message}",
                exception);
        }
    }

    private static bool IsMissingKey(AmazonS3Exception exception) =>
        string.Equals(exception.ErrorCode, _missingKeyCode, StringComparison.Ordinal);

    private static string HexChecksumOf(GetObjectMetadataResponse metadata, string objectKey)
    {
        if (string.IsNullOrWhiteSpace(metadata.ChecksumSHA256))
        {
            throw new InvalidOperationException(
                $"The object stored under '{objectKey}' carries no SHA-256 checksum. Every grant and " +
                "every write this module makes asks the store to record one, so the object was " +
                "stored some other way or the store ignored it.");
        }

        byte[] digest = Convert.FromBase64String(metadata.ChecksumSHA256);

        if (digest.Length != _sha256DigestLength)
        {
            throw new InvalidOperationException(
                $"The object stored under '{objectKey}' reports a SHA-256 of {digest.Length} bytes, " +
                $"and a SHA-256 is {_sha256DigestLength}.");
        }

        return Convert.ToHexStringLower(digest);
    }
}
