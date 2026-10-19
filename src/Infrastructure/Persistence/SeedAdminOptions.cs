namespace HQSCare.Infrastructure.Persistence;

public sealed class SeedAdminOptions
{
    public const string SectionName = "SeedAdmin";

    public string? Email { get; set; }

    public string? Password { get; set; }
}
