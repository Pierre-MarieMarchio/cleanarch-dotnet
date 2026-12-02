using AppTemplate.Application.Core.Common.Concurrency;
using Microsoft.Extensions.Logging;

namespace AppTemplate.Application.Core.Common.Ports;

public static class UnitOfWorkExtensions
{
    public static async Task<bool> TrySaveAsync(
        this IUnitOfWork unitOfWork,
        ILogger logger,
        string record,
        object recordId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(unitOfWork);
        ArgumentNullException.ThrowIfNull(logger);

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);

            return true;
        }
        catch (ConcurrencyConflictException exception)
        {
            logger.LogWarning(
                exception,
                "{Record} {RecordId} was changed by somebody else during this pass; the pass ends here " +
                "and the next one reads it afresh.",
                record,
                recordId);

            return false;
        }
    }
}
