using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using AppTemplate.Architecture.Tests.Fixtures;
using Shouldly;
using Xunit;

namespace AppTemplate.Architecture.Tests.Rules;

public sealed class SdkBandTests
{
    private static readonly string[] _rollForwardsAcceptingEveryBand = ["latestFeature", "latestMinor", "latestMajor"];

    private static readonly Regex _firstBand = new(
        @"^\d+\.0\.100$",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1));

    [Fact]
    public void GlobalJson_AcceptsEveryBandOfItsMajor()
    {
        JsonNode? sdk = JsonNode.Parse(File.ReadAllText(Path.Combine(ProjectReferenceGraph.RepositoryRoot, "global.json")))?["sdk"];

        string? version = sdk?["version"]?.GetValue<string>();
        string? rollForward = sdk?["rollForward"]?.GetValue<string>();
        bool? allowPrerelease = sdk?["allowPrerelease"]?.GetValue<bool>();

        (version is not null && _firstBand.IsMatch(version)).ShouldBeTrue(
            $"global.json requires SDK '{version}': Ubuntu's own packages ship the 1xx band of the SDK alone, so a floor above <major>.0.100 "
            + "stops every build on a machine that uses its distribution's package. Write <major>.0.100.");

        _rollForwardsAcceptingEveryBand.ShouldContain(
            rollForward,
            $"global.json rolls forward with '{rollForward ?? "nothing"}': patch and latestPatch refuse every other band of the major, "
            + "and an absent value means patch. Write latestFeature, so a machine on any band of the major builds the project.");

        allowPrerelease.ShouldBe(
            false,
            "global.json must set allowPrerelease to false: an absent value lets the SDK pick a preview over the release a machine installed.");
    }
}
