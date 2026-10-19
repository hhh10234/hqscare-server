using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Security;

[TestFixture]
public class LockoutMessageIntegrationTests
{
    [Test]
    public async Task AccountLockedTemporarily_WithCustomLockoutMinutes_UsesConfiguredMinutesInMessageOnBothBranches()
    {
        // Arrange: Factory with custom LockoutMinutes = 2
        using var factory = new CustomWebApplicationFactory();
        using var customFactory = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Security:Lockout:MaxFailedAttempts", "5");
            builder.UseSetting("Security:Lockout:LockoutMinutes", "2");
        });

        using var client = customFactory.CreateClient();

        var email = $"lockout_msg_{Guid.NewGuid():N}@hqscare.com";
        const string correctPassword = "CorrectPassword@123!";
        const string wrongPassword = "WrongPassword@123!";

        // Register user
        var regRes = await client.PostAsJsonAsync("/api/auth/register", new
        {
            Email = email,
            Password = correctPassword,
            FullName = "Lockout Message Test User"
        });
        Assert.That(regRes.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        // Act 1: 4 failed attempts -> 401
        for (var i = 1; i <= 4; i++)
        {
            var failRes = await client.PostAsJsonAsync("/api/auth/login", new { Email = email, Password = wrongPassword });
            Assert.That(failRes.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        }

        // Act 2: Branch 1 - 5th failed attempt hits the threshold -> 403 User.AccountLockedTemporarily
        var thresholdRes = await client.PostAsJsonAsync("/api/auth/login", new { Email = email, Password = wrongPassword });
        Assert.That(thresholdRes.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));

        var thresholdDoc = await thresholdRes.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.That(thresholdDoc, Is.Not.Null);
        var thresholdErrorCode = thresholdDoc!.RootElement.GetProperty("errorCode").GetString();
        var thresholdTitle = thresholdDoc.RootElement.GetProperty("title").GetString();

        // Act 3: Branch 2 - 6th attempt while already locked -> 403 User.AccountLockedTemporarily
        var alreadyLockedRes = await client.PostAsJsonAsync("/api/auth/login", new { Email = email, Password = correctPassword });
        Assert.That(alreadyLockedRes.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));

        var alreadyLockedDoc = await alreadyLockedRes.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.That(alreadyLockedDoc, Is.Not.Null);
        var alreadyLockedErrorCode = alreadyLockedDoc!.RootElement.GetProperty("errorCode").GetString();
        var alreadyLockedTitle = alreadyLockedDoc.RootElement.GetProperty("title").GetString();

        // Assert: Both branches must use the configured "2 minutes" in title message
        Assert.Multiple(() =>
        {
            Assert.That(thresholdErrorCode, Is.EqualTo("User.AccountLockedTemporarily"));
            Assert.That(thresholdTitle, Does.Contain("2 minutes"),
                "Branch 1 (threshold hit) must include configured lockout minutes in title message.");
            Assert.That(thresholdTitle, Is.EqualTo("Account is temporarily locked due to too many failed login attempts. Please try again after 2 minutes."));

            Assert.That(alreadyLockedErrorCode, Is.EqualTo("User.AccountLockedTemporarily"));
            Assert.That(alreadyLockedTitle, Does.Contain("2 minutes"),
                "Branch 2 (already locked) must include configured lockout minutes in title message.");
            Assert.That(alreadyLockedTitle, Is.EqualTo("Account is temporarily locked due to too many failed login attempts. Please try again after 2 minutes."));
        });
    }

    [Test]
    public async Task AccountLockedTemporarily_WithDefaultLockoutMinutes_UsesDefault15MinutesInMessage()
    {
        // Arrange: Factory with default settings (15 minutes)
        using var factory = new CustomWebApplicationFactory();
        using var client = factory.CreateClient();

        var email = $"lockout_default_{Guid.NewGuid():N}@hqscare.com";
        const string correctPassword = "CorrectPassword@123!";
        const string wrongPassword = "WrongPassword@123!";

        var regRes = await client.PostAsJsonAsync("/api/auth/register", new
        {
            Email = email,
            Password = correctPassword,
            FullName = "Default Lockout Test User"
        });
        Assert.That(regRes.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        // 4 failed attempts
        for (var i = 1; i <= 4; i++)
        {
            var failRes = await client.PostAsJsonAsync("/api/auth/login", new { Email = email, Password = wrongPassword });
            Assert.That(failRes.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        }

        // 5th failed attempt hits threshold
        var thresholdRes = await client.PostAsJsonAsync("/api/auth/login", new { Email = email, Password = wrongPassword });
        Assert.That(thresholdRes.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));

        var thresholdDoc = await thresholdRes.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.That(thresholdDoc, Is.Not.Null);
        var title = thresholdDoc!.RootElement.GetProperty("title").GetString();

        Assert.That(title, Does.Contain("15 minutes"), "Default configuration must result in '15 minutes' in title message.");
    }
}
