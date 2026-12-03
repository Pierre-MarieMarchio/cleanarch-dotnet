using Microsoft.Extensions.Options;

namespace AppTemplate.Application.Features.Reminders.Configuration.Options;

public sealed class RemindersOptions
{
    public const string SectionName = "Reminders";

    public int RetentionInDays { get; set; } = 30;

    public int PurgeBatchSize { get; set; } = 1000;
}

internal sealed class RemindersOptionsValidator : IValidateOptions<RemindersOptions>
{
    public ValidateOptionsResult Validate(string? name, RemindersOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var failures = new List<string>();
        string section = RemindersOptions.SectionName;

        if (options.RetentionInDays is < 1 or > 3650)
        {
            failures.Add($"'{section}:RetentionInDays' must be between 1 and 3650.");
        }

        if (options.PurgeBatchSize is < 1 or > 100000)
        {
            failures.Add($"'{section}:PurgeBatchSize' must be between 1 and 100000.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
