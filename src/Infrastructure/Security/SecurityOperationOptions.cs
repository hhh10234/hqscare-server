namespace HQSCare.Infrastructure.Security;

public sealed class SecurityOperationOptions
{
    public const string SectionName = "Security:Operations";

    public int ReceiptTtlDays { get; set; } = 7;

    public int CompletionBudgetSeconds { get; set; } = 10;

    public int SqlCommandTimeoutSeconds { get; set; } = 5;

    public int ScanIntervalSeconds { get; set; } = 30;

    public int BatchSize { get; set; } = 50;
}
