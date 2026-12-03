using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace AppTemplate.Presentation.Core.Common.Observability;

public sealed class TelemetryOptions
{
    public const string SectionName = "OpenTelemetry";

    public bool Enabled { get; set; }
}

internal sealed class TelemetryOptionsValidator(IConfiguration section) : IValidateOptions<TelemetryOptions>
{
    private static readonly Dictionary<string, string> _replacementOfEachRetiredKey =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["OtlpEndpoint"] = "'OTEL_EXPORTER_OTLP_ENDPOINT'",
            ["OtlpProtocol"] = "'OTEL_EXPORTER_OTLP_PROTOCOL', to 'grpc' or 'http/protobuf'",
            ["ServiceName"] = "'OTEL_SERVICE_NAME'",
            ["TracesSamplingRatio"] =
                "'OTEL_TRACES_SAMPLER_ARG', with 'OTEL_TRACES_SAMPLER' set to 'parentbased_traceidratio'",
        };

    public ValidateOptionsResult Validate(string? name, TelemetryOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        List<string> failures = [.. section.GetChildren()
            .Where(key => _replacementOfEachRetiredKey.ContainsKey(key.Key))
            .Select(key =>
                $"'{TelemetryOptions.SectionName}:{key.Key}' is no longer read; " +
                $"set {_replacementOfEachRetiredKey[key.Key]} instead.")];

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
