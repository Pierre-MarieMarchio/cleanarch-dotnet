using AppTemplate.Application.Features.Files.Configuration.Options;
using AppTemplate.Infrastructure.Storage.Common.Options;
using AppTemplate.Infrastructure.Storage.Features.Files.Configuration.Options;
using Microsoft.Extensions.Options;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Storage.UnitTests.Features.Files.Configuration.Options;

public sealed class FilesGrantWindowsValidatorTests
{
    private static readonly TimeSpan _ceiling = TimeSpan.FromMinutes(30);

    [Fact]
    public void WindowsWithinTheGrantCeiling_AreAccepted() =>
        Validate(new FilesOptions { UploadWindow = _ceiling, DownloadWindow = _ceiling }).Succeeded.ShouldBeTrue();

    [Fact]
    public void AnUploadWindowBeyondTheGrantCeiling_IsRefused()
    {
        var result = Validate(new FilesOptions { UploadWindow = _ceiling + TimeSpan.FromSeconds(1) });

        result.Failed.ShouldBeTrue();
        result.FailureMessage.ShouldContain("Files:UploadWindow");
        result.FailureMessage.ShouldContain("Files:Storage:S3:MaxGrantLifetime");
    }

    [Fact]
    public void ADownloadWindowBeyondTheGrantCeiling_IsRefused()
    {
        var result = Validate(new FilesOptions { DownloadWindow = _ceiling + TimeSpan.FromSeconds(1) });

        result.Failed.ShouldBeTrue();
        result.FailureMessage.ShouldContain("Files:DownloadWindow");
    }

    private static ValidateOptionsResult Validate(FilesOptions options) =>
        new FilesGrantWindowsValidator(
                Microsoft.Extensions.Options.Options.Create(new FilesStorageS3Options { MaxGrantLifetime = _ceiling }))
            .Validate(null, options);
}
