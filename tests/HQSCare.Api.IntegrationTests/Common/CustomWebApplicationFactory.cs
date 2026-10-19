using System.Globalization;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace HQSCare.Api.IntegrationTests.Common;

public class CustomWebApplicationFactory(
    string? redisKeyPrefix = null,
    int permitLimit = 1000,
    string? seedAdminEmail = CustomWebApplicationFactory.DefaultTestAdminEmail,
    string? seedAdminPassword = CustomWebApplicationFactory.DefaultTestAdminPassword,
    TimeProvider? timeProvider = null,
    string? jwtKey = null,
    string environment = "Development",
    string redisConnectionString = "localhost:6379")
    : WebApplicationFactory<Program>
{
    public const string DefaultIntegrationConnectionString =
        "Server=localhost;Database=HQSCareDb_IntegrationTests;Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True";

    public const string DefaultTestAdminEmail = "test_admin@hqscare.com";
    public const string DefaultTestAdminPassword = "TestAdmin@123456!";

    public string? SeedAdminEmail { get; set; } = seedAdminEmail;
    public string? SeedAdminPassword { get; set; } = seedAdminPassword;

    public string JwtKey { get; } = jwtKey ?? Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    private readonly string _redisKeyPrefix = redisKeyPrefix ?? $"hqscare:test:{Guid.NewGuid():N}";
    private readonly int _permitLimit = permitLimit;
    private readonly TimeProvider? _timeProvider = timeProvider;
    private readonly string _environment = environment;
    private readonly string _redisConnectionString = redisConnectionString;

    public static void AssertSafeIntegrationTestDatabase(string connectionString)
    {
        var builder = new SqlConnectionStringBuilder(connectionString);
        if (string.IsNullOrWhiteSpace(builder.InitialCatalog) ||
            !builder.InitialCatalog.EndsWith("_IntegrationTests", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Refusing to delete database: InitialCatalog '{builder.InitialCatalog}' must end with '_IntegrationTests'.");
        }
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(_environment);
        builder.UseSetting("ConnectionStrings:DefaultConnection", DefaultIntegrationConnectionString);
        builder.UseSetting("ConnectionStrings:Redis", _redisConnectionString);
        builder.UseSetting("Jwt:Key", JwtKey);
        builder.UseSetting("Redis:KeyPrefix", _redisKeyPrefix);
        builder.UseSetting("RateLimiting:Policies:Login:PermitLimit", _permitLimit.ToString(CultureInfo.InvariantCulture));
        builder.UseSetting("RateLimiting:Policies:RefreshToken:PermitLimit", _permitLimit.ToString(CultureInfo.InvariantCulture));
        builder.UseSetting("RateLimiting:Policies:Register:PermitLimit", _permitLimit.ToString(CultureInfo.InvariantCulture));
        builder.UseSetting("SeedAdmin:Email", SeedAdminEmail ?? string.Empty);
        builder.UseSetting("SeedAdmin:Password", SeedAdminPassword ?? string.Empty);

        if (_timeProvider is not null)
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(_timeProvider);
            });
        }
    }
}
