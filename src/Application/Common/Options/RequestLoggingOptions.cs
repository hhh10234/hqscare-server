namespace HQSCare.Application.Common.Options;

public sealed class RequestLoggingOptions
{
    public const string SectionName = "RequestLogging";

    public int SlowRequestThresholdMilliseconds { get; set; } = 500;
}
