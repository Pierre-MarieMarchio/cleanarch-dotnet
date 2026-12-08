using AppTemplate.Application.Features.Files.Configuration.Options;
using AppTemplate.Application.Features.Files.Model.Policies;
using AppTemplate.Application.Features.Files.Ports.FileContentScanner;
using AppTemplate.Application.Features.Files.Ports.FileContentStore;
using AppTemplate.Domain.Features.Files.Model.Entities;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AppTemplate.Application.Features.Files.Services;

internal sealed class DepositedFileInspectionService(
    IFileContentStore content,
    IFileContentScanner scanner,
    IOptions<FilesOptions> options,
    ILogger<DepositedFileInspectionService> logger) : IDepositedFileInspectionService
{
    public async Task<(ContentDecision Verdict, FileScanOutcome? Scan)> InspectAsync(
        StoredFile storedFile,
        CancellationToken cancellationToken = default)
    {
        var category = options.Value.Find(storedFile.Category);
        bool scans = category?.Scan ?? true;
        bool verifiesSignature = category?.VerifySignature ?? true;

        try
        {
            return scans
                ? await ScanWholeAsync(storedFile, verifiesSignature, cancellationToken)
                : await VerifyHeadAsync(storedFile, verifiesSignature, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException
            || !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(
                exception,
                "The content under '{ObjectKey}' could not be read for inspection; it is deferred.",
                storedFile.ObjectKey.Value);

            return (ContentDecision.Retry, FileScanOutcome.Unavailable);
        }
    }

    private async Task<(ContentDecision Verdict, FileScanOutcome? Scan)> ScanWholeAsync(
        StoredFile storedFile,
        bool verifiesSignature,
        CancellationToken cancellationToken)
    {
        string objectKey = storedFile.ObjectKey.Value;

        await using var stream = await content.OpenReadAsync(objectKey, cancellationToken);

        if (stream is null)
        {
            return NothingStoredUnder(objectKey);
        }

        byte[] head = new byte[StoredFileContentPolicy.MaxHeadBytes];
        int read = await stream.ReadAtLeastAsync(head, head.Length, throwOnEndOfStream: false, cancellationToken);

        await using var whole = new ReplayedHeadStream(head.AsMemory(0, read), stream);
        var scan = await scanner.ScanAsync(objectKey, whole, storedFile.Size.Bytes, cancellationToken);

        var verdict = StoredFileContentPolicy.Decide(
            storedFile.DeclaredMediaType,
            scan,
            head.AsSpan(0, read),
            verifiesSignature);

        return (verdict, scan);
    }

    private async Task<(ContentDecision Verdict, FileScanOutcome? Scan)> VerifyHeadAsync(
        StoredFile storedFile,
        bool verifiesSignature,
        CancellationToken cancellationToken)
    {
        string objectKey = storedFile.ObjectKey.Value;

        byte[]? head = await content.ReadHeadAsync(objectKey, StoredFileContentPolicy.MaxHeadBytes, cancellationToken);

        if (head is null)
        {
            return NothingStoredUnder(objectKey);
        }

        var verdict = StoredFileContentPolicy.Decide(storedFile.DeclaredMediaType, null, head, verifiesSignature);

        return (verdict, null);
    }

    private (ContentDecision Verdict, FileScanOutcome? Scan) NothingStoredUnder(string objectKey)
    {
        logger.LogError(
            "Nothing is stored under '{ObjectKey}', although a file's deposit was confirmed " +
            "against it. The file is quarantined and its row kept for an investigation.",
            objectKey);

        return (ContentDecision.Quarantine, null);
    }

    private sealed class ReplayedHeadStream(ReadOnlyMemory<byte> head, Stream rest) : Stream
    {
        private ReadOnlyMemory<byte> _head = head;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            if (_head.IsEmpty)
            {
                return rest.Read(buffer);
            }

            int copied = Math.Min(buffer.Length, _head.Length);
            _head.Span[..copied].CopyTo(buffer);
            _head = _head[copied..];

            return copied;
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (_head.IsEmpty)
            {
                return rest.ReadAsync(buffer, cancellationToken);
            }

            cancellationToken.ThrowIfCancellationRequested();

            return ValueTask.FromResult(Read(buffer.Span));
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
