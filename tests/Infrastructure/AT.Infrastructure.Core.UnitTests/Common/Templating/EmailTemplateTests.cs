using System.Reflection;
using AppTemplate.Infrastructure.Core.Common.Templating;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Core.UnitTests.Common.Templating;

public sealed class EmailTemplateTests
{
    private static readonly Assembly _resources = typeof(EmailTemplateTests).Assembly;

    private static readonly Dictionary<string, string> _placeholders =
        new(StringComparer.Ordinal) { ["UserName"] = "Ada" };

    private readonly EmailTemplate _sut = new(_resources, "TestEmailTemplate");

    private readonly EmailTemplate _greeting = new(_resources, "GreetingEmailTemplate");

    [Fact]
    public void TheAvailableLanguages_AreTheOnesWithATemplate() =>
        _sut.AvailableCultures.Order(StringComparer.Ordinal).ShouldBe(["en", "fr"]);

    [Theory]
    [InlineData("en", "Test subject")]
    [InlineData("fr", "Sujet de test")]
    public void EachLanguage_BringsItsOwnSubject(string tag, string subject) =>
        _sut.Render(tag, _placeholders).Subject.ShouldBe(
            subject,
            "the subject is the template's <title>, so it follows the body");

    [Fact]
    public void TheSubjectAndTheBody_AreAlwaysInTheSameLanguage()
    {
        var french = _sut.Render("fr", _placeholders);

        french.Subject.ShouldBe("Sujet de test");
        french.HtmlBody.ShouldContain("corps français");
        french.HtmlBody.ShouldNotContain(
            "English body",
            Case.Sensitive,
            "a French subject over an English body is the defect this arrangement exists to prevent");
    }

    [Theory]
    [InlineData("fr-CA")]
    [InlineData("fr-BE")]
    public void ARegionalTag_FallsBackToItsParentLanguage(string tag) =>
        _sut.Render(tag, _placeholders).Subject.ShouldBe("Sujet de test");

    [Theory]
    [InlineData("de")]
    [InlineData("ja-JP")]
    public void ALanguageWithNoTemplate_FallsBackToEnglish(string tag) =>
        _sut.Render(tag, _placeholders).Subject.ShouldBe("Test subject");

    [Theory]
    [InlineData("")]
    [InlineData("*")]
    [InlineData("not a tag")]
    public void AMalformedTag_FallsBackToEnglish(string tag) =>
        _sut.Render(tag, _placeholders).Subject.ShouldBe("Test subject");

    [Fact]
    public void EveryPlaceholder_IsHtmlEncodedInTheBody()
    {
        var mail = _sut.Render(
            "en",
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["UserName"] = "<script>alert(1)</script>",
            });

        mail.HtmlBody.ShouldNotContain("<script>");
        mail.HtmlBody.ShouldContain("&lt;script&gt;");
    }

    [Fact]
    public void AValueThatLooksLikeAPlaceholder_IsRenderedLiterally()
    {
        var mail = _greeting.Render("en", Greeting(userName: "{{Link}}"));

        mail.HtmlBody.ShouldContain(
            "<h2>Hello {{Link}}</h2>",
            Case.Sensitive,
            "a value is never read again, so what a user typed cannot pull in another value");
    }

    [Fact]
    public void APlaceholderGivenNoValue_FailsNamingTheTemplateAndTheKey()
    {
        var exception = Should.Throw<InvalidOperationException>(
            () => _sut.Render("en", new Dictionary<string, string>(StringComparer.Ordinal)));

        exception.Message.ShouldContain("TestEmailTemplate");
        exception.Message.ShouldContain("{{UserName}}");
    }

    [Fact]
    public void APlaceholderInTheTitle_IsFilledInTheSubject() =>
        _greeting.Render("en", Greeting(userName: "Ada & Grace")).Subject.ShouldBe("Hello Ada & Grace");

    [Fact]
    public void AnEntityAValueHolds_IsNotDecodedInTheSubject() =>
        _greeting.Render("en", Greeting(userName: "Ada &amp; Grace")).Subject.ShouldBe(
            "Hello Ada &amp; Grace",
            "the subject takes a value as it was given, so what a user typed is not read as markup");

    [Fact]
    public void AValueInTheSubject_StaysOnOneLine()
    {
        var mail = _greeting.Render("en", Greeting(userName: "Ada\r\nBcc: victim@example.test"));

        mail.Subject.ShouldBe(
            "Hello Ada Bcc: victim@example.test",
            "a line break in the subject would let a value write a header of its own");
    }

    [Fact]
    public void TheTextPart_KeepsTheWordsAndEachLinkWithItsAddress()
    {
        var mail = _greeting.Render("en", Greeting(userName: "Ada", link: "https://example.test/lists?id=1&page=2"));

        mail.TextBody.ShouldBe(
            "Hello Ada\n\nYour list is ready.\n\nOpen it (https://example.test/lists?id=1&page=2)");
    }

    [Fact]
    public void TheTextPart_DecodesAnEntityOnce()
    {
        var mail = _greeting.Render("en", Greeting(userName: "Ada &amp; Grace"));

        mail.TextBody.ShouldStartWith(
            "Hello Ada &amp; Grace\n",
            Case.Sensitive,
            "the text part undoes the encoding the HTML part added, and nothing the user typed");
    }

    [Fact]
    public void TheTextPart_LeavesOutWhatTheHeadHolds()
    {
        var mail = _greeting.Render("en", Greeting(userName: "Ada"));

        mail.TextBody.ShouldStartWith("Hello Ada\n", Case.Sensitive, "the title is the subject, not a line of the body");
        mail.TextBody.ShouldNotContain("color", Case.Insensitive);
    }

    [Fact]
    public void AMailWithNoTemplateAtAll_FailsLoudly()
    {
        var missing = new EmailTemplate(_resources, "NoSuchEmailTemplate");

        var exception = Should.Throw<InvalidOperationException>(() => missing.Render("en", _placeholders));

        exception.Message.ShouldContain("NoSuchEmailTemplate");
        exception.Message.ShouldContain(_resources.GetName().Name!);
    }

    [Fact]
    public void TheTemplatesAreReadFromTheAssemblyItIsGiven()
    {
        var elsewhere = new EmailTemplate(typeof(EmailTemplate).Assembly, "TestEmailTemplate");

        Should.Throw<InvalidOperationException>(() => elsewhere.Render("en", _placeholders));
    }

    [Fact]
    public void ItRefusesABlankName() =>
        Should.Throw<ArgumentException>(() => new EmailTemplate(_resources, "  "));

    private static Dictionary<string, string> Greeting(string userName, string link = "https://example.test/") =>
        new(StringComparer.Ordinal) { ["UserName"] = userName, ["Link"] = link };
}
