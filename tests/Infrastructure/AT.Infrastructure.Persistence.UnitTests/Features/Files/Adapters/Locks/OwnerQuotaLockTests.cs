using AppTemplate.Domain.Core.Common.Primitives;
using AppTemplate.Domain.Features.Files.Model.ValueObjects;
using AppTemplate.Infrastructure.Persistence.Features.Files.Adapters.Locks;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Persistence.UnitTests.Features.Files.Adapters.Locks;

public sealed class OwnerQuotaLockTests
{
    private static readonly UserId _owner = UserId.Create(Guid.Parse("01890a5d-ac96-774b-bcce-b302099a8057"));
    private static readonly FileCategory _document = FileCategory.Create("document");

    [Fact]
    public void TheKey_IsTheNamespacedDigestOfOwnerAndCategory() =>
        OwnerQuotaLock.KeyOf(_owner, _document).ShouldBe(5650554713523010619L);

    [Fact]
    public void AnotherCategoryOrOwner_HasAnotherKey()
    {
        long key = OwnerQuotaLock.KeyOf(_owner, _document);

        OwnerQuotaLock.KeyOf(_owner, FileCategory.Create("image")).ShouldNotBe(key);
        OwnerQuotaLock.KeyOf(UserId.Create(Guid.CreateVersion7()), _document).ShouldNotBe(key);
    }
}
