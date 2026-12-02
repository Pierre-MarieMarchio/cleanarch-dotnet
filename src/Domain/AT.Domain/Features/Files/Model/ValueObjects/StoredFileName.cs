using System.Buffers;
using System.Collections.Frozen;
using System.Globalization;
using System.Text;
using AppTemplate.Domain.Core.Common.Exceptions;

namespace AppTemplate.Domain.Features.Files.Model.ValueObjects;

public sealed record StoredFileName
{
    public const int MaxLength = 255;

    private static readonly SearchValues<char> _forbiddenCharacters = SearchValues.Create("/\\:*?\"<>|");

    private static readonly FrozenSet<string> _reservedStems = new[]
    {
        "CON", "PRN", "AUX", "NUL",
        "COM0", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT0", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    private StoredFileName(string value) => Value = value;

    public string Value { get; }

    public static StoredFileName Create(string value)
    {
        RequireShape(value);
        RequireCharacters(value);
        RequireNoReservedStem(value);

        return new StoredFileName(value);
    }

    internal static StoredFileName FromStored(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            throw new DomainException("A stored file name cannot be empty.");
        }

        return new StoredFileName(value);
    }

    public override string ToString() => Value;

    private static void RequireShape(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new DomainException("A file name cannot be empty.");
        }

        if (value.AsSpan().TrimEnd(" .").IsEmpty)
        {
            throw new DomainException("A file name cannot consist only of dots and spaces.");
        }

        if (value[0] == ' ' || value[^1] is ' ' or '.')
        {
            throw new DomainException("A file name cannot start with a space or end with a space or a dot.");
        }

        if (value.Length > MaxLength)
        {
            throw new DomainException($"A file name cannot exceed {MaxLength} characters.");
        }
    }

    private static void RequireCharacters(string value)
    {
        if (value.AsSpan().ContainsAny(_forbiddenCharacters))
        {
            throw new DomainException("A file name cannot contain a path separator or a reserved character.");
        }

        if (!IsWellFormed(value))
        {
            throw new DomainException("A file name cannot contain a lone surrogate.");
        }

        if (value.EnumerateRunes().Any(IsInvisible))
        {
            throw new DomainException("A file name cannot contain a control or format character.");
        }
    }

    private static bool IsWellFormed(ReadOnlySpan<char> value)
    {
        while (!value.IsEmpty)
        {
            if (Rune.DecodeFromUtf16(value, out _, out int consumed) != OperationStatus.Done)
            {
                return false;
            }

            value = value[consumed..];
        }

        return true;
    }

    private static bool IsInvisible(Rune rune) =>
        Rune.IsControl(rune) || Rune.GetUnicodeCategory(rune) == UnicodeCategory.Format;

    private static void RequireNoReservedStem(string value)
    {
        int extensionStart = value.IndexOf('.');
        string stem = extensionStart < 0 ? value : value[..extensionStart];

        if (_reservedStems.Contains(stem))
        {
            throw new DomainException($"'{stem}' is a reserved device name and cannot be used as a file name.");
        }
    }
}
