using Microsoft.Extensions.Options;

namespace AppTemplate.Presentation.Core.Http.Errors;

public sealed class ProblemTypesOptions
{
    public const string SectionName = "ProblemTypes";

    public string BaseUri { get; set; } = ProblemTypes.DefaultBaseUri;
}

internal sealed class ProblemTypesOptionsValidator : IValidateOptions<ProblemTypesOptions>
{
    public ValidateOptionsResult Validate(string? name, ProblemTypesOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (string.IsNullOrWhiteSpace(options.BaseUri)
            || !Uri.TryCreate(options.BaseUri, UriKind.Absolute, out _))
        {
            return ValidateOptionsResult.Fail(
                $"'{ProblemTypesOptions.SectionName}:{nameof(ProblemTypesOptions.BaseUri)}' must be an "
                + "absolute URI.");
        }

        return ValidateOptionsResult.Success;
    }
}
