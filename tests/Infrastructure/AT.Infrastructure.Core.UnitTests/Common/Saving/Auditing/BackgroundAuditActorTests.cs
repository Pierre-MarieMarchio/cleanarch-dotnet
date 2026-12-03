using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Infrastructure.Core.Common.Saving.Auditing;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Core.UnitTests.Common.Saving.Auditing;

public sealed class BackgroundAuditActorTests
{
    private readonly BackgroundAuditActor _sut = new();

    [Fact]
    public void UserId_IsNobody_RatherThanThrowing()
    {
        Guid? userId = _sut.UserId;

        userId.ShouldBeNull();
    }

    [Fact]
    public void TheActor_IsNotAlsoTheCurrentUser()
    {
        _sut.ShouldNotBeAssignableTo<ICurrentUser>(
            "one type answering both questions is what made a host with no principal unable to write");
    }
}
