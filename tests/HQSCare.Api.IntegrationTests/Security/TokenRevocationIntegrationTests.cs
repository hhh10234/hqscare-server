using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Auth.DTOs;
using HQSCare.Domain.Constants;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using Microsoft.IdentityModel.Tokens;
using NUnit.Framework;
using Serilog.Core;
using Serilog.Events;
using StackExchange.Redis;

namespace HQSCare.Api.IntegrationTests.Security;

[TestFixture]
public class TokenRevocationIntegrationTests
{
    private static readonly JsonSerializerOptions JsonOptions = TestJsonOptions.CaseInsensitive;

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

    private sealed class CrashingTokenRevocationService : ITokenRevocationService
    {
        public Task<bool> IsRevokedAsync(Guid userId, DateTimeOffset tokenCreatedAt, CancellationToken ct = default) =>
            throw new NotImplementedException();

        public Task RevokeAllAsync(Guid userId, DateTimeOffset revokedAt, CancellationToken ct = default) =>
            throw new NotImplementedException();

        public Task RevokeSessionAsync(Guid userId, Guid sessionId, DateTimeOffset revokedAt, CancellationToken ct = default) =>
            throw new NotImplementedException();

        public Task<bool> IsSessionRevokedAsync(Guid userId, Guid sessionId, CancellationToken ct = default) =>
            throw new NotImplementedException();

        public Task<bool> IsAccessTokenRevokedAsync(Guid userId, Guid sessionId, long iatMs, CancellationToken ct = default) =>
            throw new RedisConnectionException(ConnectionFailureType.UnableToConnect, "Simulated Redis failure during revocation check");
    }

