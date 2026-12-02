using System.Data.Common;
using System.Globalization;
using AppTemplate.Api.IntegrationTests.Infrastructure;
using AppTemplate.Application.Core.Common.Concurrency;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Application.Features.Files.Ports.OwnerQuotaLock;
using AppTemplate.Application.Features.Files.Ports.StoredFileQueries;
using AppTemplate.Application.Features.Files.Services;
using AppTemplate.Domain.Core.Common.Primitives;
using AppTemplate.Domain.Features.Files.Model.Entities;
using AppTemplate.Domain.Features.Files.Model.ValueObjects;
using AppTemplate.Domain.Features.Files.Repositories;
using AppTemplate.Infrastructure.Persistence.Common.Contexts;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace AppTemplate.Api.IntegrationTests.Files;

public sealed class OwnerQuotaLockTransactionTests(ApiFixture fixture) : IntegrationTestBase(fixture)
{
    private const int _poolSize = 4;
    private const int _beyondThePool = 4;
    private const string _applicationName = "owner-quota-lock-tests";

    private static readonly FileCategory _document = FileCategory.Create("document");
    private static readonly TimeSpan _cap = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan _settle = TimeSpan.FromSeconds(1);

    [Fact]
    public async Task UploadsBeyondThePool_WaitForAPooledConnection_AndOpenNoOther()
    {
        await using var host = CreateBoundedHost();
        var owner = UserId.Create(Guid.CreateVersion7());
        var contenders = new List<Task<int>>();

        int sessions = await RunExclusivelyInScopeAsync(host, owner, async _ =>
        {
            contenders.AddRange(Enumerable.Range(0, _poolSize + _beyondThePool)
                .Select(_ => RunExclusivelyInScopeAsync(host, owner, _ => Task.FromResult(0))));

            await WaitForSessionsAsync(_poolSize);
            await Task.Delay(_settle, TestToken);

            return await CountSessionsAsync();
        });

        await Task.WhenAll(contenders).WaitAsync(_cap, TestToken);

        sessions.ShouldBe(_poolSize, "the holder and the uploads waiting behind it share the pool and open nothing else.");
    }

    [Fact]
    public async Task AnAttemptThatFailsTransiently_IsRetriedWholeFromACleanTracker()
    {
        var owner = UserId.Create(Guid.CreateVersion7());
        int attempts = 0;

        await using (var scope = Fixture.Factory.Services.CreateAsyncScope())
        {
            var repository = scope.ServiceProvider.GetRequiredService<IStoredFileRepository>();
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

            await scope.ServiceProvider.GetRequiredService<IOwnerQuotaLock>().RunExclusivelyAsync(owner, _document, async token =>
            {
                repository.Add(PendingFileOf(owner));

                if (++attempts == 1)
                {
                    throw DatabaseServer.TransientFault();
                }

                return await unitOfWork.SaveChangesAsync(token);
            }, TestToken);
        }

        attempts.ShouldBe(2);
        (await PendingCountAsync(owner)).ShouldBe(1, "the row the failed attempt staged went with it.");
    }

    [Fact]
    public async Task WhatTheScopeStagedBeforeTheLock_IsCommittedByAFirstAttempt()
    {
        var owner = UserId.Create(Guid.CreateVersion7());

        await using (var scope = Fixture.Factory.Services.CreateAsyncScope())
        {
            var repository = scope.ServiceProvider.GetRequiredService<IStoredFileRepository>();
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            repository.Add(PendingFileOf(owner));

            await scope.ServiceProvider.GetRequiredService<IOwnerQuotaLock>().RunExclusivelyAsync(owner, _document, token =>
            {
                repository.Add(PendingFileOf(owner));

                return unitOfWork.SaveChangesAsync(token);
            }, TestToken);
        }

        (await PendingCountAsync(owner)).ShouldBe(2, "only a retry starts from a clean scope.");
    }

