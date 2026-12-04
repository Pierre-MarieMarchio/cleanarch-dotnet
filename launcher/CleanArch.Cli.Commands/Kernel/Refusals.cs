namespace CleanArch.Cli.Commands.Kernel;

internal static class Refusals
{
    public static string? WithoutApi(LocatedProject project, string command) =>
        ProjectLayout.HoldsTheApi(project)
            ? null
            : $"This project has no {command} command: its {ProjectLocator.FileName} records no presentation of framework api.";

    public static string? WithoutAContainerisedHost(LocatedProject project, string command) =>
        ProjectLayout.HoldsAContainerisedHost(project)
            ? null
            : $"This project has no {command} command: its {ProjectLocator.FileName} records no presentation of framework {string.Join(", ", ProjectLayout.ContainerisedFrameworks)}, the hosts that run in a container.";

    public static string? WithoutAGeneratedProject(LocatedProject project, string command) =>
        ProjectLayout.IsTheTemplateCheckout(project.Root)
            ? $"{command} does not run in the template's checkout, which is not a project: generate one and run it there, or let the acceptance legs run it."
            : null;
}
