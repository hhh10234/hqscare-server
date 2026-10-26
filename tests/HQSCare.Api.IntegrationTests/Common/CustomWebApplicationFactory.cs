using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace HQSCare.Api.IntegrationTests.Common;

public class CustomWebApplicationFactory(
    string? redisKeyPrefix = null,
    int permitLimit = 1000,
    string? seedAdminUsername = CustomWebApplicationFactory.DefaultTestAdminUsername,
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

    public const string DefaultTestAdminUsername = "test_admin";
    public const string DefaultTestAdminEmail = "test_admin@hqscare.com";
    public const string DefaultTestAdminPassword = "TestAdmin@123456!";

    private static readonly Regex IsolatedCatalogRegex = new(
        "^HQSCareDb_[A-Za-z]+_[0-9a-f]{32}_IntegrationTests$",
        RegexOptions.CultureInvariant);

    public string? SeedAdminUsername { get; set; } = seedAdminUsername;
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
        if (!string.Equals(builder.DataSource, "localhost", StringComparison.OrdinalIgnoreCase) ||
            !string.IsNullOrEmpty(builder.FailoverPartner) ||
            !string.Equals(builder.InitialCatalog, "HQSCareDb_IntegrationTests", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "Refusing execution: DataSource must be exactly 'localhost' and InitialCatalog must be exactly 'HQSCareDb_IntegrationTests'.");
        }
    }

    // A test that needs an empty database creates and then drops its own throwaway database. The name must carry a
    // fresh GUID so that it can never be the dev database, the shared integration database or any real database.
    public static void AssertSafeIsolatedTestDatabase(string connectionString)
    {
        var builder = new SqlConnectionStringBuilder(connectionString);
        if (!string.Equals(builder.DataSource, "localhost", StringComparison.OrdinalIgnoreCase) ||
            !string.IsNullOrEmpty(builder.FailoverPartner) ||
            !IsolatedCatalogRegex.IsMatch(builder.InitialCatalog))
        {
            throw new InvalidOperationException(
                "Refusing execution: DataSource must be exactly 'localhost' and InitialCatalog must match 'HQSCareDb_<Purpose>_<32 hex GUID>_IntegrationTests'.");
        }
    }

    public static string CreateIsolatedTestDatabaseName(string purpose) =>
        $"HQSCareDb_{purpose}_{Guid.NewGuid():N}_IntegrationTests";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(_environment);
        builder.UseSetting("ConnectionStrings:DefaultConnection", DefaultIntegrationConnectionString);
        builder.UseSetting("ConnectionStrings:Redis", _redisConnectionString);
        builder.UseSetting("Jwt:Key", JwtKey);
        builder.UseSetting("Redis:KeyPrefix", _redisKeyPrefix);
        builder.UseSetting("RateLimiting:Policies:Login:PermitLimit", _permitLimit.ToString(CultureInfo.InvariantCulture));
        builder.UseSetting("RateLimiting:Policies:RefreshToken:PermitLimit", _permitLimit.ToString(CultureInfo.InvariantCulture));
        builder.UseSetting("SeedAdmin:Username", SeedAdminUsername ?? string.Empty);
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
