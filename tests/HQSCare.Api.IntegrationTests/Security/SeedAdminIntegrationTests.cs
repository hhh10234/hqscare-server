using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Security;
using HQSCare.Application.Features.Auth.Contracts;
using HQSCare.Application.Features.Users.Contracts;
using HQSCare.Domain.Constants;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Security;

[TestFixture]
public class SeedAdminIntegrationTests
{
    private static readonly JsonSerializerOptions _jsonOptions = TestJsonOptions.CaseInsensitive;

    private const string _brokenDatabaseConnectionString =
        "Server=localhost;Database=HQSCareDb_NeverCreated_IntegrationTests;Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True;Connect Timeout=2";

    private CustomWebApplicationFactory _factory = null!;
    private HttpClient _client = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        _factory = new CustomWebApplicationFactory();
        _client = _factory.CreateClient();
    }

    [OneTimeTearDown]
    public void OneTimeTearDown()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    #region Initialiser Unit Tests With Broken DbContext (Order Independence & Pre-DB Verification)

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public async Task SeedAsync_WhenEmailMissing_SkipsSeedAndLogsWarningWithoutTouchingDatabase(string? missingEmail)
    {
        // Arrange: DbContext pointing to non-existent database; if touched, it would throw SqlException
        var dbOptions = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(_brokenDatabaseConnectionString, o => o.UseNetTopologySuite())
            .Options;
        await using var brokenContext = new ApplicationDbContext(dbOptions);

        var testLogger = new TestLogger<ApplicationDbContextInitialiser>();
        var options = Options.Create(new SeedAdminOptions
        {
            Email = missingEmail,
            Password = "ValidPassword@123"
        });

        var initialiser = new ApplicationDbContextInitialiser(
            brokenContext,
            new DummyPasswordHasher(),
            options,
            testLogger);

        // Act & Assert: Does not throw SqlException; skips seed gracefully
        Assert.DoesNotThrowAsync(async () => await initialiser.SeedAsync());

        Assert.That(
            testLogger.Logs.Any(l => l.Level == LogLevel.Warning && l.Message.Contains("Admin seed skipped")),
            Is.True,
            "A warning must be logged when SeedAdmin:Email is missing.");
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public async Task SeedAsync_WhenPasswordMissing_SkipsSeedAndLogsWarningWithoutTouchingDatabase(string? missingPassword)
    {
        // Arrange: DbContext pointing to non-existent database; if touched, it would throw SqlException
        var dbOptions = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(_brokenDatabaseConnectionString, o => o.UseNetTopologySuite())
            .Options;
        await using var brokenContext = new ApplicationDbContext(dbOptions);

        var testLogger = new TestLogger<ApplicationDbContextInitialiser>();
        var options = Options.Create(new SeedAdminOptions
        {
            Email = "admin@example.com",
            Password = missingPassword
        });

        var initialiser = new ApplicationDbContextInitialiser(
            brokenContext,
            new DummyPasswordHasher(),
            options,
            testLogger);

        // Act & Assert: Does not throw SqlException; skips seed gracefully
        Assert.DoesNotThrowAsync(async () => await initialiser.SeedAsync());

        Assert.That(
            testLogger.Logs.Any(l => l.Level == LogLevel.Warning && l.Message.Contains("Admin seed skipped")),
            Is.True,
            "A warning must be logged when SeedAdmin:Password is missing.");
    }

    [Test]
    public async Task SeedAsync_WhenEmailMissingButPasswordProvided_LogsWarningAndDoesNotContainPasswordInLogs()
    {
        // Arrange
        const string validSecretPassword = "SuperSecretPassword@123!";
        var dbOptions = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(_brokenDatabaseConnectionString, o => o.UseNetTopologySuite())
            .Options;
        await using var brokenContext = new ApplicationDbContext(dbOptions);

        var testLogger = new TestLogger<ApplicationDbContextInitialiser>();
        var options = Options.Create(new SeedAdminOptions
        {
            Email = string.Empty,
            Password = validSecretPassword
        });

        var initialiser = new ApplicationDbContextInitialiser(
            brokenContext,
            new DummyPasswordHasher(),
            options,
            testLogger);

        // Act
        await initialiser.SeedAsync();

        // Assert: Warning is logged, but secret password is never included in any log message
        Assert.Multiple(() =>
        {
            Assert.That(testLogger.Logs.Any(l => l.Level == LogLevel.Warning && l.Message.Contains("Admin seed skipped")), Is.True);
            Assert.That(testLogger.Logs.Any(l => l.Message.Contains(validSecretPassword)), Is.False);
        });
    }

    [TestCase("short1!")] // < 8 characters
    [TestCase("nodigitsallowed!")] // missing digit
    [TestCase("NOLOWERCASE123!")] // missing lowercase
    [TestCase("nouppercase123!")] // missing uppercase
    [TestCase("NoSpecialChar123")] // missing special character
    public void SeedAsync_WhenPasswordWeak_ThrowsInvalidOperationExceptionBeforeTouchingDatabase(string weakPassword)
    {
        // Arrange: DbContext pointing to non-existent database; if touched, it would throw SqlException
        var dbOptions = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(_brokenDatabaseConnectionString, o => o.UseNetTopologySuite())
            .Options;
        using var brokenContext = new ApplicationDbContext(dbOptions);

        var testLogger = new TestLogger<ApplicationDbContextInitialiser>();
        var options = Options.Create(new SeedAdminOptions
        {
            Email = "admin@example.com",
            Password = weakPassword
        });

        var initialiser = new ApplicationDbContextInitialiser(
            brokenContext,
            new DummyPasswordHasher(),
            options,
            testLogger);

        // Act & Assert: Throws InvalidOperationException; the exception message asserting SeedAdmin:Password and policy details (rather than EF Core connection failure) proves validation precedes DB access
        var ex = Assert.ThrowsAsync<InvalidOperationException>(async () => await initialiser.SeedAsync());

        Assert.Multiple(() =>
        {
            Assert.That(ex, Is.Not.Null);
            Assert.That(ex!.Message, Does.Contain("SeedAdmin:Password"));
            Assert.That(ex.Message, Does.Contain("does not meet registration password policy"));
            Assert.That(ex.Message, Does.Not.Contain(weakPassword), "Exception message must NEVER contain the password value.");
        });
    }

    [Test]
    public void SeedAsync_WhenEmailMissingAndPasswordWeak_ThrowsInvalidOperationExceptionBeforeTouchingDatabase()
    {
        // Arrange: DbContext pointing to non-existent database; weak password provided without email
        const string weakPassword = "weak_no_digit!";
        var dbOptions = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(_brokenDatabaseConnectionString, o => o.UseNetTopologySuite())
            .Options;
        using var brokenContext = new ApplicationDbContext(dbOptions);

        var testLogger = new TestLogger<ApplicationDbContextInitialiser>();
        var options = Options.Create(new SeedAdminOptions
        {
            Email = string.Empty,
            Password = weakPassword
        });

        var initialiser = new ApplicationDbContextInitialiser(
            brokenContext,
            new DummyPasswordHasher(),
            options,
            testLogger);

        // Act & Assert: Password policy is validated first and throws, even when Email is missing
        var ex = Assert.ThrowsAsync<InvalidOperationException>(async () => await initialiser.SeedAsync());

        Assert.Multiple(() =>
        {
            Assert.That(ex, Is.Not.Null);
            Assert.That(ex!.Message, Does.Contain("SeedAdmin:Password"));
            Assert.That(ex.Message, Does.Contain("does not meet registration password policy"));
            Assert.That(ex.Message, Does.Not.Contain(weakPassword), "Exception message must NEVER contain the password value.");
        });
    }

    [Test]
    public async Task SeedAsync_WhenAdminSeededSuccessfully_LogsMaskedEmailAndDoesNotContainRawEmail()
    {
        // Arrange: Use safe integration database inside an isolated transaction
        var connStr = CustomWebApplicationFactory.GetIntegrationConnectionString();
        CustomWebApplicationFactory.AssertSafeIntegrationTestDatabase(connStr);

        var dbOptions = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(connStr, o => o.UseNetTopologySuite())
            .Options;

        await using var context = new ApplicationDbContext(dbOptions);
        await using var transaction = await context.Database.BeginTransactionAsync();
        try
        {
            // Temporarily update any existing admin roles in transaction so hasAdmin evaluates to false
            await context.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE Users SET Role = 'TempNonAdmin' WHERE Role = {Roles.CooperativeRepresentative}");

            var testLogger = new TestLogger<ApplicationDbContextInitialiser>();
            const string rawEmail = "admin_seed_test@example.com";
            var options = Options.Create(new SeedAdminOptions
            {
                Email = rawEmail,
                Password = "ValidAdminPassword@123!"
            });

            var initialiser = new ApplicationDbContextInitialiser(
                context,
                new DummyPasswordHasher(),
                options,
                testLogger);

            // Act
            await initialiser.SeedAsync();

            // Assert
            var successLog = testLogger.Logs.FirstOrDefault(l =>
                l.Level == LogLevel.Information && l.Message.Contains("Default Admin account seeded successfully"));

            Assert.Multiple(() =>
            {
                Assert.That(successLog.Message, Is.Not.Null, "Success log must be emitted when admin is seeded.");
                Assert.That(successLog.Message, Does.Contain("adm***@example.com"), "Log must contain masked email.");
                Assert.That(successLog.Message, Does.Not.Contain(rawEmail), "Log must NEVER contain raw email.");
            });
        }
        finally
        {
            await transaction.RollbackAsync();
        }
    }

    [Test]
    public void InitialiseAsync_WhenMigrationFails_ThrowsWrappedExceptionWithoutLoggingError()
    {
        // Arrange: Port 1 has no SQL Server, fails fast without touching localhost DB
        const string unreachableServerConnectionString =
            "Server=127.0.0.1,1;Database=x;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=2";

        var dbOptions = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(unreachableServerConnectionString, o => o.UseNetTopologySuite())
            .Options;
        using var context = new ApplicationDbContext(dbOptions);

        var testLogger = new TestLogger<ApplicationDbContextInitialiser>();
        var options = Options.Create(new SeedAdminOptions
        {
            Email = "admin@example.com",
            Password = "ValidPassword@123!"
        });

        var initialiser = new ApplicationDbContextInitialiser(
            context,
            new DummyPasswordHasher(),
            options,
            testLogger);

        // Act & Assert: Throws InvalidOperationException wrapping the root cause, with NO Error log
        var ex = Assert.ThrowsAsync<InvalidOperationException>(async () => await initialiser.InitialiseAsync());

        Assert.Multiple(() =>
        {
            Assert.That(ex, Is.Not.Null);
            Assert.That(ex!.Message, Is.EqualTo("An error occurred while applying database migrations."));
            Assert.That(ex.InnerException, Is.Not.Null, "Root cause must be preserved as InnerException.");
            Assert.That(testLogger.Logs.Any(l => l.Level == LogLevel.Error), Is.False, "Initialiser must not log Error level to prevent duplicate logging.");
        });
    }

    [Test]
    public void SeedAsync_WhenDatabaseFails_ThrowsWrappedExceptionWithoutLoggingError()
    {
        // Arrange: DbContext pointing to non-existent database; AnyAsync will fail without creating DB
        var dbOptions = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(_brokenDatabaseConnectionString, o => o.UseNetTopologySuite())
            .Options;
        using var context = new ApplicationDbContext(dbOptions);

        var testLogger = new TestLogger<ApplicationDbContextInitialiser>();
        var options = Options.Create(new SeedAdminOptions
        {
            Email = "admin@example.com",
            Password = "ValidPassword@123!"
        });

        var initialiser = new ApplicationDbContextInitialiser(
            context,
            new DummyPasswordHasher(),
            options,
            testLogger);

        // Act & Assert: Throws InvalidOperationException wrapping the root cause, with NO Error log
        var ex = Assert.ThrowsAsync<InvalidOperationException>(async () => await initialiser.SeedAsync());

        Assert.Multiple(() =>
        {
            Assert.That(ex, Is.Not.Null);
            Assert.That(ex!.Message, Is.EqualTo("An error occurred while seeding the database."));
            Assert.That(ex.InnerException, Is.Not.Null, "Root cause must be preserved as InnerException.");
            Assert.That(testLogger.Logs.Any(l => l.Level == LogLevel.Error), Is.False, "Initialiser must not log Error level to prevent duplicate logging.");
        });
    }

    #endregion

    #region WebApplicationFactory Host Tests

    [Test]
    public async Task Host_WithValidSeedAdminConfig_StartsSuccessfullyAndCanLoginAsAdmin()
    {
        // Arrange: Login request using test credentials configured on the factory
        var loginRequest = new
        {
            Identifier = _factory.SeedAdminUsername,
            Password = _factory.SeedAdminPassword
        };

        // Act
        var loginResponse = await _client.PostAsJsonAsync("/api/auth/login", loginRequest);
        var authData = await loginResponse.Content.ReadFromJsonAsync<AuthResponse>(_jsonOptions);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(loginResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(authData, Is.Not.Null);
            Assert.That(authData!.Role, Is.EqualTo(Roles.CooperativeRepresentative));
        });

        // Act: Verify account profile
        using var profileRequest = new HttpRequestMessage(HttpMethod.Get, "/api/account/me");
        profileRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", authData!.AccessToken);
        var profileResponse = await _client.SendAsync(profileRequest);
        var profile = await profileResponse.Content.ReadFromJsonAsync<UserProfileResponse>(_jsonOptions);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(profileResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(profile, Is.Not.Null);
            Assert.That(profile!.Email, Is.EqualTo(_factory.SeedAdminEmail));
            Assert.That(profile.Role, Is.EqualTo(Roles.CooperativeRepresentative));
        });
    }

    [Test]
    public void Host_WithEmptySeedAdminConfig_StartsSuccessfullyAndOptionsAreEmpty()
    {
        // Arrange: Factory explicitly setting empty credentials (must NOT fallback to appsettings.Development.json)
        using var emptyFactory = new CustomWebApplicationFactory(seedAdminEmail: string.Empty, seedAdminPassword: string.Empty);

        // Act
        using var emptyClient = emptyFactory.CreateClient();
        var options = emptyFactory.Services.GetRequiredService<IOptions<SeedAdminOptions>>().Value;

        // Assert: Options are genuinely empty and host started without errors
        Assert.Multiple(() =>
        {
            Assert.That(string.IsNullOrWhiteSpace(options.Email), Is.True);
            Assert.That(string.IsNullOrWhiteSpace(options.Password), Is.True);
            Assert.That(emptyClient, Is.Not.Null);
        });
    }

    [Test]
