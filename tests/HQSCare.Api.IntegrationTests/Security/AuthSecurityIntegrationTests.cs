using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Security;
using HQSCare.Application.Features.Auth.Contracts;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Serilog.Core;
using Serilog.Events;

namespace HQSCare.Api.IntegrationTests.Security;

[TestFixture]
public class AuthSecurityIntegrationTests
{
    private static readonly JsonSerializerOptions _jsonOptions = TestJsonOptions.CaseInsensitive;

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

    [Test]
    public async Task Scenario1_SequentialFiveFailedLogins_LocksAccountAndRejectsCorrectPasswordWith403()
    {
        // Arrange: Dedicated test user
        var unique = Guid.NewGuid().ToString("N")[..8];
        var username = $"seq_user_{unique}";
        var email = $"{username}@hqscare.com";
        var password = "CorrectPassword123!";
        await TestAuthHelpers.SeedUserAsync(_factory, username, email, password, fullName: "Security Test User");

        // Act 1: 4 sequential failed logins
        for (var i = 0; i < 4; i++)
        {
            var res = await _client.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = "WrongPassword!" });
            Assert.That(res.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
            var doc = await res.Content.ReadFromJsonAsync<JsonDocument>();
            Assert.That(doc!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("User.InvalidCredentials"));
        }

