using Microsoft.Extensions.Options;

namespace HQSCare.Infrastructure.Options;

public sealed class ReminderJobsOptions
{
    public const string SectionName = "ReminderJobs";

    public int MaxCatchUpDays { get; set; } = 7;

    public int BatchSize { get; set; } = 50;

    public int MaxNotificationsPerCycle { get; set; } = 500;

    public TimeSpan MaxCycleRunTime { get; set; } = TimeSpan.FromMinutes(5);

    public TimeSpan LockTtl { get; set; } = TimeSpan.FromMinutes(10);

    public TimeSpan ContinuationDelay { get; set; } = TimeSpan.FromSeconds(30);

    public TimeSpan RetryBackoff { get; set; } = TimeSpan.FromMinutes(5);
}

internal sealed class ReminderJobsOptionsValidator : IValidateOptions<ReminderJobsOptions>
{
    public ValidateOptionsResult Validate(string? name, ReminderJobsOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        List<string> failures = [];

        if (options.MaxCatchUpDays is < 0 or > 365)
        {
            failures.Add("Configuration 'ReminderJobs:MaxCatchUpDays' must be between 0 and 365.");
        }

        if (options.BatchSize is < 1 or > 1000)
        {
            failures.Add("Configuration 'ReminderJobs:BatchSize' must be between 1 and 1000.");
        }

        if (options.MaxNotificationsPerCycle is < 1 or > 10000)
        {
            failures.Add("Configuration 'ReminderJobs:MaxNotificationsPerCycle' must be between 1 and 10000.");
        }

        if (options.MaxCycleRunTime <= TimeSpan.Zero)
        {
            failures.Add("Configuration 'ReminderJobs:MaxCycleRunTime' must be greater than zero.");
        }

        if (options.LockTtl <= TimeSpan.Zero)
        {
            failures.Add("Configuration 'ReminderJobs:LockTtl' must be greater than zero.");
        }

        if (options.ContinuationDelay < TimeSpan.Zero)
        {
            failures.Add("Configuration 'ReminderJobs:ContinuationDelay' cannot be negative.");
        }

        if (options.RetryBackoff <= TimeSpan.Zero)
        {
            failures.Add("Configuration 'ReminderJobs:RetryBackoff' must be greater than zero.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
