using AppTemplate.Infrastructure.Email.Common.Options;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Email.UnitTests.Common.Options;

public sealed class EmailOptionsValidatorTests
{
    private static readonly EmailOptionsValidator _validator = new();

    [Fact]
    public void Validate_AcceptsASenderWithAnAddress() =>
        _validator.Validate(name: null, Valid()).Succeeded.ShouldBeTrue();

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_RejectsABlankFromAddress(string fromAddress)
    {
        var options = Valid();
        options.FromAddress = fromAddress;

        RejectionMessageFor(options).ShouldContain("'Email:FromAddress' is required");
    }

    [Theory]
    [InlineData("no-reply@")]
    [InlineData("@example.invalid")]
    [InlineData("no-reply@one@two.invalid")]
    [InlineData("no reply@example.invalid")]
    public void Validate_RejectsAFromAddressThatIsNotAnAddress(string fromAddress)
    {
        var options = Valid();
        options.FromAddress = fromAddress;

        RejectionMessageFor(options).ShouldContain("not a valid email address");
    }

    [Fact]
    public void Validate_AcceptsAFromAddressWithNoDomainBecauseTheParserReadsItAsAMailbox()
    {
        var options = Valid();
        options.FromAddress = "no-reply";

        _validator.Validate(name: null, options).Succeeded.ShouldBeTrue();
    }

    private static string RejectionMessageFor(EmailOptions options)
    {
        var result = _validator.Validate(name: null, options);

        result.Failed.ShouldBeTrue();

        return result.FailureMessage.ShouldNotBeNull();
    }

    private static EmailOptions Valid() => new()
    {
        FromAddress = "no-reply@example.invalid",
        FromName = "AppTemplate",
    };
}
