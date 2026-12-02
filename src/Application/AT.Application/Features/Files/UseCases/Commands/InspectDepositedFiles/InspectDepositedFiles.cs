using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Application.Core.Common.Results;
using AppTemplate.Application.Features.Files.Configuration.Options;
using AppTemplate.Application.Features.Files.Model.Policies;
using AppTemplate.Application.Features.Files.Ports.FileContentScanner;
using AppTemplate.Application.Features.Files.Ports.FileContentStore;
using AppTemplate.Domain.Features.Files.Model.Entities;
using AppTemplate.Domain.Features.Files.Repositories;
using Mediator;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AppTemplate.Application.Features.Files.UseCases.Commands.InspectDepositedFiles;

public sealed record InspectDepositedFilesCommand(int BatchSize) : ICommand<Result<int>>;

public sealed class InspectDepositedFilesCommandHandler(
    IStoredFileRepository repository,
    IFileContentStore content,
    IFileContentScanner scanner,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    ILeaderLease lease,
    IOptions<FilesOptions> options,
    ILogger<InspectDepositedFilesCommandHandler> logger) : ICommandHandler<InspectDepositedFilesCommand, Result<int>>
{
    private const string _leaseName = "apptemplate.files.inspect-deposited";

    public async ValueTask<Result<int>> Handle(InspectDepositedFilesCommand command, CancellationToken cancellationToken)
    {
        int decided = 0;

        await lease.TryRunExclusivelyAsync(
            _leaseName,
            async cancellationToken => decided = await InspectBatchAsync(command.BatchSize, cancellationToken),
            cancellationToken);

        return decided;
    }

    private async Task<int> InspectBatchAsync(int batchSize, CancellationToken cancellationToken)
    {
        var candidates = await repository.GetDepositedAsync(
            timeProvider.GetUtcNow(),
            batchSize,
            cancellationToken);

        int decided = 0;
        int deferred = 0;

        foreach (var storedFile in candidates)
        {
            (var verdict, var scan) = await InspectAsync(storedFile, cancellationToken);
            var now = timeProvider.GetUtcNow();

            if (verdict == ContentDecision.Retry)
            {
                storedFile.DeferInspection(now);
            }
            else
            {
                Apply(verdict, storedFile, scan, now);
            }

            if (!await TrySaveAsync(storedFile, cancellationToken))
            {
                break;
            }

            if (verdict == ContentDecision.Retry)
            {
                deferred++;
            }
            else
            {
                decided++;
            }
        }

        ReportDeferrals(deferred);

        return decided;
    }

    private Task<bool> TrySaveAsync(StoredFile storedFile, CancellationToken cancellationToken) =>
        unitOfWork.TrySaveAsync(logger, "Stored file", storedFile.Id, cancellationToken);

    private async Task<(ContentDecision Verdict, FileScanOutcome? Scan)> InspectAsync(
        StoredFile storedFile,
        CancellationToken cancellationToken)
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

    private void Apply(ContentDecision verdict, StoredFile storedFile, FileScanOutcome? scan, DateTimeOffset now)
    {
        if (verdict == ContentDecision.Release)
        {
            storedFile.MakeAvailable(now);

            return;
        }

        storedFile.Quarantine(now);

        logger.LogError(
            "Stored file {StoredFileId} was quarantined. Category {Category}, declared " +
            "{DeclaredMediaType}, scan {ScanStatus}, signature {MalwareSignature}.",
            storedFile.Id,
            storedFile.Category.Value,
            storedFile.DeclaredMediaType.Value,
            scan?.Status.ToString() ?? "skipped",
            scan?.MalwareSignature ?? "none");
    }

    private void ReportDeferrals(int deferred)
    {
        if (deferred > 0)
        {
            logger.LogWarning(
                "{Deferred} deposited files could not be inspected; each stays unavailable and is " +
                "offered again after its backoff.",
                deferred);
        }
    }
}
