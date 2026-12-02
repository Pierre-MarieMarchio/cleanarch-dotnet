using AppTemplate.Api.UnitTests.TestSupport;
using AppTemplate.Application.Core.Common.Localization;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using Xunit;

namespace AppTemplate.Api.UnitTests.Common.Localization;

public sealed class RequestLanguageTests
{
    private const string _configured = "pt";

    [Theory]
    [InlineData("fr-CA, en;q=0.5", "fr-CA")]
    [InlineData("fr;q=0.5, en", "en")]
    [InlineData("en;q=0.8, fr;q=0.8", "en")]
    [InlineData("fr;q=0, de;q=0.1", "de")]
    [InlineData("*, fr_CA, de;q=0.2", "de")]
    public async Task ARequest_GetsTheBestWellFormedLanguageItAccepts(string header, string expected) =>
        (await LanguageOfARequestAsync(header)).ShouldBe(expected);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("*")]
    [InlineData("fr;q=0")]
    [InlineData("fr_CA")]
    public async Task ARequestNamingNoUsableLanguage_GetsTheConfiguredOne(string? header) =>
        (await LanguageOfARequestAsync(header)).ShouldBe(_configured);

    [Fact]
    public async Task TwoHostsInOneProcess_EachKeepTheirOwnLanguageInABackgroundScope()
    {
        await using var french = LanguageHost.Build("fr");
        await using var english = LanguageHost.Build("en");

        (await LanguageInAJobAsync(french)).ShouldBe("fr");
        (await LanguageInAJobAsync(english)).ShouldBe("en");
    }

    private static async Task<string> LanguageOfARequestAsync(string? header)
    {
        await using var host = LanguageHost.Build(_configured);
        await using var request = host.RequestScope(header);

        return request.ServiceProvider.GetRequiredService<ICurrentLanguage>().Tag;
    }

    private static async Task<string> LanguageInAJobAsync(LanguageHost host)
    {
        await using var job = host.BackgroundScope();

        return job.ServiceProvider.GetRequiredService<ICurrentLanguage>().Tag;
    }
}
