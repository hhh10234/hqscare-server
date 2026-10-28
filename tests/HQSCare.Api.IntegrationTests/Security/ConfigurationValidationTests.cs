using System.Security.Cryptography;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Validation;
using HQSCare.Infrastructure.Authentication;
using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Security;
using HQSCare.Infrastructure.Services;
using Microsoft.Extensions.Configuration;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Security;

[TestFixture]
public class ConfigurationValidationTests
{
    private readonly JwtOptionsValidator _jwtValidator = new();
    private readonly TokenOptionsValidator _tokenValidator = new();
    private readonly LockoutOptionsValidator _lockoutValidator = new();
    private readonly RequestLoggingOptionsValidator _requestLoggingValidator = new();
    private readonly SmtpOptionsValidator _smtpValidator = new();

    [Test]
    public void JwtOptionsValidator_WhenKeyIsMissing_FailsWithKeyRequired()
    {
        var options = new JwtOptions
        {
            Key = string.Empty,
            Issuer = "HQSCare",
            Audience = "HQSCareClient"
        };

        var result = _jwtValidator.Validate(null, options);

        Assert.Multiple(() =>
        {
            Assert.That(result.Failed, Is.True);
            Assert.That(result.FailureMessage, Does.Contain("Configuration 'Jwt:Key' is required."));
        });
    }

    [Test]
    public void JwtOptionsValidator_WhenKeyIsNotBase64_FailsWithBase64ErrorAndDoesNotLeakSecret()
    {
        const string invalidKey = "This is definitely not a base64 encoded string!!!";
        var options = new JwtOptions
        {
            Key = invalidKey,
            Issuer = "HQSCare",
            Audience = "HQSCareClient"
        };

        var result = _jwtValidator.Validate(null, options);

        Assert.Multiple(() =>
        {
            Assert.That(result.Failed, Is.True);
            Assert.That(result.FailureMessage, Does.Contain("Configuration 'Jwt:Key' must be a valid base64-encoded string."));
            Assert.That(result.FailureMessage, Does.Not.Contain(invalidKey), "Secret key value must never be logged or in exception message.");
        });
    }

    [Test]
    public void JwtOptionsValidator_WhenKeyIsShorterThan32Bytes_FailsWithLengthErrorAndDoesNotLeakSecret()
    {
        var shortKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(16));
        var options = new JwtOptions
        {
            Key = shortKey,
            Issuer = "HQSCare",
            Audience = "HQSCareClient"
        };

        var result = _jwtValidator.Validate(null, options);

