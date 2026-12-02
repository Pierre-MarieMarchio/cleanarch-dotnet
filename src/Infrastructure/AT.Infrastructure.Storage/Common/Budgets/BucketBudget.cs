namespace AppTemplate.Infrastructure.Storage.Common.Budgets;

internal static class BucketBudget
{
    internal static readonly TimeSpan AttemptTimeout = TimeSpan.FromSeconds(10);

    internal static readonly TimeSpan TotalRequestTimeout = TimeSpan.FromSeconds(30);

    internal const int MaxRetryAttempts = 3;

    internal const long MinimumWriteBytesPerSecond = 1024L * 1024;

    internal static CancellationTokenSource Start(CancellationToken cancellationToken)
    {
        var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        budget.CancelAfter(TotalRequestTimeout);

        return budget;
    }

    internal static TimeSpan WriteTimeoutFor(long sizeInBytes) =>
        AttemptTimeout + TimeSpan.FromSeconds((double)sizeInBytes / MinimumWriteBytesPerSecond);

    internal static CancellationTokenSource StartWrite(long sizeInBytes, CancellationToken cancellationToken)
    {
        var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        budget.CancelAfter(WriteTimeoutFor(sizeInBytes));

        return budget;
    }
}
