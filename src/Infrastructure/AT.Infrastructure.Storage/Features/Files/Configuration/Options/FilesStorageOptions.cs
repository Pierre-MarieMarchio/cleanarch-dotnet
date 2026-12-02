using AppTemplate.Application.Features.Files.Configuration.Options;
using AppTemplate.Infrastructure.Storage.Features.Files.Adapters.Providers;
using Microsoft.Extensions.Options;

namespace AppTemplate.Infrastructure.Storage.Features.Files.Configuration.Options;

public sealed class FilesStorageOptions
{
    public const string SectionName = "Files:Storage";

    public string Provider { get; set; } = S3FileStoreProvider.Name;
}

internal sealed class FilesCategoriesStorageValidator(FileStoreProvider store) : IValidateOptions<FilesOptions>
{
    public ValidateOptionsResult Validate(string? name, FilesOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (store.SignsUrls)
        {
            return ValidateOptionsResult.Success;
        }

        var failures = options.Categories
            .Where(category => category.Value is { } settings && IsDirectOnly(settings))
            .Select(category =>
                $"'{FilesOptions.SectionName}:Categories:{category.Key}:UploadModes' allows only " +
                $"'{FileCategoryOptions.DirectUploadMode}', which the '{store.Name}' store cannot sign. " +
                $"Add '{FileCategoryOptions.ApiUploadMode}'.")
            .ToList();

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static bool IsDirectOnly(FileCategoryOptions category) =>
        category.UploadModes.Count > 0
        && category.UploadModes.All(mode =>
            string.Equals(mode, FileCategoryOptions.DirectUploadMode, StringComparison.OrdinalIgnoreCase));
}

internal sealed class FilesGrantWindowsValidator(IOptions<FilesStorageS3Options> s3) : IValidateOptions<FilesOptions>
{
    public ValidateOptionsResult Validate(string? name, FilesOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        TimeSpan ceiling = s3.Value.MaxGrantLifetime;

        string[] failures =
        [
            .. Refusal(nameof(FilesOptions.UploadWindow), options.UploadWindow, ceiling),
            .. Refusal(nameof(FilesOptions.DownloadWindow), options.DownloadWindow, ceiling),
        ];

        return failures.Length == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static IEnumerable<string> Refusal(string key, TimeSpan window, TimeSpan ceiling)
    {
        if (window > ceiling)
        {
            yield return
                $"'{FilesOptions.SectionName}:{key}' ({window}) exceeds " +
                $"'{FilesStorageS3Options.SectionName}:MaxGrantLifetime' ({ceiling}), which would cut every " +
                "grant short of it. Shorten the window or raise the ceiling.";
        }
    }
}
