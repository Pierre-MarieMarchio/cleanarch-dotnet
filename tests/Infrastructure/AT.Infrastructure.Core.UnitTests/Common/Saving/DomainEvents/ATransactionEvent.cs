using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace AppTemplate.Infrastructure.Core.UnitTests.Common.Saving.DomainEvents;

internal static class ATransactionEvent
{
    internal static TransactionEndEventData Ended(DbContext context, Guid transactionId) =>
        new(null!, null!, null!, context, transactionId, Guid.Empty, async: true, DateTimeOffset.UtcNow, TimeSpan.Zero);

    internal static TransactionErrorEventData Failed(DbContext context, Guid transactionId, string action, Exception exception) =>
        new(
            null!,
            null!,
            null!,
            context,
            transactionId,
            Guid.Empty,
            async: true,
            action,
            exception,
            DateTimeOffset.UtcNow,
            TimeSpan.Zero);
}
