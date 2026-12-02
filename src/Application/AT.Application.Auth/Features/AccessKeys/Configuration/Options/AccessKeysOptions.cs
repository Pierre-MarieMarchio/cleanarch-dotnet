using Microsoft.Extensions.Options;

namespace AppTemplate.Application.Auth.Features.AccessKeys.Configuration.Options;

public sealed class AccessKeysOptions
{
    public const string SectionName = "AccessKeys";

    public int MaximumLifetimeInDays { get; set; } = 90;

    public TimeSpan MaximumLifetime => TimeSpan.FromDays(MaximumLifetimeInDays);
}

internal sealed class AccessKeysOptionsValidator : IValidateOptions<AccessKeysOptions>
{
    private const int _longestLifetimeInDays = 365;

    public ValidateOptionsResult Validate(string? name, AccessKeysOptions options) =>
        options.MaximumLifetimeInDays is < 1 or > _longestLifetimeInDays
            ? ValidateOptionsResult.Fail(
                $"'{AccessKeysOptions.SectionName}:MaximumLifetimeInDays' must be between 1 and {_longestLifetimeInDays}.")
            : ValidateOptionsResult.Success;
}