        // Act 2: 5th failed login hits the lockout threshold -> 403
        var res5th = await _client.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = "WrongPassword!" });
        Assert.That(res5th.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        var doc5th = await res5th.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.That(doc5th!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("User.AccountLockedTemporarily"));

        // Act 3: 6th attempt with CORRECT password during lockout -> still 403
        var resCorrect = await _client.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = password });
        Assert.That(resCorrect.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        var docCorrect = await resCorrect.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.That(docCorrect!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("User.AccountLockedTemporarily"));
    }

    private static int? GetEventId(LogEvent logEvent)
    {
        if (logEvent.Properties.TryGetValue("EventId", out var prop) && prop is StructureValue sv)
        {
            var idProp = sv.Properties.FirstOrDefault(p => p.Name == "Id");
            if (idProp?.Value is ScalarValue scalar && scalar.Value is int id)
            {
                return id;
            }
        }

        return null;
    }

    public sealed class ConcurrencyBarrierState(int targetCount)
    {
        private int _totalCallCount;
        private int _arrivedCount;
        private readonly TaskCompletionSource _allArrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly object _lock = new();

        public int TotalCallCount => _totalCallCount;
        public int ArrivedCount => _arrivedCount;
        public int ArrivedBeforeRelease { get; private set; }

        public bool ShouldWait()
        {
            return Interlocked.Increment(ref _totalCallCount) <= targetCount;
        }

        public async Task SignalAndWaitAsync(TimeSpan timeout, CancellationToken cancellationToken = default)
        {
            Task waitTask;
            lock (_lock)
            {
                _arrivedCount++;
                if (_arrivedCount == targetCount)
                {
                    ArrivedBeforeRelease = _arrivedCount;
                    _allArrived.TrySetResult();
                }

                waitTask = _allArrived.Task;
            }

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var completedTask = await Task.WhenAny(waitTask, Task.Delay(timeout, cts.Token));

            if (completedTask != waitTask)
            {
                throw new TimeoutException($"Barrier timed out after {timeout.TotalSeconds}s waiting for {targetCount} concurrent requests to arrive at RecordFailureAsync.");
            }

            await cts.CancelAsync();
        }
    }

    public sealed class ConcurrencyBarrierLoginAttemptService(
        ILoginAttemptService inner,
        ConcurrencyBarrierState barrierState)
        : ILoginAttemptService
    {
        public int LockoutMinutes => inner.LockoutMinutes;

        public Task<bool> IsLockedOutAsync(string normalizedUsername, CancellationToken ct = default)
        {
            return inner.IsLockedOutAsync(normalizedUsername, ct);
        }

        public async Task<LoginFailureResult> RecordFailureAsync(string normalizedUsername, CancellationToken ct = default)
        {
            if (barrierState.ShouldWait())
            {
                await barrierState.SignalAndWaitAsync(TimeSpan.FromSeconds(30), ct);
            }

            return await inner.RecordFailureAsync(normalizedUsername, ct);
        }

        public Task ResetAsync(string normalizedUsername, CancellationToken ct = default)
        {
            return inner.ResetAsync(normalizedUsername, ct);
        }

        public Task<bool> TryUnlockAsync(string normalizedUsername, CancellationToken ct = default)
        {
            return inner.TryUnlockAsync(normalizedUsername, ct);
        }
    }

    [Test]
    public async Task Scenario2_TenParallelFailedLogins_LocksAccountAndRejectsCorrectPasswordWith403()
    {
        // Arrange
        const int n = 10;
        var barrierState = new ConcurrencyBarrierState(n);
        var sink = new InMemoryLogSink();

        using var baseFactory = new CustomWebApplicationFactory();
        using var factory = baseFactory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<ILogEventSink>(sink);
                var descriptor = services.FirstOrDefault(s => s.ServiceType == typeof(ILoginAttemptService));
                if (descriptor is not null)
                {
                    services.Remove(descriptor);
                    services.AddScoped<ILoginAttemptService>(sp =>
                    {
                        var inner = (ILoginAttemptService)ActivatorUtilities.GetServiceOrCreateInstance(sp, descriptor.ImplementationType!);
                        return new ConcurrencyBarrierLoginAttemptService(inner, barrierState);
                    });
                }
            });
        });

        using var client = factory.CreateClient();

        var unique = Guid.NewGuid().ToString("N")[..8];
        var username = $"parallel10_{unique}";
        var email = $"{username}@hqscare.com";
        var password = "CorrectPassword123!";
        await TestAuthHelpers.SeedUserAsync(factory, username, email, password, fullName: "Security Test User");

        // Act 1: 10 parallel failed login attempts
        var tasks = Enumerable.Range(0, n)
            .Select(_ => client.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = "WrongPassword!" }))
            .ToArray();

        var responses = await Task.WhenAll(tasks);

        // Assert: barrier, responses count and status codes
        Assert.That(barrierState.ArrivedBeforeRelease, Is.EqualTo(n));

        var unauthorizedResponses = responses.Where(r => r.StatusCode == HttpStatusCode.Unauthorized).ToList();
        var forbiddenResponses = responses.Where(r => r.StatusCode == HttpStatusCode.Forbidden).ToList();
        Assert.That(unauthorizedResponses, Has.Count.EqualTo(4));
        Assert.That(forbiddenResponses, Has.Count.EqualTo(n - 4));

        foreach (var r in unauthorizedResponses)
        {
            var doc = await r.Content.ReadFromJsonAsync<JsonDocument>();
            Assert.That(doc!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("User.InvalidCredentials"));
        }

        foreach (var r in forbiddenResponses)
        {
            var doc = await r.Content.ReadFromJsonAsync<JsonDocument>();
            Assert.That(doc!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("User.AccountLockedTemporarily"));
        }

        // Security events in sink immediately after parallel phase, before final login
        var securityEvents = sink.Events
            .Select(GetEventId)
            .Where(id => id is >= 9001 and <= 9099)
            .Select(id => id!.Value)
            .ToList();

        Assert.That(securityEvents.Count(id => id == 9001), Is.EqualTo(4));
        Assert.That(securityEvents.Count(id => id == 9002), Is.EqualTo(1));
        Assert.That(securityEvents.Count(id => id == 9003), Is.EqualTo(n - 5));
        Assert.That(securityEvents, Has.Count.EqualTo(4 + 1 + (n - 5)));

        // Act 2: Login with CORRECT password after parallel failures -> 403
        var resCorrect = await client.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = password });
        Assert.That(resCorrect.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        var docCorrect = await resCorrect.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.That(docCorrect!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("User.AccountLockedTemporarily"));
    }

    [Test]
    public async Task Scenario3_ExactlyFiveParallelFailedLogins_LocksAccountAndRejectsCorrectPasswordWith403()
    {
        // Arrange
        const int n = 5;
        var barrierState = new ConcurrencyBarrierState(n);
        var sink = new InMemoryLogSink();

        using var baseFactory = new CustomWebApplicationFactory();
        using var factory = baseFactory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<ILogEventSink>(sink);
                var descriptor = services.FirstOrDefault(s => s.ServiceType == typeof(ILoginAttemptService));
                if (descriptor is not null)
                {
                    services.Remove(descriptor);
                    services.AddScoped<ILoginAttemptService>(sp =>
                    {
                        var inner = (ILoginAttemptService)ActivatorUtilities.GetServiceOrCreateInstance(sp, descriptor.ImplementationType!);
                        return new ConcurrencyBarrierLoginAttemptService(inner, barrierState);
                    });
                }
            });
        });

        using var client = factory.CreateClient();

        var unique = Guid.NewGuid().ToString("N")[..8];
        var username = $"parallel5_{unique}";
        var email = $"{username}@hqscare.com";
        var password = "CorrectPassword123!";
        await TestAuthHelpers.SeedUserAsync(factory, username, email, password, fullName: "Security Test User");

        // Act 1: Exactly 5 parallel failed login attempts
        var tasks = Enumerable.Range(0, n)
            .Select(_ => client.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = "WrongPassword!" }))
            .ToArray();

        var responses = await Task.WhenAll(tasks);

        // Assert: barrier, responses count and status codes
        Assert.That(barrierState.ArrivedBeforeRelease, Is.EqualTo(n));

        var unauthorizedResponses = responses.Where(r => r.StatusCode == HttpStatusCode.Unauthorized).ToList();
        var forbiddenResponses = responses.Where(r => r.StatusCode == HttpStatusCode.Forbidden).ToList();
        Assert.That(unauthorizedResponses, Has.Count.EqualTo(4));
        Assert.That(forbiddenResponses, Has.Count.EqualTo(n - 4));

        foreach (var r in unauthorizedResponses)
        {
            var doc = await r.Content.ReadFromJsonAsync<JsonDocument>();
            Assert.That(doc!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("User.InvalidCredentials"));
        }

        foreach (var r in forbiddenResponses)
        {
            var doc = await r.Content.ReadFromJsonAsync<JsonDocument>();
            Assert.That(doc!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("User.AccountLockedTemporarily"));
        }

        // Security events in sink immediately after parallel phase, before final login
        var securityEvents = sink.Events
            .Select(GetEventId)
            .Where(id => id is >= 9001 and <= 9099)
            .Select(id => id!.Value)
            .ToList();

        Assert.That(securityEvents.Count(id => id == 9001), Is.EqualTo(4));
        Assert.That(securityEvents.Count(id => id == 9002), Is.EqualTo(1));
        Assert.That(securityEvents.Count(id => id == 9003), Is.EqualTo(n - 5));
        Assert.That(securityEvents, Has.Count.EqualTo(4 + 1 + (n - 5)));

        // Act 2: Login with CORRECT password -> MUST be locked (403), proving zero counter loss in Redis Lua
        var resCorrect = await client.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = password });
        Assert.That(resCorrect.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        var docCorrect = await resCorrect.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.That(docCorrect!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("User.AccountLockedTemporarily"));
    }

    [Test]
    public async Task Scenario4_NonExistentEmail_BehavesIdenticallyToExistingAccount()
    {
        // Arrange: Username that does not exist in DB
        var nonExistentUsername = $"ghost_{Guid.NewGuid():N}"[..15];

        // Act 1: 4 failed attempts -> 401
        for (var i = 0; i < 4; i++)
        {
            var res = await _client.PostAsJsonAsync("/api/auth/login", new { Identifier = nonExistentUsername, Password = "AnyPassword123!" });
            Assert.That(res.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
            var doc = await res.Content.ReadFromJsonAsync<JsonDocument>();
            Assert.That(doc!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("User.InvalidCredentials"));
        }

        // Act 2: 5th failed attempt -> 403
        var res5th = await _client.PostAsJsonAsync("/api/auth/login", new { Identifier = nonExistentUsername, Password = "AnyPassword123!" });
        Assert.That(res5th.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        var doc5th = await res5th.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.That(doc5th!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("User.AccountLockedTemporarily"));

        // Act 3: Subsequent attempt -> still 403
        var res6th = await _client.PostAsJsonAsync("/api/auth/login", new { Identifier = nonExistentUsername, Password = "AnyPassword123!" });
        Assert.That(res6th.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task Scenario5_TokenRotationAndReuse_RevokesEntireFamilyOnRedis()
    {
        // Arrange: Seed and login to obtain token A
        var unique = Guid.NewGuid().ToString("N")[..8];
        var username = $"reuse_{unique}";
        var email = $"{username}@hqscare.com";
        var password = "StrongPassword123!";
        await TestAuthHelpers.SeedUserAsync(_factory, username, email, password, fullName: "Security Test User");

        var loginRes = await _client.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = password });
        var authA = await loginRes.Content.ReadFromJsonAsync<AuthResponse>(_jsonOptions);
        Assert.That(authA, Is.Not.Null);
        var tokenA = authA!.RefreshToken;

        // Act 1: Normal rotation with token A -> returns token B
        var refreshRes1 = await _client.PostAsJsonAsync("/api/auth/refresh-token", new { RefreshToken = tokenA });
        Assert.That(refreshRes1.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var authB = await refreshRes1.Content.ReadFromJsonAsync<AuthResponse>(_jsonOptions);
        Assert.That(authB, Is.Not.Null);
        var tokenB = authB!.RefreshToken;
        Assert.That(tokenB, Is.Not.EqualTo(tokenA));

        // Act 2: Attacker/victim reuses token A -> returns 401 Auth.RefreshTokenReused
        var reuseRes = await _client.PostAsJsonAsync("/api/auth/refresh-token", new { RefreshToken = tokenA });
        Assert.That(reuseRes.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        var reuseDoc = await reuseRes.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.That(reuseDoc!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Auth.RefreshTokenReused"));

        // Act 3: Subsequent attempt to use token B -> returns 401 Auth.InvalidRefreshToken (entire family killed via Redis cutoff)
        var tokenBRes = await _client.PostAsJsonAsync("/api/auth/refresh-token", new { RefreshToken = tokenB });
        Assert.That(tokenBRes.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        var tokenBDoc = await tokenBRes.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.That(tokenBDoc!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Auth.InvalidRefreshToken"));
    }

    [Test]
    public async Task Scenario6_TemporaryPasswordLockout_DoesNotKillActiveValidRefreshSessions()
    {
        // Arrange: Legitimate user logs in and obtains active refresh token
        var unique = Guid.NewGuid().ToString("N")[..8];
        var username = $"session_{unique}";
        var email = $"{username}@hqscare.com";
        var password = "LegitPassword123!";
        await TestAuthHelpers.SeedUserAsync(_factory, username, email, password, fullName: "Security Test User");

        var loginRes = await _client.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = password });
        var auth = await loginRes.Content.ReadFromJsonAsync<AuthResponse>(_jsonOptions);
        Assert.That(auth, Is.Not.Null);
        var activeRefreshToken = auth!.RefreshToken;

        // Act 1: Attacker tries 5 wrong passwords -> locks the account for password login
        for (var i = 0; i < 5; i++)
        {
            await _client.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = "WrongPassword!" });
        }

        // Verify password login is locked
        var checkLogin = await _client.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = password });
        Assert.That(checkLogin.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));

        // Act 2: Legitimate user refreshes existing valid session -> MUST succeed (200 OK)
        var refreshRes = await _client.PostAsJsonAsync("/api/auth/refresh-token", new { RefreshToken = activeRefreshToken });
        Assert.That(refreshRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var refreshedAuth = await refreshRes.Content.ReadFromJsonAsync<AuthResponse>(_jsonOptions);
        Assert.Multiple(() =>
        {
            Assert.That(refreshedAuth, Is.Not.Null);
            Assert.That(refreshedAuth!.AccessToken, Is.Not.Empty);
            Assert.That(refreshedAuth.RefreshToken, Is.Not.Empty);
            Assert.That(refreshedAuth.RefreshToken, Is.Not.EqualTo(activeRefreshToken));
        });
    }

    [Test]
    public async Task Scenario7_RateLimiting_ExceedingLimitReturns429WithRetryAfterAndProblemDetails()
    {
        // Arrange: Dedicated factory with low rate limit (PermitLimit = 2)
        using var limitedFactory = new CustomWebApplicationFactory(permitLimit: 2);

        using var client = limitedFactory.CreateClient();

        var dummyPayload = new { Identifier = "ratelimit_user", Password = "SomePassword123!" };

        // Act 1: 1st and 2nd requests -> within limit (2 permits)
        var res1 = await client.PostAsJsonAsync("/api/auth/login", dummyPayload);
        var res2 = await client.PostAsJsonAsync("/api/auth/login", dummyPayload);

        Assert.That(res1.StatusCode, Is.Not.EqualTo(HttpStatusCode.TooManyRequests));
        Assert.That(res2.StatusCode, Is.Not.EqualTo(HttpStatusCode.TooManyRequests));

        // Act 2: 3rd request -> exceeds limit -> 429 TooManyRequests
        var res3 = await client.PostAsJsonAsync("/api/auth/login", dummyPayload);

        // Assert
        await Assert.MultipleAsync(async () =>
        {
            Assert.That(res3.StatusCode, Is.EqualTo(HttpStatusCode.TooManyRequests));
            Assert.That(res3.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
            Assert.That(res3.Headers.RetryAfter, Is.Not.Null);

            var doc = await res3.Content.ReadFromJsonAsync<JsonDocument>();
            Assert.That(doc, Is.Not.Null);
            var root = doc!.RootElement;
            Assert.That(root.GetProperty("status").GetInt32(), Is.EqualTo(429));
            Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Common.TooManyRequests"));
            Assert.That(root.GetProperty("title").GetString(), Is.EqualTo("Too Many Requests"));
            Assert.That(root.TryGetProperty("traceId", out _), Is.True);
        });
    }

    [Test]
    public async Task RateLimiting_EachPolicyEnforcesItsOwnConfiguredLimit()
    {
        // Arrange: Cấu hình hạn mức riêng biệt cho từng policy
        // Login = 1, RefreshToken = 2
        using var factory = new CustomWebApplicationFactory();
        using var customFactory = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("RateLimiting:Policies:Login:PermitLimit", "1");
            builder.UseSetting("RateLimiting:Policies:RefreshToken:PermitLimit", "2");
        });

        using var client = customFactory.CreateClient();

        var dummyLogin = new { Identifier = $"dummy_{Guid.NewGuid():N}"[..12], Password = "SomePassword123!" };
        var dummyRefresh = new { RefreshToken = Guid.NewGuid().ToString() };

        // 1. Kiểm chứng policy Login (PermitLimit = 1):
        // Lần 1: trong hạn mức (không phải 429)
        var login1 = await client.PostAsJsonAsync("/api/auth/login", dummyLogin);
        Assert.That(login1.StatusCode, Is.Not.EqualTo(HttpStatusCode.TooManyRequests));

        // Lần 2: vượt hạn mức 1 permit -> 429 TooManyRequests
        var login2 = await client.PostAsJsonAsync("/api/auth/login", dummyLogin);
        Assert.That(login2.StatusCode, Is.EqualTo(HttpStatusCode.TooManyRequests));

        // 2. Kiểm chứng policy RefreshToken (PermitLimit = 2) vẫn độc lập với Login:
        // Lần 1 và lần 2: trong hạn mức 2 permits (không phải 429)
        var refresh1 = await client.PostAsJsonAsync("/api/auth/refresh-token", dummyRefresh);
        var refresh2 = await client.PostAsJsonAsync("/api/auth/refresh-token", dummyRefresh);
        Assert.That(refresh1.StatusCode, Is.Not.EqualTo(HttpStatusCode.TooManyRequests));
        Assert.That(refresh2.StatusCode, Is.Not.EqualTo(HttpStatusCode.TooManyRequests));

        // Lần 3: vượt hạn mức 2 permits -> 429 TooManyRequests
        var refresh3 = await client.PostAsJsonAsync("/api/auth/refresh-token", dummyRefresh);
        Assert.That(refresh3.StatusCode, Is.EqualTo(HttpStatusCode.TooManyRequests));
    }

    [Test]
    public async Task Scenario8_AuthErrors_Return401Unauthorized()
    {
        // Act 1: Wrong password on registered user
        var unique = Guid.NewGuid().ToString("N")[..8];
        var username = $"unauth_{unique}";
        var email = $"{username}@hqscare.com";
        await TestAuthHelpers.SeedUserAsync(_factory, username, email, "Password123!", fullName: "Security Test User");
        var loginWrongPw = await _client.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = "WrongPassword!" });
        var doc1 = await loginWrongPw.Content.ReadFromJsonAsync<JsonDocument>();

        // Act 2: Invalid refresh token
        var refreshInvalid = await _client.PostAsJsonAsync("/api/auth/refresh-token", new { RefreshToken = "invalid_token_string" });
        var doc2 = await refreshInvalid.Content.ReadFromJsonAsync<JsonDocument>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(loginWrongPw.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
            Assert.That(doc1!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("User.InvalidCredentials"));

            Assert.That(refreshInvalid.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
            Assert.That(doc2!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Auth.InvalidRefreshToken"));
        });
    }

    [Test]
    public async Task Scenario9_SuccessfulLogin_ResetsFailedLoginCounter()
    {
        // Arrange: Dedicated test user
        var unique = Guid.NewGuid().ToString("N")[..8];
        var username = $"login_reset_{unique}";
        var email = $"{username}@hqscare.com";
        var password = "CorrectPassword123!";
        await TestAuthHelpers.SeedUserAsync(_factory, username, email, password, fullName: "Security Test User");

        // Act 1: 4 sequential failed logins -> all return 401
        for (var i = 0; i < 4; i++)
        {
            var res = await _client.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = "WrongPassword!" });
            Assert.That(res.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
            var doc = await res.Content.ReadFromJsonAsync<JsonDocument>();
            Assert.That(doc!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("User.InvalidCredentials"));
        }

        // Act 2: Login with CORRECT password -> returns 200 OK and resets counter in Redis
        var loginSuccess = await _client.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = password });
        Assert.That(loginSuccess.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var authData = await loginSuccess.Content.ReadFromJsonAsync<AuthResponse>(_jsonOptions);
        Assert.Multiple(() =>
        {
            Assert.That(authData, Is.Not.Null);
            Assert.That(authData!.AccessToken, Is.Not.Empty);
            Assert.That(authData.RefreshToken, Is.Not.Empty);
        });

        // Act 3: 4 sequential failed logins after reset -> all MUST return 401 (proves counter was reset to 0, not 4+1)
        for (var i = 0; i < 4; i++)
        {
            var res = await _client.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = "WrongPassword!" });
            Assert.That(res.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
            var doc = await res.Content.ReadFromJsonAsync<JsonDocument>();
            Assert.That(doc!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("User.InvalidCredentials"));
        }

        // Act 4: 5th failed login after reset -> hits lockout threshold -> returns 403 (proves counter is still active)
        var res5th = await _client.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = "WrongPassword!" });
        Assert.That(res5th.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        var doc5th = await res5th.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.That(doc5th!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("User.AccountLockedTemporarily"));
    }

    [Test]
    public async Task Scenario10_LogoutReuse_TriggersFamilyRevocationAndRejectsOtherSessions()
    {
        // Arrange: Dedicated test user
        var unique = Guid.NewGuid().ToString("N")[..8];
        var username = $"logout_reuse_{unique}";
        var email = $"{username}@hqscare.com";
        var password = "StrongPassword123!";
        await TestAuthHelpers.SeedUserAsync(_factory, username, email, password, fullName: "Security Test User");

        // Act 1: Login session 1 (P1)
        var loginRes1 = await _client.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = password });
        Assert.That(loginRes1.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var authP1 = await loginRes1.Content.ReadFromJsonAsync<AuthResponse>(_jsonOptions);
        Assert.That(authP1, Is.Not.Null);
        var tokenP1 = authP1!.RefreshToken;

        // Act 2: Login session 2 (P2)
        var loginRes2 = await _client.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = password });
        Assert.That(loginRes2.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var authP2 = await loginRes2.Content.ReadFromJsonAsync<AuthResponse>(_jsonOptions);
        Assert.That(authP2, Is.Not.Null);
        var tokenP2 = authP2!.RefreshToken;
        Assert.That(tokenP2, Is.Not.EqualTo(tokenP1));

        // Act 3: Logout session 1 with token P1
        using var logoutReq = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout")
        {
            Content = JsonContent.Create(new { RefreshToken = tokenP1 })
        };
        logoutReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", authP1.AccessToken);
        var logoutRes = await _client.SendAsync(logoutReq);
        Assert.That(logoutRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // Act 4: Re-send logged-out refresh token P1 -> 401 Auth.RefreshTokenReused
        var reuseRes = await _client.PostAsJsonAsync("/api/auth/refresh-token", new { RefreshToken = tokenP1 });
        var reuseDoc = await reuseRes.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Multiple(() =>
        {
            Assert.That(reuseRes.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
            Assert.That(reuseDoc, Is.Not.Null);
            Assert.That(reuseDoc!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Auth.RefreshTokenReused"));
        });

        // Act 5: Subsequent attempt to use session 2 refresh token P2 -> 401 (family revoked)
        var p2Res = await _client.PostAsJsonAsync("/api/auth/refresh-token", new { RefreshToken = tokenP2 });
        var p2Doc = await p2Res.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.Multiple(() =>
        {
            Assert.That(p2Res.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
            Assert.That(p2Doc, Is.Not.Null);
            Assert.That(p2Doc!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Auth.InvalidRefreshToken"));
        });
    }

    [Test]
    public async Task Scenario11_LogoutOwnership_UserCannotRevokeOtherUsersToken_AndNonExistentTokenReturns200()
    {
        // Arrange: Dedicated test users A and B
        var uniqueA = Guid.NewGuid().ToString("N")[..8];
        var uniqueB = Guid.NewGuid().ToString("N")[..8];
        var usernameA = $"logout_owner_a_{uniqueA}";
        var usernameB = $"logout_owner_b_{uniqueB}";
        var emailA = $"{usernameA}@hqscare.com";
        var emailB = $"{usernameB}@hqscare.com";
        var password = "StrongPassword123!";

        await TestAuthHelpers.SeedUserAsync(_factory, usernameA, emailA, password, fullName: "Security Test User");
        await TestAuthHelpers.SeedUserAsync(_factory, usernameB, emailB, password, fullName: "Security Test User");

        // Login User A
        var loginResA = await _client.PostAsJsonAsync("/api/auth/login", new { Identifier = usernameA, Password = password });
        Assert.That(loginResA.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var authA = await loginResA.Content.ReadFromJsonAsync<AuthResponse>(_jsonOptions);
        Assert.That(authA, Is.Not.Null);

        // Login User B
        var loginResB = await _client.PostAsJsonAsync("/api/auth/login", new { Identifier = usernameB, Password = password });
        Assert.That(loginResB.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var authB = await loginResB.Content.ReadFromJsonAsync<AuthResponse>(_jsonOptions);
        Assert.That(authB, Is.Not.Null);
        var tokenB = authB!.RefreshToken;

        // Act 1: User A attempts to logout using User B's token
        using var logoutOtherReq = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout")
        {
            Content = JsonContent.Create(new { RefreshToken = tokenB })
        };
        logoutOtherReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", authA!.AccessToken);
        var logoutOtherRes = await _client.SendAsync(logoutOtherReq);

        // Assert 1: Logout returns 200 OK (no leakage)
        Assert.That(logoutOtherRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // Act 2 & Assert 2: User B can still refresh with token B (it was not revoked)
        var refreshResB = await _client.PostAsJsonAsync("/api/auth/refresh-token", new { RefreshToken = tokenB });
        Assert.That(refreshResB.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var newAuthB = await refreshResB.Content.ReadFromJsonAsync<AuthResponse>(_jsonOptions);
        Assert.Multiple(() =>
        {
            Assert.That(newAuthB, Is.Not.Null);
            Assert.That(newAuthB!.AccessToken, Is.Not.Empty);
            Assert.That(newAuthB.RefreshToken, Is.Not.Empty);
        });

        // Act 3 & Assert 3: User A attempts to logout with a non-existent token -> returns 200 OK
        // Re-authenticate User A because Act 1 closed User A's session per immediate session revocation
        var loginResA2 = await _client.PostAsJsonAsync("/api/auth/login", new { Identifier = usernameA, Password = password });
        Assert.That(loginResA2.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var authA2 = await loginResA2.Content.ReadFromJsonAsync<AuthResponse>(_jsonOptions);
        Assert.That(authA2, Is.Not.Null);

        using var logoutNonExistentReq = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout")
        {
            Content = JsonContent.Create(new { RefreshToken = $"non_existent_token_{Guid.NewGuid():N}" })
        };
        logoutNonExistentReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", authA2!.AccessToken);
        var logoutNonExistentRes = await _client.SendAsync(logoutNonExistentReq);
        Assert.That(logoutNonExistentRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }
}
