namespace HQSCare.Infrastructure.Persistence;

public sealed class SeedAdminOptions
{
    public const string SectionName = "SeedAdmin";

    public string? Username { get; set; } = "admin";

    public string? Email { get; set; }

    public string? Password { get; set; }
}
