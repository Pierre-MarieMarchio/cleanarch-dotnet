using System.Text;

namespace CleanArch.Cli.Generators.Shared;

internal static class SourceText
{
    internal static string Decode(byte[] bytes) =>
        Encoding.UTF8.GetString(bytes, bytes is [0xEF, 0xBB, 0xBF, ..] ? 3 : 0, bytes.Length - (bytes is [0xEF, 0xBB, 0xBF, ..] ? 3 : 0));

    internal static IEnumerable<string> SourceFiles(string folder, string pattern) =>
        Directory.Exists(folder) ? TreeWalk.Files(folder, pattern) : [];
}
