using System.Diagnostics;
using CleanArch.Cli.Commands.Kernel;

namespace CleanArch.Cli.Commands.EndToEnd;

internal static class HealthProbe
{
    private const string _hostSetting = "STACK_HOST";

    private static readonly TimeSpan _interval = TimeSpan.FromSeconds(1);

    public static Uri Of(int publishedPort) =>
        new UriBuilder(Uri.UriSchemeHttp, Environment.GetEnvironmentVariable(_hostSetting) is { Length: > 0 } host ? host : "localhost", publishedPort, "health").Uri;

    public static int WaitFor(Shell shell, IReadOnlyList<(string Service, Uri Health)> hosts, TimeSpan timeout)
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        var clock = Stopwatch.StartNew();
        foreach ((string service, Uri health) in hosts)
        {
            shell.Output.WriteLine($"Waiting for {service} to answer {health}");
            if (!Answers(client, health, () => clock.Elapsed < timeout))
            {
                return shell.Fail($"{service} did not answer {health} within {timeout.TotalSeconds} seconds of the stack starting.");
            }

            shell.Output.WriteLine($"{service} answers {health}");
        }

        return ExitCode.Succeeded;
    }

    private static bool Answers(HttpClient client, Uri health, Func<bool> inTime)
    {
        do
        {
            if (Healthy(client, health))
            {
                return true;
            }

            Thread.Sleep(_interval);
        }
        while (inTime());

        return false;
    }

    private static bool Healthy(HttpClient client, Uri health)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, health);
            using HttpResponseMessage response = client.Send(request);
            return response.IsSuccessStatusCode;
        }
        catch (HttpRequestException)
        {
            return false;
        }
        catch (TaskCanceledException)
        {
            return false;
        }
    }
}
