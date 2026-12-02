using AppTemplate.Infrastructure.Core.Common.Saving.Auditing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Time.Testing;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Core.UnitTests.Common.Saving.Auditing;

public sealed class AuditingSaveChangesInterceptorTests
{
    private static readonly DateTimeOffset _now = new(2026, 6, 7, 8, 9, 10, TimeSpan.Zero);

    private static readonly Guid _userId = new("22222222-2222-2222-2222-222222222222");

    [Fact]
    public void AnActorNamingNobody_StampsTheRowWithoutAUser()
    {
        using var context = new ProbeContext();
        var record = new ProbeRecord();
        context.Add(record);

        Save(context, new StubAuditActor(null));

        record.CreatedAt.ShouldBe(_now);
        record.CreatedBy.ShouldBeNull("nobody is a fact about a background write, not a missing value");
    }

    [Fact]
    public void AnActorNamingAUser_StampsThatUser()
    {
        using var context = new ProbeContext();
        var record = new ProbeRecord();
        context.Add(record);

        Save(context, new StubAuditActor(_userId));

        record.CreatedBy.ShouldBe(_userId);
    }

    [Fact]
    public void AModifiedRow_TakesTheLastModifiedStampAndKeepsItsCreatedOne()
    {
        using var context = new ProbeContext();
        var record = new ProbeRecord();
        context.Attach(record);
        context.Entry(record).State = EntityState.Modified;

        Save(context, new StubAuditActor(null));

        record.LastModifiedAt.ShouldBe(_now);
        record.LastModifiedBy.ShouldBeNull();
        record.CreatedAt.ShouldBe(default(DateTimeOffset), "a modification does not re-create the row");
    }

    [Fact]
    public void AnAuthorlessRow_LosesItsAuthors_AndTakesNoActorWhenModified()
    {
        using var context = new ProbeContext();
        var createdAt = _now.AddDays(-1);
        var record = new ProbeRecord { CreatedAt = createdAt, CreatedBy = _userId, LastModifiedBy = _userId, IsAuthorless = true };
        context.Attach(record);
        context.Entry(record).State = EntityState.Modified;

        Save(context, new StubAuditActor(_userId));

        record.CreatedAt.ShouldBe(createdAt);
        record.CreatedBy.ShouldBeNull();
        record.LastModifiedAt.ShouldBe(_now);
        record.LastModifiedBy.ShouldBeNull("the write that erases an author must not name its own actor in its place");
    }

    [Fact]
    public void TheInterceptor_ReadsTheActorExactlyOncePerSave_AndNothingElse()
    {
        using var context = new ProbeContext();
        context.Add(new ProbeRecord());
        context.Add(new ProbeRecord());

        var actor = new StubAuditActor(null);

        Save(context, actor);

        actor.Reads.ShouldBe(1, "the stamp is one question per save, not one per row");
    }

    private static void Save(DbContext context, IAuditActor actor)
    {
        var interceptor = new AuditingSaveChangesInterceptor(actor, new FakeTimeProvider(_now));

        interceptor.SavingChanges(new DbContextEventData(null!, null!, context), default);
    }

    private sealed class StubAuditActor(Guid? userId) : IAuditActor
    {
        internal int Reads { get; private set; }

        public Guid? UserId
        {
            get
            {
                Reads++;

                return userId;
            }
        }
    }
}
