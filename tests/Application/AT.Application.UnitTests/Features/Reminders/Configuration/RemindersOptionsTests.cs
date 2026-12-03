using AppTemplate.Application.Features.Reminders.Configuration.Options;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Shouldly;
using Xunit;

namespace AppTemplate.Application.UnitTests.Features.Reminders.Configuration;

public sealed class RemindersOptionsTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(3650)]
    public void RetentionInDays_AtItsBounds_Passes(int value) =>
        Validate(options => options.RetentionInDays = value).Succeeded.ShouldBeTrue();

    [Theory]
    [InlineData(0)]
    [InlineData(3651)]
    public void RetentionInDays_PastItsBounds_NamesTheKey(int value)
    {
        var result = Validate(options => options.RetentionInDays = value);

        result.Failed.ShouldBeTrue();
        result.FailureMessage.ShouldContain("Reminders:RetentionInDays");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(100000)]
    public void PurgeBatchSize_AtItsBounds_Passes(int value) =>
        Validate(options => options.PurgeBatchSize = value).Succeeded.ShouldBeTrue();

    [Theory]
    [InlineData(0)]
    [InlineData(100001)]
    public void PurgeBatchSize_PastItsBounds_NamesTheKey(int value)
    {
        var result = Validate(options => options.PurgeBatchSize = value);

        result.Failed.ShouldBeTrue();
        result.FailureMessage.ShouldContain("Reminders:PurgeBatchSize");
    }

    [Fact]
    public void ASectionOutOfRange_StopsTheHostAtStart()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Reminders:RetentionInDays"] = "3651",
            })
            .Build();
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddReminders();

        using var provider = services.BuildServiceProvider();

        var failure = Should.Throw<Exception>(() => provider.GetRequiredService<IStartupValidator>().Validate());

        failure.ToString().ShouldContain("'Reminders:RetentionInDays'");
    }

    [Fact]
    public void ASectionInRange_IsBoundFromItsConfiguration()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Reminders:RetentionInDays"] = "1",
                ["Reminders:PurgeBatchSize"] = "1",
            })
            .Build();
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddReminders();

        using var provider = services.BuildServiceProvider();
        var bound = provider.GetRequiredService<IOptions<RemindersOptions>>().Value;

        bound.RetentionInDays.ShouldBe(1);
        bound.PurgeBatchSize.ShouldBe(1);
    }

    private static RemindersOptions ValidOptions() =>
        new();

    private static ValidateOptionsResult Validate(Action<RemindersOptions> change)
    {
        var options = ValidOptions();
        change(options);

        return new RemindersOptionsValidator().Validate(name: null, options);
    }
}
