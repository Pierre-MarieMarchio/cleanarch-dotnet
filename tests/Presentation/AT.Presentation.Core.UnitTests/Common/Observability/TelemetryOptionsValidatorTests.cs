using System.Linq.Expressions;
using AppTemplate.Presentation.Core.Common.Observability;
using Microsoft.Extensions.Configuration;
using Shouldly;
using Xunit;

namespace AppTemplate.Presentation.Core.UnitTests.Common.Observability;

public sealed class TelemetryOptionsValidatorTests
{
    [Fact]
    public void Validate_Succeeds_WithTheSwitchAlone()
    {
        var options = new TelemetryOptions { Enabled = true };

        ValidatorOver(new() { ["Enabled"] = "true" }).Validate(name: null, options).Succeeded.ShouldBeTrue();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Validate_RefusesEveryRetiredKey_NamingTheVariableThatReplacesIt(bool enabled)
    {
        var validator = ValidatorOver(new()
        {
            ["Enabled"] = enabled ? "true" : "false",
            ["OtlpEndpoint"] = "http://collector:4317",
            ["OtlpProtocol"] = "Grpc",
            ["ServiceName"] = "checkout",
            ["TracesSamplingRatio"] = "0.5",
        });

        var result = validator.Validate(name: null, new TelemetryOptions { Enabled = enabled });

        result.Failed.ShouldBeTrue();
        result.Failures.ShouldNotBeNull();
        result.Failures.ShouldSatisfyAllConditions(
            () => result.Failures.ShouldContain(Naming("OtlpEndpoint", "OTEL_EXPORTER_OTLP_ENDPOINT")),
            () => result.Failures.ShouldContain(Naming("OtlpProtocol", "OTEL_EXPORTER_OTLP_PROTOCOL")),
            () => result.Failures.ShouldContain(Naming("ServiceName", "OTEL_SERVICE_NAME")),
            () => result.Failures.ShouldContain(Naming("TracesSamplingRatio", "OTEL_TRACES_SAMPLER_ARG")));
    }

    private static Expression<Func<string, bool>> Naming(string key, string variable) =>
        failure => failure.Contains($"'{TelemetryOptions.SectionName}:{key}'", StringComparison.Ordinal)
            && failure.Contains($"'{variable}'", StringComparison.Ordinal);

    private static TelemetryOptionsValidator ValidatorOver(Dictionary<string, string?> section) =>
        new(new ConfigurationBuilder()
            .AddInMemoryCollection(section.ToDictionary(
                pair => $"{TelemetryOptions.SectionName}:{pair.Key}",
                pair => pair.Value))
            .Build()
            .GetSection(TelemetryOptions.SectionName));
}
