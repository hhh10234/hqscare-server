using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Auth.DTOs;
using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Security;

[TestFixture]
public class TokenLifecycleIntegrationTests
{
    private static readonly JsonSerializerOptions _jsonOptions = TestJsonOptions.CaseInsensitive;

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

    [Test]
    public async Task ExpiredTokenCleanup_WhenLoggingIn_DeletesExpiredTokensAndRetainsRevokedNonExpiredTokens()
    {
        // Arrange: Register a dedicated test user
        var username = $"cleanup_login_{Guid.NewGuid():N}"[..18];
        var email = $"{username}@hqscare.com";
        var password = "StrongPassword123!";
        await TestAuthHelpers.SeedUserAsync(_factory, username, email, password, fullName: "Lifecycle Test User");

        var rawExpired = $"raw_exp_{Guid.NewGuid():N}";
        var rawRevoked = $"raw_rev_{Guid.NewGuid():N}";
        string hashExpired;
        string hashRevoked;

        using (var scope = _factory.Services.CreateScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var jwtGen = scope.ServiceProvider.GetRequiredService<IJwtTokenGenerator>();
            hashExpired = jwtGen.HashRefreshToken(rawExpired);
            hashRevoked = jwtGen.HashRefreshToken(rawRevoked);

            var user = await dbContext.Users.Include(u => u.RefreshTokens).FirstAsync(u => u.Email == email);
            var now = DateTimeOffset.UtcNow;

            var expToken = RefreshToken.Create(user.Id, hashExpired, now.AddDays(-1), now.AddDays(-8), sessionId: Guid.NewGuid());
            var revToken = RefreshToken.Create(user.Id, hashRevoked, now.AddDays(3), now.AddDays(-4), sessionId: Guid.NewGuid());
            revToken.Revoke(now.AddDays(-1));

            user.AddRefreshToken(expToken);
            user.AddRefreshToken(revToken);

            await dbContext.SaveChangesAsync();
        }

        // Act: User logs in -> triggers inline cleanup of expired tokens
        var loginRes = await _client.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = password });
        Assert.That(loginRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // Assert: Expired token was purged from DB; revoked non-expired token was retained
        using (var scope = _factory.Services.CreateScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var user = await dbContext.Users.Include(u => u.RefreshTokens).AsNoTracking().FirstAsync(u => u.Email == email);

            Assert.Multiple(() =>
            {
                Assert.That(user.RefreshTokens.Any(t => t.TokenHash == hashExpired), Is.False, "Expired token must be purged from database.");
                Assert.That(user.RefreshTokens.Any(t => t.TokenHash == hashRevoked), Is.True, "Revoked non-expired token must be retained in database.");
            });
        }

        // Assert: Re-sending the retained revoked token still triggers 401 Auth.RefreshTokenReused
        var refreshRes = await _client.PostAsJsonAsync("/api/auth/refresh-token", new { RefreshToken = rawRevoked });
        var doc = await refreshRes.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Multiple(() =>
        {
            Assert.That(refreshRes.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
            Assert.That(doc, Is.Not.Null);
            Assert.That(doc!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Auth.RefreshTokenReused"));
        });
    }

    [Test]
    public async Task ExpiredTokenCleanup_WhenRefreshingToken_DeletesExpiredTokensAndRetainsRevokedNonExpiredTokens()
    {
        // Arrange: Register a dedicated test user and obtain active refresh token
        var username = $"cleanup_refresh_{Guid.NewGuid():N}"[..18];
        var email = $"{username}@hqscare.com";
        var password = "StrongPassword123!";
        await TestAuthHelpers.SeedUserAsync(_factory, username, email, password, fullName: "Lifecycle Test User");

        var loginRes = await _client.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = password });
        Assert.That(loginRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var authData = await loginRes.Content.ReadFromJsonAsync<AuthResponseDto>(_jsonOptions);
        var rawActive = authData!.RefreshToken;

        var rawExpired = $"raw_exp_{Guid.NewGuid():N}";
        var rawRevoked = $"raw_rev_{Guid.NewGuid():N}";
        string hashExpired;
        string hashRevoked;

        using (var scope = _factory.Services.CreateScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var jwtGen = scope.ServiceProvider.GetRequiredService<IJwtTokenGenerator>();
            hashExpired = jwtGen.HashRefreshToken(rawExpired);
            hashRevoked = jwtGen.HashRefreshToken(rawRevoked);

            var user = await dbContext.Users.Include(u => u.RefreshTokens).FirstAsync(u => u.Email == email);
            var now = DateTimeOffset.UtcNow;

            var expToken = RefreshToken.Create(user.Id, hashExpired, now.AddDays(-1), now.AddDays(-8), sessionId: Guid.NewGuid());
            var revToken = RefreshToken.Create(user.Id, hashRevoked, now.AddDays(3), now.AddDays(-4), sessionId: Guid.NewGuid());
            revToken.Revoke(now.AddDays(-1));

            user.AddRefreshToken(expToken);
            user.AddRefreshToken(revToken);

            await dbContext.SaveChangesAsync();
        }

        // Act: User refreshes token with active token -> triggers inline cleanup of expired tokens
        var refreshRes = await _client.PostAsJsonAsync("/api/auth/refresh-token", new { RefreshToken = rawActive });
        Assert.That(refreshRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // Assert: Expired token was purged from DB; revoked non-expired token was retained
        using (var scope = _factory.Services.CreateScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var user = await dbContext.Users.Include(u => u.RefreshTokens).AsNoTracking().FirstAsync(u => u.Email == email);

            Assert.Multiple(() =>
            {
                Assert.That(user.RefreshTokens.Any(t => t.TokenHash == hashExpired), Is.False, "Expired token must be purged from database.");
                Assert.That(user.RefreshTokens.Any(t => t.TokenHash == hashRevoked), Is.True, "Revoked non-expired token must be retained in database.");
            });
        }

        // Assert: Re-sending the retained revoked token still triggers 401 Auth.RefreshTokenReused
        var reuseRes = await _client.PostAsJsonAsync("/api/auth/refresh-token", new { RefreshToken = rawRevoked });
        var doc = await reuseRes.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Multiple(() =>
        {
            Assert.That(reuseRes.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
            Assert.That(doc, Is.Not.Null);
            Assert.That(doc!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Auth.RefreshTokenReused"));
        });
    }

    [Test]
    public async Task TokenLifetime_LoginAndRefreshToken_IssueTokensWithAccurateLifetimes()
    {
        // Arrange: Real current time truncated to seconds (User Note 1)
        var t0 = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        var fakeClock = new FakeTimeProvider(t0);

        using var timeFactory = new CustomWebApplicationFactory(timeProvider: fakeClock);
        using var timeClient = timeFactory.CreateClient();

        var username = $"lifetime_{Guid.NewGuid():N}"[..18];
        var email = $"{username}@hqscare.com";
        var password = "StrongPassword123!";
        await TestAuthHelpers.SeedUserAsync(timeFactory, username, email, password, fullName: "Lifecycle Test User");

        // Act 1: Login at T0
        var loginRes = await timeClient.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = password });
        Assert.That(loginRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var loginAuth = await loginRes.Content.ReadFromJsonAsync<AuthResponseDto>(_jsonOptions);
        Assert.That(loginAuth, Is.Not.Null);

        // Assert 1a: Access token expiresAt = T0 + 15 minutes
        var expectedAccessTokenExpiresAtT0 = t0.AddMinutes(15);
        Assert.That(loginAuth!.ExpiresAt, Is.EqualTo(expectedAccessTokenExpiresAtT0));

        // Assert 1b: Access token exp claim = T0 + 15 minutes (Unix seconds)
        var jwtHandler = new JwtSecurityTokenHandler();
        var jwtT0 = jwtHandler.ReadJwtToken(loginAuth.AccessToken);
        Assert.That(jwtT0.Payload.Expiration, Is.EqualTo(expectedAccessTokenExpiresAtT0.ToUnixTimeSeconds()));

        // Assert 1c: Refresh token in DB ExpiresAt = T0 + 7 days
        var expectedRefreshTokenExpiresAtT0 = t0.AddDays(7);
        using (var scope = timeFactory.Services.CreateScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var jwtGen = scope.ServiceProvider.GetRequiredService<IJwtTokenGenerator>();
            var tokenHash = jwtGen.HashRefreshToken(loginAuth.RefreshToken);

            var user = await dbContext.Users.Include(u => u.RefreshTokens).AsNoTracking().FirstAsync(u => u.Email == email);
            var dbToken = user.RefreshTokens.First(t => t.TokenHash == tokenHash);
            Assert.That(dbToken.ExpiresAt, Is.EqualTo(expectedRefreshTokenExpiresAtT0));
        }

        // Act 2: Advance fake clock forward by 1 hour (User Note 2)
        fakeClock.Advance(TimeSpan.FromHours(1));
        var t1 = fakeClock.GetUtcNow();

        // Act 3: Refresh token at T1
        var refreshRes = await timeClient.PostAsJsonAsync("/api/auth/refresh-token", new { RefreshToken = loginAuth.RefreshToken });
        Assert.That(refreshRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var refreshAuth = await refreshRes.Content.ReadFromJsonAsync<AuthResponseDto>(_jsonOptions);
        Assert.That(refreshAuth, Is.Not.Null);

        // Assert 2a: New access token expiresAt = T1 + 15 minutes
        var expectedAccessTokenExpiresAtT1 = t1.AddMinutes(15);
        Assert.That(refreshAuth!.ExpiresAt, Is.EqualTo(expectedAccessTokenExpiresAtT1));

        // Assert 2b: New access token exp claim = T1 + 15 minutes (Unix seconds)
        var jwtT1 = jwtHandler.ReadJwtToken(refreshAuth.AccessToken);
        Assert.That(jwtT1.Payload.Expiration, Is.EqualTo(expectedAccessTokenExpiresAtT1.ToUnixTimeSeconds()));

        // Assert 2c: New rotated refresh token in DB ExpiresAt = T1 + 7 days (new 7-day token from T1, NOT inherited T0 validity)
        var expectedRefreshTokenExpiresAtT1 = t1.AddDays(7);
        using (var scope = timeFactory.Services.CreateScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var jwtGen = scope.ServiceProvider.GetRequiredService<IJwtTokenGenerator>();
            var newTokenHash = jwtGen.HashRefreshToken(refreshAuth.RefreshToken);

            var user = await dbContext.Users.Include(u => u.RefreshTokens).AsNoTracking().FirstAsync(u => u.Email == email);
            var dbNewToken = user.RefreshTokens.First(t => t.TokenHash == newTokenHash);
            Assert.That(dbNewToken.ExpiresAt, Is.EqualTo(expectedRefreshTokenExpiresAtT1));
        }
    }
}
