namespace HQSCare.Infrastructure.Security;

public sealed class RedisOptions
{
    public const string SectionName = "Redis";

    public string KeyPrefix { get; set; } = string.Empty;
}