    [Fact]
    public async Task ARetry_ReloadsAnAggregateTheFailedAttemptChanged()
    {
        var owner = UserId.Create(Guid.CreateVersion7());
        var pending = await SavedAsync(PendingFileOf(owner));
        int attempts = 0;

        await using (var scope = Fixture.Factory.Services.CreateAsyncScope())
        {
            var repository = scope.ServiceProvider.GetRequiredService<IStoredFileRepository>();
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

            await scope.ServiceProvider.GetRequiredService<IOwnerQuotaLock>().RunExclusivelyAsync(owner, _document, async token =>
            {
                var file = await repository.GetAsync(owner, pending.Id, token);
                file!.ConfirmDeposit(pending.Size, pending.Checksum);

                if (++attempts == 1)
                {
                    throw DatabaseServer.TransientFault();
                }

                return await unitOfWork.SaveChangesAsync(token);
            }, TestToken);
        }

        attempts.ShouldBe(2);
        (await LoadAsync(owner, pending.Id)).State.ShouldBe(StoredFileState.Deposited);
    }

    [Fact]
    public async Task ARegistrationWhoseCommitIsNotAcknowledged_IsRetriedOntoItsOwnRow()
    {
        var owner = UserId.Create(Guid.CreateVersion7());
        var fault = new LostCommitAcknowledgement("StoredFiles");

        await using var host = Fixture.Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(
            services => services.ConfigureDbContext<AppDbContext>(options => options.AddInterceptors(fault.Interceptors))));
        await using var scope = host.Services.CreateAsyncScope();

        await Should.ThrowAsync<UniquenessConflictException>(() => scope.ServiceProvider
            .GetRequiredService<IStoredFileRegistrationService>()
            .RegisterAsync(
                owner,
                _document,
                "quarterly-report.pdf",
                "application/pdf",
                4_096,
                new string('a', Sha256Checksum.Length),
                TestToken));

        fault.Fired.ShouldBeTrue();
        (await PendingCountAsync(owner)).ShouldBe(
            1,
            "the retry inserts the same registration again, which the committed row refuses.");
    }

    private static async Task<int> RunExclusivelyInScopeAsync(
        IServiceProvider host,
        UserId owner,
        Func<CancellationToken, Task<int>> work)
    {
        await using var scope = host.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<IOwnerQuotaLock>()
            .RunExclusivelyAsync(owner, _document, work, TestToken);
    }

    private async Task WaitForSessionsAsync(int expected)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestToken);
        timeout.CancelAfter(_cap);

        while (await CountSessionsAsync() < expected)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(100), timeout.Token);
        }
    }

    private Task<int> CountSessionsAsync() =>
        Database.CountAsync(DatabaseServer.SessionsSql(_applicationName), TestToken);

    private ServiceProvider CreateBoundedHost()
    {
        var connectionString = new DbConnectionStringBuilder { ConnectionString = Fixture.ConnectionString };
        connectionString["Application Name"] = _applicationName;

        return PersistenceHost.Create(new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["ConnectionStrings:Default"] = connectionString.ConnectionString,
            ["Database:MaxPoolSize"] = _poolSize.ToString(CultureInfo.InvariantCulture),
        });
    }

    private StoredFile PendingFileOf(UserId owner) =>
        StoredFile.Register(
            owner,
            _document,
            StoredFileDeclaration.Create(
                StoredFileName.Create("quarterly-report.pdf"),
                DeclaredMediaType.Create("application/pdf"),
                FileSize.Create(4_096),
                Sha256Checksum.Create(new string('a', Sha256Checksum.Length))),
            Fixture.Clock.GetUtcNow());

    private async Task<StoredFile> SavedAsync(StoredFile storedFile)
    {
        await using var scope = Fixture.Factory.Services.CreateAsyncScope();

        scope.ServiceProvider.GetRequiredService<IStoredFileRepository>().Add(storedFile);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(TestToken);

        return storedFile;
    }

    private async Task<StoredFile> LoadAsync(UserId owner, Guid id)
    {
        await using var scope = Fixture.Factory.Services.CreateAsyncScope();

        var loaded = await scope.ServiceProvider.GetRequiredService<IStoredFileRepository>().GetAsync(owner, id, TestToken);

        return loaded.ShouldNotBeNull();
    }

    private async Task<int> PendingCountAsync(UserId owner)
    {
        await using var scope = Fixture.Factory.Services.CreateAsyncScope();

        var usage = await scope.ServiceProvider
            .GetRequiredService<IStoredFileQueries>()
            .GetUsageForOwnerAsync(owner, _document, TestToken);

        return usage.PendingCount;
    }
}