#if NAME_KEY_DROP || NAME_KEY_ENFORCE
    public async Task Host_WithUnusedSeedAdminOptions_StartsWithoutSeedingAgainstReleasedSchema()
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        var username = $"unused_{Guid.NewGuid():N}";
        var email = $"{username}@example.com";
        using var host = new CustomWebApplicationFactory(seedAdminUsername: username, seedAdminEmail: email,
            seedAdminPassword: "weak_password_no_digits!");
        using var client = host.CreateClient();
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await db.Users.AnyAsync(user => user.Username == username || user.Email == email, ct), Is.False);
        Assert.That(await db.Users.AnyAsync(user => user.Email == _factory.SeedAdminEmail && user.Role == Roles.CooperativeRepresentative, ct), Is.True);
    }
#else
    public void Host_WithWeakPassword_FailsStartupWhereasValidPasswordSucceeds()
    {
        // Arrange 1: Factory with weak password
        using var weakFactory = new CustomWebApplicationFactory(seedAdminPassword: "weak_password_no_digits!");

        // Act & Assert 1: Host fails to start
        Assert.Catch<Exception>(() =>
        {
            using var client = weakFactory.CreateClient();
        }, "Host startup must fail when SeedAdmin:Password does not satisfy password policy.");

        // Arrange 2 (Đối chứng): Same configuration with default valid test admin password
        using var validFactory = new CustomWebApplicationFactory(seedAdminPassword: CustomWebApplicationFactory.DefaultTestAdminPassword);

        // Act & Assert 2: Host starts up successfully
        Assert.DoesNotThrow(() =>
        {
            using var validClient = validFactory.CreateClient();
            Assert.That(validClient, Is.Not.Null);
        }, "Host startup must succeed when SeedAdmin:Password satisfies password policy.");
    }
#endif

    #endregion

    private sealed class DummyPasswordHasher : IPasswordHasher
    {
        public string HashPassword(string password) => $"hash_{password}";
        public PasswordCheckResult VerifyHashedPassword(string hashedPassword, string providedPassword) => PasswordCheckResult.Success;
    }

    private sealed class TestLogger<T> : ILogger<T>
    {
        public List<(LogLevel Level, string Message)> Logs { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            Logs.Add((logLevel, formatter(state, exception)));
        }
    }
}
