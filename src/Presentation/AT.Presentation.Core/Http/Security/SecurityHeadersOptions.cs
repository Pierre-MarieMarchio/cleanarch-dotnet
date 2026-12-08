using Microsoft.Extensions.Options;

namespace AppTemplate.Presentation.Core.Http.Security;

public sealed class SecurityHeadersOptions
{
    public const string SectionName = "SecurityHeaders";

    public const string DefaultContentSecurityPolicy =
        "default-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'";

    public string ContentSecurityPolicy { get; set; } = DefaultContentSecurityPolicy;
}

internal sealed class SecurityHeadersOptionsValidator : IValidateOptions<SecurityHeadersOptions>
{
    public ValidateOptionsResult Validate(string? name, SecurityHeadersOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var failures = new List<string>();

        if (string.IsNullOrWhiteSpace(options.ContentSecurityPolicy))
        {
            failures.Add(
                $"'{SecurityHeadersOptions.SectionName}:{nameof(SecurityHeadersOptions.ContentSecurityPolicy)}' " +
                "must not be blank. A blank policy sends an empty header, which browsers treat as " +
                "'deny everything' on some directives and 'no policy' on others.");
        }
        else
        {
            if (options.ContentSecurityPolicy.Any(char.IsControl))
            {
                failures.Add(
                    $"'{SecurityHeadersOptions.SectionName}:{nameof(SecurityHeadersOptions.ContentSecurityPolicy)}' " +
                    "contains a control character.");
            }

            if (!options.ContentSecurityPolicy.Contains("frame-ancestors", StringComparison.OrdinalIgnoreCase))
            {
                failures.Add(
                    $"'{SecurityHeadersOptions.SectionName}:{nameof(SecurityHeadersOptions.ContentSecurityPolicy)}' " +
                    "declares no 'frame-ancestors' directive.");
            }
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
