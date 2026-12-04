namespace AppTemplate.Presentation.Core.Common.Jobs;

public static class PeriodicJob
{
    public static async Task RunAsync(
        TimeSpan interval,
        TimeProvider timeProvider,
        Func<CancellationToken, Task> iteration,
        CancellationToken stoppingToken)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(iteration);

        using var timer = new PeriodicTimer(interval, timeProvider);

        bool running;

        do
        {
            running = await IterateAsync(timer, iteration, stoppingToken);
        }
        while (running);
    }

    private static async Task<bool> IterateAsync(PeriodicTimer timer, Func<CancellationToken, Task> iteration, CancellationToken stoppingToken)
    {
        try
        {
            await iteration(stoppingToken);

            return await timer.WaitForNextTickAsync(stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            return false;
        }
    }
}
