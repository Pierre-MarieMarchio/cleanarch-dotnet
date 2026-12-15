using Microsoft.Extensions.Options;

namespace AppTemplate.Infrastructure.Auth.Features.Accounts.Configuration.Options;

public sealed class RegistrationOptions
{
    public const string SectionName = "Registration";

    public TimeSpan CodeLifetime { get; set; } = TimeSpan.FromMinutes(15);

    public TimeSpan AttemptLifetime { get; set; } = TimeSpan.FromHours(1);

    public int MaxFailedAttempts { get; set; } = 5;

    public int MaxResends { get; set; } = 3;

    public int MaxCodesPerHour { get; set; } = 5;

    public int MaxCodesPerDay { get; set; } = 20;
}

internal sealed class RegistrationOptionsValidator : IValidateOptions<RegistrationOptions>
{
    private static readonly TimeSpan _minimumCodeLifetime = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan _maximumCodeLifetime = TimeSpan.FromHours(1);
    private static readonly TimeSpan _minimumAttemptLifetime = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan _maximumAttemptLifetime = TimeSpan.FromDays(1);

    public ValidateOptionsResult Validate(string? name, RegistrationOptions options)
    {
        var failures = new List<string>();

        if (options.CodeLifetime < _minimumCodeLifetime || options.CodeLifetime > _maximumCodeLifetime)
        {
            failures.Add(
                $"'{RegistrationOptions.SectionName}:CodeLifetime' must be between {_minimumCodeLifetime} and " +
                $"{_maximumCodeLifetime}.");
        }

        if (options.AttemptLifetime < _minimumAttemptLifetime || options.AttemptLifetime > _maximumAttemptLifetime)
        {
            failures.Add(
                $"'{RegistrationOptions.SectionName}:AttemptLifetime' must be between {_minimumAttemptLifetime} and " +
                $"{_maximumAttemptLifetime}.");
        }
        else if (options.AttemptLifetime < options.CodeLifetime)
        {
            failures.Add(
                $"'{RegistrationOptions.SectionName}:AttemptLifetime' must not be shorter than " +
                $"'{RegistrationOptions.SectionName}:CodeLifetime'.");
        }

        if (options.MaxFailedAttempts is < 1 or > 10)
        {
            failures.Add($"'{RegistrationOptions.SectionName}:MaxFailedAttempts' must be between 1 and 10.");
        }

        if (options.MaxResends is < 0 or > 10)
        {
            failures.Add($"'{RegistrationOptions.SectionName}:MaxResends' must be between 0 and 10.");
        }

        if (options.MaxCodesPerHour is < 1 or > 20)
        {
            failures.Add($"'{RegistrationOptions.SectionName}:MaxCodesPerHour' must be between 1 and 20.");
        }

        if (options.MaxCodesPerDay is < 1 or > 100)
        {
            failures.Add($"'{RegistrationOptions.SectionName}:MaxCodesPerDay' must be between 1 and 100.");
        }
        else if (options.MaxCodesPerDay < options.MaxCodesPerHour)
        {
            failures.Add(
                $"'{RegistrationOptions.SectionName}:MaxCodesPerDay' must not be lower than " +
                $"'{RegistrationOptions.SectionName}:MaxCodesPerHour'.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
