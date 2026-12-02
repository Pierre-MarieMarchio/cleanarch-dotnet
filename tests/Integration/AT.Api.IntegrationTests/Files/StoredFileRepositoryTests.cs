using AppTemplate.Api.IntegrationTests.Infrastructure;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Domain.Core.Common.Primitives;
using AppTemplate.Domain.Features.Files.Model.Entities;
using AppTemplate.Domain.Features.Files.Model.ValueObjects;
using AppTemplate.Domain.Features.Files.Repositories;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace AppTemplate.Api.IntegrationTests.Files;

public sealed class StoredFileRepositoryTests(ApiFixture fixture) : IntegrationTestBase(fixture)
{
    private static readonly UserId _owner = UserId.Create(Guid.CreateVersion7());

    private static readonly FileCategory _document = FileCategory.Create("document");

    [Fact]
    public async Task ARemovedFile_StaysRemovedForTheRestOfTheScope()
    {
        var fileId = await AStoredFileAsync();

        await using var scope = Fixture.Factory.Services.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IStoredFileRepository>();

        var file = await repository.GetAsync(_owner, fileId, TestToken);
        repository.Remove(file.ShouldNotBeNull());

        (await repository.GetAsync(_owner, fileId, TestToken)).ShouldBeNull(
            "the scope removed it: reloading the row it has not deleted yet would hand back a live file");
        (await repository.GetReadableAsync(_owner, fileId, [], TestToken)).ShouldBeNull(
            "reading it rather than changing it reloads the same row");
    }

    [Fact]
    public async Task AListRead_OmitsAFileTheScopeRemoved()
    {
        var fileId = await AStoredFileAsync();

        await using var scope = Fixture.Factory.Services.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IStoredFileRepository>();

        repository.Remove((await repository.GetAsync(_owner, fileId, TestToken)).ShouldNotBeNull());

        (await repository.GetForOwnerAsync(_owner, TestToken)).ShouldNotContain(
            file => file.Id == fileId,
            "the scope removed it: the row it has not deleted yet must not come back through a list");
    }

    private async Task<Guid> AStoredFileAsync()
    {
        await using var scope = Fixture.Factory.Services.CreateAsyncScope();
        var file = StoredFile.Register(
            _owner,
            _document,
            StoredFileDeclaration.Create(
                StoredFileName.Create("quarterly-report.png"),
                DeclaredMediaType.Create("image/png"),
                FileSize.Create(4_096),
                Sha256Checksum.Create(new string('a', Sha256Checksum.Length))),
            Clock.GetUtcNow());

        scope.ServiceProvider.GetRequiredService<IStoredFileRepository>().Add(file);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(TestToken);

        return file.Id;
    }
}
