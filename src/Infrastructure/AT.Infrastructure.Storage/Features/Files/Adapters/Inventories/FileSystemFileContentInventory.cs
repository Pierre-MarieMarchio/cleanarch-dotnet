using AppTemplate.Application.Core.Common.Results;
using AppTemplate.Application.Features.Files.Ports.FileContentInventory;
using AppTemplate.Infrastructure.Storage.Features.Files.Access.Stores;
using AppTemplate.Infrastructure.Storage.Features.Files.Configuration.Options;
using Microsoft.Extensions.Options;

namespace AppTemplate.Infrastructure.Storage.Features.Files.Adapters.Inventories;

internal sealed class FileSystemFileContentInventory(
    IOptions<FilesStorageFileSystemOptions> options,
    TimeProvider timeProvider) : IFileContentInventory
{
    internal static readonly TimeSpan StaleTemporaryFileAge = TimeSpan.FromDays(1);

    public Task<PagedResult<string>> ListKeysAsync(
        string prefix,
        string? startAfter,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(prefix);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pageSize);
        cancellationToken.ThrowIfCancellationRequested();

        var walk = new Walk(Path.GetFullPath(options.Value.RootPath), prefix, startAfter, cancellationToken);
        List<string> keys = [.. KeysUnder(walk, StartDirectory(walk.Root, prefix)).Take(pageSize + 1)];

        bool truncated = keys.Count > pageSize;
        List<string> page = truncated ? keys[..pageSize] : keys;

        return Task.FromResult(PagedResult.Keyset(page, pageSize, truncated ? page[^1] : null));
    }

    private IEnumerable<string> KeysUnder(Walk walk, string directory)
    {
        foreach (var entry in EntriesInKeyOrder(walk, directory))
        {
            walk.CancellationToken.ThrowIfCancellationRequested();

            if (entry.Info is DirectoryInfo)
            {
                foreach (string key in KeysUnder(walk, entry.Info.FullName))
                {
                    yield return key;
                }
            }
            else
            {
                yield return entry.Key;
            }
        }
    }

    private IEnumerable<Entry> EntriesInKeyOrder(Walk walk, string directory)
    {
        if (!Directory.Exists(directory))
        {
            return [];
        }

        var children = new DirectoryInfo(directory).EnumerateFileSystemInfos().ToList();

        foreach (var temporary in children.Where(IsTemporaryFile))
        {
            DeleteIfStale(temporary.FullName);
        }

        return children
            .Where(info => !IsTemporaryFile(info))
            .Select(info => new Entry(KeyOf(walk.Root, info), info))
            .Where(walk.Reaches)
            .OrderBy(entry => entry.Key, StringComparer.Ordinal);
    }

    private static bool IsTemporaryFile(FileSystemInfo info) =>
        info is FileInfo && info.Name.StartsWith(FileSystemFileContentStore.TemporaryFilePrefix, StringComparison.Ordinal);

    private static string KeyOf(string root, FileSystemInfo info)
    {
        string key = Path.GetRelativePath(root, info.FullName).Replace(Path.DirectorySeparatorChar, '/');

        return info is DirectoryInfo ? key + "/" : key;
    }

    private void DeleteIfStale(string path)
    {
        try
        {
            if (timeProvider.GetUtcNow() - File.GetLastWriteTimeUtc(path) > StaleTemporaryFileAge)
            {
                File.Delete(path);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A temporary file still held or already gone is left to the next walk.
        }
    }

    private static string StartDirectory(string root, string prefix)
    {
        int lastSeparator = prefix.LastIndexOf('/');

        return lastSeparator <= 0
            ? root
            : FileSystemFileContentStore.PathFor(root, prefix[..lastSeparator]);
    }

    private sealed record Entry(string Key, FileSystemInfo Info);

    private sealed record Walk(string Root, string Prefix, string? StartAfter, CancellationToken CancellationToken)
    {
        internal bool Reaches(Entry entry) =>
            entry.Info is DirectoryInfo ? MayHoldKeysToList(entry.Key) : Lists(entry.Key);

        private bool Lists(string key) =>
            key.StartsWith(Prefix, StringComparison.Ordinal) && IsAfterCursor(key);

        private bool MayHoldKeysToList(string directoryKey) =>
            (directoryKey.StartsWith(Prefix, StringComparison.Ordinal)
                || Prefix.StartsWith(directoryKey, StringComparison.Ordinal))
            && (StartAfter?.StartsWith(directoryKey, StringComparison.Ordinal) is true || IsAfterCursor(directoryKey));

        private bool IsAfterCursor(string key) =>
            StartAfter is null || string.CompareOrdinal(key, StartAfter) > 0;
    }
}
