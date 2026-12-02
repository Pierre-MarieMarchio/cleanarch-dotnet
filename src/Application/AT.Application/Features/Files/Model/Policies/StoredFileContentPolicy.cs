using System.Text;
using AppTemplate.Application.Features.Files.Ports.FileContentScanner;
using AppTemplate.Domain.Features.Files.Model.ValueObjects;

namespace AppTemplate.Application.Features.Files.Model.Policies;

public static class StoredFileContentPolicy
{
    public const int MaxHeadBytes = 1024;

    public static ContentDecision Decide(
        DeclaredMediaType declared,
        FileScanOutcome? scan,
        ReadOnlySpan<byte> head,
        bool verifySignature)
    {
        ArgumentNullException.ThrowIfNull(declared);

        if (scan?.Status == FileScanStatus.Unavailable)
        {
            return ContentDecision.Retry;
        }

        if (scan?.Status is FileScanStatus.Infected or FileScanStatus.NotInspectable)
        {
            return ContentDecision.Quarantine;
        }

        if (MediaTypeSignatures.IsScriptContainer(head) || MediaTypeSignatures.BeginsAsMarkup(head))
        {
            return ContentDecision.Quarantine;
        }

        return verifySignature ? DecideFromSignature(declared, head) : ContentDecision.Release;
    }

    public static bool CanVerifySignatureOf(DeclaredMediaType mediaType)
    {
        ArgumentNullException.ThrowIfNull(mediaType);

        return MediaTypeSignatures.IsRecognisable(mediaType.Value)
            || MediaTypeSignatures.IsWithoutSignature(mediaType.Value);
    }

    private static ContentDecision DecideFromSignature(DeclaredMediaType declared, ReadOnlySpan<byte> head)
    {
        if (MediaTypeSignatures.DetectedMediaTypeOf(head) is { } detected)
        {
            return string.Equals(detected, declared.Value, StringComparison.Ordinal)
                ? ContentDecision.Release
                : ContentDecision.Quarantine;
        }

        return MediaTypeSignatures.IsWithoutSignature(declared.Value)
            ? ContentDecision.Release
            : ContentDecision.Quarantine;
    }

    internal static class MediaTypeSignatures
    {
        private const string _textTypePrefix = "text/";

        private static readonly Signature[] _signatures =
        [
            new("image/png", new Part(0, [0x89, .. "PNG"u8, 0x0D, 0x0A, 0x1A, 0x0A])),
            new("image/gif", new Part(0, "GIF87a"u8.ToArray())),
            new("image/gif", new Part(0, "GIF89a"u8.ToArray())),
            new("image/webp", new Part(0, "RIFF"u8.ToArray()), new Part(8, "WEBP"u8.ToArray())),
            new("application/pdf", new Part(0, "%PDF-"u8.ToArray())),
            new("audio/ogg", new Part(0, "OggS"u8.ToArray())),
            new("audio/flac", new Part(0, "fLaC"u8.ToArray())),
            new("image/jpeg", new Part(0, [0xFF, 0xD8, 0xFF])),
            new("audio/mpeg", new Part(0, "ID3"u8.ToArray())),
            new("image/bmp", new Part(0, "BM"u8.ToArray()), new Part(6, [0x00, 0x00, 0x00, 0x00])),
        ];

        private static readonly string[] _scriptContainerMarkup =
        [
            "<svg",
            "<html",
            "<!doctype html",
            "<script",
        ];

        internal static string? DetectedMediaTypeOf(ReadOnlySpan<byte> head)
        {
            foreach (var signature in _signatures)
            {
                if (signature.IsFoundIn(head))
                {
                    return signature.MediaType;
                }
            }

            return null;
        }

        internal static bool IsRecognisable(string mediaType) =>
            Array.Exists(_signatures, signature => string.Equals(signature.MediaType, mediaType, StringComparison.Ordinal));

        internal static bool IsWithoutSignature(string mediaType) =>
            mediaType.StartsWith(_textTypePrefix, StringComparison.Ordinal);

        internal static bool IsScriptContainer(ReadOnlySpan<byte> head)
        {
            string text = Encoding.ASCII.GetString(head).Replace("\0", string.Empty, StringComparison.Ordinal)
                .ToLowerInvariant();

            return Array.Exists(_scriptContainerMarkup, markup => text.Contains(markup, StringComparison.Ordinal));
        }

        internal static bool BeginsAsMarkup(ReadOnlySpan<byte> head)
        {
            foreach (byte value in WithoutByteOrderMark(head))
            {
                if (value == 0)
                {
                    continue;
                }

                if (value is _tab or _lineFeed or _carriageReturn or _space)
                {
                    continue;
                }

                return value == _lessThan;
            }

            return false;
        }

        private const byte _tab = 0x09;
        private const byte _lineFeed = 0x0A;
        private const byte _carriageReturn = 0x0D;
        private const byte _space = 0x20;
        private const byte _lessThan = (byte)'<';

        private static ReadOnlySpan<byte> WithoutByteOrderMark(ReadOnlySpan<byte> head)
        {
            foreach (byte[] mark in _byteOrderMarks)
            {
                if (head.StartsWith(mark))
                {
                    return head[mark.Length..];
                }
            }

            return head;
        }

        private static readonly byte[][] _byteOrderMarks =
        [
            [0xEF, 0xBB, 0xBF],
            [0xFF, 0xFE],
            [0xFE, 0xFF],
        ];

        private sealed record Signature(string MediaType, params Part[] Parts)
        {
            public bool IsFoundIn(ReadOnlySpan<byte> head)
            {
                foreach (var part in Parts)
                {
                    if (!part.IsFoundIn(head))
                    {
                        return false;
                    }
                }

                return true;
            }
        }

        private readonly record struct Part(int Offset, byte[] Magic)
        {
            public bool IsFoundIn(ReadOnlySpan<byte> head) => head.Length >= Offset && head[Offset..].StartsWith(Magic);
        }
    }
}
