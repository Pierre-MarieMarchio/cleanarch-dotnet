namespace CleanArch.Cli.Commands.Kernel;

internal static class Docker
{
    public static ExternalCall Call(string root, params IReadOnlyList<string> arguments) => new("docker", arguments, root);

    public static ExternalCall Compose(string root, params IReadOnlyList<string> arguments) => Call(root, ["compose", .. arguments]);
}
