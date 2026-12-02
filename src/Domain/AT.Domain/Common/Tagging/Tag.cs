using AppTemplate.Domain.Core.Common.Exceptions;

namespace AppTemplate.Domain.Common.Tagging;

public sealed record Tag
{
    public const int MaxLength = 50;

    private Tag(string value) => Value = value;

    public string Value { get; }

    public static Tag Create(string value)
    {
        string normalised = Normalise(value);

        if (normalised.Length > MaxLength)
        {
            throw new DomainException($"A tag cannot exceed {MaxLength} characters.");
        }

        return new Tag(normalised);
    }

    internal static Tag FromStored(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            throw new DomainException("A stored tag cannot be empty.");
        }

        return new Tag(value);
    }

    internal static string Normalise(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new DomainException("A tag cannot be empty.");
        }

        return Fold(value);
    }

    internal bool IsNamed(string normalisedName) =>
        string.Equals(Fold(Value), normalisedName, StringComparison.Ordinal);

    public override string ToString() => Value;

    private static string Fold(string value) => value.Trim().ToLowerInvariant();
}
