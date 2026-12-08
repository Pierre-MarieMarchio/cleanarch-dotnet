using AppTemplate.Application.Core.Common.Redaction;
using Shouldly;
using Xunit;

namespace AppTemplate.Application.Core.UnitTests.Common.Redaction;

public sealed class RedactedMembersTests
{
    [Fact]
    public void Describe_PrintsARecordAsItsGeneratedToStringDoes_ExceptForTheMarkedMember()
    {
        var written = new Written("jane@example.com", "hunter2", 3);
        var generated = new Generated("jane@example.com", RedactedMembers.Mark, 3);

        written.ToString().ShouldBe(generated.ToString());
    }

    [Fact]
    public void Describe_AType_WithoutMembers_PrintsEmptyBraces() =>
        RedactedMembers.Describe("Empty").ShouldBe("Empty { }");

    private sealed record Written(string Email, string Password, int Attempts)
    {
        public override string ToString() =>
            RedactedMembers.Describe(
                nameof(Generated),
                (nameof(Email), Email),
                (nameof(Password), RedactedMembers.Mark),
                (nameof(Attempts), Attempts));
    }

    private sealed record Generated(string Email, string Password, int Attempts);
}
