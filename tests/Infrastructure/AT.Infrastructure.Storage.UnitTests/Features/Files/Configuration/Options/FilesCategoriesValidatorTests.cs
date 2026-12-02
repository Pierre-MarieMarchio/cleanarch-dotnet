using AppTemplate.Application.Features.Files.Configuration.Options;
using AppTemplate.Infrastructure.Storage.Features.Files.Adapters.Providers;
using AppTemplate.Infrastructure.Storage.Features.Files.Configuration.Options;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Storage.UnitTests.Features.Files.Configuration.Options;

public sealed class FilesCategoriesValidatorTests
{
    [Fact]
    public void AScannedCategory_IsRefusedWhileScanningIsDisabled()
    {
        var result = ScanningValidator(enabled: false).Validate(null, Categories(scan: true));

        result.Failed.ShouldBeTrue();
        result.FailureMessage.ShouldContain("Files:Categories:document:Scan");
    }

    [Fact]
    public void AScannedCategory_IsAcceptedWhileScanningIsEnabled() =>
        ScanningValidator(enabled: true).Validate(null, Categories(scan: true)).Succeeded.ShouldBeTrue();

    [Fact]
    public void TheShippedDocumentCategory_IsRefusedOnceItScans()
    {
        var result = ScanningValidator(enabled: true)
            .Validate(null, Categories(scan: true, maxSizeInBytes: 50L * 1024 * 1024));

        result.Failed.ShouldBeTrue();
        result.FailureMessage.ShouldContain("Files:Categories:document:MaxSizeInBytes");
        result.FailureMessage.ShouldContain("Files:Scanning:MaxScannableBytes");
    }

    [Fact]
    public void AnUnscannedCategory_AboveTheScanningCeiling_IsAccepted() =>
        ScanningValidator(enabled: true)
            .Validate(null, Categories(scan: false, maxSizeInBytes: 50L * 1024 * 1024))
            .Succeeded.ShouldBeTrue();

    [Fact]
    public void AnUnscannedCategory_IsAcceptedWhileScanningIsDisabled() =>
        ScanningValidator(enabled: false).Validate(null, Categories(scan: false)).Succeeded.ShouldBeTrue();

    [Fact]
    public void ADirectOnlyCategory_IsRefusedByAStoreThatCannotSign()
    {
        var result = StorageValidator(new FileStoreProvider("Archive", SignsUrls: false))
            .Validate(null, Categories(modes: [FileCategoryOptions.DirectUploadMode]));

        result.Failed.ShouldBeTrue();
        result.FailureMessage.ShouldContain("Files:Categories:document:UploadModes");
        result.FailureMessage.ShouldContain("'Archive' store");
    }

    [Fact]
    public void ACategoryAlsoUploadedThroughTheApi_IsAcceptedByAStoreThatCannotSign() =>
        StorageValidator(new FileStoreProvider("Archive", SignsUrls: false))
            .Validate(null, Categories(modes: [FileCategoryOptions.DirectUploadMode, FileCategoryOptions.ApiUploadMode]))
            .Succeeded.ShouldBeTrue();

    [Fact]
    public void ADirectOnlyCategory_IsAcceptedByAStoreThatSigns() =>
        StorageValidator(new FileStoreProvider("Archive", SignsUrls: true))
            .Validate(null, Categories(modes: [FileCategoryOptions.DirectUploadMode]))
            .Succeeded.ShouldBeTrue();

    private static FilesCategoriesScanningValidator ScanningValidator(bool enabled) =>
        new(Microsoft.Extensions.Options.Options.Create(new FilesScanningOptions { Enabled = enabled, Host = "clamav" }));

    private static FilesCategoriesStorageValidator StorageValidator(FileStoreProvider store) => new(store);

    private static FilesOptions Categories(bool scan = false, string[]? modes = null, long maxSizeInBytes = 1024)
    {
        var category = new FileCategoryOptions { MaxSizeInBytes = maxSizeInBytes, Scan = scan };
        category.AllowedMediaTypes.Add("application/pdf");
        category.UploadModes.AddRange(modes ?? [FileCategoryOptions.DirectUploadMode]);

        var options = new FilesOptions();
        options.Categories["document"] = category;

        return options;
    }
}
