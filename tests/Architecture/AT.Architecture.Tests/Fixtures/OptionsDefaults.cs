using System.Collections;
using System.Globalization;
using System.Reflection;

namespace AppTemplate.Architecture.Tests.Fixtures;

internal static class OptionsDefaults
{
    private static readonly Lazy<List<(string Section, Type Type)>> _optionsTypes = new(() =>
    [
        .. Directory
            .EnumerateFiles(AppContext.BaseDirectory, $"{typeof(OptionsDefaults).Assembly.GetName().Name![..^".Architecture.Tests".Length]}.*.dll")
            .Select(Assembly.LoadFrom)
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => type is { IsClass: true, IsAbstract: false } && type.GetConstructor(Type.EmptyTypes) is not null)
            .Select(type => (Field: type.GetField("SectionName", BindingFlags.Public | BindingFlags.Static), Type: type))
            .Where(candidate => candidate.Field is { IsLiteral: true } && candidate.Field.GetRawConstantValue() is string)
            .Select(candidate => ((string)candidate.Field!.GetRawConstantValue()!, candidate.Type)),
    ]);

    internal static bool TryFind(string path, out object? value)
    {
        value = null;
        string[] segments = path.Split(':');

        for (int length = segments.Length - 1; length > 0; length--)
        {
            string section = string.Join(':', segments[..length]);
            var defaults = _optionsTypes.Value
                .Where(type => type.Section == section)
                .Select(type => (Found: PropertyPath(Activator.CreateInstance(type.Type), segments[length..], out object? found), Value: found))
                .ToList();

            if (defaults.Count > 0)
            {
                var found = defaults.Where(candidate => candidate.Found).ToList();
                value = found.Select(candidate => candidate.Value).FirstOrDefault();

                return found.Select(candidate => Text(candidate.Value)).Distinct(StringComparer.Ordinal).Count() == 1;
            }
        }

        return false;
    }

    internal static string? Text(object? value) =>
        value switch
        {
            null => null,
            TimeSpan span => span.ToString("c", CultureInfo.InvariantCulture),
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
            string text => text,
            IEnumerable items => $"[{string.Join(", ", items.Cast<object?>().Select(Text))}]",
            _ => value.ToString(),
        };

    private static bool PropertyPath(object? instance, string[] segments, out object? value)
    {
        value = instance;

        foreach (string segment in segments)
        {
            if (value is IList list && int.TryParse(segment, NumberStyles.None, CultureInfo.InvariantCulture, out int index))
            {
                value = index < list.Count ? list[index] : null;
            }
            else if (value?.GetType().GetProperty(segment, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase) is { } property)
            {
                value = property.GetValue(value);
            }
            else
            {
                return false;
            }
        }

        return true;
    }
}
