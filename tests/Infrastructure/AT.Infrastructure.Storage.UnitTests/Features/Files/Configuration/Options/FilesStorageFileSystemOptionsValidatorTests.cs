using AppTemplate.Infrastructure.Storage.Features.Files.Configuration.Options;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Storage.UnitTests.Features.Files.Configuration.Options;

public sealed class FilesStorageFileSystemOptionsValidatorTests
{
    [Fact]
    public void AnAbsoluteRoot_IsValid() =>
        new FilesStorageFileSystemOptionsValidator()
            .Validate(null, new FilesStorageFileSystemOptions { RootPath = Path.GetTempPath() })
            .Succeeded.ShouldBeTrue();

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void AMissingRoot_IsRefused(string rootPath)
    {
        var result = new FilesStorageFileSystemOptionsValidator()
            .Validate(null, new FilesStorageFileSystemOptions { RootPath = rootPath });

        result.Failed.ShouldBeTrue();
        result.FailureMessage.ShouldContain("Files:Storage:FileSystem:RootPath");
    }

    [Theory]
    [InlineData("files")]
    [InlineData("./files")]
    [InlineData("../files")]
    public void ARelativeRoot_IsRefused(string rootPath)
    {
        var result = new FilesStorageFileSystemOptionsValidator()
            .Validate(null, new FilesStorageFileSystemOptions { RootPath = rootPath });

        result.Failed.ShouldBeTrue();
        result.FailureMessage.ShouldContain("absolute");
    }
}
