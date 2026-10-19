using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Features.Auth.DTOs;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;
using StackExchange.Redis;

namespace HQSCare.Api.IntegrationTests.Security;

[TestFixture]
public class TokenLifetimeIntegrationTests
{
    private static readonly JsonSerializerOptions JsonOptions = TestJsonOptions.CaseInsensitive;

    [Test]
    public async Task ConfiguredTokenLifetimes_LoginAndRefreshToken_UseConfiguredLifetimesAndRedisTtl()
    {
        // Arrange: Custom lifetimes - AccessToken = 30 min, RefreshToken = 10 days
        const int customAccessTokenMinutes = 30;
        const int customRefreshTokenDays = 10;
        const int expectedRedisTtlSeconds = customRefreshTokenDays * 24 * 60 * 60; // 864,000 seconds

        var t0 = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        var fakeClock = new FakeTimeProvider(t0);
        var testPrefix = $"hqscare:test:{Guid.NewGuid():N}";

        using var factory = new CustomWebApplicationFactory(redisKeyPrefix: testPrefix, timeProvider: fakeClock);
        using var customFactory = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Auth:Tokens:AccessTokenMinutes", customAccessTokenMinutes.ToString(CultureInfo.InvariantCulture));
            builder.UseSetting("Auth:Tokens:RefreshTokenDays", customRefreshTokenDays.ToString(CultureInfo.InvariantCulture));
        });

        using var client = customFactory.CreateClient();

        var email = $"token_lifetime_{Guid.NewGuid():N}@hqscare.com";
        const string password = "StrongPassword@123!";

        // Register user
        var regRes = await client.PostAsJsonAsync("/api/auth/register", new
        {
            Email = email,
            Password = password,
            FullName = "Token Lifetime Test User"
        });
        Assert.That(regRes.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        // Act 1: Login at T0
        var loginRes = await client.PostAsJsonAsync("/api/auth/login", new { Email = email, Password = password });
        Assert.That(loginRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var loginAuth = await loginRes.Content.ReadFromJsonAsync<AuthResponseDto>(JsonOptions);
        Assert.That(loginAuth, Is.Not.Null);

        // Assert 1a: Access token DTO ExpiresAt = T0 + 30 minutes
        var expectedAccessExpiresAtT0 = t0.AddMinutes(customAccessTokenMinutes);
        Assert.That(loginAuth!.ExpiresAt, Is.EqualTo(expectedAccessExpiresAtT0),
            "Login response DTO ExpiresAt must equal T0 + configured AccessTokenMinutes (30m).");

        // Assert 1b: Access token JWT exp claim = T0 + 30 minutes
        var jwtHandler = new JwtSecurityTokenHandler();
        var jwtT0 = jwtHandler.ReadJwtToken(loginAuth.AccessToken);
        Assert.That(jwtT0.Payload.Expiration, Is.EqualTo(expectedAccessExpiresAtT0.ToUnixTimeSeconds()),
            "Access token JWT exp claim must equal T0 + configured AccessTokenMinutes (30m).");

        // Extract sub (userId) and sid (sessionId) from JWT
        var subClaim = jwtT0.Claims.First(c => c.Type == "sub").Value;
        var sidClaim = jwtT0.Claims.First(c => c.Type == "sid").Value;
        var userId = Guid.Parse(subClaim);
        var sessionId = Guid.Parse(sidClaim);

        // Assert 1c: Refresh token in DB ExpiresAt = T0 + 10 days
        var expectedRefreshExpiresAtT0 = t0.AddDays(customRefreshTokenDays);
        using (var scope = customFactory.Services.CreateScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var userInDb = await dbContext.Users.Include(u => u.RefreshTokens).AsNoTracking().FirstAsync(u => u.Id == userId);
            var dbToken = userInDb.RefreshTokens.OrderByDescending(t => t.CreatedAt).First();
            Assert.That(dbToken.ExpiresAt, Is.EqualTo(expectedRefreshExpiresAtT0),
                "Database RefreshToken.ExpiresAt must equal T0 + configured RefreshTokenDays (10d).");
        }

        // Act 2: Logout at T0 -> writes session-revoked key in Redis
        using (var logoutReq = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout"))
        {
            logoutReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", loginAuth.AccessToken);
            logoutReq.Content = JsonContent.Create(new { RefreshToken = loginAuth.RefreshToken });
            var logoutRes = await client.SendAsync(logoutReq);
            Assert.That(logoutRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }

        // Assert 2a: Redis session-revoked key TTL must equal configured RefreshTokenDays (864,000s)
        // Range: [expected - 120s, expected] because Redis TTL counts down in real wall-clock seconds
        var multiplexer = customFactory.Services.GetRequiredService<IConnectionMultiplexer>();
        var redisDb = multiplexer.GetDatabase();
        var sessionRevokedKey = $"{testPrefix}:auth:session-revoked:{userId:D}:{sessionId:D}";
        var sessionTtl = await redisDb.KeyTimeToLiveAsync(sessionRevokedKey);

        Assert.That(sessionTtl.HasValue, Is.True, "Session revocation key must exist in Redis.");
        Assert.That(sessionTtl!.Value.TotalSeconds, Is.InRange(expectedRedisTtlSeconds - 120, expectedRedisTtlSeconds),
            $"Session revocation key TTL in Redis must be in range [{expectedRedisTtlSeconds - 120}, {expectedRedisTtlSeconds}] seconds.");

        // Act 3: Trigger reuse detection by sending already revoked refresh token -> writes refresh-revoked-before key in Redis
        var reuseRes = await client.PostAsJsonAsync("/api/auth/refresh-token", new { RefreshToken = loginAuth.RefreshToken });
        Assert.That(reuseRes.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        // Assert 3a: Redis refresh-revoked-before key TTL must equal configured RefreshTokenDays (864,000s)
        var userRevokedKey = $"{testPrefix}:auth:refresh-revoked-before:{userId:D}";
        var userTtl = await redisDb.KeyTimeToLiveAsync(userRevokedKey);

        Assert.That(userTtl.HasValue, Is.True, "User revocation key must exist in Redis after token reuse.");
        Assert.That(userTtl!.Value.TotalSeconds, Is.InRange(expectedRedisTtlSeconds - 120, expectedRedisTtlSeconds),
            $"User revocation key TTL in Redis must be in range [{expectedRedisTtlSeconds - 120}, {expectedRedisTtlSeconds}] seconds.");

        // Act 4: Login again to get a fresh active token, advance time, and test Refresh Token endpoint
        fakeClock.Advance(TimeSpan.FromMinutes(10));
        var t1 = fakeClock.GetUtcNow();

        var login2Res = await client.PostAsJsonAsync("/api/auth/login", new { Email = email, Password = password });
        Assert.That(login2Res.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var login2Auth = await login2Res.Content.ReadFromJsonAsync<AuthResponseDto>(JsonOptions);
        Assert.That(login2Auth, Is.Not.Null);

        // Advance 5 minutes before refreshing
        fakeClock.Advance(TimeSpan.FromMinutes(5));
        var t2 = fakeClock.GetUtcNow();

        var refreshRes = await client.PostAsJsonAsync("/api/auth/refresh-token", new { RefreshToken = login2Auth!.RefreshToken });
        Assert.That(refreshRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var refreshAuth = await refreshRes.Content.ReadFromJsonAsync<AuthResponseDto>(JsonOptions);
        Assert.That(refreshAuth, Is.Not.Null);

        // Assert 4a: Refreshed Access Token DTO ExpiresAt = T2 + 30 minutes
        var expectedRefreshAccessExpiresAt = t2.AddMinutes(customAccessTokenMinutes);
        Assert.That(refreshAuth!.ExpiresAt, Is.EqualTo(expectedRefreshAccessExpiresAt),
            "Refresh response DTO ExpiresAt must equal T2 + configured AccessTokenMinutes (30m).");

        // Assert 4b: Refreshed Access Token JWT exp claim = T2 + 30 minutes
        var jwtT2 = jwtHandler.ReadJwtToken(refreshAuth.AccessToken);
        Assert.That(jwtT2.Payload.Expiration, Is.EqualTo(expectedRefreshAccessExpiresAt.ToUnixTimeSeconds()),
            "Refreshed access token JWT exp claim must equal T2 + configured AccessTokenMinutes (30m).");

        // Assert 4c: Refreshed Refresh Token in DB ExpiresAt = T2 + 10 days
        var expectedRefreshExpiresAtT2 = t2.AddDays(customRefreshTokenDays);
        using (var scope = customFactory.Services.CreateScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var userInDb = await dbContext.Users.Include(u => u.RefreshTokens).AsNoTracking().FirstAsync(u => u.Id == userId);
            var activeDbToken = userInDb.RefreshTokens.OrderByDescending(t => t.CreatedAt).First();
            Assert.That(activeDbToken.ExpiresAt, Is.EqualTo(expectedRefreshExpiresAtT2),
                "Refreshed database RefreshToken.ExpiresAt must equal T2 + configured RefreshTokenDays (10d).");
        }
    }
}
