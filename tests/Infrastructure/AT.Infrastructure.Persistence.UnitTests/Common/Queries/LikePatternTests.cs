using AppTemplate.Infrastructure.Core.Common.Contexts;
using AppTemplate.Infrastructure.Persistence.Common.Queries;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Persistence.UnitTests.Common.Queries;

public sealed class LikePatternTests
{
    [Fact]
    public void Contains_WrapsTheTermInWildcards() =>
        LikePattern.Contains("milk").ShouldBe("%milk%");

    [Fact]
    public void Contains_Escapes_APercentSign() =>
        LikePattern.Contains("50% off").ShouldBe("%50\\% off%");

    [Fact]
    public void Contains_Escapes_AnUnderscore() =>
        LikePattern.Contains("a_b").ShouldBe("%a\\_b%");

    [Fact]
    public void Contains_Escapes_TheEscapeCharacterItself() =>
        LikePattern.Contains("a\\b").ShouldBe("%a\\\\b%");

    [Fact]
    public void Contains_EscapesAnOpeningBracket_OnlyWhereTheDatabaseReadsItAsAWildcard() =>
        LikePattern.Contains("[a]").ShouldBe(DatabaseProvider.IsLikeWildcard('[') ? "%\\[a]%" : "%[a]%");
}
