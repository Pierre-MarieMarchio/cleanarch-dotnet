using AppTemplate.Application.Core;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Application.Features.Files.Configuration.Options;
using AppTemplate.Application.Features.Files.Ports.FileContentScanner;
using AppTemplate.Application.Features.Files.Ports.FileContentStore;
using AppTemplate.Application.Features.Files.Services;
using AppTemplate.Application.Features.Files.UseCases.Commands.InspectDepositedFiles;
using AppTemplate.Domain.Core.Common.Primitives;
using AppTemplate.Domain.Features.Files.Model.Entities;
using AppTemplate.Domain.Features.Files.Model.ValueObjects;
using AppTemplate.Domain.Features.Files.Repositories;
using AppTemplate.Infrastructure.Storage.Features.Files.Access.Stores;
using AppTemplate.Infrastructure.Storage.UnitTests.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Storage.UnitTests.Features.Files.Access.Stores;

public sealed class UnmountedRootInspectionTests : IDisposable
{
    private const long _size = 4_096;

    private static readonly DateTimeOffset _now = new(2026, 8, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly TemporaryRoot _root = new();

    public void Dispose() => _root.Dispose();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ADepositedFileUnderAnUnmountedRoot_IsDeferred_NeverQuarantined(bool scans)
    {
        var storedFile = ADepositedFile();
        _root.Dispose();

        await InspectAsync(storedFile, scans);

        storedFile.State.ShouldBe(StoredFileState.Deposited);
        storedFile.InspectionAttempts.ShouldBe(1);
    }

    private static StoredFile ADepositedFile()
    {
        var checksum = Sha256Checksum.Create(new string('a', Sha256Checksum.Length));
        var storedFile = StoredFile.Register(
            UserId.Create(Guid.CreateVersion7()),
            FileCategory.Create("document"),
            StoredFileDeclaration.Create(
                StoredFileName.Create("report.pdf"),
                DeclaredMediaType.Create("application/pdf"),
                FileSize.Create(_size),
                checksum),
            _now.AddMinutes(-5));
        storedFile.ConfirmDeposit(FileSize.Create(_size), checksum);

        return storedFile;
    }

    private async Task InspectAsync(StoredFile storedFile, bool scans)
    {
        var repository = Substitute.For<IStoredFileRepository>();
        repository.GetDepositedAsync(Arg.Any<DateTimeOffset>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns([storedFile]);

        var lease = Substitute.For<ILeaderLease>();
        lease.TryRunExclusivelyAsync(Arg.Any<string>(), Arg.Any<Func<CancellationToken, Task>>(), Arg.Any<CancellationToken>())
            .Returns(async call =>
            {
                await call.Arg<Func<CancellationToken, Task>>()(call.Arg<CancellationToken>());

                return true;
            });

        var options = new FilesOptions();
        options.Categories["document"] = new FileCategoryOptions { Scan = scans };

        await using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IFileContentStore>(new FileSystemFileContentStore(_root.Options))
            .AddSingleton(Substitute.For<IFileContentScanner>())
            .AddSingleton(Microsoft.Extensions.Options.Options.Create(options))
            .AddFeatureServices(typeof(IDepositedFileInspectionService).Assembly)
            .BuildServiceProvider();

        await new InspectDepositedFilesCommandHandler(
            repository,
            services.GetRequiredService<IDepositedFileInspectionService>(),
            Substitute.For<IUnitOfWork>(),
            new FakeTimeProvider(_now),
            lease,
            NullLogger<InspectDepositedFilesCommandHandler>.Instance)
            .Handle(new InspectDepositedFilesCommand(10), TestContext.Current.CancellationToken);
    }
}