    private string CreateCustomJwtToken(
        Guid userId,
        string email,
        string role,
        string? sid,
        string? iatMs,
        string? signingKey = null)
    {
        const string issuer = "HQSCare";
        const string audience = "HQSCareClient";
        var expiresAt = DateTime.UtcNow.AddMinutes(15);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, userId.ToString()),
            new(ClaimTypes.NameIdentifier, userId.ToString()),
            new(JwtRegisteredClaimNames.Email, email),
            new(ClaimTypes.Role, role),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };

        if (sid is not null)
        {
            claims.Add(new Claim("sid", sid));
        }

        if (iatMs is not null)
        {
            claims.Add(new Claim("iat_ms", iatMs));
        }

        var keyBytes = Convert.FromBase64String(signingKey ?? _factory.JwtKey);
        var tokenDescriptor = new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(claims),
            Expires = expiresAt,
            Issuer = issuer,
            Audience = audience,
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(keyBytes),
                SecurityAlgorithms.HmacSha256)
        };

        var handler = new JwtSecurityTokenHandler();
        return handler.WriteToken(handler.CreateToken(tokenDescriptor));
    }

    [Test]
    public async Task DeactivateRevokesAccess_AC1()
    {
        // 1. Customer registers & logs in
        var (userId, email, password, auth) = await _client.RegisterAndLoginUserAsync(_factory);

        // Control: GET /me returns 200 with active token
        using var request1 = new HttpRequestMessage(HttpMethod.Get, "/api/account/me");
        request1.Headers.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        var response1 = await _client.SendAsync(request1);
        Assert.That(response1.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // 2. Admin deactivates account
        var adminToken = await _client.GetAdminTokenAsync(_factory);
        using var deactRequest = new HttpRequestMessage(HttpMethod.Put, $"/api/users/{userId}/status");
        deactRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        deactRequest.Content = JsonContent.Create(new { IsActive = false });
        var deactResponse = await _client.SendAsync(deactRequest);
        Assert.That(deactResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // 3. Same access token calls /me -> 401
        using var request2 = new HttpRequestMessage(HttpMethod.Get, "/api/account/me");
        request2.Headers.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        var response2 = await _client.SendAsync(request2);
        Assert.That(response2.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        // 4. Refresh with old refresh token -> 401 Auth.InvalidRefreshToken
        var refreshResponse1 = await _client.PostAsJsonAsync("/api/auth/refresh-token", new { auth.RefreshToken });
        var refreshDoc1 = await refreshResponse1.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Multiple(() =>
        {
            Assert.That(refreshResponse1.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
            Assert.That(refreshDoc1, Is.Not.Null);
            Assert.That(refreshDoc1!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Auth.InvalidRefreshToken"));
        });

        // 5. Admin reactivates account
        using var reactRequest = new HttpRequestMessage(HttpMethod.Put, $"/api/users/{userId}/status");
        reactRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        reactRequest.Content = JsonContent.Create(new { IsActive = true });
        var reactResponse = await _client.SendAsync(reactRequest);
        Assert.That(reactResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // 6. Old access token is STILL 401
        using var request3 = new HttpRequestMessage(HttpMethod.Get, "/api/account/me");
        request3.Headers.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        var response3 = await _client.SendAsync(request3);
        Assert.That(response3.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        // 7. Login again with password -> 200, new token works
        var loginResponse2 = await _client.PostAsJsonAsync("/api/auth/login", new { Email = email, Password = password });
        Assert.That(loginResponse2.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var auth2 = await loginResponse2.Content.ReadFromJsonAsync<AuthResponseDto>(JsonOptions);

        using var request4 = new HttpRequestMessage(HttpMethod.Get, "/api/account/me");
        request4.Headers.Authorization = new AuthenticationHeaderValue("Bearer", auth2!.AccessToken);
        var response4 = await _client.SendAsync(request4);
        Assert.That(response4.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task DeactivatedAdminCannotSelfReactivate_AC2()
    {
        // 1. Create and login as Admin 2
        var (admin2Id, _, _, admin2Auth) = await _client.RegisterAndLoginUserAsync(_factory, role: Roles.Admin);

        // 2. Admin 1 deactivates Admin 2
        var admin1Token = await _client.GetAdminTokenAsync(_factory);
        using var deactRequest = new HttpRequestMessage(HttpMethod.Put, $"/api/users/{admin2Id}/status");
        deactRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", admin1Token);
        deactRequest.Content = JsonContent.Create(new { IsActive = false });
        var deactResponse = await _client.SendAsync(deactRequest);
        Assert.That(deactResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // 3. Admin 2 attempts to reactivate self with old access token -> 401
        using var selfReactRequest = new HttpRequestMessage(HttpMethod.Put, $"/api/users/{admin2Id}/status");
        selfReactRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", admin2Auth.AccessToken);
        selfReactRequest.Content = JsonContent.Create(new { IsActive = true });
        var selfReactResponse = await _client.SendAsync(selfReactRequest);
        Assert.That(selfReactResponse.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        // 4. Verify in DB: Admin 2 remains IsActive = false
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var admin2InDb = await db.Users.AsNoTracking().FirstAsync(u => u.Id == admin2Id);
        Assert.That(admin2InDb.IsActive, Is.False);
    }

    [Test]
    public async Task SoftDeleteRevokesAccess_AC3()
    {
        // 1. Customer registers & logs in
        var (userId, _, _, auth) = await _client.RegisterAndLoginUserAsync(_factory);

        // Control: GET /me returns 200
        using var request1 = new HttpRequestMessage(HttpMethod.Get, "/api/account/me");
        request1.Headers.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        var response1 = await _client.SendAsync(request1);
        Assert.That(response1.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // 2. Admin soft-deletes user
        var adminToken = await _client.GetAdminTokenAsync(_factory);
        using var deleteRequest = new HttpRequestMessage(HttpMethod.Delete, $"/api/users/{userId}");
        deleteRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var deleteResponse = await _client.SendAsync(deleteRequest);
        Assert.That(deleteResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // 3. Same access token calls /me -> 401
        using var request2 = new HttpRequestMessage(HttpMethod.Get, "/api/account/me");
        request2.Headers.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        var response2 = await _client.SendAsync(request2);
        Assert.That(response2.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task ChangePasswordRevokesAccess_AC4()
    {
        // 1. User registers
        var (_, email, oldPassword, authSession1) = await _client.RegisterAndLoginUserAsync(_factory);

        // 2. Login second time for Session 2
        var login2Response = await _client.PostAsJsonAsync("/api/auth/login", new { Email = email, Password = oldPassword });
        Assert.That(login2Response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var authSession2 = await login2Response.Content.ReadFromJsonAsync<AuthResponseDto>(JsonOptions);

        // Control: Both access tokens return 200 before password change
        using var ctrlReq1 = new HttpRequestMessage(HttpMethod.Get, "/api/account/me");
        ctrlReq1.Headers.Authorization = new AuthenticationHeaderValue("Bearer", authSession1.AccessToken);
        var ctrlRes1 = await _client.SendAsync(ctrlReq1);
        Assert.That(ctrlRes1.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var ctrlReq2 = new HttpRequestMessage(HttpMethod.Get, "/api/account/me");
        ctrlReq2.Headers.Authorization = new AuthenticationHeaderValue("Bearer", authSession2!.AccessToken);
        var ctrlRes2 = await _client.SendAsync(ctrlReq2);
        Assert.That(ctrlRes2.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // 3. Session 1 changes password
        var newPassword = "NewStrongPassword123!";
        using var changePassReq = new HttpRequestMessage(HttpMethod.Post, "/api/account/change-password");
        changePassReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", authSession1.AccessToken);
        changePassReq.Content = JsonContent.Create(new { CurrentPassword = oldPassword, NewPassword = newPassword });
        var changePassRes = await _client.SendAsync(changePassReq);
        Assert.That(changePassRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // 4. Access tokens of BOTH sessions are now 401
        using var postReq1 = new HttpRequestMessage(HttpMethod.Get, "/api/account/me");
        postReq1.Headers.Authorization = new AuthenticationHeaderValue("Bearer", authSession1.AccessToken);
        var postRes1 = await _client.SendAsync(postReq1);
        Assert.That(postRes1.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        using var postReq2 = new HttpRequestMessage(HttpMethod.Get, "/api/account/me");
        postReq2.Headers.Authorization = new AuthenticationHeaderValue("Bearer", authSession2.AccessToken);
        var postRes2 = await _client.SendAsync(postReq2);
        Assert.That(postRes2.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        // 5. Login with new password works -> new token returns 200
        var loginNewRes = await _client.PostAsJsonAsync("/api/auth/login", new { Email = email, Password = newPassword });
        Assert.That(loginNewRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var authNew = await loginNewRes.Content.ReadFromJsonAsync<AuthResponseDto>(JsonOptions);

        using var newReq = new HttpRequestMessage(HttpMethod.Get, "/api/account/me");
        newReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", authNew!.AccessToken);
        var newRes = await _client.SendAsync(newReq);
        Assert.That(newRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task ChangePassword_SameSecondRelogin_AllowsNewToken_Test12()
    {
        // Arrange: Anchor T0 to .100 ms in the recent past (5 minutes ago) to ensure token stays valid
        var utcNow = DateTimeOffset.UtcNow.AddMinutes(-5);
        var t0 = new DateTimeOffset(utcNow.Year, utcNow.Month, utcNow.Day, utcNow.Hour, utcNow.Minute, utcNow.Second, 100, TimeSpan.Zero);
        var fakeClock = new FakeTimeProvider(t0);

        using var timeFactory = new CustomWebApplicationFactory(timeProvider: fakeClock);
        using var timeClient = timeFactory.CreateClient();

        var email = $"samesec_{Guid.NewGuid():N}@hqscare.com";
        var oldPassword = "OldPassword123!";
        var newPassword = "NewPassword123!";

        var regRes = await timeClient.PostAsJsonAsync("/api/auth/register", new
        {
            Email = email,
            Password = oldPassword,
            FullName = "Same Second User",
            PhoneNumber = "0912345678"
        });
        Assert.That(regRes.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        var loginRes1 = await timeClient.PostAsJsonAsync("/api/auth/login", new { Email = email, Password = oldPassword });
        Assert.That(loginRes1.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var auth1 = await loginRes1.Content.ReadFromJsonAsync<AuthResponseDto>(JsonOptions);

        // Act 1: Change password at T0 (.100 ms)
        using var changePassReq = new HttpRequestMessage(HttpMethod.Post, "/api/account/change-password");
        changePassReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", auth1!.AccessToken);
        changePassReq.Content = JsonContent.Create(new { CurrentPassword = oldPassword, NewPassword = newPassword });
        var changePassRes = await timeClient.SendAsync(changePassReq);
        Assert.That(changePassRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // Act 2: Advance fake clock by 50 ms -> T1 has ms = 150 (strictly same second)
        fakeClock.Advance(TimeSpan.FromMilliseconds(50));
        var t1 = fakeClock.GetUtcNow();

        Assert.Multiple(() =>
        {
            Assert.That(t1.ToUnixTimeSeconds(), Is.EqualTo(t0.ToUnixTimeSeconds()), "T1 must be in the exact same second as T0.");
            Assert.That(t1.ToUnixTimeMilliseconds(), Is.GreaterThan(t0.ToUnixTimeMilliseconds()), "T1 milliseconds must be strictly greater than T0.");
        });

        // Act 3: Relogin with new password at T1
        var loginRes2 = await timeClient.PostAsJsonAsync("/api/auth/login", new { Email = email, Password = newPassword });
        Assert.That(loginRes2.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var auth2 = await loginRes2.Content.ReadFromJsonAsync<AuthResponseDto>(JsonOptions);

        // Verify claims in newly issued access token
        var jwtHandler = new JwtSecurityTokenHandler();
        var jwtToken = jwtHandler.ReadJwtToken(auth2!.AccessToken);

        Assert.Multiple(() =>
        {
            var issuedAtSeconds = new DateTimeOffset(DateTime.SpecifyKind(jwtToken.Payload.IssuedAt, DateTimeKind.Utc)).ToUnixTimeSeconds();
            Assert.That(issuedAtSeconds, Is.EqualTo(t0.ToUnixTimeSeconds()));
            var iatMsClaim = jwtToken.Claims.FirstOrDefault(c => c.Type == "iat_ms");
            Assert.That(iatMsClaim, Is.Not.Null, "Token must contain 'iat_ms' claim.");
            if (iatMsClaim is not null)
            {
                Assert.That(long.Parse(iatMsClaim.Value, CultureInfo.InvariantCulture), Is.EqualTo(t1.ToUnixTimeMilliseconds()));
            }
        });

        // Act 4: Call GET /me with new access token issued at T1 -> must return 200 OK
        using var meReq = new HttpRequestMessage(HttpMethod.Get, "/api/account/me");
        meReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", auth2.AccessToken);
        var meRes = await timeClient.SendAsync(meReq);
        Assert.That(meRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // Act 5: Call GET /me with old access token issued at T0 (exact millisecond of cutoff) -> must return 401 Unauthorized
        using var oldMeReq = new HttpRequestMessage(HttpMethod.Get, "/api/account/me");
        oldMeReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", auth1.AccessToken);
        var oldMeRes = await timeClient.SendAsync(oldMeReq);
        Assert.That(oldMeRes.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized),
            "Old access token issued at T0 (exact millisecond of cutoff) must be revoked (401) after password change.");
    }

    [Test]
    public async Task ReuseRevokesAccess_AC5()
    {
        // 1. Register user and login twice -> Session 1 and Session 2
        var (_, email, password, authSession1) = await _client.RegisterAndLoginUserAsync(_factory);

        var login2Response = await _client.PostAsJsonAsync("/api/auth/login", new { Email = email, Password = password });
        Assert.That(login2Response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var authSession2 = await login2Response.Content.ReadFromJsonAsync<AuthResponseDto>(JsonOptions);

        // 2. Session 1 rotates refresh token (Token A -> Token B)
        var refreshRes1 = await _client.PostAsJsonAsync("/api/auth/refresh-token", new { authSession1.RefreshToken });
        Assert.That(refreshRes1.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // Control: Session 2 access token is valid before reuse
        using var ctrlReq = new HttpRequestMessage(HttpMethod.Get, "/api/account/me");
        ctrlReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", authSession2!.AccessToken);
        var ctrlRes = await _client.SendAsync(ctrlReq);
        Assert.That(ctrlRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // 3. Session 1 sends old refresh token A again -> 401 Auth.RefreshTokenReused
        var reuseRes = await _client.PostAsJsonAsync("/api/auth/refresh-token", new { authSession1.RefreshToken });
        var reuseDoc = await reuseRes.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Multiple(() =>
        {
            Assert.That(reuseRes.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
            Assert.That(reuseDoc, Is.Not.Null);
            Assert.That(reuseDoc!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Auth.RefreshTokenReused"));
        });

        // 4. Session 2 access token is now revoked -> 401
        using var postReq = new HttpRequestMessage(HttpMethod.Get, "/api/account/me");
        postReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", authSession2.AccessToken);
        var postRes = await _client.SendAsync(postReq);
        Assert.That(postRes.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task RevocationCheckFailClosed_EmitsStrictlyOneExceptionLog_AC6()
    {
        // Arrange
        var sink = new InMemoryLogSink();
        using var factory = new CustomWebApplicationFactory();
        using var customFactory = factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<ILogEventSink>(sink);
                services.RemoveAll<ITokenRevocationService>();
                services.AddScoped<ITokenRevocationService>(_ => new CrashingTokenRevocationService());
            });
        });

        using var client = customFactory.CreateClient();

        // Register and login to obtain a valid access token
        var email = $"failclosed_{Guid.NewGuid():N}@hqscare.com";
        var password = "StrongPassword123!";
        var regRes = await client.PostAsJsonAsync("/api/auth/register", new
        {
            Email = email,
            Password = password,
            FullName = "Fail Closed User",
            PhoneNumber = "0912345678"
        });
        Assert.That(regRes.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        var loginRes = await client.PostAsJsonAsync("/api/auth/login", new { Email = email, Password = password });
        Assert.That(loginRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var auth = await loginRes.Content.ReadFromJsonAsync<AuthResponseDto>(JsonOptions);

        // Act: Make authenticated request with valid access token while Redis check fails
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/account/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);
        var response = await client.SendAsync(request);

        // Assert HTTP response: 500 Internal Server Error, ProblemDetails format
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        });

        var problemDoc = await response.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Multiple(() =>
        {
            Assert.That(problemDoc, Is.Not.Null);
            Assert.That(problemDoc!.RootElement.GetProperty("status").GetInt32(), Is.EqualTo(500));
            Assert.That(problemDoc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Common.UnexpectedError"));
            Assert.That(problemDoc.RootElement.TryGetProperty("traceId", out _), Is.True);
        });

        // Assert Logging:
        // (a) strictly ONE event carrying an exception across ALL categories
        // (b) strictly TWO Error-level events total (GlobalExceptionHandler + Serilog summary)
        // (c) ZERO error-level events from JwtBearerHandler or subclasses
        var eventsWithException = sink.Events.Where(e => e.Exception is not null).ToList();
        var errorEvents = sink.Events.Where(e => e.Level >= LogEventLevel.Error).ToList();
        var jwtBearerErrorEvents = sink.Events.Where(e =>
            e.Level >= LogEventLevel.Error &&
            e.Properties.TryGetValue("SourceContext", out var sc) &&
            sc.ToString().Contains("JwtBearerHandler")).ToList();

        Assert.Multiple(() =>
        {
            Assert.That(eventsWithException, Has.Count.EqualTo(1),
                $"Expected strictly ONE event carrying an exception, but found {eventsWithException.Count}: {string.Join(" | ", eventsWithException.Select(e => e.Exception?.GetType().Name))}");
            Assert.That(errorEvents, Has.Count.EqualTo(2),
                $"Expected strictly TWO Error-level events, but found {errorEvents.Count}: {string.Join(" | ", errorEvents.Select(e => $"[{e.Level}] {e.MessageTemplate.Text}"))}");
            Assert.That(jwtBearerErrorEvents, Is.Empty,
                "Expected ZERO Error-level events from JwtBearerHandler or subclasses.");
        });
    }

    [Test]
    public async Task LegacyAccessTokenRejected_MissingClaims_AC7()
    {
        var (userId, email, _, _) = await _client.RegisterAndLoginUserAsync(_factory);

        // 1. Missing sid -> 401
        var tokenMissingSid = CreateCustomJwtToken(
            userId,
            email,
            Roles.Customer,
            sid: null,
            iatMs: DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture));

        using var req1 = new HttpRequestMessage(HttpMethod.Get, "/api/account/me");
        req1.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokenMissingSid);
        var res1 = await _client.SendAsync(req1);
        Assert.That(res1.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        // 2. Missing iat_ms -> 401
        var tokenMissingIatMs = CreateCustomJwtToken(
            userId,
            email,
            Roles.Customer,
            sid: Guid.NewGuid().ToString(),
            iatMs: null);

        using var req2 = new HttpRequestMessage(HttpMethod.Get, "/api/account/me");
        req2.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokenMissingIatMs);
        var res2 = await _client.SendAsync(req2);
        Assert.That(res2.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        // 3. Invalid sid (not a valid Guid) -> 401
        var tokenInvalidSid = CreateCustomJwtToken(
            userId,
            email,
            Roles.Customer,
            sid: "not-a-valid-guid",
            iatMs: DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture));

        using var req3 = new HttpRequestMessage(HttpMethod.Get, "/api/account/me");
        req3.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokenInvalidSid);
        var res3 = await _client.SendAsync(req3);
        Assert.That(res3.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        // 4. Invalid iat_ms (not a valid number) -> 401
        var tokenInvalidIatMs = CreateCustomJwtToken(
            userId,
            email,
            Roles.Customer,
            sid: Guid.NewGuid().ToString(),
            iatMs: "not-a-valid-long");

        using var req4 = new HttpRequestMessage(HttpMethod.Get, "/api/account/me");
        req4.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokenInvalidIatMs);
        var res4 = await _client.SendAsync(req4);
        Assert.That(res4.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        // 5. Control: Valid sub, sid, iat_ms -> 200
        var tokenValid = CreateCustomJwtToken(
            userId,
            email,
            Roles.Customer,
            sid: Guid.NewGuid().ToString(),
            iatMs: DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture));

        using var req5 = new HttpRequestMessage(HttpMethod.Get, "/api/account/me");
        req5.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokenValid);
        var res5 = await _client.SendAsync(req5);
        Assert.That(res5.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task AccessToken_WithEmptyGuidSub_Returns401()
    {
        var tokenWithEmptyUserId = CreateCustomJwtToken(
            Guid.Empty,
            "empty_guid@hqscare.com",
            Roles.Customer,
            sid: Guid.NewGuid().ToString(),
            iatMs: DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture));

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/account/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokenWithEmptyUserId);
        var response = await _client.SendAsync(request);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task LogoutRevokesSession_AC8()
    {
        // 1. User registers and logs in twice (Session 1, Session 2)
        var (_, email, password, authSession1) = await _client.RegisterAndLoginUserAsync(_factory);

        var login2Res = await _client.PostAsJsonAsync("/api/auth/login", new { Email = email, Password = password });
        Assert.That(login2Res.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var authSession2 = await login2Res.Content.ReadFromJsonAsync<AuthResponseDto>(JsonOptions);

        // Control: Both sessions work before logout
        using var ctrlReq1 = new HttpRequestMessage(HttpMethod.Get, "/api/account/me");
        ctrlReq1.Headers.Authorization = new AuthenticationHeaderValue("Bearer", authSession1.AccessToken);
        var ctrlRes1 = await _client.SendAsync(ctrlReq1);
        Assert.That(ctrlRes1.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var ctrlReq2 = new HttpRequestMessage(HttpMethod.Get, "/api/account/me");
        ctrlReq2.Headers.Authorization = new AuthenticationHeaderValue("Bearer", authSession2!.AccessToken);
        var ctrlRes2 = await _client.SendAsync(ctrlReq2);
        Assert.That(ctrlRes2.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // 2. Session 1 logs out
        using var logoutReq = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout");
        logoutReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", authSession1.AccessToken);
        logoutReq.Content = JsonContent.Create(new { authSession1.RefreshToken });
        var logoutRes = await _client.SendAsync(logoutReq);
        Assert.That(logoutRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // 3. Session 1 access token is revoked immediately -> 401
        using var s1Req = new HttpRequestMessage(HttpMethod.Get, "/api/account/me");
        s1Req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", authSession1.AccessToken);
        var s1Res = await _client.SendAsync(s1Req);
        Assert.That(s1Res.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        // 4. Session 2 remains fully active BEFORE resending logged-out token
        using var s2Req = new HttpRequestMessage(HttpMethod.Get, "/api/account/me");
        s2Req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", authSession2.AccessToken);
        var s2Res = await _client.SendAsync(s2Req);
        Assert.That(s2Res.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var s2RefreshRes = await _client.PostAsJsonAsync("/api/auth/refresh-token", new { authSession2.RefreshToken });
        Assert.That(s2RefreshRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // 5. Resending Session 1 logged-out refresh token -> 401 Auth.RefreshTokenReused
        var resendRes = await _client.PostAsJsonAsync("/api/auth/refresh-token", new { authSession1.RefreshToken });
        var resendDoc = await resendRes.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Multiple(() =>
        {
            Assert.That(resendRes.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
            Assert.That(resendDoc, Is.Not.Null);
            Assert.That(resendDoc!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Auth.RefreshTokenReused"));
        });
    }

    [Test]
    public async Task LogoutClosesCallerSession_WhenRefreshTokenDoesNotExist_AC9()
    {
        // 1. User logs in twice (Session 1, Session 2)
        var (_, email, password, authSession1) = await _client.RegisterAndLoginUserAsync(_factory);

        var login2Res = await _client.PostAsJsonAsync("/api/auth/login", new { Email = email, Password = password });
        Assert.That(login2Res.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var authSession2 = await login2Res.Content.ReadFromJsonAsync<AuthResponseDto>(JsonOptions);

        // 2. Session 1 calls logout with non-existent refresh token in body -> returns 200
        using var logoutReq = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout");
        logoutReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", authSession1.AccessToken);
        logoutReq.Content = JsonContent.Create(new { RefreshToken = $"non_existent_{Guid.NewGuid():N}" });
        var logoutRes = await _client.SendAsync(logoutReq);
        Assert.That(logoutRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // 3. Session 1 access token is revoked immediately -> 401
        using var s1Req = new HttpRequestMessage(HttpMethod.Get, "/api/account/me");
        s1Req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", authSession1.AccessToken);
        var s1Res = await _client.SendAsync(s1Req);
        Assert.That(s1Res.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        // 4. Session 1 real refresh token (not revoked in DB) -> 401 Auth.InvalidRefreshToken (NOT RefreshTokenReused)
        var s1RefreshRes = await _client.PostAsJsonAsync("/api/auth/refresh-token", new { authSession1.RefreshToken });
        var s1Doc = await s1RefreshRes.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Multiple(() =>
        {
            Assert.That(s1RefreshRes.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
            Assert.That(s1Doc, Is.Not.Null);
            Assert.That(s1Doc!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Auth.InvalidRefreshToken"));
        });

        // 5. Session 2 remains fully active AFTER above steps
        using var s2Req = new HttpRequestMessage(HttpMethod.Get, "/api/account/me");
        s2Req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", authSession2!.AccessToken);
        var s2Res = await _client.SendAsync(s2Req);
        Assert.That(s2Res.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var s2RefreshRes = await _client.PostAsJsonAsync("/api/auth/refresh-token", new { authSession2.RefreshToken });
        Assert.That(s2RefreshRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task RefreshToken_RotatedTokenSharesSessionId_AndOldAccessTokenRevokedOnLogout_ADR018_ScenarioA()
    {
        // 1. User logs in -> AccessToken A1, RefreshToken R1
        var (_, _, _, auth) = await _client.RegisterAndLoginUserAsync(_factory);
        var tokenA1 = auth.AccessToken;
        var tokenR1 = auth.RefreshToken;

        // 2. User rotates refresh token -> AccessToken A2, RefreshToken R2
        var refreshRes = await _client.PostAsJsonAsync("/api/auth/refresh-token", new { RefreshToken = tokenR1 });
        Assert.That(refreshRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var rotatedAuth = await refreshRes.Content.ReadFromJsonAsync<AuthResponseDto>(JsonOptions);
        var tokenA2 = rotatedAuth!.AccessToken;
        var tokenR2 = rotatedAuth.RefreshToken;

        // 3. User logs out using AccessToken A2 and RefreshToken R2 -> 200
        using var logoutReq = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout");
        logoutReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokenA2);
        logoutReq.Content = JsonContent.Create(new { RefreshToken = tokenR2 });
        var logoutRes = await _client.SendAsync(logoutReq);
        Assert.That(logoutRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // 4. Old AccessToken A1 (issued before rotation) is also revoked -> 401
        using var oldReq = new HttpRequestMessage(HttpMethod.Get, "/api/account/me");
        oldReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokenA1);
        var oldRes = await _client.SendAsync(oldReq);
        Assert.That(oldRes.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task Logout_TwoUsersIsolation_ADR018_ScenarioB()
    {
        // 1. User A logs in
        var (_, _, _, authA) = await _client.RegisterAndLoginUserAsync(_factory);

        // 2. User B logs in
        var (_, _, _, authB) = await _client.RegisterAndLoginUserAsync(_factory);

        // 3. User A logs out
        using var logoutReq = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout");
        logoutReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", authA.AccessToken);
        logoutReq.Content = JsonContent.Create(new { authA.RefreshToken });
        var logoutRes = await _client.SendAsync(logoutReq);
        Assert.That(logoutRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // 4. User B access token remains valid -> 200
        using var reqB = new HttpRequestMessage(HttpMethod.Get, "/api/account/me");
        reqB.Headers.Authorization = new AuthenticationHeaderValue("Bearer", authB.AccessToken);
        var resB = await _client.SendAsync(reqB);
        Assert.That(resB.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task JwtTokenGenerator_Claims_ContainsSidAndIatMs_MatchingSessionAndClock()
    {
        // Arrange: Anchor time far from system clock (e.g. fixed time in 2026)
        var fixedTime = new DateTimeOffset(2026, 9, 26, 10, 30, 45, 123, TimeSpan.Zero);
        var fakeClock = new FakeTimeProvider(fixedTime);

        using var timeFactory = new CustomWebApplicationFactory(timeProvider: fakeClock);
        using var timeClient = timeFactory.CreateClient();

        var email = $"claims_{Guid.NewGuid():N}@hqscare.com";
        var password = "StrongPassword123!";
        var regRes = await timeClient.PostAsJsonAsync("/api/auth/register", new
        {
            Email = email,
            Password = password,
            FullName = "Claims Test User",
            PhoneNumber = "0912345678"
        });
        Assert.That(regRes.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        // Act: Login to receive access token
        var loginRes = await timeClient.PostAsJsonAsync("/api/auth/login", new { Email = email, Password = password });
        Assert.That(loginRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var auth = await loginRes.Content.ReadFromJsonAsync<AuthResponseDto>(JsonOptions);
        Assert.That(auth, Is.Not.Null);

        // Assert: Read claims from access token
        var jwtHandler = new JwtSecurityTokenHandler();
        var jwt = jwtHandler.ReadJwtToken(auth!.AccessToken);

        var sidClaim = jwt.Claims.FirstOrDefault(c => c.Type == "sid");
        var iatMsClaim = jwt.Claims.FirstOrDefault(c => c.Type == "iat_ms");

        var expectedSeconds = fixedTime.ToUnixTimeSeconds();
        var expectedExpSeconds = fixedTime.AddMinutes(15).ToUnixTimeSeconds();
        var expectedMs = fixedTime.ToUnixTimeMilliseconds();

        var iatSeconds = new DateTimeOffset(DateTime.SpecifyKind(jwt.Payload.IssuedAt, DateTimeKind.Utc)).ToUnixTimeSeconds();
        var nbfSeconds = new DateTimeOffset(DateTime.SpecifyKind(jwt.Payload.ValidFrom, DateTimeKind.Utc)).ToUnixTimeSeconds();
        var expSeconds = new DateTimeOffset(DateTime.SpecifyKind(jwt.Payload.ValidTo, DateTimeKind.Utc)).ToUnixTimeSeconds();

        Assert.Multiple(() =>
        {
            Assert.That(sidClaim, Is.Not.Null, "Access token must contain 'sid' claim.");
            Assert.That(iatMsClaim, Is.Not.Null, "Access token must contain 'iat_ms' claim.");
            Assert.That(iatSeconds, Is.EqualTo(expectedSeconds), "IssuedAt (iat) must match clock seconds.");
            Assert.That(nbfSeconds, Is.EqualTo(expectedSeconds), "NotBefore (nbf) must match clock seconds.");
            Assert.That(expSeconds, Is.EqualTo(expectedExpSeconds), "ValidTo (exp) must match clock + 15 minutes.");
            Assert.That(long.Parse(iatMsClaim!.Value, CultureInfo.InvariantCulture), Is.EqualTo(expectedMs), "iat_ms must match clock milliseconds.");
        });

        Assert.That(Guid.TryParse(sidClaim!.Value, out var sidGuid), Is.True);

        // Verify in DB that SessionId on RefreshToken matches sid in JWT
        using var scope = timeFactory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var user = await db.Users.Include(u => u.RefreshTokens).AsNoTracking().FirstAsync(u => u.Email == email);
        var activeToken = user.RefreshTokens.OrderByDescending(t => t.CreatedAt).First();

        Assert.That(activeToken.SessionId, Is.EqualTo(sidGuid));
    }

    [Test]
    public async Task ChangePassword_WhenCurrentPasswordInvalid_DoesNotRevokeAccessToken_Integration()
    {
        // 1. User registers and logs in
        var (_, _, _, auth) = await _client.RegisterAndLoginUserAsync(_factory);

        // 2. User calls change-password with wrong current password -> 400 Bad Request
        using var changeReq = new HttpRequestMessage(HttpMethod.Post, "/api/account/change-password");
        changeReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        changeReq.Content = JsonContent.Create(new { CurrentPassword = "WrongPassword123!", NewPassword = "NewPassword123!" });
        var changeRes = await _client.SendAsync(changeReq);
        Assert.That(changeRes.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        // 3. User's existing access token must still be valid (RevokeAllAsync must NOT have been called)
        using var meReq = new HttpRequestMessage(HttpMethod.Get, "/api/account/me");
        meReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        var meRes = await _client.SendAsync(meReq);
        Assert.That(meRes.StatusCode, Is.EqualTo(HttpStatusCode.OK),
            "Failed change-password must NOT revoke access token on subsequent authenticated requests.");
    }

    [Test]
    public async Task UpdateUserStatus_WhenCannotDeactivateSelf_DoesNotRevokeAccessToken_Integration()
    {
        // 1. Create and login as Admin
        var (adminId, _, _, adminAuth) = await _client.RegisterAndLoginUserAsync(_factory, role: Roles.Admin);

        // 2. Admin attempts to deactivate self -> 400 Bad Request (CannotDeactivateSelf)
        using var statusReq = new HttpRequestMessage(HttpMethod.Put, $"/api/users/{adminId}/status");
        statusReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminAuth.AccessToken);
        statusReq.Content = JsonContent.Create(new { IsActive = false });
        var statusRes = await _client.SendAsync(statusReq);
        Assert.That(statusRes.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        // 3. Admin's access token must still be valid (RevokeAllAsync must NOT have been called)
        using var meReq = new HttpRequestMessage(HttpMethod.Get, "/api/account/me");
        meReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminAuth.AccessToken);
        var meRes = await _client.SendAsync(meReq);
        Assert.That(meRes.StatusCode, Is.EqualTo(HttpStatusCode.OK),
            "CannotDeactivateSelf failure must NOT revoke access token on subsequent authenticated requests.");
    }

    [Test]
    public async Task DeleteUser_WhenCannotDeleteSelf_DoesNotRevokeAccessToken_Integration()
    {
        // 1. Create and login as Admin
        var (adminId, _, _, adminAuth) = await _client.RegisterAndLoginUserAsync(_factory, role: Roles.Admin);

        // 2. Admin attempts to delete self -> 400 Bad Request (CannotDeleteSelf)
        using var delReq = new HttpRequestMessage(HttpMethod.Delete, $"/api/users/{adminId}");
        delReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminAuth.AccessToken);
        var delRes = await _client.SendAsync(delReq);
        Assert.That(delRes.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        // 3. Admin's access token must still be valid (RevokeAllAsync must NOT have been called)
        using var meReq = new HttpRequestMessage(HttpMethod.Get, "/api/account/me");
        meReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminAuth.AccessToken);
        var meRes = await _client.SendAsync(meReq);
        Assert.That(meRes.StatusCode, Is.EqualTo(HttpStatusCode.OK),
            "CannotDeleteSelf failure must NOT revoke access token on subsequent authenticated requests.");
    }
}
