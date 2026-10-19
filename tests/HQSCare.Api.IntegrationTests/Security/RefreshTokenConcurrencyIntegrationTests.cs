using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Auth.DTOs;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Security;

[TestFixture]
public class RefreshTokenConcurrencyIntegrationTests
{
    private static readonly JsonSerializerOptions JsonOptions = TestJsonOptions.CaseInsensitive;

    public sealed class ConcurrencyBarrierState
    {
        private int _totalCallCount;
        private int _arrivedCount;
        private readonly TaskCompletionSource _bothArrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly object _lock = new();

        public int TotalCallCount => _totalCallCount;
        public int ArrivedCount => _arrivedCount;
        public int ArrivedBeforeRelease { get; private set; }

        public bool ShouldWait()
        {
            return Interlocked.Increment(ref _totalCallCount) <= 2;
        }

        public async Task SignalAndWaitAsync(TimeSpan timeout, CancellationToken cancellationToken = default)
        {
            Task waitTask;
            lock (_lock)
            {
                _arrivedCount++;
                if (_arrivedCount == 2)
                {
                    ArrivedBeforeRelease = _arrivedCount;
                    _bothArrived.TrySetResult();
                }

                waitTask = _bothArrived.Task;
            }

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var completedTask = await Task.WhenAny(waitTask, Task.Delay(timeout, cts.Token));

            if (completedTask != waitTask)
            {
                throw new TimeoutException($"Barrier timed out after {timeout.TotalSeconds}s waiting for 2 concurrent requests to arrive at IsRevokedAsync.");
            }

            await cts.CancelAsync();
        }
    }

    public sealed class ConcurrencyBarrierTokenRevocationService(
        ITokenRevocationService inner,
        ConcurrencyBarrierState barrierState)
        : ITokenRevocationService
    {
        public async Task<bool> IsRevokedAsync(Guid userId, DateTimeOffset tokenCreatedAt, CancellationToken ct = default)
        {
            if (barrierState.ShouldWait())
            {
                await barrierState.SignalAndWaitAsync(TimeSpan.FromSeconds(5), ct);
            }

            return await inner.IsRevokedAsync(userId, tokenCreatedAt, ct);
        }

        public Task RevokeAllAsync(Guid userId, DateTimeOffset revokedAt, CancellationToken ct = default)
        {
            return inner.RevokeAllAsync(userId, revokedAt, ct);
        }

        public Task RevokeSessionAsync(Guid userId, Guid sessionId, DateTimeOffset revokedAt, CancellationToken ct = default)
        {
            return inner.RevokeSessionAsync(userId, sessionId, revokedAt, ct);
        }

        public Task<bool> IsSessionRevokedAsync(Guid userId, Guid sessionId, CancellationToken ct = default)
        {
            return inner.IsSessionRevokedAsync(userId, sessionId, ct);
        }

        public Task<bool> IsAccessTokenRevokedAsync(Guid userId, Guid sessionId, long iatMs, CancellationToken ct = default)
        {
            return inner.IsAccessTokenRevokedAsync(userId, sessionId, iatMs, ct);
        }
    }

    [Test]
    public async Task RefreshToken_ConcurrentRequestsWithSameToken_OnlyOneSucceeds_OtherGets409_AndOriginalTokenReuseWorks()
    {
        // Arrange: Dedicated barrier state and isolated WebApplicationFactory
        var barrierState = new ConcurrencyBarrierState();

        using var baseFactory = new CustomWebApplicationFactory();
        using var factory = baseFactory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                var descriptor = services.FirstOrDefault(s => s.ServiceType == typeof(ITokenRevocationService));
                if (descriptor is not null)
                {
                    services.Remove(descriptor);
                    services.AddScoped<ITokenRevocationService>(sp =>
                    {
                        var inner = (ITokenRevocationService)ActivatorUtilities.GetServiceOrCreateInstance(sp, descriptor.ImplementationType!);
                        return new ConcurrencyBarrierTokenRevocationService(inner, barrierState);
                    });
                }
            });
        });

        using var client1 = factory.CreateClient();
        using var client2 = factory.CreateClient();

        // 1. Register a dedicated user
        var email = $"concurrent_{Guid.NewGuid():N}@hqscare.com";
        var password = "StrongPassword123!";
        var registerRes = await client1.PostAsJsonAsync("/api/auth/register", new
        {
            Email = email,
            Password = password,
            FullName = "Concurrent User"
        });
        Assert.That(registerRes.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        // 2. Login to get initial refresh token
        var loginRes = await client1.PostAsJsonAsync("/api/auth/login", new
        {
            Email = email,
            Password = password
        });
        Assert.That(loginRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var authData = await loginRes.Content.ReadFromJsonAsync<AuthResponseDto>(JsonOptions);
        Assert.That(authData, Is.Not.Null);
        var initialRefreshToken = authData!.RefreshToken;

        // 3. Send 2 parallel refresh requests with the EXACT SAME refresh token
        var refreshPayload = new { RefreshToken = initialRefreshToken };
        var task1 = client1.PostAsJsonAsync("/api/auth/refresh-token", refreshPayload);
        var task2 = client2.PostAsJsonAsync("/api/auth/refresh-token", refreshPayload);

        var responses = await Task.WhenAll(task1, task2);

        // 4. Assert barrier confirmed exactly 2 calls reached barrier before it opened
        Assert.That(barrierState.ArrivedBeforeRelease, Is.EqualTo(2),
            "Barrier must confirm exactly 2 concurrent requests reached IsRevokedAsync before opening.");

        // 5. Assert: One must be 200 OK, the other must be 409 Conflict
        var statusCodes = responses.Select(r => r.StatusCode).ToList();
        Assert.That(statusCodes, Does.Contain(HttpStatusCode.OK), "Exactly one request must succeed with 200 OK.");
        Assert.That(statusCodes, Does.Contain(HttpStatusCode.Conflict), "The concurrent request must fail with 409 Conflict.");

        // 6. Assert 409 response has ProblemDetails with Common.ConcurrencyConflict
        var conflictResponse = responses.First(r => r.StatusCode == HttpStatusCode.Conflict);
        var problem = await conflictResponse.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.That(problem, Is.Not.Null);
        var errorCode = problem!.RootElement.GetProperty("errorCode").GetString();
        Assert.That(errorCode, Is.EqualTo("Common.ConcurrencyConflict"));

        // 7. Assert child token from winning request can refresh successfully (409 did not kill session)
        var successResponse = responses.First(r => r.StatusCode == HttpStatusCode.OK);
        var successData = await successResponse.Content.ReadFromJsonAsync<AuthResponseDto>(JsonOptions);
        Assert.That(successData, Is.Not.Null);
        var childRefreshToken = successData!.RefreshToken;

        var childRefreshRes = await client1.PostAsJsonAsync("/api/auth/refresh-token", new { RefreshToken = childRefreshToken });
        Assert.That(childRefreshRes.StatusCode, Is.EqualTo(HttpStatusCode.OK),
            "Child token of winning request must remain valid and refresh successfully (409 must not revoke session).");

        // 8. Assert reuse detection: sending initial token again results in 401 Auth.RefreshTokenReused
        var reuseRes = await client1.PostAsJsonAsync("/api/auth/refresh-token", new { RefreshToken = initialRefreshToken });
        Assert.That(reuseRes.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        var reuseProblem = await reuseRes.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.That(reuseProblem, Is.Not.Null);
        var reuseErrorCode = reuseProblem!.RootElement.GetProperty("errorCode").GetString();
        Assert.That(reuseErrorCode, Is.EqualTo("Auth.RefreshTokenReused"));
    }
}
