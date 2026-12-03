namespace AppTemplate.AppHost.Common.Hosting;

internal static class ContainerImages
{
    private const string _digestSeparator = "@sha256:";

    internal static IReadOnlyDictionary<string, string> FromCompose(string root) =>
        ComposeStack.Read(root).Services.Values
            .Where(service => service.Image is not null)
            .ToDictionary(service => service.Name, service => service.Image!, StringComparer.Ordinal);

    internal static IResourceBuilder<T> WithComposeImage<T>(
        this IResourceBuilder<T> container,
        IReadOnlyDictionary<string, string> images)
        where T : ContainerResource
    {
        string reference = images.TryGetValue(container.Resource.Name, out string? image)
            ? image
            : throw new InvalidOperationException(
                $"No Compose file gives the service {container.Resource.Name} an image, and the app host runs "
                + "the image Compose pins.");
        int digestAt = reference.IndexOf(_digestSeparator, StringComparison.Ordinal);
        int tagAt = digestAt < 0 ? -1 : reference.LastIndexOf(':', digestAt);

        if (tagAt < 0 || digestAt == reference.Length - _digestSeparator.Length)
        {
            throw new InvalidOperationException(
                $"Compose gives {container.Resource.Name} the image '{reference}', not name:tag@sha256:digest.");
        }

        string name = reference[..tagAt];
        int registryEnd = name.IndexOf('/', StringComparison.Ordinal);

        if (registryEnd > 0 && name[..registryEnd].Contains('.', StringComparison.Ordinal))
        {
            container = container.WithImageRegistry(name[..registryEnd]);
            name = name[(registryEnd + 1)..];
        }

        return container.WithImage(name, reference[(tagAt + 1)..]);
    }
}
