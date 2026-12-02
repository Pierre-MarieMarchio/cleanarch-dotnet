using System.Text.Json.Nodes;
using CleanArch.Cli.Commands.Kernel;

namespace CleanArch.Cli.Commands.EndToEnd;

internal static class HostImage
{
    private static readonly string[] _servedPorts = [$"{ComposeHost.ContainerPort}/tcp"];

    public static int Check(Shell shell, string root, string image)
    {
        ExternalCall inspect = Docker.Call(root, "image", "inspect", "--format", "{{json .Config}}", image);
        shell.Output.WriteLine(inspect.Line);
        CapturedRun run = shell.Capture(inspect, echo: false);
        if (run.ExitCode != ExitCode.Succeeded)
        {
            return run.ExitCode;
        }

        JsonNode? config = JsonNode.Parse(run.Output);
        string user = config?["User"]?.GetValue<string>() ?? string.Empty;
        string[] ports = [.. (config?["ExposedPorts"]?.AsObject() ?? []).Select(port => port.Key).Order(StringComparer.Ordinal)];
        return Verdict(shell, image, user, ports);
    }

    private static int Verdict(Shell shell, string image, string user, string[] ports)
    {
        if (user.Split(':')[0] is "" or "root" or "0")
        {
            return shell.Fail($"{image} runs as root: the image must switch to a user of its own, as the Dockerfile's USER $APP_UID does.");
        }

        if (!ports.SequenceEqual(_servedPorts, StringComparer.Ordinal))
        {
            return shell.Fail($"{image} exposes '{string.Join(' ', ports)}' rather than {_servedPorts[0]} alone: TLS terminates upstream, so a host speaks HTTP on that port only.");
        }

        shell.Output.WriteLine($"{image} runs as user {user} and exposes {_servedPorts[0]} only.");
        return ExitCode.Succeeded;
    }
}
