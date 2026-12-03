using AppTemplate.Application.Features.ExternalIdentity.Ports.ExternalIdentityStore;
using AppTemplate.Domain.Core.Common.Primitives;
using AppTemplate.Infrastructure.Core.Common.Contexts;
using AppTemplate.Infrastructure.Persistence.Common.Contexts;
using AppTemplate.Infrastructure.Persistence.Features.ExternalIdentity.Access.Stores;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Persistence.UnitTests.Features.ExternalIdentity.Access.Stores;

public sealed class ExternalIdentityStoreTests
{
    [Fact]
    public async Task TryAddAsync_LetsAFailureOtherThanAUniqueViolationThrough()
    {
        var failure = new DbUpdateException("a check constraint refused the row");
        var store = new ExternalIdentityStore(new OneContextFactory(failure));

        var thrown = await Should.ThrowAsync<DbUpdateException>(
            () => store.TryAddAsync(ALink(), TestContext.Current.CancellationToken));

        thrown.ShouldBeSameAs(failure, "only a unique violation means the link is already there");
    }

    private static ExternalIdentityLink ALink() =>
        new(
            "https://issuer.example",
            "subject-1",
            UserId.Create(Guid.CreateVersion7()),
            "someone@example.invalid",
            "Someone",
            "en",
            new DateTimeOffset(2026, 6, 7, 8, 9, 10, TimeSpan.Zero));

    private sealed class OneContextFactory(DbUpdateException failure) : IDbContextFactory<AppDbContext>
    {
        private bool _created;

        public AppDbContext CreateDbContext()
        {
            if (_created)
            {
                throw new InvalidOperationException("The store looked the link up after a failure that says nothing of it.");
            }

            _created = true;

            return new AppDbContext(
                new DbContextOptionsBuilder<AppDbContext>()
                    .UseDatabase(DatabaseProvider.DesignTimeConnectionString)
                    .AddInterceptors(new FailingSave(failure))
                    .Options);
        }
    }

    private sealed class FailingSave(DbUpdateException failure) : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default) => throw failure;
    }
}
