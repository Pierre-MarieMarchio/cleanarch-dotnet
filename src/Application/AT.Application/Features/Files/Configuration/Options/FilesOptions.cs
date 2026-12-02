using AppTemplate.Application.Features.Files.Model.Policies;
using AppTemplate.Domain.Core.Common.Exceptions;
using AppTemplate.Domain.Features.Files.Model.ValueObjects;
using Microsoft.Extensions.Options;

namespace AppTemplate.Application.Features.Files.Configuration.Options;

public sealed class FilesOptions
{
    public const string SectionName = "Files";

    public const long DefaultApiUploadMaxBytes = 10L * 1024 * 1024;

    public long ApiUploadMaxBytes { get; set; } = DefaultApiUploadMaxBytes;

    public TimeSpan UploadWindow { get; set; } = TimeSpan.FromMinutes(30);

    public TimeSpan DownloadWindow { get; set; } = TimeSpan.FromMinutes(5);

    public OrphanSweepOptions OrphanSweep { get; } = new();

    public Dictionary<string, FileCategoryOptions> Categories { get; } = new(StringComparer.Ordinal);

    public FileCategoryOptions? Find(FileCategory category)
    {
        ArgumentNullException.ThrowIfNull(category);

        return Categories.GetValueOrDefault(category.Value);
    }
}

internal sealed class FilesOptionsValidator : IValidateOptions<FilesOptions>
{
    internal const long MinApiUploadMaxBytes = 1024;

    internal const long MaxApiUploadMaxBytes = 30L * 1024 * 1024;

    internal const int MaxOrphanSweepPageSize = 1000;

    internal const int MaxOrphanSweepPagesPerPass = 10_000;

    internal static readonly TimeSpan MinWindow = TimeSpan.FromMinutes(1);

    internal static readonly TimeSpan MaxWindow = TimeSpan.FromDays(1);

    public ValidateOptionsResult Validate(string? name, FilesOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var failures = new List<string>();
        string section = FilesOptions.SectionName;

        if (options.ApiUploadMaxBytes is < MinApiUploadMaxBytes or > MaxApiUploadMaxBytes)
        {
            failures.Add(
                $"'{section}:ApiUploadMaxBytes' must be between {MinApiUploadMaxBytes} and " +
                $"{MaxApiUploadMaxBytes} bytes.");
        }

        ValidateWindow($"{section}:UploadWindow", options.UploadWindow, failures);
        ValidateWindow($"{section}:DownloadWindow", options.DownloadWindow, failures);

        if (options.OrphanSweep.PageSize is < 1 or > MaxOrphanSweepPageSize)
        {
            failures.Add($"'{section}:OrphanSweep:PageSize' must be between 1 and {MaxOrphanSweepPageSize}.");
        }

        if (options.OrphanSweep.MaxPagesPerPass is < 1 or > MaxOrphanSweepPagesPerPass)
        {
            failures.Add(
                $"'{section}:OrphanSweep:MaxPagesPerPass' must be between 1 and {MaxOrphanSweepPagesPerPass}.");
        }

        if (options.Categories.Count == 0)
        {
            failures.Add($"'{section}:Categories' must declare at least one category.");
        }

        foreach ((string categoryName, var category) in options.Categories)
        {
            ValidateCategory($"{section}:Categories:{categoryName}", categoryName, category, failures);
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static void ValidateWindow(string key, TimeSpan window, List<string> failures)
    {
        if (window < MinWindow || window > MaxWindow)
        {
            failures.Add($"'{key}' must be between {MinWindow} and {MaxWindow}.");
        }
    }

    private static void ValidateCategory(
        string key,
        string categoryName,
        FileCategoryOptions? category,
        List<string> failures)
    {
        if (!FileCategory.IsValid(categoryName))
        {
            failures.Add(
                $"'{key}': a category name is 1 to {FileCategory.MaxLength} characters of lower-case " +
                "letters, digits and '-'.");
        }

        if (category is null)
        {
            failures.Add($"'{key}' declares nothing.");

            return;
        }

        if (category.AllowedMediaTypes.Count == 0)
        {
            failures.Add($"'{key}:AllowedMediaTypes' must name at least one media type.");
        }

        foreach (string mediaType in category.AllowedMediaTypes)
        {
            ValidateMediaType(key, mediaType, category.VerifySignature, failures);
        }

        if (category.MaxSizeInBytes is < FileSize.MinBytes or > FileSize.MaxBytes)
        {
            failures.Add(
                $"'{key}:MaxSizeInBytes' must be between {FileSize.MinBytes} and {FileSize.MaxBytes} bytes.");
        }

        if (!FileCategoryOptions.IsKnownVisibility(category.Visibility))
        {
            failures.Add(
                $"'{key}:Visibility' must be '{FileCategoryOptions.PrivateVisibility}' or " +
                $"'{FileCategoryOptions.AuthenticatedVisibility}'.");
        }

        if (category.UploadModes.Count == 0)
        {
            failures.Add($"'{key}:UploadModes' must name at least one upload mode.");
        }

        foreach (string mode in category.UploadModes.Where(mode => !FileCategoryOptions.IsKnownUploadMode(mode)))
        {
            failures.Add(
                $"'{key}:UploadModes' holds '{mode}', which is neither " +
                $"'{FileCategoryOptions.DirectUploadMode}' nor '{FileCategoryOptions.ApiUploadMode}'.");
        }

        ValidateQuota($"{key}:Quota", category.Quota, failures);
    }

    private static void ValidateMediaType(
        string key,
        string mediaType,
        bool verifiesSignature,
        List<string> failures)
    {
        DeclaredMediaType declared;

        try
        {
            declared = DeclaredMediaType.Create(mediaType);
        }
        catch (DomainException exception)
        {
            failures.Add($"'{key}:AllowedMediaTypes' holds '{mediaType}': {exception.Message}");

            return;
        }

        if (verifiesSignature && !StoredFileContentPolicy.CanVerifySignatureOf(declared))
        {
            failures.Add(
                $"'{key}:VerifySignature' is true, but '{declared.Value}' has no signature to verify: add " +
                "its signature to StoredFileContentPolicy, or set VerifySignature to false for this category.");
        }
    }

    private static void ValidateQuota(string key, FileCategoryQuotaOptions quota, List<string> failures)
    {
        if (!FileCategoryQuotaOptions.IsKnownMode(quota.Mode))
        {
            failures.Add(
                $"'{key}:Mode' must be '{FileCategoryQuotaOptions.StrictMode}' or " +
                $"'{FileCategoryQuotaOptions.IndicativeMode}'.");
        }

        if (quota.MaxFiles <= 0)
        {
            failures.Add($"'{key}:MaxFiles' must be positive.");
        }

        if (quota.MaxBytes <= 0)
        {
            failures.Add($"'{key}:MaxBytes' must be positive.");
        }

        if (quota.MaxPendingUploads <= 0)
        {
            failures.Add($"'{key}:MaxPendingUploads' must be positive.");
        }
    }
}
