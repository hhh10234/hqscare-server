namespace HQSCare.Infrastructure.Options;

internal sealed class StorageTelemetryWriterOptions
{
    public const string SectionName = "StorageTelemetryWriter";

    public bool Enabled { get; set; }

    public bool InitializeEmptyLedger { get; set; }

    public bool ExclusiveWriterConfirmed { get; set; }

    public TimeSpan PollInterval { get; set; } = TimeSpan.FromMinutes(15);
}
