using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Application.Core.Common.Results;
using AppTemplate.Application.Features.Files.Model.Policies;
using AppTemplate.Application.Features.Files.Ports.FileContentScanner;
using AppTemplate.Application.Features.Files.Services;
using AppTemplate.Domain.Features.Files.Model.Entities;
using AppTemplate.Domain.Features.Files.Repositories;
using Mediator;
using Microsoft.Extensions.Logging;

namespace AppTemplate.Application.Features.Files.UseCases.Commands.InspectDepositedFiles;

public sealed record InspectDepositedFilesCommand(int BatchSize) : ICommand<Result<int>>;

public sealed class InspectDepositedFilesCommandHandler(
    IStoredFileRepository repository,
    IDepositedFileInspectionService inspector,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    ILeaderLease lease,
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
            (var verdict, var scan) = await inspector.InspectAsync(storedFile, cancellationToken);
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
