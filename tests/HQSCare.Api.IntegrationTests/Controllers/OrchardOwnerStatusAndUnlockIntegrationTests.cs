using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class OrchardOwnerStatusAndUnlockIntegrationTests
{
    private CustomWebApplicationFactory _factory = null!;
    private HttpClient _client = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        _factory = new CustomWebApplicationFactory();
    }

    [SetUp]
    public void SetUp()
    {
        _client = _factory.CreateClient();
    }

    [TearDown]
    public void TearDown()
    {
        _client.Dispose();
    }

    [OneTimeTearDown]
    public void OneTimeTearDown()
    {
        _factory.Dispose();
    }

    private async Task<(User User, string Password)> SeedOrchardOwnerUserAsync(bool isActive = true)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();

        var suffix = Guid.NewGuid().ToString("N")[..8];
        const string password = "StrongPassword123!";
        var user = User.Create(
            $"owner_{suffix}",
            $"owner_{suffix}@hqscare.com",
            hasher.HashPassword(password),
            $"Owner {suffix}",
            "0912345678",
            Roles.OrchardOwner);

        if (!isActive)
        {
            user.Deactivate(DateTimeOffset.UtcNow);
        }

        db.Users.Add(user);
        await db.SaveChangesAsync();

        return (user, password);
    }

    [Test]
    public async Task ToggleStatus_WhenDeactivated_RevokesToken_AndDisallowsLoginWithAccountLocked()
    {
        // Arrange
        var (userId, username, email, password, auth) = await _client.RegisterAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var adminToken = await _client.GetAdminTokenAsync(_factory);

        // Verify active token works on /api/account/me
        using var activeTokenRequest = new HttpRequestMessage(HttpMethod.Get, "/api/account/me");
        activeTokenRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        var activeTokenResponse = await _client.SendAsync(activeTokenRequest);
        Assert.That(activeTokenResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // Get latest RowVersion from DB
        byte[] currentRowVersion;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var seededUser = await db.Users.AsNoTracking().FirstAsync(u => u.Id == userId);
            currentRowVersion = seededUser.RowVersion;
        }

        const string deactivationReason = "Temporary cooperative suspension due to audit";
        var togglePayload = new
        {
            IsActive = false,
            Reason = deactivationReason,
            RowVersion = currentRowVersion
        };

        // Act: Deactivate orchard owner
        using var deactRequest = new HttpRequestMessage(HttpMethod.Put, $"/api/orchard-owners/{userId}/status")
        {
            Content = JsonContent.Create(togglePayload)
        };
        deactRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var deactResponse = await _client.SendAsync(deactRequest);

        // Assert: 200 OK
        Assert.That(deactResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // Token Revocation: Existing access token immediately rejected with 401 Unauthorized
        using var revokedTokenRequest = new HttpRequestMessage(HttpMethod.Get, "/api/account/me");
        revokedTokenRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        var revokedTokenResponse = await _client.SendAsync(revokedTokenRequest);
        Assert.That(revokedTokenResponse.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        // Login check: Subsequent login attempt with valid credentials rejected with 403 User.AccountLocked
        var loginResponse = await _client.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = password });
        Assert.That(loginResponse.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        var loginDoc = await loginResponse.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.That(loginDoc, Is.Not.Null);
        Assert.That(loginDoc!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("User.AccountLocked"));

        // Audit check: ChangeHistory record written with Action "UpdateStatus" and Reason
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var updatedUser = await db.Users.AsNoTracking().FirstAsync(u => u.Id == userId);
            Assert.That(updatedUser.IsActive, Is.False);

            var audit = await db.ChangeHistories.AsNoTracking()
                .Where(ch => ch.EntityId == userId && ch.Action == "StatusChange")
                .OrderByDescending(ch => ch.ChangedAt)
                .FirstOrDefaultAsync();

            Assert.That(audit, Is.Not.Null);
            Assert.Multiple(() =>
            {
                Assert.That(audit!.EntityType, Is.EqualTo("User"));
                Assert.That(audit.Reason, Is.EqualTo(deactivationReason));
                Assert.That(audit.NewValues, Does.Contain("\"IsActive\":\"Inactive\""));
            });
        }
    }

    [Test]
    public async Task ToggleStatus_WhenReactivated_AllowsLogin()
    {
        // Arrange: Seed an inactive orchard owner
        var (user, password) = await SeedOrchardOwnerUserAsync(isActive: false);
        var adminToken = await _client.GetAdminTokenAsync(_factory);

        const string reactivationReason = "Audit passed and suspension lifted";
        var togglePayload = new
        {
            IsActive = true,
            Reason = reactivationReason,
            RowVersion = user.RowVersion
        };

        // Act: Reactivate orchard owner
        using var reactRequest = new HttpRequestMessage(HttpMethod.Put, $"/api/orchard-owners/{user.Id}/status")
        {
            Content = JsonContent.Create(togglePayload)
        };
        reactRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var reactResponse = await _client.SendAsync(reactRequest);

        // Assert: 200 OK
        Assert.That(reactResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // User can now log in successfully
        var loginResponse = await _client.PostAsJsonAsync("/api/auth/login", new { Identifier = user.Username, Password = password });
        Assert.That(loginResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // Verify DB state and audit
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var updatedUser = await db.Users.AsNoTracking().FirstAsync(u => u.Id == user.Id);
        Assert.That(updatedUser.IsActive, Is.True);

        var audit = await db.ChangeHistories.AsNoTracking()
            .Where(ch => ch.EntityId == user.Id && ch.Action == "StatusChange")
            .OrderByDescending(ch => ch.ChangedAt)
            .FirstOrDefaultAsync();

        Assert.That(audit, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(audit!.Reason, Is.EqualTo(reactivationReason));
            Assert.That(audit.NewValues, Does.Contain("\"IsActive\":\"Active\""));
        });
    }

    [TestCase("absent")]
    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public async Task ToggleStatus_WhenActivatingWithoutReason_Returns400WithoutChanges(string? reason)
    {
        var (user, _) = await SeedOrchardOwnerUserAsync(isActive: false);
        var adminToken = await _client.GetAdminTokenAsync(_factory);
        var rowVersion = Convert.ToBase64String(user.RowVersion);
        var body = reason == "absent"
            ? JsonSerializer.Serialize(new { isActive = true, rowVersion })
            : JsonSerializer.Serialize(new { isActive = true, reason, rowVersion });

        using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/orchard-owners/{user.Id}/status")
        {
            Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json")
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        using var response = await _client.SendAsync(request);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(problem.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ValidationFailed"));
        var errors = problem.RootElement.GetProperty("validationErrors").EnumerateArray();
        Assert.That(errors.Any(error => error.GetProperty("field").GetString() == "reason" &&
            error.GetProperty("code").GetString() == UserValidationCodes.ReasonRequired), Is.True);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var unchanged = await db.Users.AsNoTracking().FirstAsync(u => u.Id == user.Id);
        Assert.Multiple(() =>
        {
            Assert.That(unchanged.IsActive, Is.False);
            Assert.That(unchanged.RowVersion, Is.EqualTo(user.RowVersion));
        });
        Assert.That(await db.ChangeHistories.AnyAsync(h => h.EntityId == user.Id), Is.False);
    }

    [Test]
    public async Task ToggleStatus_WhenStaleRowVersion_Returns409Conflict_BeforeEvaluatingNoOp()
    {
        // Arrange: Seed active orchard owner
        var (user, _) = await SeedOrchardOwnerUserAsync(isActive: true);
        var adminToken = await _client.GetAdminTokenAsync(_factory);

        var staleRowVersion = new byte[] { 0, 0, 0, 0, 0, 0, 0, 1 };
        var togglePayload = new
        {
            IsActive = true, // Same as current (would be no-op if rowVersion was valid)
            Reason = "Attempt with stale row version",
            RowVersion = staleRowVersion
        };

        // Act
        using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/orchard-owners/{user.Id}/status")
        {
            Content = JsonContent.Create(togglePayload)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var response = await _client.SendAsync(request);

        // Assert: Stale-before-noop means ConcurrencyConflict (409) is returned, NOT 200 OK
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        var doc = await response.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.That(doc, Is.Not.Null);
        Assert.That(doc!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(CommonErrors.ConcurrencyConflict.Code));
    }

    [Test]
    public async Task ToggleStatus_WhenValidRowVersionAndNoOp_Returns409WithoutAudit()
    {
        // Arrange: Seed active orchard owner
        var (user, _) = await SeedOrchardOwnerUserAsync(isActive: true);
        var adminToken = await _client.GetAdminTokenAsync(_factory);

        var togglePayload = new
        {
            IsActive = true, // No change
            Reason = "No-op identical status toggle",
            RowVersion = user.RowVersion
        };

        // Act
        using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/orchard-owners/{user.Id}/status")
        {
            Content = JsonContent.Create(togglePayload)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var response = await _client.SendAsync(request);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        using var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.That(problem!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(UserErrors.StatusAlreadySet.Code));

        // Assert: NO audit record written for no-op
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var audit = await db.ChangeHistories.AsNoTracking()
            .FirstOrDefaultAsync(ch => ch.EntityId == user.Id && ch.Reason == "No-op identical status toggle");
        Assert.That(audit, Is.Null, "No-op request must not generate audit record.");
    }

    [Test]
    public async Task ToggleStatus_WhenValidationFails_Returns400BadRequest()
    {
        // Arrange
        var (user, _) = await SeedOrchardOwnerUserAsync(isActive: true);
        var adminToken = await _client.GetAdminTokenAsync(_factory);

        // Case 1: Missing reason
        var payloadMissingReason = new
        {
            IsActive = false,
            Reason = "   ",
            RowVersion = user.RowVersion
        };
        using var req1 = new HttpRequestMessage(HttpMethod.Put, $"/api/orchard-owners/{user.Id}/status")
        {
            Content = JsonContent.Create(payloadMissingReason)
        };
        req1.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var res1 = await _client.SendAsync(req1);
        Assert.That(res1.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        // Case 2: Reason exceeds 500 characters
        var payloadLongReason = new
        {
            IsActive = false,
            Reason = new string('X', 501),
            RowVersion = user.RowVersion
        };
        using var req2 = new HttpRequestMessage(HttpMethod.Put, $"/api/orchard-owners/{user.Id}/status")
        {
            Content = JsonContent.Create(payloadLongReason)
        };
        req2.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var res2 = await _client.SendAsync(req2);
        Assert.That(res2.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        // Case 3: Missing RowVersion
        var payloadMissingVersion = new
        {
            IsActive = false,
            Reason = "Valid reason but missing row version",
            RowVersion = (byte[]?)null
        };
        using var req3 = new HttpRequestMessage(HttpMethod.Put, $"/api/orchard-owners/{user.Id}/status")
        {
            Content = JsonContent.Create(payloadMissingVersion)
        };
        req3.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var res3 = await _client.SendAsync(req3);
        Assert.That(res3.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task ToggleStatus_WhenIsActiveMissingOrNull_ReturnsRequiredWithoutSideEffects(bool includeNull)
    {
        var (user, password) = await SeedOrchardOwnerUserAsync();
        var adminToken = await _client.GetAdminTokenAsync(_factory);
        var payload = new Dictionary<string, object?>
        {
            ["reason"] = "Presence validation",
            ["rowVersion"] = user.RowVersion
        };
        if (includeNull)
        {
            payload["isActive"] = null;
        }

        using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/orchard-owners/{user.Id}/status")
        {
            Content = JsonContent.Create(payload)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        using var response = await _client.SendAsync(request);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using var problem = await response.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.That(problem!.RootElement.GetProperty("validationErrors").EnumerateArray().Any(item =>
            item.GetProperty("field").GetString() == "isActive" &&
            item.GetProperty("code").GetString() == "User.IsActive.Required"), Is.True);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var unchanged = await db.Users.AsNoTracking().SingleAsync(u => u.Id == user.Id);
        Assert.Multiple(() =>
        {
            Assert.That(unchanged.IsActive, Is.True);
            Assert.That(unchanged.RowVersion, Is.EqualTo(user.RowVersion));
        });
        Assert.That(await db.ChangeHistories.AnyAsync(ch => ch.EntityId == user.Id), Is.False);
        using var login = await _client.PostAsJsonAsync("/api/auth/login", new { Identifier = user.Username, Password = password });
        Assert.That(login.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task Unlock_WhenActiveAndLockedOut_ClearsRedisLockout_AndAllowsLoginWithExistingPassword()
    {
        // Arrange: Seed active orchard owner
        var (user, password) = await SeedOrchardOwnerUserAsync(isActive: true);
        var adminToken = await _client.GetAdminTokenAsync(_factory);

        // Simulate 5 consecutive failed logins to trigger Redis lockout
        const string wrongPassword = "WrongPassword@123!";
        for (var i = 1; i <= 4; i++)
        {
            var failRes = await _client.PostAsJsonAsync("/api/auth/login", new { Identifier = user.Username, Password = wrongPassword });
            Assert.That(failRes.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        }

        // 5th attempt hits the threshold -> 403 AccountLockedTemporarily
        var thresholdRes = await _client.PostAsJsonAsync("/api/auth/login", new { Identifier = user.Username, Password = wrongPassword });
        Assert.That(thresholdRes.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        var thresholdDoc = await thresholdRes.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.That(thresholdDoc, Is.Not.Null);
        Assert.That(thresholdDoc!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("User.AccountLockedTemporarily"));

        // 6th attempt with correct password while locked still returns 403
        var lockedRes = await _client.PostAsJsonAsync("/api/auth/login", new { Identifier = user.Username, Password = password });
        Assert.That(lockedRes.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));

        // Act: Representative calls Unlock endpoint with mandatory reason
        const string unlockReason = "Orchard owner visited cooperative office to verify identity";
        var unlockPayload = new { Reason = unlockReason };

        using var unlockRequest = new HttpRequestMessage(HttpMethod.Post, $"/api/orchard-owners/{user.Id}/unlock")
        {
            Content = JsonContent.Create(unlockPayload)
        };
        unlockRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var unlockResponse = await _client.SendAsync(unlockRequest);

        // Assert: 200 OK
        Assert.That(unlockResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // Verify: User can immediately log in with original existing password (no password reset, no credential disclosure)
        var loginAfterUnlockRes = await _client.PostAsJsonAsync("/api/auth/login", new { Identifier = user.Username, Password = password });
        Assert.That(loginAfterUnlockRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // Verify: ChangeHistory audit record recorded with Action "Unlock"
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var audit = await db.ChangeHistories.AsNoTracking()
            .Where(ch => ch.EntityId == user.Id && ch.Action == "StatusChange")
            .OrderByDescending(ch => ch.ChangedAt)
            .FirstOrDefaultAsync();

        Assert.That(audit, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(audit!.EntityType, Is.EqualTo("User"));
            Assert.That(audit.ChangedFields, Is.EqualTo("LockoutStatus"));
            Assert.That(audit.Reason, Is.EqualTo(unlockReason));
        });
    }

    [Test]
    public async Task Unlock_WhenAccountNotLocked_Returns409Conflict()
    {
        // Arrange: Seed active orchard owner who is NOT locked
        var (user, _) = await SeedOrchardOwnerUserAsync(isActive: true);
        var adminToken = await _client.GetAdminTokenAsync(_factory);

        var unlockPayload = new { Reason = "Attempt to unlock non-locked account" };
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/orchard-owners/{user.Id}/unlock")
        {
            Content = JsonContent.Create(unlockPayload)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        // Act
        var response = await _client.SendAsync(request);

        // Assert: 409 Conflict User.AccountNotLocked
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        var doc = await response.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.That(doc, Is.Not.Null);
        Assert.That(doc!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("User.AccountNotLocked"));
    }

    [Test]
    public async Task Unlock_WhenAccountIsInactive_Returns409Conflict()
    {
        // Arrange: Seed an INACTIVE orchard owner
        var (user, _) = await SeedOrchardOwnerUserAsync(isActive: false);
        var adminToken = await _client.GetAdminTokenAsync(_factory);

        var unlockPayload = new { Reason = "Attempt to unlock inactive account" };
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/orchard-owners/{user.Id}/unlock")
        {
            Content = JsonContent.Create(unlockPayload)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        // Act
        var response = await _client.SendAsync(request);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        var doc = await response.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.That(doc, Is.Not.Null);
        Assert.That(doc!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(UserErrors.AccountInactive.Code));
    }

    [Test]
    public async Task Unlock_WhenReasonMissingOrBlank_Returns400BadRequest()
    {
        // Arrange
        var (user, _) = await SeedOrchardOwnerUserAsync(isActive: true);
        var adminToken = await _client.GetAdminTokenAsync(_factory);

        // Case 1: Empty string
        using var req1 = new HttpRequestMessage(HttpMethod.Post, $"/api/orchard-owners/{user.Id}/unlock")
        {
            Content = JsonContent.Create(new { Reason = "" })
        };
        req1.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var res1 = await _client.SendAsync(req1);
        Assert.That(res1.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        // Case 2: Whitespace only
        using var req2 = new HttpRequestMessage(HttpMethod.Post, $"/api/orchard-owners/{user.Id}/unlock")
        {
            Content = JsonContent.Create(new { Reason = "   " })
        };
        req2.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var res2 = await _client.SendAsync(req2);
        Assert.That(res2.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        // Case 3: Over 500 characters
        using var req3 = new HttpRequestMessage(HttpMethod.Post, $"/api/orchard-owners/{user.Id}/unlock")
        {
            Content = JsonContent.Create(new { Reason = new string('Z', 501) })
        };
        req3.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var res3 = await _client.SendAsync(req3);
        Assert.That(res3.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task UnauthorizedAndForbiddenRoles_CannotToggleOrUnlock()
    {
        // Arrange
        var (user, _) = await SeedOrchardOwnerUserAsync(isActive: true);
        var (ownerUserId, _, _, _, ownerAuth) = await _client.RegisterAndLoginUserAsync(_factory, Roles.OrchardOwner);

        // Anonymous -> 401
        var anonToggleRes = await _client.PutAsJsonAsync($"/api/orchard-owners/{user.Id}/status", new
        {
            IsActive = false,
            Reason = "Anon attempt",
            RowVersion = user.RowVersion
        });
        Assert.That(anonToggleRes.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        var anonUnlockRes = await _client.PostAsJsonAsync($"/api/orchard-owners/{user.Id}/unlock", new
        {
            Reason = "Anon attempt"
        });
        Assert.That(anonUnlockRes.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        // OrchardOwner role -> 403 Forbidden
        using var forbiddenToggleReq = new HttpRequestMessage(HttpMethod.Put, $"/api/orchard-owners/{user.Id}/status")
        {
            Content = JsonContent.Create(new
            {
                IsActive = false,
                Reason = "Non-admin attempt",
                RowVersion = user.RowVersion
            })
        };
        forbiddenToggleReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ownerAuth.AccessToken);
        var forbiddenToggleRes = await _client.SendAsync(forbiddenToggleReq);
        Assert.That(forbiddenToggleRes.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));

        using var forbiddenUnlockReq = new HttpRequestMessage(HttpMethod.Post, $"/api/orchard-owners/{user.Id}/unlock")
        {
            Content = JsonContent.Create(new
            {
                Reason = "Non-admin attempt"
            })
        };
        forbiddenUnlockReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ownerAuth.AccessToken);
        var forbiddenUnlockRes = await _client.SendAsync(forbiddenUnlockReq);
        Assert.That(forbiddenUnlockRes.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }
}
