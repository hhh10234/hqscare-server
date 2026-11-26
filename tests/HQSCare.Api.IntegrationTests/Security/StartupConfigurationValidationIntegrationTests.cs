using HQSCare.Api.IntegrationTests.Common;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Security;

[TestFixture]
public class StartupConfigurationValidationIntegrationTests
{
    private const string _unreachableDatabaseConnectionString =
        "Server=127.0.0.1,1;Database=HQSCareDb_IntegrationTests;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=2";

    [TestCase("Auth:Tokens:AccessTokenMinutes", "0")]
    [TestCase("Auth:Tokens:AccessTokenMinutes", "-1")]
    [TestCase("Auth:Tokens:AccessTokenMinutes", "61")]
    [TestCase("Auth:Tokens:RefreshTokenDays", "0")]
    [TestCase("Auth:Tokens:RefreshTokenDays", "-1")]
    [TestCase("Auth:Tokens:RefreshTokenDays", "31")]
    [TestCase("Security:Lockout:MaxFailedAttempts", "0")]
    [TestCase("Security:Lockout:MaxFailedAttempts", "-5")]
    [TestCase("Security:Lockout:FailureWindowMinutes", "0")]
    [TestCase("Security:Lockout:FailureWindowMinutes", "-1")]
    [TestCase("Security:Lockout:LockoutMinutes", "0")]
    [TestCase("Security:Lockout:LockoutMinutes", "-1")]
    [TestCase("RequestLogging:SlowRequestThresholdMilliseconds", "0")]
    [TestCase("RequestLogging:SlowRequestThresholdMilliseconds", "-100")]
    [TestCase("Frontend:BaseUrl", "")]
    [TestCase("Frontend:BaseUrl", "not-a-url")]
    [TestCase("Frontend:BaseUrl", "http://app.example.com")]
    [TestCase("Frontend:BaseUrl", "ftp://localhost")]
    public void Startup_WhenConfigurationIsInvalid_StopsStartupAndMessageExplicitlyNamesKey(string configKey, string invalidValue)
    {
        // Arrange
        using var factory = new CustomWebApplicationFactory();
        using var customFactory = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting(configKey, invalidValue);
        });

        // Act & Assert
        var ex = Assert.Catch<Exception>(() =>
        {
            using var client = customFactory.CreateClient();
        }, $"Startup must fail when '{configKey}' has invalid value '{invalidValue}'.");

        Assert.That(ex, Is.Not.Null);
        var fullExceptionText = ex.ToString();
        Assert.That(fullExceptionText, Does.Contain(configKey),
            $"Startup exception message must explicitly name the invalid configuration key '{configKey}'.");
    }

    [Test]
    public void Startup_WhenJwtKeyIsMissing_StopsStartupAndMessageExplicitlyNamesKey()
    {
        // Arrange: Factory with empty Jwt:Key
        using var factory = new CustomWebApplicationFactory(jwtKey: string.Empty);

        // Act & Assert
        var ex = Assert.Catch<Exception>(() =>
        {
            using var client = factory.CreateClient();
        }, "Startup must fail when Jwt:Key is empty.");

        Assert.That(ex, Is.Not.Null);
        var fullExceptionText = ex.ToString();
        Assert.That(fullExceptionText, Does.Contain("Jwt:Key"),
            "Startup exception message must explicitly name 'Jwt:Key'.");
    }

    [TestCase("Auth:Tokens:AccessTokenMinutes", "0")]
    [TestCase("Security:Lockout:LockoutMinutes", "0")]
    [TestCase("RequestLogging:SlowRequestThresholdMilliseconds", "0")]
    public void Startup_WhenConfigurationIsInvalidAndDatabaseIsUnreachable_StopsAtConfigurationValidationBeforeMigration(
        string configKey, string invalidValue)
    {
        using var factory = new CustomWebApplicationFactory();
        using var customFactory = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting(configKey, invalidValue);
            builder.UseSetting("ConnectionStrings:DefaultConnection", _unreachableDatabaseConnectionString);
        });

        var ex = Assert.Catch<Exception>(() =>
        {
            using var client = customFactory.CreateClient();
        }, $"Startup must fail fast on invalid '{configKey}' before database migration.");

        Assert.That(ex, Is.Not.Null);
        var fullExceptionText = ex.ToString();
        Assert.That(fullExceptionText, Does.Contain(configKey),
            $"Configuration validation must fail fast and explicitly name '{configKey}' before attempting database migration.");
    }

    [Test]
    public void Startup_WhenJwtKeyIsMissingAndDatabaseIsUnreachable_StopsAtConfigurationValidationBeforeMigration()
    {
        using var factory = new CustomWebApplicationFactory(jwtKey: string.Empty);
        using var customFactory = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:DefaultConnection", _unreachableDatabaseConnectionString);
        });

        var ex = Assert.Catch<Exception>(() =>
        {
            using var client = customFactory.CreateClient();
        }, "Startup must fail fast on missing Jwt:Key before database migration.");

        Assert.That(ex, Is.Not.Null);
        var fullExceptionText = ex.ToString();
        Assert.That(fullExceptionText, Does.Contain("Jwt:Key"),
            "Configuration validation must fail fast and explicitly name 'Jwt:Key' before attempting database migration.");
    }

    [Test]
    public void Startup_WhenConfigurationIsValid_StartsSuccessfully()
    {
        // Arrange & Act (Đối chứng): Default valid configuration
        using var factory = new CustomWebApplicationFactory();

        // Assert
        Assert.DoesNotThrow(() =>
        {
            using var client = factory.CreateClient();
            Assert.That(client, Is.Not.Null);
        }, "Host startup must succeed when all configuration settings are valid.");
    }

    [TestCase("RateLimiting:Policies:Login:PermitLimit", "0")]
    [TestCase("RateLimiting:Policies:Login:PermitLimit", "-1")]
    [TestCase("RateLimiting:Policies:Login:WindowSeconds", "0")]
    [TestCase("RateLimiting:Policies:Login:WindowSeconds", "-1")]
    [TestCase("RateLimiting:Policies:RefreshToken:PermitLimit", "0")]
    [TestCase("RateLimiting:Policies:RefreshToken:PermitLimit", "-1")]
    [TestCase("RateLimiting:Policies:RefreshToken:WindowSeconds", "0")]
    [TestCase("RateLimiting:Policies:RefreshToken:WindowSeconds", "-1")]
    [TestCase("RateLimiting:Policies:RecoveryEmailRequest:PermitLimit", "0")]
    [TestCase("RateLimiting:Policies:RecoveryEmailRequest:PermitLimit", "-1")]
    [TestCase("RateLimiting:Policies:RecoveryEmailRequest:WindowSeconds", "0")]
    [TestCase("RateLimiting:Policies:RecoveryEmailRequest:WindowSeconds", "-1")]
    [TestCase("RateLimiting:Policies:RecoveryEmailConfirm:PermitLimit", "0")]
    [TestCase("RateLimiting:Policies:RecoveryEmailConfirm:PermitLimit", "-1")]
    [TestCase("RateLimiting:Policies:RecoveryEmailConfirm:WindowSeconds", "0")]
    [TestCase("RateLimiting:Policies:RecoveryEmailConfirm:WindowSeconds", "-1")]
    public void Startup_WhenRateLimitingPolicyConfigurationIsInvalid_StopsStartupAndMessageExplicitlyNamesKey(
        string configKey, string invalidValue)
    {
        using var factory = new CustomWebApplicationFactory();
        using var customFactory = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting(configKey, invalidValue);
        });

        var ex = Assert.Catch<Exception>(() =>
        {
            using var client = customFactory.CreateClient();
        }, $"Startup must fail when '{configKey}' has invalid value '{invalidValue}'.");

        Assert.That(ex, Is.Not.Null);
        var fullExceptionText = ex.ToString();
        Assert.That(fullExceptionText, Does.Contain(configKey),
            $"Startup exception message must explicitly name the invalid configuration key '{configKey}'.");
    }

    [TestCase("RateLimiting:Policies:Login:PermitLimit", "0")]
    [TestCase("RateLimiting:Policies:Login:WindowSeconds", "0")]
    [TestCase("RateLimiting:Policies:RefreshToken:PermitLimit", "0")]
    [TestCase("RateLimiting:Policies:RefreshToken:WindowSeconds", "0")]
    [TestCase("RateLimiting:Policies:RecoveryEmailRequest:PermitLimit", "0")]
    [TestCase("RateLimiting:Policies:RecoveryEmailRequest:WindowSeconds", "0")]
    [TestCase("RateLimiting:Policies:RecoveryEmailConfirm:PermitLimit", "0")]
    [TestCase("RateLimiting:Policies:RecoveryEmailConfirm:WindowSeconds", "0")]
    public void Startup_WhenRateLimitingPolicyConfigurationIsInvalidAndDatabaseIsUnreachable_StopsAtConfigurationValidationBeforeMigration(
        string configKey, string invalidValue)
    {
        using var factory = new CustomWebApplicationFactory();
        using var customFactory = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting(configKey, invalidValue);
            builder.UseSetting("ConnectionStrings:DefaultConnection", _unreachableDatabaseConnectionString);
        });

        var ex = Assert.Catch<Exception>(() =>
        {
            using var client = customFactory.CreateClient();
        }, $"Startup must fail fast on invalid '{configKey}' before database migration.");

        Assert.That(ex, Is.Not.Null);
        var fullExceptionText = ex.ToString();
        Assert.That(fullExceptionText, Does.Contain(configKey),
            $"Configuration validation must fail fast and explicitly name '{configKey}' before attempting database migration.");
    }

    [TestCase("RateLimiting:Policies:Login:PermitLimit", "abc")]
    [TestCase("RateLimiting:Policies:RefreshToken:PermitLimit", "abc")]
    public void Startup_WhenRateLimitingPermitLimitIsNonNumericString_StopsStartupAndMessageExplicitlyNamesKey(
        string configKey, string invalidValue)
    {
        using var factory = new CustomWebApplicationFactory();
        using var customFactory = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting(configKey, invalidValue);
        });

        var ex = Assert.Catch<Exception>(() =>
        {
            using var client = customFactory.CreateClient();
        }, $"Startup must fail when '{configKey}' has non-numeric value '{invalidValue}'.");

        Assert.That(ex, Is.Not.Null);
        var fullExceptionText = ex.ToString();
        Assert.That(fullExceptionText, Does.Contain(configKey),
            $"Startup exception message must explicitly name the invalid configuration key '{configKey}'.");
    }

    [TestCase("RateLimiting:Policies:Login:PermitLimit", "abc")]
    public void Startup_WhenRateLimitingPermitLimitIsNonNumericStringAndDatabaseIsUnreachable_StopsBeforeMigration(
        string configKey, string invalidValue)
    {
        using var factory = new CustomWebApplicationFactory();
        using var customFactory = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting(configKey, invalidValue);
            builder.UseSetting("ConnectionStrings:DefaultConnection", _unreachableDatabaseConnectionString);
        });

        var ex = Assert.Catch<Exception>(() =>
        {
            using var client = customFactory.CreateClient();
        }, $"Startup must fail fast on non-numeric '{configKey}' before database migration.");

        Assert.That(ex, Is.Not.Null);
        var fullExceptionText = ex.ToString();
        Assert.That(fullExceptionText, Does.Contain(configKey),
            $"Configuration reading must fail fast and explicitly name '{configKey}' before attempting database migration.");
    }

    [TestCase("not-an-ip")]
    [TestCase("")]
    [TestCase("10.0.0")]
    [TestCase("010.0.0.1")]
    public void Startup_WhenKnownProxyIsInvalidIp_StopsStartupAndMessageExplicitlyNamesKeyAndValue(string invalidIp)
    {
        using var factory = new CustomWebApplicationFactory();
        using var customFactory = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ForwardedHeaders:KnownProxies:0", invalidIp);
        });

        var ex = Assert.Catch<Exception>(() =>
        {
            using var client = customFactory.CreateClient();
        }, $"Startup must fail when proxy IP has invalid value '{invalidIp}'.");

        Assert.That(ex, Is.Not.Null);
        var fullExceptionText = ex.ToString();
        Assert.Multiple(() =>
        {
            Assert.That(fullExceptionText, Does.Contain("ForwardedHeaders:KnownProxies"),
                "Exception message must explicitly name 'ForwardedHeaders:KnownProxies'.");
            Assert.That(fullExceptionText, Does.Contain($"'{invalidIp}'"),
                $"Exception message must explicitly include the invalid proxy value '{invalidIp}' enclosed in single quotes.");
        });
    }

    [TestCase("not-an-ip")]
    [TestCase("")]
    [TestCase("10.0.0")]
    [TestCase("010.0.0.1")]
    public void Startup_WhenKnownProxyIsInvalidIpAndDatabaseIsUnreachable_StopsAtConfigurationValidationBeforeMigration(string invalidIp)
    {
        using var factory = new CustomWebApplicationFactory();
        using var customFactory = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ForwardedHeaders:KnownProxies:0", invalidIp);
            builder.UseSetting("ConnectionStrings:DefaultConnection", _unreachableDatabaseConnectionString);
        });

        var ex = Assert.Catch<Exception>(() =>
        {
            using var client = customFactory.CreateClient();
        }, $"Startup must fail fast when proxy IP has invalid value '{invalidIp}' before database migration.");

        Assert.That(ex, Is.Not.Null);
        var fullExceptionText = ex.ToString();
        Assert.Multiple(() =>
        {
            Assert.That(fullExceptionText, Does.Contain("ForwardedHeaders:KnownProxies"),
                "Exception message must explicitly name 'ForwardedHeaders:KnownProxies'.");
            Assert.That(fullExceptionText, Does.Contain($"'{invalidIp}'"),
                $"Exception message must explicitly include the invalid proxy value '{invalidIp}' enclosed in single quotes.");
        });
    }

    [Test]
    public void Startup_WhenKnownProxiesIsConfiguredAsScalar_StopsStartupAndMessageSuggestsListSyntax()
    {
        using var factory = new CustomWebApplicationFactory();
        using var customFactory = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ForwardedHeaders:KnownProxies", "10.0.0.5");
        });

        var ex = Assert.Catch<Exception>(() =>
        {
            using var client = customFactory.CreateClient();
        }, "Startup must fail when ForwardedHeaders:KnownProxies is configured as a scalar instead of a list.");

        Assert.That(ex, Is.Not.Null);
        var fullExceptionText = ex.ToString();
        Assert.Multiple(() =>
        {
            Assert.That(fullExceptionText, Does.Contain("ForwardedHeaders:KnownProxies"),
                "Exception message must explicitly name 'ForwardedHeaders:KnownProxies'.");
            Assert.That(fullExceptionText, Does.Contain("ForwardedHeaders__KnownProxies__0"),
                "Exception message must suggest list syntax using 'ForwardedHeaders__KnownProxies__0'.");
        });
    }

    [Test]
    public void Startup_WhenKnownProxiesIsConfiguredAsScalarAndDatabaseIsUnreachable_StopsAtConfigurationValidationBeforeMigration()
    {
        using var factory = new CustomWebApplicationFactory();
        using var customFactory = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ForwardedHeaders:KnownProxies", "10.0.0.5");
            builder.UseSetting("ConnectionStrings:DefaultConnection", _unreachableDatabaseConnectionString);
        });

        var ex = Assert.Catch<Exception>(() =>
        {
            using var client = customFactory.CreateClient();
        }, "Startup must fail fast when ForwardedHeaders:KnownProxies is configured as a scalar before database migration.");

        Assert.That(ex, Is.Not.Null);
        var fullExceptionText = ex.ToString();
        Assert.Multiple(() =>
        {
            Assert.That(fullExceptionText, Does.Contain("ForwardedHeaders:KnownProxies"),
                "Exception message must explicitly name 'ForwardedHeaders:KnownProxies'.");
            Assert.That(fullExceptionText, Does.Contain("ForwardedHeaders__KnownProxies__0"),
                "Exception message must suggest list syntax using 'ForwardedHeaders__KnownProxies__0'.");
        });
    }

    [Test]
    public void Startup_WhenKnownProxiesAreValidIps_StartsSuccessfully()
    {
        using var factory = new CustomWebApplicationFactory();
        using var customFactory = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ForwardedHeaders:KnownProxies:0", "127.0.0.1");
            builder.UseSetting("ForwardedHeaders:KnownProxies:1", "10.0.0.1");
            builder.UseSetting("ForwardedHeaders:KnownProxies:2", "::1");
        });

        Assert.DoesNotThrow(() =>
        {
            using var client = customFactory.CreateClient();
            Assert.That(client, Is.Not.Null);
        }, "Host startup must succeed when KnownProxies are valid IPv4 and IPv6 addresses.");
    }
}
