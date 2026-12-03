using AppTemplate.Presentation.Core.Http.Errors;
using Shouldly;
using Xunit;

namespace AppTemplate.Presentation.Core.UnitTests.Http.Errors;

public sealed class ProblemTypesTests
{
    [Fact]
    public void For_UsesTheGivenBaseUri() =>
        ProblemTypes.For("todoList.notFound", "https://example.org/problems")
            .ShouldBe("https://example.org/problems/todoList.notFound");

    [Fact]
    public void For_TrimsATrailingSlashOnTheBaseUri_SoTheResultNeverDoublesIt() =>
        ProblemTypes.For("todoList.notFound", "https://example.org/problems/")
            .ShouldBe("https://example.org/problems/todoList.notFound");

    [Fact]
    public void For_DistinguishesTwoCodesThatShareOneStatus() =>
        ProblemTypes.For("request.validationFailed", ProblemTypes.DefaultBaseUri)
            .ShouldNotBe(ProblemTypes.For("precondition.malformed", ProblemTypes.DefaultBaseUri));

    [Fact]
    public void For_IsStable_ForTheSameCode() =>
        ProblemTypes.For("todoList.notFound", ProblemTypes.DefaultBaseUri)
            .ShouldBe(ProblemTypes.For("todoList.notFound", ProblemTypes.DefaultBaseUri));
}
