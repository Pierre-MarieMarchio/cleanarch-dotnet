namespace AppTemplate.Application.Core.Common.Registration;

public static class FeatureFolder
{
    private const string _features = ".Features.";

    public static string? Of(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);

        if (type.IsNested || type.Namespace is not { } space)
        {
            return null;
        }

        string assembly = type.Assembly.GetName().Name + ".";

        if (!space.StartsWith(assembly, StringComparison.Ordinal))
        {
            return null;
        }

        int features = space.IndexOf(_features, assembly.Length - 1, StringComparison.Ordinal);

        if (features < 0)
        {
            return null;
        }

        string withinFeatures = space[(features + _features.Length)..];
        int feature = withinFeatures.IndexOf('.', StringComparison.Ordinal);

        return feature < 0 ? null : withinFeatures[(feature + 1)..];
    }
}