        Assert.Multiple(() =>
        {
            Assert.That(result.Failed, Is.True);
            Assert.That(result.FailureMessage, Does.Contain("Configuration 'Jwt:Key' must decode to at least 256 bits (32 bytes)."));
            Assert.That(result.FailureMessage, Does.Not.Contain(shortKey), "Secret key value must never be logged or in exception message.");
        });
    }

    [Test]
    public void JwtOptionsValidator_WhenIssuerIsMissing_FailsWithIssuerRequired()
    {
        var options = new JwtOptions
        {
            Key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
            Issuer = string.Empty,
            Audience = "HQSCareClient"
        };

        var result = _jwtValidator.Validate(null, options);

        Assert.Multiple(() =>
        {
            Assert.That(result.Failed, Is.True);
            Assert.That(result.FailureMessage, Does.Contain("Jwt:Issuer"));
        });
    }

    [Test]
    public void JwtOptionsValidator_WhenAudienceIsMissing_FailsWithAudienceRequired()
    {
        var options = new JwtOptions
        {
            Key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
            Issuer = "HQSCare",
            Audience = string.Empty
        };

        var result = _jwtValidator.Validate(null, options);

        Assert.Multiple(() =>
        {
            Assert.That(result.Failed, Is.True);
            Assert.That(result.FailureMessage, Does.Contain("Jwt:Audience"));
        });
    }

    [Test]
    public void JwtOptionsValidator_WhenConfigurationIsValid_Succeeds()
    {
        var validKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var options = new JwtOptions
        {
            Key = validKey,
            Issuer = "HQSCare",
            Audience = "HQSCareClient"
        };

        var result = _jwtValidator.Validate(null, options);

        Assert.That(result.Succeeded, Is.True);
    }

    [TestCase("")]
    [TestCase("   ")]
    [TestCase(null)]
    public void DatabaseConfigurationValidator_WhenDefaultConnectionMissing_ThrowsExceptionNamingKey(string? connectionString)
    {
        var inMemorySettings = new Dictionary<string, string?>();
        if (connectionString is not null)
        {
            inMemorySettings["ConnectionStrings:DefaultConnection"] = connectionString;
        }

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(inMemorySettings)
            .Build();

        var ex = Assert.Throws<InvalidOperationException>(
            () => DatabaseConfigurationValidator.ValidateDefaultConnection(configuration));

        Assert.Multiple(() =>
        {
            Assert.That(ex, Is.Not.Null);
            Assert.That(ex!.Message, Does.Contain("ConnectionStrings:DefaultConnection"));
        });
    }

    [Test]
    public void DatabaseConfigurationValidator_WhenDefaultConnectionPresent_ReturnsConnectionString()
    {
        const string expectedConnection = "Server=localhost;Database=HQSCareDb;";
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = expectedConnection
            })
            .Build();

        var actualConnection = DatabaseConfigurationValidator.ValidateDefaultConnection(configuration);

        Assert.That(actualConnection, Is.EqualTo(expectedConnection));
    }

    [TestCase(0)]
    [TestCase(-1)]
    [TestCase(61)]
    public void TokenOptionsValidator_WhenAccessTokenMinutesInvalid_FailsNamingKey(int minutes)
    {
        var options = new TokenOptions { AccessTokenMinutes = minutes, RefreshTokenDays = 7 };
        var result = _tokenValidator.Validate(null, options);

        Assert.Multiple(() =>
        {
            Assert.That(result.Failed, Is.True);
            Assert.That(result.FailureMessage, Does.Contain("Auth:Tokens:AccessTokenMinutes"));
        });
    }

    [TestCase(0)]
    [TestCase(-1)]
    [TestCase(31)]
    public void TokenOptionsValidator_WhenRefreshTokenDaysInvalid_FailsNamingKey(int days)
    {
        var options = new TokenOptions { AccessTokenMinutes = 15, RefreshTokenDays = days };
        var result = _tokenValidator.Validate(null, options);

        Assert.Multiple(() =>
        {
            Assert.That(result.Failed, Is.True);
            Assert.That(result.FailureMessage, Does.Contain("Auth:Tokens:RefreshTokenDays"));
        });
    }

    [Test]
    public void TokenOptionsValidator_WhenOptionsValid_Succeeds()
    {
        var options = new TokenOptions { AccessTokenMinutes = 15, RefreshTokenDays = 7 };
        var result = _tokenValidator.Validate(null, options);

        Assert.That(result.Succeeded, Is.True);
    }

    [TestCase(0)]
    [TestCase(-1)]
    public void LockoutOptionsValidator_WhenMaxFailedAttemptsInvalid_FailsNamingKey(int attempts)
    {
        var options = new LockoutOptions { MaxFailedAttempts = attempts, FailureWindowMinutes = 15, LockoutMinutes = 15 };
        var result = _lockoutValidator.Validate(null, options);

        Assert.Multiple(() =>
        {
            Assert.That(result.Failed, Is.True);
            Assert.That(result.FailureMessage, Does.Contain("Security:Lockout:MaxFailedAttempts"));
        });
    }

    [TestCase(0)]
    [TestCase(-1)]
    public void LockoutOptionsValidator_WhenFailureWindowMinutesInvalid_FailsNamingKey(int window)
    {
        var options = new LockoutOptions { MaxFailedAttempts = 5, FailureWindowMinutes = window, LockoutMinutes = 15 };
        var result = _lockoutValidator.Validate(null, options);

        Assert.Multiple(() =>
        {
            Assert.That(result.Failed, Is.True);
            Assert.That(result.FailureMessage, Does.Contain("Security:Lockout:FailureWindowMinutes"));
        });
    }

    [TestCase(0)]
    [TestCase(-1)]
    public void LockoutOptionsValidator_WhenLockoutMinutesInvalid_FailsNamingKey(int lockout)
    {
        var options = new LockoutOptions { MaxFailedAttempts = 5, FailureWindowMinutes = 15, LockoutMinutes = lockout };
        var result = _lockoutValidator.Validate(null, options);

        Assert.Multiple(() =>
        {
            Assert.That(result.Failed, Is.True);
            Assert.That(result.FailureMessage, Does.Contain("Security:Lockout:LockoutMinutes"));
        });
    }

    [Test]
    public void LockoutOptionsValidator_WhenOptionsValid_Succeeds()
    {
        var options = new LockoutOptions { MaxFailedAttempts = 5, FailureWindowMinutes = 15, LockoutMinutes = 15 };
        var result = _lockoutValidator.Validate(null, options);

        Assert.That(result.Succeeded, Is.True);
    }

    [TestCase(0)]
    [TestCase(-1)]
    public void RequestLoggingOptionsValidator_WhenSlowRequestThresholdInvalid_FailsNamingKey(int threshold)
    {
        var options = new RequestLoggingOptions { SlowRequestThresholdMilliseconds = threshold };
        var result = _requestLoggingValidator.Validate(null, options);

        Assert.Multiple(() =>
        {
            Assert.That(result.Failed, Is.True);
            Assert.That(result.FailureMessage, Does.Contain("RequestLogging:SlowRequestThresholdMilliseconds"));
        });
    }

    [Test]
    public void RequestLoggingOptionsValidator_WhenOptionsValid_Succeeds()
    {
        var options = new RequestLoggingOptions { SlowRequestThresholdMilliseconds = 500 };
        var result = _requestLoggingValidator.Validate(null, options);

        Assert.That(result.Succeeded, Is.True);
    }

    [TestCase("")]
    [TestCase(" ")]
    [TestCase(null)]
    public void SmtpOptionsValidator_WhenHostMissing_FailsNamingKey(string? host)
    {
        var options = new SmtpOptions { Host = host!, Port = 25, SenderEmail = "noreply@hqscare.com" };
        var result = _smtpValidator.Validate(null, options);

        Assert.Multiple(() =>
        {
            Assert.That(result.Failed, Is.True);
            Assert.That(result.FailureMessage, Does.Contain("Smtp:Host"));
        });
    }

    [TestCase(0)]
    [TestCase(-1)]
    [TestCase(70000)]
    public void SmtpOptionsValidator_WhenPortInvalid_FailsNamingKey(int port)
    {
        var options = new SmtpOptions { Host = "localhost", Port = port, SenderEmail = "noreply@hqscare.com" };
        var result = _smtpValidator.Validate(null, options);

        Assert.Multiple(() =>
        {
            Assert.That(result.Failed, Is.True);
            Assert.That(result.FailureMessage, Does.Contain("Smtp:Port"));
        });
    }

    [TestCase("")]
    [TestCase(" ")]
    [TestCase(null)]
    public void SmtpOptionsValidator_WhenSenderEmailMissing_FailsNamingKey(string? senderEmail)
    {
        var options = new SmtpOptions { Host = "localhost", Port = 25, SenderEmail = senderEmail! };
        var result = _smtpValidator.Validate(null, options);

        Assert.Multiple(() =>
        {
            Assert.That(result.Failed, Is.True);
            Assert.That(result.FailureMessage, Does.Contain("Smtp:SenderEmail"));
        });
    }

    [Test]
    public void SmtpOptionsValidator_WhenOptionsValid_Succeeds()
    {
        var options = new SmtpOptions { Host = "localhost", Port = 25, SenderEmail = "noreply@hqscare.com" };
        var result = _smtpValidator.Validate(null, options);

        Assert.That(result.Succeeded, Is.True);
    }
}
