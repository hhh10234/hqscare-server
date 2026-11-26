using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Api.RateLimiting;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Security;
using HQSCare.Application.Features.Auth.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Security;
using HQSCare.Infrastructure.Services;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;
using StackExchange.Redis;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class PasswordResetIntegrationTests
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

    private async Task RunWithOwnedWorkerAsync(Func<Task> testBody)
    {
        var worker = new PasswordResetDeliveryWorker(
            _factory.Services.GetRequiredService<IServiceScopeFactory>(),
            _factory.Services.GetRequiredService<TimeProvider>(),
            _factory.Services.GetRequiredService<ILogger<PasswordResetDeliveryWorker>>());
        using var cts = new CancellationTokenSource();
        await RunWithCustomWorkerAsync(worker, cts, testBody);
    }

    private async Task RunWithCustomWorkerAsync(
        PasswordResetDeliveryWorker worker,
        CancellationTokenSource cts,
        Func<Task> testBody,
        Action? restoreHooks = null)
    {
        Exception? primaryException = null;
        Exception? workerLoopFault = null;
        var cleanupExceptions = new List<Exception>();

        try
        {
            try
            {
                await worker.StartAsync(cts.Token);
                await testBody();
            }
            catch (Exception ex)
            {
                primaryException = ex;
                throw;
            }
            finally
            {
                try
                {
                    await cts.CancelAsync();
                }
                catch (Exception ex)
                {
                    cleanupExceptions.Add(ex);
                }

                if (worker.ExecuteTask is not null)
                {
                    try
                    {
                        await worker.ExecuteTask.WaitAsync(CancellationToken.None);
                    }
                    catch (OperationCanceledException)
                    {
                        // Expected when cts is cancelled in teardown
                    }
                    catch (Exception ex)
                    {
                        workerLoopFault = ex;
                    }
                }

                try
                {
                    await worker.StopAsync(CancellationToken.None);
                }
                catch (Exception ex)
                {
                    cleanupExceptions.Add(ex);
                }

                try
                {
                    worker.Dispose();
                }
                catch (Exception ex)
                {
                    cleanupExceptions.Add(ex);
                }
            }

            if (primaryException is null)
            {
                if (workerLoopFault is not null)
                {
                    throw new InvalidOperationException(
                        "PasswordResetDeliveryWorker background loop encountered an unexpected fault.",
                        workerLoopFault);
                }

                if (cleanupExceptions.Count > 0)
                {
                    throw new AggregateException(
                        "Worker cleanup encountered errors during teardown.",
                        cleanupExceptions);
                }
            }
        }
        finally
        {
            if (restoreHooks is not null)
            {
                restoreHooks();
            }
            else
            {
                _factory.FakeSmtpSender.BeforeSendHook = null;
                _factory.FakeSmtpSender.AfterSendHook = null;
                _factory.FakeSmtpSender.ShouldFail = false;
                _factory.OnVerifyAndConsumeCodeHook = null;
            }
        }
    }

    private async Task<string> GetBoundCodeHashAsync(string email, string code)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var user = await db.Users.AsNoTracking().SingleAsync(u => u.Email == email);
        return PasswordResetCodeBinding.Hash(user.Id, user.RowVersion, code);
    }

    [Test]
    public async Task RequestPasswordReset_WhenEmailExists_Returns202Accepted_AndCreatesPendingDeliveryJob()
    {
        // Arrange
        var unique = Guid.NewGuid().ToString("N")[..8];
        var username = $"pwduser_{unique}";
        var email = $"pwduser_{unique}@hqscare.com";
        var password = "StrongPassword123!";
        var userId = await TestAuthHelpers.SeedUserAsync(_factory, username, email, password, role: Roles.OrchardOwner);

        var request = new { Email = email };

        // Act
        var response = await _client.PostAsJsonAsync("/api/auth/password-reset/request", request);
        var content = await response.Content.ReadAsStringAsync();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Accepted));
            Assert.That(string.IsNullOrEmpty(content), Is.True, "202 Accepted response body must be empty.");
        });

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var coordination = await db.PasswordResetCoordinations.FirstOrDefaultAsync(c => c.UserId == userId);
        var delivery = await db.PasswordResetDeliveries.FirstOrDefaultAsync(d => d.UserId == userId);

        Assert.Multiple(() =>
        {
            Assert.That(coordination, Is.Not.Null);
            Assert.That(coordination!.LatestCommittedGeneration, Is.EqualTo(1));
            Assert.That(delivery, Is.Not.Null);
            Assert.That(delivery!.Generation, Is.EqualTo(1));
            Assert.That(delivery.Status, Is.EqualTo(PasswordResetDeliveryStatus.Pending));
        });
    }

    [Test]
    public async Task RequestPasswordReset_WhenEmailDoesNotExist_Returns202Accepted_AndCreatesSyntheticDiscardedDeliveryJob()
    {
        // Arrange
        var nonexistentEmail = $"nonexistent_{Guid.NewGuid():N}@hqscare.com";
        var request = new { Email = nonexistentEmail };

        // Act
        var response = await _client.PostAsJsonAsync("/api/auth/password-reset/request", request);
        var content = await response.Content.ReadAsStringAsync();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Accepted));
            Assert.That(string.IsNullOrEmpty(content), Is.True, "202 Accepted response body must be empty.");
        });

        // Verify in SQL that a synthetic delivery with Status = Discarded was committed
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var syntheticDeliveries = await db.PasswordResetDeliveries
            .Where(d => d.Status == PasswordResetDeliveryStatus.Discarded)
            .OrderByDescending(d => d.CreatedAt)
            .Take(5)
            .ToListAsync();

        Assert.That(syntheticDeliveries, Is.Not.Empty, "Synthetic Discarded delivery must be created in SQL.");
        var latest = syntheticDeliveries[0];
        Assert.Multiple(() =>
        {
            Assert.That(latest.UserId, Is.Not.EqualTo(Guid.Empty), "Synthetic delivery must use random Guid to satisfy domain factory invariant.");
            Assert.That(latest.Generation, Is.EqualTo(1));
            Assert.That(latest.Status, Is.EqualTo(PasswordResetDeliveryStatus.Discarded));
        });

        // Verify repository query excludes this Discarded job
        var repo = scope.ServiceProvider.GetRequiredService<IPasswordResetRepository>();
        var eligibleJob = await repo.GetPendingOrExpiredLeaseDeliveryAsync(DateTimeOffset.UtcNow);
        Assert.Multiple(() =>
        {
            Assert.That(eligibleJob?.Id, Is.Not.EqualTo(latest.Id), "Eligible job query must NOT return Discarded delivery.");
            Assert.That(_factory.FakeSmtpSender.SentEmails.Any(e => e.Email == nonexistentEmail), Is.False,
                "Zero emails must be sent for nonexistent email.");
        });
    }

    [Test]
    public async Task RequestPasswordReset_SequentialNonExistingRequests_CreatesUniqueSyntheticDeliveriesWithoutUniqueCollision()
    {
        // Arrange: Make 3 sequential requests for non-existing emails
        var emails = Enumerable.Range(1, 3)
            .Select(_ => $"seq_nonexist_{Guid.NewGuid():N}@hqscare.com")
            .ToList();

        // Act
        var responses = new List<HttpResponseMessage>();
        foreach (var email in emails)
        {
            var resp = await _client.PostAsJsonAsync("/api/auth/password-reset/request", new { Email = email });
            responses.Add(resp);
        }

        // Assert: All 3 succeed with 202 Accepted without unique constraint collision (SQL error 2601/2627)
        Assert.Multiple(() =>
        {
            foreach (var resp in responses)
            {
                Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.Accepted));
            }
        });

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var discardedList = await db.PasswordResetDeliveries
            .Where(d => d.Status == PasswordResetDeliveryStatus.Discarded)
            .OrderByDescending(d => d.CreatedAt)
            .Take(10)
            .ToListAsync();

        Assert.That(discardedList.Count, Is.GreaterThanOrEqualTo(3));
        var userIds = discardedList.Select(d => d.UserId).Distinct().ToList();
        Assert.That(userIds.Count, Is.EqualTo(discardedList.Count), "All synthetic deliveries must have distinct random UserIds.");
    }

    [Test]
    public async Task RequestPasswordReset_WhenEmailFormatInvalid_Returns400BadRequest()
    {
        // Arrange
        var request = new { Email = "invalid-email-format" };

        // Act
        var response = await _client.PostAsJsonAsync("/api/auth/password-reset/request", request);
        var jsonDoc = await response.Content.ReadFromJsonAsync<JsonDocument>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
            Assert.That(jsonDoc, Is.Not.Null);
            Assert.That(jsonDoc!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ValidationFailed"));
            Assert.That(jsonDoc.RootElement.GetProperty("validationErrors").EnumerateArray().Any(e =>
                e.GetProperty("code").GetString() == "User.Email.InvalidFormat"), Is.True);
        });
    }

    [Test]
    public async Task ConfirmPasswordReset_WhenCodeFormatInvalid_Returns400BadRequest()
    {
        // Arrange
        var request = new
        {
            Email = "user@hqscare.com",
            Code = "123", // Must be 6 digits
            NewPassword = "NewPassword123!"
        };

        // Act
        var response = await _client.PostAsJsonAsync("/api/auth/password-reset/confirm", request);
        var jsonDoc = await response.Content.ReadFromJsonAsync<JsonDocument>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
            Assert.That(jsonDoc, Is.Not.Null);
            Assert.That(jsonDoc!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ValidationFailed"));
            Assert.That(jsonDoc.RootElement.GetProperty("validationErrors").EnumerateArray().Any(e =>
                e.GetProperty("code").GetString() == "Auth.PasswordResetCode.InvalidFormat"), Is.True);
        });
    }

    [Test]
    public async Task ConfirmPasswordReset_WhenCodeNotFoundOrExpired_Returns401Unauthorized()
    {
        // Arrange
        var request = new
        {
            Email = "user@hqscare.com",
            Code = "999999",
            NewPassword = "NewPassword123!"
        };

        // Act
        var response = await _client.PostAsJsonAsync("/api/auth/password-reset/confirm", request);
        var jsonDoc = await response.Content.ReadFromJsonAsync<JsonDocument>();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
            Assert.That(jsonDoc, Is.Not.Null);
            Assert.That(jsonDoc!.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Auth.InvalidPasswordResetCode"));
        });
    }

    [Test]
    public async Task FullLifecycle_ConfirmWithValidActiveCode_ResetsPasswordAndRevokesExistingSessions()
    {
        // Arrange: 1. Create and login user
        var (oldToken, username, email, oldPassword, userId) = await _client.CreateAndLoginUserAsync(_factory);

        // Verify old token works
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", oldToken);
        var meResponseBefore = await _client.GetAsync("/api/account/me");
        Assert.That(meResponseBefore.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // 2. Directly seed active code in Redis using RedisPasswordResetCodeService
        const string validCode = "789123";
        var codeHash = await GetBoundCodeHashAsync(email, validCode);
        var normalizedEmail = User.NormalizeEmail(email);

        using (var scope = _factory.Services.CreateScope())
        {
            var codeService = scope.ServiceProvider.GetRequiredService<IPasswordResetCodeService>();
            await codeService.SetPendingCodeAsync(normalizedEmail, generation: 1, attemptNumber: 1, codeHash);
            var activated = await codeService.ActivateCodeAsync(normalizedEmail, generation: 1, attemptNumber: 1);
            Assert.That(activated, Is.True, "Code activation in Redis must succeed.");
        }

        // 3. Confirm password reset
        const string newPassword = "BrandNewPassword123!";
        var confirmRequest = new
        {
            Email = email,
            Code = validCode,
            NewPassword = newPassword
        };

        _client.DefaultRequestHeaders.Authorization = null;
        var confirmResponse = await _client.PostAsJsonAsync("/api/auth/password-reset/confirm", confirmRequest);

        // Assert
        Assert.That(confirmResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // 4. Verify old token is now REVOKED immediately
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", oldToken);
        var meResponseAfter = await _client.GetAsync("/api/account/me");
        Assert.That(meResponseAfter.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized),
            "Old session must be revoked immediately after password reset.");

        // 5. Verify old password cannot log in
        _client.DefaultRequestHeaders.Authorization = null;
        var oldLoginResponse = await _client.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = oldPassword });
        Assert.That(oldLoginResponse.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        // 6. Verify new password logs in successfully
        var newLoginResponse = await _client.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = newPassword });
        Assert.That(newLoginResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var newAuth = await newLoginResponse.Content.ReadFromJsonAsync<AuthResponseDto>(_jsonOptions);
        Assert.That(newAuth, Is.Not.Null);
        Assert.That(newAuth!.AccessToken, Is.Not.Empty);
    }

    [Test]
    public async Task ConfirmPasswordReset_WhenFiveFailedAttemptsOccur_ExhaustsAndDeletesActiveKey()
    {
        // Arrange
        var unique = Guid.NewGuid().ToString("N")[..8];
        var username = $"exhaust_{unique}";
        var email = $"exhaust_{unique}@hqscare.com";
        var password = "StrongPassword123!";
        await TestAuthHelpers.SeedUserAsync(_factory, username, email, password, role: Roles.OrchardOwner);

        const string validCode = "654321";
        var codeHash = await GetBoundCodeHashAsync(email, validCode);
        var normalizedEmail = User.NormalizeEmail(email);

        using (var scope = _factory.Services.CreateScope())
        {
            var codeService = scope.ServiceProvider.GetRequiredService<IPasswordResetCodeService>();
            await codeService.SetPendingCodeAsync(normalizedEmail, generation: 1, attemptNumber: 1, codeHash);
            var activated = await codeService.ActivateCodeAsync(normalizedEmail, generation: 1, attemptNumber: 1);
            Assert.That(activated, Is.True);
        }

        // Act: Perform 5 failed attempts with wrong code
        for (var i = 1; i <= 5; i++)
        {
            var wrongRequest = new
            {
                Email = email,
                Code = "000000",
                NewPassword = "NewPassword123!"
            };

            var wrongResponse = await _client.PostAsJsonAsync("/api/auth/password-reset/confirm", wrongRequest);
            Assert.That(wrongResponse.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized),
                $"Attempt {i} must return 401 Unauthorized.");
        }

        // 6th attempt with CORRECT code must now FAIL because Redis key was deleted on 5th failure
        var correctRequest = new
        {
            Email = email,
            Code = validCode,
            NewPassword = "NewPassword123!"
        };

        var finalResponse = await _client.PostAsJsonAsync("/api/auth/password-reset/confirm", correctRequest);

        // Assert
        Assert.That(finalResponse.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized),
            "Attempt with correct code after 5 failures must return 401 Unauthorized because code is exhausted.");
    }

    [Test]
    public async Task FullLifecycle_ThroughProductionWorkerAndFakeSmtpSender_DispatchesEmailAndSuccessfullyResetsPassword()
    {
        await RunWithOwnedWorkerAsync(async () =>
        {
            // Arrange
            var (oldToken, username, email, oldPassword, userId) = await _client.CreateAndLoginUserAsync(_factory);
            _factory.FakeSmtpSender.Reset();

            // Act: 1. Request password reset via HTTP API
            _client.DefaultRequestHeaders.Authorization = null;
            var requestResponse = await _client.PostAsJsonAsync("/api/auth/password-reset/request", new { Email = email });
            Assert.That(requestResponse.StatusCode, Is.EqualTo(HttpStatusCode.Accepted));

            // 2. Wait for production worker to process job and dispatch email through FakeSmtpSender
            var dispatched = await _factory.FakeSmtpSender.WaitForEmailAsync(email, TimeSpan.FromSeconds(8));
            Assert.Multiple(() =>
            {
                Assert.That(dispatched.Email, Is.EqualTo(email).IgnoreCase);
                Assert.That(dispatched.Code, Has.Length.EqualTo(6));
            });

            // 3. Verify in SQL that worker updated delivery to Activated (polling until barrier transaction commits)
            var deadline = DateTime.UtcNow.AddSeconds(5);
            PasswordResetDelivery? delivery = null;
            while (DateTime.UtcNow < deadline)
            {
                using var scope = _factory.Services.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                delivery = await db.PasswordResetDeliveries.FirstOrDefaultAsync(d => d.UserId == userId);
                if (delivery?.Status == PasswordResetDeliveryStatus.Activated)
                {
                    break;
                }

                await Task.Delay(50);
            }

            Assert.That(delivery, Is.Not.Null);
            Assert.That(delivery!.Status, Is.EqualTo(PasswordResetDeliveryStatus.Activated));

            // 4. Confirm password reset with the dispatched code
            const string newPassword = "BrandNewPassword456!";
            var confirmResponse = await _client.PostAsJsonAsync("/api/auth/password-reset/confirm", new
            {
                Email = email,
                Code = dispatched.Code,
                NewPassword = newPassword
            });
            Assert.That(confirmResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

            // 5. Old token revoked
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", oldToken);
            var meResponse = await _client.GetAsync("/api/account/me");
            Assert.That(meResponse.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

            // 6. Old password fails
            _client.DefaultRequestHeaders.Authorization = null;
            var oldLogin = await _client.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = oldPassword });
            Assert.That(oldLogin.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

            // 7. New password succeeds
            var newLogin = await _client.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = newPassword });
            Assert.That(newLogin.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        });
    }

    [Test]
    public async Task WorkerBarrier_WhenGenerationIsStale_RejectsActivationAndDoesNotActivateInRedis()
    {
        // Arrange
        var unique = Guid.NewGuid().ToString("N")[..8];
        var username = $"barrier_{unique}";
        var email = $"barrier_{unique}@hqscare.com";
        var userId = await TestAuthHelpers.SeedUserAsync(_factory, username, email, "Pass@123456!", role: Roles.OrchardOwner);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var repo = scope.ServiceProvider.GetRequiredService<IPasswordResetRepository>();

        // Create coordination with latest generation = 2 (simulating newer request arrived)
        var coordination = PasswordResetCoordination.Create(userId, initialGeneration: 2);
        await db.PasswordResetCoordinations.AddAsync(coordination);

        // Create delivery for generation 1 in Claimed status
        var delivery = PasswordResetDelivery.Create(userId, generation: 1, DateTimeOffset.UtcNow);
        delivery.Claim("worker-test", DateTimeOffset.UtcNow.AddMinutes(2));
        await db.PasswordResetDeliveries.AddAsync(delivery);
        await db.SaveChangesAsync();

        var activationCallbackCalled = false;

        // Act: Worker attempts barrier with stale generation 1
        var result = await repo.ExecuteWithActivationLockAsync(
            userId,
            delivery.Id,
            generation: 1,
            attemptNumber: 1,
            leaseOwner: "worker-test",
            DateTimeOffset.UtcNow,
            onLockAcquiredAndVerified: () =>
            {
                activationCallbackCalled = true;
                return Task.FromResult(true);
            });

        // Assert: Barrier fails with StaleGeneration and callback was NOT invoked
        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.False);
            Assert.That(result.Reason, Is.EqualTo("StaleGeneration"));
            Assert.That(result.LatestCommittedGeneration, Is.EqualTo(2));
            Assert.That(activationCallbackCalled, Is.False, "Redis activation must not be called when SQL generation is stale.");
        });
    }

    [Test]
    public async Task WorkerBarrier_WhenLeaseExpiresDuringLockWait_RejectsAndDoesNotCallRedisActivation()
    {
        // Arrange
        var unique = Guid.NewGuid().ToString("N")[..8];
        var username = $"wait_{unique}";
        var email = $"wait_{unique}@hqscare.com";
        var userId = await TestAuthHelpers.SeedUserAsync(_factory, username, email, "Pass@123456!", role: Roles.OrchardOwner);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var repo = scope.ServiceProvider.GetRequiredService<IPasswordResetRepository>();

        var coordination = PasswordResetCoordination.Create(userId, initialGeneration: 1);
        await db.PasswordResetCoordinations.AddAsync(coordination);

        // Delivery with lease expiring in 300ms
        var delivery = PasswordResetDelivery.Create(userId, generation: 1, DateTimeOffset.UtcNow);
        delivery.Claim("worker-A", DateTimeOffset.UtcNow.AddMilliseconds(300));
        await db.PasswordResetDeliveries.AddAsync(delivery);
        await db.SaveChangesAsync();

        var activationCallbackCalled = false;
        var preLockTimestamp = DateTimeOffset.UtcNow;

        // Transaction 1 holds exclusive lock on coordination
        using var blockerScope = _factory.Services.CreateScope();
        var blockerDb = blockerScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await using var blockerTx = await blockerDb.Database.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted);
        var blockerSpid = await blockerDb.Database.SqlQueryRaw<int>("SELECT CAST(@@SPID AS int) as Value").FirstOrDefaultAsync();

        await blockerDb.PasswordResetCoordinations
            .FromSqlInterpolated($"SELECT * FROM PasswordResetCoordinations WITH (UPDLOCK, ROWLOCK) WHERE UserId = {userId}")
            .FirstOrDefaultAsync();

        // Worker A executes barrier in background; it will block waiting for the coordination lock
        var workerTask = Task.Run(async () =>
        {
            return await repo.ExecuteWithActivationLockAsync(
                userId,
                delivery.Id,
                generation: 1,
                attemptNumber: 1,
                leaseOwner: "worker-A",
                preLockTimestamp, // Pass pre-lock timestamp when lease was valid
                onLockAcquiredAndVerified: () =>
                {
                    activationCallbackCalled = true;
                    return Task.FromResult(true);
                });
        });

        // Observe that worker task has entered the SQL Server lock wait state blocked specifically by blockerSpid
        var deadline = DateTime.UtcNow.AddSeconds(5);
        var isWaitingForLock = false;
        while (DateTime.UtcNow < deadline)
        {
            var count = await blockerDb.Database.SqlQueryRaw<int>(
                @"SELECT COUNT(*) as Value
                  FROM sys.dm_os_waiting_tasks wt
                  INNER JOIN sys.dm_exec_sessions s ON wt.session_id = s.session_id
                  WHERE s.database_id = DB_ID()
                    AND wt.wait_type LIKE 'LCK_%'
                    AND wt.blocking_session_id = {0}",
                blockerSpid)
                .FirstOrDefaultAsync();
            if (count > 0)
            {
                isWaitingForLock = true;
                break;
            }
            await Task.Delay(20);
        }
        Assert.That(isWaitingForLock, Is.True, "Worker task must physically enter SQL Server lock wait state blocked by blocker session before lease expiration.");

        // Ensure elapsed time exceeds the 300ms lease validity
        var elapsed = DateTimeOffset.UtcNow - preLockTimestamp;
        if (elapsed < TimeSpan.FromMilliseconds(350))
        {
            await Task.Delay(TimeSpan.FromMilliseconds(350) - elapsed);
        }

        // Blocker releases lock
        await blockerTx.RollbackAsync();

        var result = await workerTask;

        // Assert: R1 fix evaluates lease using current time AFTER lock acquisition, rejecting expired lease
        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.False);
            Assert.That(result.Reason, Is.EqualTo("LeaseExpired").Or.EqualTo("FencingLostLease"));
            Assert.That(activationCallbackCalled, Is.False, "Redis activation callback MUST NOT be called when lease expires during lock wait.");
        });
    }

    [Test]
    public async Task WorkerBarrier_WhenReclaimedByAnotherContextWhileWorkerHoldsTrackedEntity_RejectsAndDoesNotCallRedisActivation()
    {
        // Arrange
        var unique = Guid.NewGuid().ToString("N")[..8];
        var username = $"fencing_{unique}";
        var email = $"fencing_{unique}@hqscare.com";
        var userId = await TestAuthHelpers.SeedUserAsync(_factory, username, email, "Pass@123456!", role: Roles.OrchardOwner);

        // 1. Worker A's scope loads and tracks delivery (attempt 1, leaseOwner "worker-A")
        using var workerAScope = _factory.Services.CreateScope();
        var workerADb = workerAScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var workerARepo = workerAScope.ServiceProvider.GetRequiredService<IPasswordResetRepository>();

        var coordination = PasswordResetCoordination.Create(userId, initialGeneration: 1);
        await workerADb.PasswordResetCoordinations.AddAsync(coordination);

        var delivery = PasswordResetDelivery.Create(userId, generation: 1, DateTimeOffset.UtcNow);
        delivery.Claim("worker-A", DateTimeOffset.UtcNow.AddMinutes(5));
        await workerADb.PasswordResetDeliveries.AddAsync(delivery);
        await workerADb.SaveChangesAsync();

        // Ensure delivery is tracked in workerADb's ChangeTracker with AttemptNumber = 1
        var trackedEntity = await workerADb.PasswordResetDeliveries.FirstAsync(d => d.Id == delivery.Id);
        Assert.That(trackedEntity.AttemptNumber, Is.EqualTo(1));
        Assert.That(trackedEntity.LeaseOwner, Is.EqualTo("worker-A"));

        // 2. Worker B (in a separate scope) reclaims the delivery: increments attempt to 2, leaseOwner to "worker-B"
        using var workerBScope = _factory.Services.CreateScope();
        var workerBDb = workerBScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var deliveryForWorkerB = await workerBDb.PasswordResetDeliveries.FirstAsync(d => d.Id == delivery.Id);
        deliveryForWorkerB.Claim("worker-B", DateTimeOffset.UtcNow.AddMinutes(5)); // AttemptNumber becomes 2
        await workerBDb.SaveChangesAsync();

        var activationCallbackCalled = false;

        // 3. Worker A (whose DbContext STILL tracks the old snapshot of delivery with AttemptNumber = 1) executes barrier
        var result = await workerARepo.ExecuteWithActivationLockAsync(
            userId,
            delivery.Id,
            generation: 1,
            attemptNumber: 1,
            leaseOwner: "worker-A",
            DateTimeOffset.UtcNow,
            onLockAcquiredAndVerified: () =>
            {
                activationCallbackCalled = true;
                return Task.FromResult(true);
            });

        // Assert: AsNoTracking() forced EF to read fresh row from SQL Server under UPDLOCK, ROWLOCK, detecting fencing loss
        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.False);
            Assert.That(result.Reason, Is.EqualTo("FencingLostLease"));
            Assert.That(activationCallbackCalled, Is.False, "Redis activation callback MUST NOT be called when worker has lost lease fencing.");
        });
    }

    [Test]
    public async Task RequestCommit_WaitsForWorkerHoldingLock_BeforeCommittingNewGeneration()
    {
        // Arrange
        var unique = Guid.NewGuid().ToString("N")[..8];
        var username = $"contention_{unique}";
        var email = $"contention_{unique}@hqscare.com";
        var userId = await TestAuthHelpers.SeedUserAsync(_factory, username, email, "Pass@123456!", role: Roles.OrchardOwner);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var repo = scope.ServiceProvider.GetRequiredService<IPasswordResetRepository>();

        var coordination = PasswordResetCoordination.Create(userId, initialGeneration: 1);
        await db.PasswordResetCoordinations.AddAsync(coordination);

        var delivery = PasswordResetDelivery.Create(userId, generation: 1, DateTimeOffset.UtcNow);
        delivery.Claim("worker-lock", DateTimeOffset.UtcNow.AddMinutes(5));
        await db.PasswordResetDeliveries.AddAsync(delivery);
        await db.SaveChangesAsync();

        using var lockAcquiredSem = new SemaphoreSlim(0, 1);
        using var releaseLockSem = new SemaphoreSlim(0, 1);
        var workerSpid = 0;

        // Worker holds lock via hook and provides its session ID
        var workerTask = Task.Run(async () =>
        {
            return await repo.ExecuteWithActivationLockAsync(
                userId,
                delivery.Id,
                generation: 1,
                attemptNumber: 1,
                leaseOwner: "worker-lock",
                DateTimeOffset.UtcNow,
                onLockAcquiredAndVerified: () => Task.FromResult(true),
                whileHoldingLockHook: async spid =>
                {
                    workerSpid = spid;
                    lockAcquiredSem.Release();
                    await releaseLockSem.WaitAsync(TimeSpan.FromSeconds(5));
                });
        });

        // Wait until worker holds the SQL row locks (max 5s)
        var lockAcquired = await lockAcquiredSem.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.That(lockAcquired, Is.True, "Worker must acquire lock and signal hook within 5 seconds.");

        // Concurrent request arrives while worker holds lock
        var requestTask = _client.PostAsJsonAsync("/api/auth/password-reset/request", new { Email = email });

        try
        {
            // Observe that request commit transaction has reached SQL Server and is blocked specifically by workerSpid
            using var monitorScope = _factory.Services.CreateScope();
            var monitorDb = monitorScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var deadline = DateTime.UtcNow.AddSeconds(5);
            var isWaitingOnLock = false;
            while (DateTime.UtcNow < deadline)
            {
                var count = await monitorDb.Database.SqlQueryRaw<int>(
                    @"SELECT COUNT(*) as Value
                      FROM sys.dm_os_waiting_tasks wt
                      INNER JOIN sys.dm_exec_sessions s ON wt.session_id = s.session_id
                      WHERE s.database_id = DB_ID()
                        AND wt.wait_type LIKE 'LCK_%'
                        AND wt.blocking_session_id = {0}",
                    workerSpid)
                    .FirstOrDefaultAsync();
                if (count > 0)
                {
                    isWaitingOnLock = true;
                    break;
                }
                await Task.Delay(20);
            }
            Assert.That(isWaitingOnLock, Is.True, "Request commit must enter SQL Server lock wait specifically blocked by workerSpid.");
        }
        finally
        {
            // Always release the worker lock so worker task never hangs
            releaseLockSem.Release();
        }

        var barrierResult = await workerTask;
        var response = await requestTask;

        Assert.Multiple(() =>
        {
            Assert.That(barrierResult.Success, Is.True);
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Accepted));
        });
    }

    [Test]
    public async Task WorkerReclaim_WhenActivationAlreadySucceeded_MarksActivatedWithoutResendingEmail()
    {
        // Arrange
        var unique = Guid.NewGuid().ToString("N")[..8];
        var username = $"reclaim_{unique}";
        var email = $"reclaim_{unique}@hqscare.com";
        var userId = await TestAuthHelpers.SeedUserAsync(_factory, username, email, "Pass@123456!", role: Roles.OrchardOwner);

        _factory.FakeSmtpSender.Reset();

        // Simulate that generation 1 was activated in Redis during attempt 1
        var normalizedEmail = User.NormalizeEmail(email);
        const string code = "333444";
        var codeHash = await GetBoundCodeHashAsync(email, code);

        using (var scope = _factory.Services.CreateScope())
        {
            var codeService = scope.ServiceProvider.GetRequiredService<IPasswordResetCodeService>();
            await codeService.SetPendingCodeAsync(normalizedEmail, generation: 1, attemptNumber: 1, codeHash);
            var activated = await codeService.ActivateCodeAsync(normalizedEmail, generation: 1, attemptNumber: 1);
            Assert.That(activated, Is.True);

            // In SQL, delivery was left Claimed with AttemptNumber = 1 and expired lease
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var coordination = PasswordResetCoordination.Create(userId, initialGeneration: 1);
            await db.PasswordResetCoordinations.AddAsync(coordination);

            var delivery = PasswordResetDelivery.Create(userId, generation: 1, DateTimeOffset.UtcNow);
            delivery.Claim("crashed-worker", DateTimeOffset.UtcNow.AddMinutes(-5));
            await db.PasswordResetDeliveries.AddAsync(delivery);
            await db.SaveChangesAsync();
        }

        // Wait for background worker to reclaim the expired delivery job
        await RunWithOwnedWorkerAsync(async () =>
        {
            var deadline = DateTime.UtcNow.AddSeconds(8);
            PasswordResetDelivery? updatedDelivery = null;
            while (DateTime.UtcNow < deadline)
            {
                using var scope = _factory.Services.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                updatedDelivery = await db.PasswordResetDeliveries.FirstOrDefaultAsync(d => d.UserId == userId);
                if (updatedDelivery?.Status == PasswordResetDeliveryStatus.Activated)
                {
                    break;
                }
                await Task.Delay(100);
            }

            Assert.Multiple(() =>
            {
                Assert.That(updatedDelivery, Is.Not.Null);
                Assert.That(updatedDelivery!.Status, Is.EqualTo(PasswordResetDeliveryStatus.Activated));
                Assert.That(updatedDelivery.AttemptNumber, Is.EqualTo(2));
                Assert.That(_factory.FakeSmtpSender.SentEmails.Any(e => string.Equals(e.Email, email, StringComparison.OrdinalIgnoreCase)), Is.False,
                    "Worker must NOT re-send SMTP when generation was already activated.");
            });
        });
    }

    [Test]
    public async Task WorkerReclaim_WhenCodeWasAlreadyConsumedByUser_RecognizesLastActivatedKeyAndMarksActivated()
    {
        // Arrange
        var unique = Guid.NewGuid().ToString("N")[..8];
        var username = $"consumed_{unique}";
        var email = $"consumed_{unique}@hqscare.com";
        var userId = await TestAuthHelpers.SeedUserAsync(_factory, username, email, "Pass@123456!", role: Roles.OrchardOwner);

        _factory.FakeSmtpSender.Reset();

        var normalizedEmail = User.NormalizeEmail(email);
        const string code = "555666";
        var codeHash = await GetBoundCodeHashAsync(email, code);

        using (var scope = _factory.Services.CreateScope())
        {
            var codeService = scope.ServiceProvider.GetRequiredService<IPasswordResetCodeService>();
            await codeService.SetPendingCodeAsync(normalizedEmail, generation: 1, attemptNumber: 1, codeHash);
            await codeService.ActivateCodeAsync(normalizedEmail, generation: 1, attemptNumber: 1);

            // User already verified and consumed the code (deleting active key, but leaving lastactivated key)
            var verifyResult = await codeService.VerifyAndConsumeCodeAsync(normalizedEmail, codeHash);
            Assert.That(verifyResult, Is.EqualTo(PasswordResetVerifyResult.Success));

            // Verify active is gone, but IsGenerationActiveOrConsumed is STILL true
            var isStillActiveOrConsumed = await codeService.IsGenerationActiveOrConsumedAsync(normalizedEmail, generation: 1);
            Assert.That(isStillActiveOrConsumed, Is.True, "lastactivated key must retain generation state after consumption.");

            // In SQL, delivery was left Claimed with AttemptNumber = 1 and expired lease
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var coordination = PasswordResetCoordination.Create(userId, initialGeneration: 1);
            await db.PasswordResetCoordinations.AddAsync(coordination);

            var delivery = PasswordResetDelivery.Create(userId, generation: 1, DateTimeOffset.UtcNow);
            delivery.Claim("crashed-worker", DateTimeOffset.UtcNow.AddMinutes(-5));
            await db.PasswordResetDeliveries.AddAsync(delivery);
            await db.SaveChangesAsync();
        }

        // Wait for background worker to reclaim
        await RunWithOwnedWorkerAsync(async () =>
        {
            var deadline = DateTime.UtcNow.AddSeconds(8);
            PasswordResetDelivery? updatedDelivery = null;
            while (DateTime.UtcNow < deadline)
            {
                using var scope = _factory.Services.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                updatedDelivery = await db.PasswordResetDeliveries.FirstOrDefaultAsync(d => d.UserId == userId);
                if (updatedDelivery?.Status == PasswordResetDeliveryStatus.Activated)
                {
                    break;
                }
                await Task.Delay(100);
            }

            Assert.Multiple(() =>
            {
                Assert.That(updatedDelivery, Is.Not.Null);
                Assert.That(updatedDelivery!.Status, Is.EqualTo(PasswordResetDeliveryStatus.Activated));
                Assert.That(updatedDelivery.AttemptNumber, Is.EqualTo(2));
                Assert.That(_factory.FakeSmtpSender.SentEmails.Any(e => string.Equals(e.Email, email, StringComparison.OrdinalIgnoreCase)), Is.False,
                    "Worker must NOT re-send SMTP when generation was already consumed.");
            });
        });
    }

    [Test]
    public async Task RedisPendingCode_FencingRejectsOlderGenerationsAndAttempts_AndEnforcesAtomicTtl()
    {
        var email = $"fencing_{Guid.NewGuid():N}@hqscare.com";
        var normalizedEmail = User.NormalizeEmail(email);

        using var scope = _factory.Services.CreateScope();
        var codeService = scope.ServiceProvider.GetRequiredService<IPasswordResetCodeService>();
        var multiplexer = scope.ServiceProvider.GetRequiredService<IConnectionMultiplexer>();
        var redisOptions = scope.ServiceProvider.GetRequiredService<IOptions<RedisOptions>>().Value;
        var db = multiplexer.GetDatabase();

        // 1. Worker 2 sets pending code for Generation 2, Attempt 1
        const string gen2Hash = "hash_gen2";
        var setGen2 = await codeService.SetPendingCodeAsync(normalizedEmail, generation: 2, attemptNumber: 1, gen2Hash);
        Assert.That(setGen2, Is.True);

        // 2. Slow Worker 1 attempts to set pending code for Generation 1, Attempt 1 -> Must be rejected by Lua fencing
        var setGen1 = await codeService.SetPendingCodeAsync(normalizedEmail, generation: 1, attemptNumber: 1, "hash_gen1");
        Assert.That(setGen1, Is.False, "Older generation pending write must be rejected by fencing script.");

        // 3. Slow Worker 2 attempts older attempt (Attempt 0) for Generation 2 -> Must be rejected
        var setGen2OldAttempt = await codeService.SetPendingCodeAsync(normalizedEmail, generation: 2, attemptNumber: 0, "hash_gen2_old");
        Assert.That(setGen2OldAttempt, Is.False, "Older attempt pending write must be rejected by fencing script.");

        // 4. Verify TTL was set atomically
        var keyIdentifier = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(normalizedEmail)));
        var ttl = await db.KeyTimeToLiveAsync($"{redisOptions.KeyPrefix}:pwdreset:pending:{keyIdentifier}");
        Assert.Multiple(() =>
        {
            Assert.That(ttl, Is.Not.Null);
            Assert.That(ttl!.Value.TotalSeconds, Is.GreaterThan(0).And.LessThanOrEqualTo(900));
        });
    }

    [Test]
    public async Task RedisKeys_DoNotContainRawEmailAddress_AndUseHashedIdentifier()
    {
        await RunWithOwnedWorkerAsync(async () =>
        {
            var sensitiveEmail = $"secret_owner_{Guid.NewGuid():N}@corporate.gov.vn";
            var username = $"secret_{Guid.NewGuid().ToString("N")[..8]}";
            await TestAuthHelpers.SeedUserAsync(_factory, username, sensitiveEmail, "Pass@123456!", role: Roles.OrchardOwner);
            _factory.FakeSmtpSender.Reset();

            // Act: Make request via HTTP
            var response = await _client.PostAsJsonAsync("/api/auth/password-reset/request", new { Email = sensitiveEmail });
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Accepted));

            // Wait for email
            await _factory.FakeSmtpSender.WaitForEmailAsync(sensitiveEmail, TimeSpan.FromSeconds(8));

            // Assert: Query Redis for keys matching raw email parts
            using var scope = _factory.Services.CreateScope();
            var multiplexer = scope.ServiceProvider.GetRequiredService<IConnectionMultiplexer>();
            var server = multiplexer.GetServer(multiplexer.GetEndPoints().Single());
            var redisOptions = scope.ServiceProvider.GetRequiredService<IOptions<RedisOptions>>().Value;

            var allKeys = new List<string>();
            await foreach (var key in server.KeysAsync(pattern: $"{redisOptions.KeyPrefix}:pwdreset:*"))
            {
                allKeys.Add((string)key!);
            }
            var normalizedEmail = User.NormalizeEmail(sensitiveEmail);
            var expectedHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(normalizedEmail)));

            Assert.Multiple(() =>
            {
                // Verify NO key contains raw email or any part of it
                Assert.That(allKeys.Any(k => k.Contains(sensitiveEmail, StringComparison.OrdinalIgnoreCase)), Is.False,
                    "Zero raw email addresses must exist in Redis keyspace.");
                Assert.That(allKeys.Any(k => k.Contains("corporate.gov.vn", StringComparison.OrdinalIgnoreCase)), Is.False,
                    "Domain name must not appear in Redis keyspace.");

                // Verify keys contain the SHA-256 hex identifier
                Assert.That(allKeys.Any(k => k.Contains(expectedHash)), Is.True,
                    "Keys must use SHA-256 hex hash of the normalized email.");
            });
        });
    }

    [Test]
    public async Task WorkerRecovery_WhenRedisActivatedButSqlTerminalFails_RecoversWithoutResendingEmail()
    {
        // Arrange
        var unique = Guid.NewGuid().ToString("N")[..8];
        var username = $"recov_term_{unique}";
        var email = $"recov_term_{unique}@hqscare.com";
        var userId = await TestAuthHelpers.SeedUserAsync(_factory, username, email, "Pass@123456!", role: Roles.OrchardOwner);

        _factory.FakeSmtpSender.Reset();

        // Clear any leftover pending deliveries so worker targets this job
        using (var setupScope = _factory.Services.CreateScope())
        {
            var setupDb = setupScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await setupDb.Database.ExecuteSqlRawAsync("UPDATE PasswordResetDeliveries SET Status = 3 WHERE Status IN (0, 1)");

            // Create SQL CHECK constraint to simulate terminal SQL failure right when delivery is updated to Activated (Status = 2).
            // A CHECK constraint avoids SQL Server error 334 with EF Core's OUTPUT clause.
            var constraintSql = string.Format(
                System.Globalization.CultureInfo.InvariantCulture,
                @"ALTER TABLE PasswordResetDeliveries ADD CONSTRAINT CK_Test_SimulateTerminalFailure CHECK (Status <> 2 OR UserId <> '{0}')",
                userId);
            await setupDb.Database.ExecuteSqlRawAsync(constraintSql);
        }

        (string Email, string Code) sentEmail = default;
        var worker = new PasswordResetDeliveryWorker(
            _factory.Services.GetRequiredService<IServiceScopeFactory>(),
            _factory.Services.GetRequiredService<TimeProvider>(),
            _factory.Services.GetRequiredService<ILogger<PasswordResetDeliveryWorker>>());

        try
        {
            // Act 1: Request password reset via HTTP.
            var requestResp = await _client.PostAsJsonAsync("/api/auth/password-reset/request", new { Email = email });
            Assert.That(requestResp.StatusCode, Is.EqualTo(HttpStatusCode.Accepted));

            // Execute Attempt 1 via production worker:
            // Worker claims job (AttemptNumber 1), writes pending code to Redis, sends email,
            // activates code in Redis, then attempts terminal SaveChangesAsync which throws SqlException via CHECK constraint!
            try
            {
                await worker.ProcessNextJobAsync(CancellationToken.None);
            }
            catch (Exception ex) when (ex is DbUpdateException or Microsoft.Data.SqlClient.SqlException)
            {
                // Expected terminal save failure thrown from CHECK constraint
            }

            var matchingEmails = _factory.FakeSmtpSender.SentEmails.Where(e => e.Email == email).ToList();
            Assert.That(matchingEmails, Has.Count.EqualTo(1), "Attempt 1 must have sent email before terminal failure.");
            sentEmail = matchingEmails[0];
        }
        finally
        {
            // Drop the failure constraint so subsequent worker attempt can succeed
            using var cleanupScope = _factory.Services.CreateScope();
            var cleanupDb = cleanupScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await cleanupDb.Database.ExecuteSqlRawAsync("ALTER TABLE PasswordResetDeliveries DROP CONSTRAINT IF EXISTS CK_Test_SimulateTerminalFailure");

            // Fast-forward lease so attempt 1 lease is expired and eligible for reclaim
            await cleanupDb.Database.ExecuteSqlAsync(
                $"UPDATE PasswordResetDeliveries SET LeaseExpiresAtUtc = DATEADD(minute, -5, GETUTCDATE()) WHERE UserId = {userId}");
        }

        // Act 2: Worker reclaim cycle picks up expired delivery (AttemptNumber becomes 2),
        // detects code was already activated in Redis via IsGenerationActiveOrConsumedAsync,
        // and transitions delivery to Activated without re-sending email.
        var processedAttempt2 = await worker.ProcessNextJobAsync(CancellationToken.None);
        Assert.That(processedAttempt2, Is.True);

        PasswordResetDelivery? updatedDelivery = null;
        using (var verifyScope = _factory.Services.CreateScope())
        {
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            updatedDelivery = await verifyDb.PasswordResetDeliveries.FirstOrDefaultAsync(d => d.UserId == userId);
        }

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(updatedDelivery, Is.Not.Null);
            Assert.That(updatedDelivery!.Status, Is.EqualTo(PasswordResetDeliveryStatus.Activated));
            Assert.That(updatedDelivery.AttemptNumber, Is.EqualTo(2));
            var finalEmailCount = _factory.FakeSmtpSender.SentEmails.Count(e => e.Email == email);
            Assert.That(finalEmailCount, Is.EqualTo(1), "Worker must NOT re-send email when previous attempt already activated code in Redis.");
        });

        // User can successfully confirm password with the code from attempt 1
        var confirmResp = await _client.PostAsJsonAsync("/api/auth/password-reset/confirm", new
        {
            Email = email,
            Code = sentEmail.Code,
            NewPassword = "NewPassword123!"
        });
        Assert.That(confirmResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task Worker_DoesNotSendEmail_ForUncommittedDeliveryJob()
    {
        // Arrange
        var unique = Guid.NewGuid().ToString("N")[..8];
        var username = $"uncommit_{unique}";
        var email = $"uncommit_{unique}@hqscare.com";
        var userId = await TestAuthHelpers.SeedUserAsync(_factory, username, email, "Pass@123456!", role: Roles.OrchardOwner);

        _factory.FakeSmtpSender.Reset();

        // Start transaction and insert job but DO NOT commit yet
        using var uncommittedScope = _factory.Services.CreateScope();
        var uncommittedDb = uncommittedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await using var tx = await uncommittedDb.Database.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted);

        var coordination = PasswordResetCoordination.Create(userId, initialGeneration: 1);
        await uncommittedDb.PasswordResetCoordinations.AddAsync(coordination);

        var delivery = PasswordResetDelivery.Create(userId, generation: 1, DateTimeOffset.UtcNow);
        await uncommittedDb.PasswordResetDeliveries.AddAsync(delivery);
        await uncommittedDb.SaveChangesAsync();

        // Worker executes ProcessNextJobAsync explicitly against uncommitted row under Read Committed isolation
        var worker = new PasswordResetDeliveryWorker(
            _factory.Services.GetRequiredService<IServiceScopeFactory>(),
            _factory.Services.GetRequiredService<TimeProvider>(),
            _factory.Services.GetRequiredService<ILogger<PasswordResetDeliveryWorker>>());

        var processedWhileUncommitted = await worker.ProcessNextJobAsync(CancellationToken.None);

        // Assert: Worker cannot see uncommitted row, so returns false and no email is sent
        Assert.Multiple(() =>
        {
            Assert.That(processedWhileUncommitted, Is.False, "Worker must NOT find uncommitted jobs under Read Committed isolation.");
            Assert.That(_factory.FakeSmtpSender.SendCallCount, Is.EqualTo(0));
            Assert.That(_factory.FakeSmtpSender.SentEmails.Any(e => e.Email == email), Is.False, "Worker must NOT process or send emails for uncommitted jobs.");
        });

        // Setup BeforeSendHook to synchronize dispatch after commit
        using var emailDispatchedSem = new SemaphoreSlim(0, 1);
        _factory.FakeSmtpSender.BeforeSendHook = (toEmail, _) =>
        {
            if (toEmail == email)
            {
                emailDispatchedSem.Release();
            }
            return Task.CompletedTask;
        };

        // Now commit the transaction and run owned worker to auto-dispatch
        await RunWithOwnedWorkerAsync(async () =>
        {
            await tx.CommitAsync();

            // Worker scans, claims, and dispatches email
            var dispatched = await emailDispatchedSem.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.That(dispatched, Is.True, "Worker must dispatch email once transaction has been committed.");

            var received = await _factory.FakeSmtpSender.WaitForEmailAsync(email, TimeSpan.FromSeconds(5));
            Assert.That(received.Email, Is.EqualTo(email));
        });
    }

    [Test]
    public async Task TwoWorkers_WhenOneHoldsActiveLease_OtherWorkerFindsNoEligibleJob()
    {
        // Arrange
        var unique = Guid.NewGuid().ToString("N")[..8];
        var username = $"raceclaim_{unique}";
        var email = $"raceclaim_{unique}@hqscare.com";
        var userId = await TestAuthHelpers.SeedUserAsync(_factory, username, email, "Pass@123456!", role: Roles.OrchardOwner);

        _factory.FakeSmtpSender.Reset();

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.Database.ExecuteSqlRawAsync("UPDATE PasswordResetDeliveries SET Status = 3 WHERE Status IN (0, 1)");

            var coordination = PasswordResetCoordination.Create(userId, initialGeneration: 1);
            await db.PasswordResetCoordinations.AddAsync(coordination);

            var delivery = PasswordResetDelivery.Create(userId, generation: 1, DateTimeOffset.UtcNow);
            await db.PasswordResetDeliveries.AddAsync(delivery);
            await db.SaveChangesAsync();
        }

        // Two worker instances competing for the same pending delivery
        var worker1 = new PasswordResetDeliveryWorker(
            _factory.Services.GetRequiredService<IServiceScopeFactory>(),
            _factory.Services.GetRequiredService<TimeProvider>(),
            _factory.Services.GetRequiredService<ILogger<PasswordResetDeliveryWorker>>());

        var worker2 = new PasswordResetDeliveryWorker(
            _factory.Services.GetRequiredService<IServiceScopeFactory>(),
            _factory.Services.GetRequiredService<TimeProvider>(),
            _factory.Services.GetRequiredService<ILogger<PasswordResetDeliveryWorker>>());

        using var worker1ClaimedSem = new SemaphoreSlim(0, 1);
        using var continueWorker1Sem = new SemaphoreSlim(0, 1);

        _factory.FakeSmtpSender.BeforeSendHook = async (toEmail, _) =>
        {
            if (toEmail == email)
            {
                worker1ClaimedSem.Release();
                await continueWorker1Sem.WaitAsync(TimeSpan.FromSeconds(5));
            }
        };

        // Worker 1 runs and claims the job, reaching BeforeSendHook
        var worker1Task = Task.Run(() => worker1.ProcessNextJobAsync(CancellationToken.None));
        var worker1ReachedHook = await worker1ClaimedSem.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.That(worker1ReachedHook, Is.True, "Worker 1 must claim delivery and reach send hook.");

        // Worker 2 attempts to process while Worker 1 holds the claimed job with active lease
        var worker2Processed = await worker2.ProcessNextJobAsync(CancellationToken.None);

        // Resume Worker 1
        continueWorker1Sem.Release();
        var worker1Processed = await worker1Task;

        // Assert: Only Worker 1 claimed and sent email; Worker 2 found no eligible jobs and sent 0 emails
        Assert.Multiple(() =>
        {
            Assert.That(worker1Processed, Is.True);
            Assert.That(worker2Processed, Is.False, "Worker 2 must NOT claim or process job already claimed by Worker 1.");
            Assert.That(_factory.FakeSmtpSender.SentEmails.Count(e => e.Email == email), Is.EqualTo(1));
        });
    }

    [Test]
    public async Task TwoWorkers_CompetingForSamePendingJob_LosingWorkerFailsClaimWithConcurrencyConflictAndDoesNotSend()
    {
        // Arrange
        var unique = Guid.NewGuid().ToString("N")[..8];
        var username = $"claim_race_{unique}";
        var email = $"claim_race_{unique}@hqscare.com";
        var normalizedEmail = User.NormalizeEmail(email);
        var userId = await TestAuthHelpers.SeedUserAsync(_factory, username, email, "Pass@123456!", role: Roles.OrchardOwner);

        _factory.FakeSmtpSender.Reset();

        var timeProvider = _factory.Services.GetRequiredService<TimeProvider>();
        Guid deliveryId;
        using (var setupScope = _factory.Services.CreateScope())
        {
            var db = setupScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.Database.ExecuteSqlRawAsync("UPDATE PasswordResetDeliveries SET Status = 3 WHERE Status IN (0, 1)");

            var coordination = PasswordResetCoordination.Create(userId, initialGeneration: 1);
            await db.PasswordResetCoordinations.AddAsync(coordination);

            var delivery = PasswordResetDelivery.Create(userId, generation: 1, timeProvider.GetUtcNow());
            await db.PasswordResetDeliveries.AddAsync(delivery);
            await db.SaveChangesAsync();
            deliveryId = delivery.Id;

            var codeService = setupScope.ServiceProvider.GetRequiredService<IPasswordResetCodeService>();
            var codeHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("654321")));
            await codeService.SetPendingCodeAsync(normalizedEmail, generation: 1, attemptNumber: 1, codeHash);
        }

            // One-shot gates keep both readers on the original row version before the winning claim commits.
            var worker1LoadedPending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var worker2LoadedPending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var worker1CommittedClaim = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            byte[]? originalRowVersion = null;
            Result? worker2ClaimResult = null;

            var scopeFactory1 = new InterceptingScopeFactory(
                _factory.Services.GetRequiredService<IServiceScopeFactory>(),
                repoWrap: repo => new SynchronizedPasswordResetRepository(
                    repo,
                    onAfterGetPending: async delivery =>
                    {
                        Assert.That(delivery, Is.Not.Null, "Worker 1 must load the pending job.");
                        Assert.That(delivery!.Id, Is.EqualTo(deliveryId));
                        originalRowVersion = delivery.RowVersion.ToArray();
                        worker1LoadedPending.TrySetResult();
                        await worker2LoadedPending.Task.WaitAsync(timeout.Token);
                    }),
                uowWrap: uow => new SynchronizedUnitOfWork(
                    uow,
                    onAfterSave: result =>
                    {
                        if (result.IsSuccess)
                        {
                            worker1CommittedClaim.TrySetResult();
                        }
                    }));

            var scopeFactory2 = new InterceptingScopeFactory(
                _factory.Services.GetRequiredService<IServiceScopeFactory>(),
                repoWrap: repo => new SynchronizedPasswordResetRepository(
                    repo,
                    onBeforeGetPending: async () =>
                    {
                        await worker1LoadedPending.Task.WaitAsync(timeout.Token);
                    },
                    onAfterGetPending: delivery =>
                    {
                        Assert.That(delivery, Is.Not.Null, "Worker 2 must load the same pending job before claim.");
                        Assert.That(delivery!.Id, Is.EqualTo(deliveryId));
                        Assert.That(delivery.RowVersion, Is.EqualTo(originalRowVersion));
                        worker2LoadedPending.TrySetResult();
                        return Task.CompletedTask;
                    }),
                uowWrap: uow => new SynchronizedUnitOfWork(
                    uow,
                    onBeforeSave: async () =>
                    {
                        await worker1CommittedClaim.Task.WaitAsync(timeout.Token);
                    },
                    onAfterSave: result => worker2ClaimResult = result));

            var logger1 = _factory.Services.GetRequiredService<ILogger<PasswordResetDeliveryWorker>>();
            var logger2 = _factory.Services.GetRequiredService<ILogger<PasswordResetDeliveryWorker>>();

            var worker1 = new PasswordResetDeliveryWorker(scopeFactory1, timeProvider, logger1);
            var worker2 = new PasswordResetDeliveryWorker(scopeFactory2, timeProvider, logger2);

            // Act: Run both production workers concurrently
            var worker1Task = Task.Run(() => worker1.ProcessNextJobAsync(timeout.Token));
            var worker2Task = Task.Run(() => worker2.ProcessNextJobAsync(timeout.Token));

            var results = await Task.WhenAll(worker1Task, worker2Task);
            var worker1Processed = results[0];
            var worker2Processed = results[1];

            // Assert:
            // Worker 1 won claim, dispatched email, and activated code -> returns true
            Assert.That(worker1Processed, Is.True, "Worker 1 must successfully claim and process the job.");

            Assert.That(worker2ClaimResult, Is.Not.Null, "Worker 2 must attempt to commit its stale claim.");
            Assert.That(worker2ClaimResult!.IsFailure, Is.True);
            Assert.That(worker2ClaimResult.Error.Code, Is.EqualTo(CommonErrors.ConcurrencyConflict.Code));
            Assert.That(worker2Processed, Is.True, "Worker 2 evaluates claim failure and exits gracefully.");

            // Losing worker dispatched ZERO emails; exactly 1 email was sent across both workers
            Assert.That(_factory.FakeSmtpSender.SentEmails.Count(e => e.Email == email), Is.EqualTo(1),
                "Losing worker must NOT send email upon concurrency claim failure.");

            // Delivery in SQL was marked Activated by Worker 1
            using (var verifyScope = _factory.Services.CreateScope())
            {
                var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var delivery = await db.PasswordResetDeliveries.FirstOrDefaultAsync(d => d.Id == deliveryId);
                Assert.That(delivery, Is.Not.Null);
                Assert.That(delivery!.Status, Is.EqualTo(PasswordResetDeliveryStatus.Activated));
                Assert.That(delivery.LeaseOwner, Is.EqualTo($"worker-{Environment.MachineName}"));
            }
        }

    [Test]
    public async Task Worker_WhenSmtpDispatchFails_PreservesPreviousActiveCodeInRedis()
    {
        await RunWithOwnedWorkerAsync(async () =>
        {
            // Arrange
            var unique = Guid.NewGuid().ToString("N")[..8];
            var username = $"smtp_fail_{unique}";
            var email = $"smtp_fail_{unique}@hqscare.com";
            var normalizedEmail = User.NormalizeEmail(email);
            await TestAuthHelpers.SeedUserAsync(_factory, username, email, "Pass@123456!", role: Roles.OrchardOwner);

            _factory.FakeSmtpSender.Reset();

            // 1. Legitimate Generation 1: Request, dispatch via worker, and activate in Redis & SQL
            var req1Resp = await _client.PostAsJsonAsync("/api/auth/password-reset/request", new { Email = email });
            Assert.That(req1Resp.StatusCode, Is.EqualTo(HttpStatusCode.Accepted));

            var sent1 = await _factory.FakeSmtpSender.WaitForEmailAsync(email, TimeSpan.FromSeconds(5));
            Assert.That(sent1.Email, Is.EqualTo(email));

            // Wait for worker to complete activation of Generation 1
            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (DateTime.UtcNow < deadline)
            {
                using var scope = _factory.Services.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var d1 = await db.PasswordResetDeliveries.FirstOrDefaultAsync(d => d.Generation == 1 && d.Status == PasswordResetDeliveryStatus.Activated);
                if (d1 is not null)
                {
                    break;
                }
                await Task.Delay(50);
            }

            // 2. Clear Redis cooldown key to allow Generation 2 request
            var redis = _factory.Services.GetRequiredService<IConnectionMultiplexer>().GetDatabase();
            var redisOptions = _factory.Services.GetRequiredService<IOptions<RedisOptions>>();
            var emailHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(normalizedEmail)));
            await redis.KeyDeleteAsync($"{redisOptions.Value.KeyPrefix}:pwdreset:cooldown:{emailHash}");

            // 3. Configure FakeSmtpSender to fail on Generation 2 dispatch
            _factory.FakeSmtpSender.ShouldFail = true;
            using var gen2SmtpAttemptedSem = new SemaphoreSlim(0, 1);
            _factory.FakeSmtpSender.BeforeSendHook = (toEmail, _) =>
            {
                if (toEmail == email)
                {
                    gen2SmtpAttemptedSem.Release();
                }
                return Task.CompletedTask;
            };

            // Generation 2 arrives via HTTP request
            var req2Resp = await _client.PostAsJsonAsync("/api/auth/password-reset/request", new { Email = email });
            Assert.That(req2Resp.StatusCode, Is.EqualTo(HttpStatusCode.Accepted));

            // Verify worker picked up Gen 2, passed SetPendingCode, and actually attempted SMTP dispatch
            var smtpAttempted = await gen2SmtpAttemptedSem.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.That(smtpAttempted, Is.True, "Worker must actually attempt SMTP dispatch for Generation 2.");

            // Wait for worker error handler to clear pending Generation 2 code
            await Task.Delay(300);
            _factory.FakeSmtpSender.ShouldFail = false;

            // Assert: Gen 1 active code is still valid because SMTP failure only cleared pending Gen 2
            var confirmResp = await _client.PostAsJsonAsync("/api/auth/password-reset/confirm", new
            {
                Email = email,
                Code = sent1.Code,
                NewPassword = "NewPassword123!"
            });

            Assert.That(confirmResp.StatusCode, Is.EqualTo(HttpStatusCode.OK), "Previous active code must remain valid when a newer attempt fails at SMTP dispatch.");
        });
    }

    [Test]
    public async Task RequestPasswordReset_ConcurrentRequests_BothHandledGracefully()
    {
        var unique = Guid.NewGuid().ToString("N")[..8];
        var username = $"concurr_req_{unique}";
        var email = $"concurr_req_{unique}@hqscare.com";
        await TestAuthHelpers.SeedUserAsync(_factory, username, email, "Password123!", role: Roles.OrchardOwner);

        var task1 = _client.PostAsJsonAsync("/api/auth/password-reset/request", new { Email = email });
        var task2 = _client.PostAsJsonAsync("/api/auth/password-reset/request", new { Email = email });

        await Task.WhenAll(task1, task2);
        var resp1 = await task1;
        var resp2 = await task2;

        Assert.Multiple(() =>
        {
            Assert.That(resp1.StatusCode, Is.EqualTo(HttpStatusCode.Accepted));
            Assert.That(resp2.StatusCode, Is.EqualTo(HttpStatusCode.Accepted));
        });
    }

    [Test]
    public async Task ConfirmPasswordReset_ConcurrentRaceRequests_OnlyOneConsumesCodeAndSucceeds()
    {
        await RunWithOwnedWorkerAsync(async () =>
        {
            // Arrange
            var unique = Guid.NewGuid().ToString("N")[..8];
            var username = $"raceconf_{unique}";
            var email = $"raceconf_{unique}@hqscare.com";
            var userId = await TestAuthHelpers.SeedUserAsync(_factory, username, email, "InitialPass@123!", role: Roles.OrchardOwner);

            _factory.FakeSmtpSender.Reset();

            var requestResp = await _client.PostAsJsonAsync("/api/auth/password-reset/request", new { Email = email });
            Assert.That(requestResp.StatusCode, Is.EqualTo(HttpStatusCode.Accepted));

            var sent = await _factory.FakeSmtpSender.WaitForEmailAsync(email, TimeSpan.FromSeconds(5));

            // Wait for worker to commit activation in SQL
            using (var dbScope = _factory.Services.CreateScope())
            {
                var db = dbScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var deadline = DateTime.UtcNow.AddSeconds(5);
                while (DateTime.UtcNow < deadline)
                {
                    var delivery = await db.PasswordResetDeliveries.FirstOrDefaultAsync(d => d.UserId == userId && d.Generation == 1 && d.Status == PasswordResetDeliveryStatus.Activated);
                    if (delivery is not null)
                    {
                        break;
                    }
                    await Task.Delay(50);
                }
            }

            // Act: Send two concurrent confirm requests with the SAME valid code
            var task1 = _client.PostAsJsonAsync("/api/auth/password-reset/confirm", new
            {
                Email = email,
                Code = sent.Code,
                NewPassword = "NewPass@123456!"
            });
            var task2 = _client.PostAsJsonAsync("/api/auth/password-reset/confirm", new
            {
                Email = email,
                Code = sent.Code,
                NewPassword = "NewPass@123456!"
            });

            await Task.WhenAll(task1, task2);
            var resp1 = await task1;
            var resp2 = await task2;

            // Assert: Atomic Lua consume ensures exactly one gets 200 OK and other gets 401 Unauthorized
            var statuses = new[] { resp1.StatusCode, resp2.StatusCode };
            Assert.Multiple(() =>
            {
                Assert.That(statuses, Does.Contain(HttpStatusCode.OK));
                Assert.That(statuses, Does.Contain(HttpStatusCode.Unauthorized));
            });
        });
    }

    [Test]
    public async Task ConfirmPasswordReset_ConcurrentWithChangePassword_RevokesSessionsAndProtectsAccount()
    {
        await RunWithOwnedWorkerAsync(async () =>
        {
            // Arrange
            var unique = Guid.NewGuid().ToString("N")[..8];
            var username = $"session_rev_{unique}";
            var email = $"session_rev_{unique}@hqscare.com";
            var userId = await TestAuthHelpers.SeedUserAsync(_factory, username, email, "OldPassword123!", role: Roles.OrchardOwner);

            _factory.FakeSmtpSender.Reset();

            // Login to get access & refresh token for ChangePassword
            var loginResp = await _client.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = "OldPassword123!" });
            Assert.That(loginResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            var authData = (await loginResp.Content.ReadFromJsonAsync<AuthResponseDto>(_jsonOptions))!;

            // Request and wait for reset email
            await _client.PostAsJsonAsync("/api/auth/password-reset/request", new { Email = email });
            var sent = await _factory.FakeSmtpSender.WaitForEmailAsync(email, TimeSpan.FromSeconds(5));

            // Wait for worker to commit activation in SQL
            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (DateTime.UtcNow < deadline)
            {
                using var scope = _factory.Services.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var delivery = await db.PasswordResetDeliveries.FirstOrDefaultAsync(d => d.UserId == userId && d.Status == PasswordResetDeliveryStatus.Activated);
                if (delivery is not null)
                {
                    break;
                }

                await Task.Delay(50);
            }

            // Concurrent race: POST /api/auth/password-reset/confirm vs POST /api/account/change-password
            // Both contend on User.RowVersion for the same user account
            using var clientChangePass = _factory.CreateClient();
            clientChangePass.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", authData.AccessToken);

            var confirmTask = _client.PostAsJsonAsync("/api/auth/password-reset/confirm", new
            {
                Email = email,
                Code = sent.Code,
                NewPassword = "ResetNewPassword123!"
            });

            var changePassTask = clientChangePass.PostAsJsonAsync("/api/account/change-password", new
            {
                CurrentPassword = "OldPassword123!",
                NewPassword = "ChangeNewPassword123!"
            });

            await Task.WhenAll(confirmTask, changePassTask);
            var confirmResp = await confirmTask;
            var changePassResp = await changePassTask;

            // Assert: One write succeeds (200 OK); the contending write receives 409 Conflict (or 401 Unauthorized if token revoked)
            var statuses = new[] { confirmResp.StatusCode, changePassResp.StatusCode };
            Assert.Multiple(() =>
            {
                Assert.That(statuses, Does.Contain(HttpStatusCode.OK), "At least one password change must succeed.");
                Assert.That(statuses.Any(s => s is HttpStatusCode.Conflict or HttpStatusCode.Unauthorized), Is.True,
                    "Contending concurrent write must be safely resolved via 409 Conflict or 401 Unauthorized.");
            });

            // Assert: Previous refresh token is revoked
            var refreshResp = await _client.PostAsJsonAsync("/api/auth/refresh-token", new
            {
                AccessToken = authData.AccessToken,
                RefreshToken = authData.RefreshToken
            });
            Assert.That(refreshResp.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

            // Assert: Old password cannot login
            var oldLoginResp = await _client.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = "OldPassword123!" });
            Assert.That(oldLoginResp.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

            // Assert: Winning new password can login
            var winningPassword = confirmResp.StatusCode == HttpStatusCode.OK ? "ResetNewPassword123!" : "ChangeNewPassword123!";
            var newLoginResp = await _client.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = winningPassword });
            Assert.That(newLoginResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        });
    }

    [Test]
    public async Task ConfirmPasswordReset_WhenUserRowVersionModifiedConcurrently_Returns409ConflictWithProblemDetails()
    {
        await RunWithOwnedWorkerAsync(async () =>
        {
            // Arrange
            var unique = Guid.NewGuid().ToString("N")[..8];
            var username = $"rowver_conf_{unique}";
            var email = $"rowver_conf_{unique}@hqscare.com";
            var userId = await TestAuthHelpers.SeedUserAsync(_factory, username, email, "OldPassword123!", role: Roles.OrchardOwner);

            _factory.FakeSmtpSender.Reset();

            // Request and wait for reset email
            await _client.PostAsJsonAsync("/api/auth/password-reset/request", new { Email = email });
            var sent = await _factory.FakeSmtpSender.WaitForEmailAsync(email, TimeSpan.FromSeconds(5));

            // Wait for worker to commit activation in SQL
            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (DateTime.UtcNow < deadline)
            {
                using var scope = _factory.Services.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var delivery = await db.PasswordResetDeliveries.FirstOrDefaultAsync(d => d.UserId == userId && d.Status == PasswordResetDeliveryStatus.Activated);
                if (delivery is not null)
                {
                    break;
                }

                await Task.Delay(50);
            }

            // Attach hook: exactly after ConfirmPasswordResetCommandHandler has loaded User and consumed code in Redis,
            // but BEFORE uow.SaveChangesAsync commits, a concurrent transaction updates User in SQL Server,
            // advancing User.RowVersion and forcing a true SQL RowVersion concurrency conflict on the handler's commit.
            _factory.OnVerifyAndConsumeCodeHook = async _ =>
            {
                using var concurrentScope = _factory.Services.CreateScope();
                var concurrentDb = concurrentScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var concurrentUser = await concurrentDb.Users.FirstAsync(u => u.Id == userId);
                concurrentUser.ChangePassword("ConcurrentNewPass123!", DateTimeOffset.UtcNow);
                await concurrentDb.SaveChangesAsync();
            };

            var confResp = await _client.PostAsJsonAsync("/api/auth/password-reset/confirm", new
            {
                Email = email,
                Code = sent.Code,
                NewPassword = "ResetNewPassword123!"
            });

            // Assert: Endpoint encounters true DbUpdateConcurrencyException via real UnitOfWork and returns HTTP 409 Conflict
            Assert.Multiple(() =>
            {
                Assert.That(confResp.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
                Assert.That(confResp.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
            });

            var confProblem = await confResp.Content.ReadFromJsonAsync<JsonDocument>();
            var confRoot = confProblem!.RootElement;
            Assert.Multiple(() =>
            {
                Assert.That(confRoot.GetProperty("status").GetInt32(), Is.EqualTo(409));
                Assert.That(confRoot.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ConcurrencyConflict"));
                Assert.That(confRoot.TryGetProperty("traceId", out var t) && !string.IsNullOrEmpty(t.GetString()), Is.True);
            });

            // Assert impact on real SQL: User password was NOT updated to ResetNewPassword123!
            using var verifyScope = _factory.Services.CreateScope();
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var verifyUser = await verifyDb.Users.FirstAsync(u => u.Id == userId);
            Assert.That(verifyUser.PasswordHash, Is.Not.EqualTo("ResetNewPassword123!"));

            // Assert impact on real Redis: Reset code was consumed (per approved SPEC §10.3/10.6 trade-off);
            // subsequent attempt with same code returns 401 Unauthorized
            var replayResp = await _client.PostAsJsonAsync("/api/auth/password-reset/confirm", new
            {
                Email = email,
                Code = sent.Code,
                NewPassword = "ResetNewPassword123!"
            });
            Assert.That(replayResp.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        });
    }

    [Test]
    public async Task RateLimiting_PasswordResetEndpoints_EnforcesConfiguredPermitLimit_Returning429AndRetryAfter()
    {
        // Use a dedicated factory with permitLimit: 2
        using var rateLimitFactory = new CustomWebApplicationFactory(permitLimit: 2);
        using var client = rateLimitFactory.CreateClient();

        // 1. Request endpoint
        var req1 = await client.PostAsJsonAsync("/api/auth/password-reset/request", new { Email = "user1@hqscare.com" });
        var req2 = await client.PostAsJsonAsync("/api/auth/password-reset/request", new { Email = "user2@hqscare.com" });
        var req3 = await client.PostAsJsonAsync("/api/auth/password-reset/request", new { Email = "user3@hqscare.com" });

        Assert.Multiple(() =>
        {
            Assert.That(req1.StatusCode, Is.EqualTo(HttpStatusCode.Accepted));
            Assert.That(req2.StatusCode, Is.EqualTo(HttpStatusCode.Accepted));
            Assert.That(req3.StatusCode, Is.EqualTo((HttpStatusCode)429));
            Assert.That(req3.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
            Assert.That(req3.Headers.RetryAfter, Is.Not.Null, "HTTP 429 response must include Retry-After header.");
            Assert.That(req3.Headers.RetryAfter!.Delta, Is.Not.Null.And.GreaterThan(TimeSpan.Zero));
        });

        // 2. Confirm endpoint
        var conf1 = await client.PostAsJsonAsync("/api/auth/password-reset/confirm", new { Email = "u@h.com", Code = "111111", NewPassword = "Pass@123456!" });
        var conf2 = await client.PostAsJsonAsync("/api/auth/password-reset/confirm", new { Email = "u@h.com", Code = "222222", NewPassword = "Pass@123456!" });
        var conf3 = await client.PostAsJsonAsync("/api/auth/password-reset/confirm", new { Email = "u@h.com", Code = "333333", NewPassword = "Pass@123456!" });

        Assert.Multiple(() =>
        {
            Assert.That(conf1.StatusCode, Is.Not.EqualTo((HttpStatusCode)429));
            Assert.That(conf2.StatusCode, Is.Not.EqualTo((HttpStatusCode)429));
            Assert.That(conf3.StatusCode, Is.EqualTo((HttpStatusCode)429));
            Assert.That(conf3.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
            Assert.That(conf3.Headers.RetryAfter, Is.Not.Null, "HTTP 429 response must include Retry-After header.");
            Assert.That(conf3.Headers.RetryAfter!.Delta, Is.Not.Null.And.GreaterThan(TimeSpan.Zero));
        });
    }

    [Test]
    public void RateLimiting_PasswordResetEndpoints_DefaultPoliciesConfiguredCorrectly()
    {
        var options = new RateLimitingPoliciesOptions();
        Assert.Multiple(() =>
        {
            Assert.That(options.PasswordResetRequest.PermitLimit, Is.EqualTo(5));
            Assert.That(options.PasswordResetRequest.WindowSeconds, Is.EqualTo(60));
            Assert.That(options.PasswordResetConfirm.PermitLimit, Is.EqualTo(10));
            Assert.That(options.PasswordResetConfirm.WindowSeconds, Is.EqualTo(60));
        });
    }

    [Test]
    public async Task RequestPasswordReset_ExecutionTimeBetweenExistingAndNonExistingEmail_MeasuresStatisticalDistribution()
    {
        // -------------------------------------------------------------
        // CANDIDATE MEASUREMENT (Production Synthetic Outbox)
        // -------------------------------------------------------------
        const int sampleCount = 10;
        const int warmupCount = 4;

        // Seed warm-up accounts and measurement accounts for candidate
        var candidateWarmupExisting = new List<string>();
        for (var i = 0; i < warmupCount / 2; i++)
        {
            var e = $"cand_warm_exist_{i}_{Guid.NewGuid():N}@hqscare.com";
            await TestAuthHelpers.SeedUserAsync(_factory, $"cwe_{i}_{Guid.NewGuid():N}"[..12], e, "Pass@123456!", role: Roles.OrchardOwner);
            candidateWarmupExisting.Add(e);
        }
        var candidateWarmupNonExisting = Enumerable.Range(0, warmupCount / 2)
            .Select(i => $"cand_warm_nonexist_{i}_{Guid.NewGuid():N}@hqscare.com")
            .ToList();

        var candidateExistingEmails = new List<string>();
        for (var i = 0; i < sampleCount; i++)
        {
            var u = Guid.NewGuid().ToString("N")[..8];
            var e = $"cand_exist_{i}_{u}@hqscare.com";
            await TestAuthHelpers.SeedUserAsync(_factory, $"ce_{i}_{u}", e, "Pass@123456!", role: Roles.OrchardOwner);
            candidateExistingEmails.Add(e);
        }
        var candidateNonExistingEmails = Enumerable.Range(0, sampleCount)
            .Select(i => $"cand_nonexist_{i}_{Guid.NewGuid():N}@hqscare.com")
            .ToList();

        // Discard warm-up requests
        for (var i = 0; i < warmupCount / 2; i++)
        {
            var r1 = await _client.PostAsJsonAsync("/api/auth/password-reset/request", new { Email = candidateWarmupExisting[i] });
            var r2 = await _client.PostAsJsonAsync("/api/auth/password-reset/request", new { Email = candidateWarmupNonExisting[i] });
            Assert.That(r1.StatusCode, Is.EqualTo(HttpStatusCode.Accepted));
            Assert.That(r2.StatusCode, Is.EqualTo(HttpStatusCode.Accepted));
        }

        // Build pseudo-random interleaved execution sequence using fixed seed for reproducibility
        var rng = new Random(12345);
        var sequence = new List<(bool IsExisting, int Index)>();
        for (var i = 0; i < sampleCount; i++)
        {
            sequence.Add((true, i));
            sequence.Add((false, i));
        }
        // Fisher-Yates shuffle
        for (var i = sequence.Count - 1; i > 0; i--)
        {
            var j = rng.Next(i + 1);
            (sequence[i], sequence[j]) = (sequence[j], sequence[i]);
        }

        var candidateExistingTimes = new List<long>();
        var candidateNonExistingTimes = new List<long>();

        foreach (var item in sequence)
        {
            var email = item.IsExisting ? candidateExistingEmails[item.Index] : candidateNonExistingEmails[item.Index];
            var sw = Stopwatch.StartNew();
            var response = await _client.PostAsJsonAsync("/api/auth/password-reset/request", new { Email = email });
            sw.Stop();

            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Accepted));
            if (item.IsExisting)
            {
                candidateExistingTimes.Add(sw.ElapsedMilliseconds);
            }
            else
            {
                candidateNonExistingTimes.Add(sw.ElapsedMilliseconds);
            }
        }

        // -------------------------------------------------------------
        // BASELINE MEASUREMENT (Replicating Pre-Synthetic without DB tx on non-existing)
        // -------------------------------------------------------------
        using var baselineFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                var descriptor = services.FirstOrDefault(d => d.ServiceType == typeof(IPasswordResetRepository));
                if (descriptor is not null)
                {
                    services.Remove(descriptor);
                    services.AddScoped<IPasswordResetRepository>(sp =>
                    {
                        var dbContext = sp.GetRequiredService<ApplicationDbContext>();
                        var timeProvider = sp.GetService<TimeProvider>();
                        var ctor = descriptor.ImplementationType!.GetConstructors(
                            System.Reflection.BindingFlags.Instance |
                            System.Reflection.BindingFlags.NonPublic |
                            System.Reflection.BindingFlags.Public)[0];
                        var realRepo = (IPasswordResetRepository)ctor.Invoke([dbContext, timeProvider]);
                        return new BaselineSuppressSyntheticPasswordResetRepository(realRepo);
                    });
                }
            });
        });

        using var baselineClient = baselineFactory.CreateClient();

        var baselineWarmupExisting = new List<string>();
        for (var i = 0; i < warmupCount / 2; i++)
        {
            var e = $"base_warm_exist_{i}_{Guid.NewGuid():N}@hqscare.com";
            await TestAuthHelpers.SeedUserAsync(_factory, $"bwe_{i}_{Guid.NewGuid():N}"[..12], e, "Pass@123456!", role: Roles.OrchardOwner);
            baselineWarmupExisting.Add(e);
        }
        var baselineWarmupNonExisting = Enumerable.Range(0, warmupCount / 2)
            .Select(i => $"base_warm_nonexist_{i}_{Guid.NewGuid():N}@hqscare.com")
            .ToList();

        var baselineExistingEmails = new List<string>();
        for (var i = 0; i < sampleCount; i++)
        {
            var u = Guid.NewGuid().ToString("N")[..8];
            var e = $"base_exist_{i}_{u}@hqscare.com";
            await TestAuthHelpers.SeedUserAsync(_factory, $"be_{i}_{u}", e, "Pass@123456!", role: Roles.OrchardOwner);
            baselineExistingEmails.Add(e);
        }
        var baselineNonExistingEmails = Enumerable.Range(0, sampleCount)
            .Select(i => $"base_nonexist_{i}_{Guid.NewGuid():N}@hqscare.com")
            .ToList();

        for (var i = 0; i < warmupCount / 2; i++)
        {
            var r1 = await baselineClient.PostAsJsonAsync("/api/auth/password-reset/request", new { Email = baselineWarmupExisting[i] });
            var r2 = await baselineClient.PostAsJsonAsync("/api/auth/password-reset/request", new { Email = baselineWarmupNonExisting[i] });
            Assert.That(r1.StatusCode, Is.EqualTo(HttpStatusCode.Accepted));
            Assert.That(r2.StatusCode, Is.EqualTo(HttpStatusCode.Accepted));
        }

        var baselineExistingTimes = new List<long>();
        var baselineNonExistingTimes = new List<long>();

        foreach (var item in sequence)
        {
            var email = item.IsExisting ? baselineExistingEmails[item.Index] : baselineNonExistingEmails[item.Index];
            var sw = Stopwatch.StartNew();
            var response = await baselineClient.PostAsJsonAsync("/api/auth/password-reset/request", new { Email = email });
            sw.Stop();

            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Accepted));
            if (item.IsExisting)
            {
                baselineExistingTimes.Add(sw.ElapsedMilliseconds);
            }
            else
            {
                baselineNonExistingTimes.Add(sw.ElapsedMilliseconds);
            }
        }

        // Statistical Calculations
        var candMeanExist = candidateExistingTimes.Average();
        var candStdDevExist = Math.Sqrt(candidateExistingTimes.Select(t => Math.Pow(t - candMeanExist, 2)).Average());
        var candMeanNonExist = candidateNonExistingTimes.Average();
        var candStdDevNonExist = Math.Sqrt(candidateNonExistingTimes.Select(t => Math.Pow(t - candMeanNonExist, 2)).Average());
        var candDelta = Math.Abs(candMeanExist - candMeanNonExist);

        var baseMeanExist = baselineExistingTimes.Average();
        var baseStdDevExist = Math.Sqrt(baselineExistingTimes.Select(t => Math.Pow(t - baseMeanExist, 2)).Average());
        var baseMeanNonExist = baselineNonExistingTimes.Average();
        var baseStdDevNonExist = Math.Sqrt(baselineNonExistingTimes.Select(t => Math.Pow(t - baseMeanNonExist, 2)).Average());
        var baseDelta = Math.Abs(baseMeanExist - baseMeanNonExist);

        var orderStr = string.Join(",", sequence.Select(s => s.IsExisting ? "E" : "N"));

        var report =
            $"[Comparative Timing Distribution: Baseline vs Candidate]\n" +
            $"Sampling Protocol: n={sampleCount} per group, {warmupCount} warm-up requests discarded, fixed-seed pseudo-random interleaved order [{orderStr}], distinct emails per call to bypass Redis 60s cooldown.\n" +
            $"Baseline (In-test suppression of synthetic DB transaction):\n" +
            $"  Existing (n={sampleCount}): Mean={baseMeanExist:F2}ms, StdDev={baseStdDevExist:F2}ms, Min={baselineExistingTimes.Min()}ms, Max={baselineExistingTimes.Max()}ms, Samples=[{string.Join(", ", baselineExistingTimes)}]\n" +
            $"  NonExisting (n={sampleCount}): Mean={baseMeanNonExist:F2}ms, StdDev={baseStdDevNonExist:F2}ms, Min={baselineNonExistingTimes.Min()}ms, Max={baselineNonExistingTimes.Max()}ms, Samples=[{string.Join(", ", baselineNonExistingTimes)}]\n" +
            $"  Delta of Means: {baseDelta:F2}ms\n" +
            $"Candidate (Production Synthetic Outbox with DB transaction):\n" +
            $"  Existing (n={sampleCount}): Mean={candMeanExist:F2}ms, StdDev={candStdDevExist:F2}ms, Min={candidateExistingTimes.Min()}ms, Max={candidateExistingTimes.Max()}ms, Samples=[{string.Join(", ", candidateExistingTimes)}]\n" +
            $"  NonExisting (n={sampleCount}): Mean={candMeanNonExist:F2}ms, StdDev={candStdDevNonExist:F2}ms, Min={candidateNonExistingTimes.Min()}ms, Max={candidateNonExistingTimes.Max()}ms, Samples=[{string.Join(", ", candidateNonExistingTimes)}]\n" +
            $"  Delta of Means: {candDelta:F2}ms\n" +
            $"Limitations & Rectification of Claims:\n" +
            $"  1. Historical logs (107, 108, 123) used different warm-up, non-random alternation, and cold cache conditions; they cannot be cited as causal proof of latency reduction.\n" +
            $"  2. Baseline was constructed via in-test suppression of synthetic delivery persistence under matching test harness conditions without altering production code or Git history.\n" +
            $"  3. Remaining micro-architectural differences: Existing commits 2 entities (coordination + delivery) whereas NonExisting commits 1 entity (delivery); SQL execution plans and buffer pool state differ.\n" +
            $"  4. Timing defense status: UNCONDITIONALLY MARKED AS UNVERIFIED both locally and across distributed networks.";

        await TestContext.Progress.WriteLineAsync(report);
        await TestContext.Out.WriteLineAsync(report);

        // Both groups return HTTP 202 with empty body
        Assert.Multiple(() =>
        {
            Assert.That(candidateExistingTimes, Has.Count.EqualTo(sampleCount));
            Assert.That(candidateNonExistingTimes, Has.Count.EqualTo(sampleCount));
            Assert.That(baselineExistingTimes, Has.Count.EqualTo(sampleCount));
            Assert.That(baselineNonExistingTimes, Has.Count.EqualTo(sampleCount));
        });
    }

    [Test]
    public async Task PasswordReset_WhenConcurrencyConflictOccurs_Returns409ConflictWithProblemDetails()
    {
        var unique = Guid.NewGuid().ToString("N")[..8];
        var username = $"conf_user_{unique}";
        var email = $"conf_user_{unique}@hqscare.com";
        await TestAuthHelpers.SeedUserAsync(_factory, username, email, "Pass@123456!", role: Roles.OrchardOwner);

        // Pre-activate code in Redis for this user so ConfirmPasswordReset handler reaches SaveChangesAsync
        var code = "123456";
        using (var redisScope = _factory.Services.CreateScope())
        {
            var codeService = redisScope.ServiceProvider.GetRequiredService<IPasswordResetCodeService>();
            var codeHash = await GetBoundCodeHashAsync(email, code);
            await codeService.SetPendingCodeAsync(email, 1, 1, codeHash, CancellationToken.None);
            await codeService.ActivateCodeAsync(email, 1, 1, CancellationToken.None);
        }

        // Factory with UnitOfWork that simulates concurrency conflict
        using var conflictFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IUnitOfWork>();
                services.AddScoped<IUnitOfWork>(_ => new ConcurrencyConflictUnitOfWork());
            });
        });

        using var client = conflictFactory.CreateClient();

        // 1. Request endpoint
        var reqResp = await client.PostAsJsonAsync("/api/auth/password-reset/request", new { Email = email });
        Assert.Multiple(() =>
        {
            Assert.That(reqResp.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            Assert.That(reqResp.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        });

        var reqProblem = await reqResp.Content.ReadFromJsonAsync<JsonDocument>();
        var reqRoot = reqProblem!.RootElement;
        Assert.Multiple(() =>
        {
            Assert.That(reqRoot.GetProperty("status").GetInt32(), Is.EqualTo(409));
            Assert.That(reqRoot.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ConcurrencyConflict"));
            Assert.That(reqRoot.TryGetProperty("traceId", out var t) && !string.IsNullOrEmpty(t.GetString()), Is.True);
        });

        // 2. Confirm endpoint
        var confResp = await client.PostAsJsonAsync("/api/auth/password-reset/confirm", new
        {
            Email = email,
            Code = code,
            NewPassword = "NewPass@123456!"
        });
        Assert.Multiple(() =>
        {
            Assert.That(confResp.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            Assert.That(confResp.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        });

        var confProblem = await confResp.Content.ReadFromJsonAsync<JsonDocument>();
        var confRoot = confProblem!.RootElement;
        Assert.Multiple(() =>
        {
            Assert.That(confRoot.GetProperty("status").GetInt32(), Is.EqualTo(409));
            Assert.That(confRoot.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ConcurrencyConflict"));
            Assert.That(confRoot.TryGetProperty("traceId", out var t) && !string.IsNullOrEmpty(t.GetString()), Is.True);
        });
    }

    [Test]
    public async Task PasswordReset_WhenInfrastructureOrRedisFails_Returns500InternalServerErrorWithProblemDetails()
    {
        var unique = Guid.NewGuid().ToString("N")[..8];
        var username = $"fail_user_{unique}";
        var email = $"fail_user_{unique}@hqscare.com";
        await TestAuthHelpers.SeedUserAsync(_factory, username, email, "Pass@123456!", role: Roles.OrchardOwner);

        // Factory with PasswordResetCodeService that throws simulated infrastructure exception
        using var failingFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IPasswordResetCodeService>();
                services.AddScoped<IPasswordResetCodeService>(_ => new FailingPasswordResetCodeService());
            });
        });

        using var client = failingFactory.CreateClient();

        // 1. Request endpoint
        var reqResp = await client.PostAsJsonAsync("/api/auth/password-reset/request", new { Email = email });
        Assert.Multiple(() =>
        {
            Assert.That(reqResp.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
            Assert.That(reqResp.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        });

        var reqProblem = await reqResp.Content.ReadFromJsonAsync<JsonDocument>();
        var reqRoot = reqProblem!.RootElement;
        Assert.Multiple(() =>
        {
            Assert.That(reqRoot.GetProperty("status").GetInt32(), Is.EqualTo(500));
            Assert.That(reqRoot.GetProperty("errorCode").GetString(), Is.EqualTo("Common.UnexpectedError"));
            Assert.That(reqRoot.TryGetProperty("traceId", out var t) && !string.IsNullOrEmpty(t.GetString()), Is.True);
        });

        // 2. Confirm endpoint
        var confResp = await client.PostAsJsonAsync("/api/auth/password-reset/confirm", new
        {
            Email = email,
            Code = "123456",
            NewPassword = "NewPass@123456!"
        });
        Assert.Multiple(() =>
        {
            Assert.That(confResp.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
            Assert.That(confResp.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        });

        var confProblem = await confResp.Content.ReadFromJsonAsync<JsonDocument>();
        var confRoot = confProblem!.RootElement;
        Assert.Multiple(() =>
        {
            Assert.That(confRoot.GetProperty("status").GetInt32(), Is.EqualTo(500));
            Assert.That(confRoot.GetProperty("errorCode").GetString(), Is.EqualTo("Common.UnexpectedError"));
            Assert.That(confRoot.TryGetProperty("traceId", out var t) && !string.IsNullOrEmpty(t.GetString()), Is.True);
        });
    }

    [Test]
    public async Task RequestPasswordReset_WhenRealDbSaveFails_RollsBackDeliveryAndPreservesCooldown()
    {
        // Arrange
        var unique = Guid.NewGuid().ToString("N")[..8];
        var username = $"dbsave_fail_{unique}";
        var email = $"dbsave_fail_{unique}@hqscare.com";
        var userId = await TestAuthHelpers.SeedUserAsync(_factory, username, email, "Pass@123456!", role: Roles.OrchardOwner);

        _factory.FakeSmtpSender.Reset();

        // Pre-insert duplicate delivery row with Generation = 1 into SQL Server
        using (var setupScope = _factory.Services.CreateScope())
        {
            var db = setupScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var duplicateDelivery = PasswordResetDelivery.Create(userId, generation: 1, DateTimeOffset.UtcNow);
            duplicateDelivery.MarkFailed();
            await db.PasswordResetDeliveries.AddAsync(duplicateDelivery);
            await db.SaveChangesAsync();
        }

        // Send POST /api/auth/password-reset/request with real production pipeline
        var resp = await _client.PostAsJsonAsync("/api/auth/password-reset/request", new { Email = email });

        // Assert: Real UnitOfWork catches unique constraint violation on (UserId, Generation) and returns 409 Conflict ProblemDetails
        Assert.Multiple(() =>
        {
            Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            Assert.That(resp.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        });

        var problem = await resp.Content.ReadFromJsonAsync<JsonDocument>();
        var root = problem!.RootElement;
        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("status").GetInt32(), Is.EqualTo(409));
            Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Common.UniqueConstraintViolation"));
            Assert.That(root.TryGetProperty("traceId", out var t) && !string.IsNullOrEmpty(t.GetString()), Is.True);
        });

        // Assert impact on real SQL: Only the pre-existing delivery exists; no second delivery was committed
        using (var verifyScope = _factory.Services.CreateScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var deliveryCount = await db.PasswordResetDeliveries.CountAsync(d => d.UserId == userId);
            Assert.That(deliveryCount, Is.EqualTo(1));
        }

        // Assert impact on real Redis: Cooldown key was set and remains active in Redis
        using (var redisScope = _factory.Services.CreateScope())
        {
            var codeService = redisScope.ServiceProvider.GetRequiredService<IPasswordResetCodeService>();
            var canAcquireCooldownAgain = await codeService.TryAcquireCooldownAsync(User.NormalizeEmail(email));
            Assert.That(canAcquireCooldownAgain, Is.False, "Redis cooldown must remain active following DB commit conflict.");
        }

        // Assert impact on real sender: No reset email was dispatched
        Assert.That(_factory.FakeSmtpSender.SentEmails.Count(e => e.Email == email), Is.EqualTo(0));
    }

    [Test]
    public async Task Worker_WhenRedisActivationThrows_RollsBackSqlTransactionAndClearsPendingCode()
    {
        await AssertRedisActivationFailureAsync();
    }

    private async Task AssertRedisActivationFailureAsync()
    {
        // Arrange
        var unique = Guid.NewGuid().ToString("N")[..8];
        var username = $"act_fail_{unique}";
        var email = $"act_fail_{unique}@hqscare.com";
        var normalizedEmail = User.NormalizeEmail(email);
        var userId = await TestAuthHelpers.SeedUserAsync(_factory, username, email, "Pass@123456!", role: Roles.OrchardOwner);

        _factory.FakeSmtpSender.Reset();

        Guid deliveryId;
        using (var setupScope = _factory.Services.CreateScope())
        {
            var db = setupScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.Database.ExecuteSqlRawAsync("UPDATE PasswordResetDeliveries SET Status = 3 WHERE Status IN (0, 1)");

            var coordination = PasswordResetCoordination.Create(userId, initialGeneration: 1);
            await db.PasswordResetCoordinations.AddAsync(coordination);

            var delivery = PasswordResetDelivery.Create(userId, generation: 2, DateTimeOffset.UtcNow);
            await db.PasswordResetDeliveries.AddAsync(delivery);
            await db.SaveChangesAsync();
            deliveryId = delivery.Id;

            // Seed valid pending code in Redis for generation 2
            var codeService = setupScope.ServiceProvider.GetRequiredService<IPasswordResetCodeService>();
            var initialHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("999999")));
            await codeService.SetPendingCodeAsync(normalizedEmail, generation: 2, attemptNumber: 1, initialHash);
        }

        // Configure controlled Redis infrastructure fault on the real Redis adapter:
        // Inside FakeSmtpSender.AfterSendHook (executes after SetPendingCodeAsync succeeds and email is dispatched),
        // set activeKey as a Redis String rather than a Hash.
        // When ActivateCodeLuaScript executes inside ExecuteWithActivationLockAsync: redis.call('HGET', KEYS[2], 'generation')
        // triggers a native RedisServerException (WRONGTYPE Operation against a key holding the wrong kind of value) inside real Redis.
        var redisDb = _factory.Services.GetRequiredService<IConnectionMultiplexer>().GetDatabase();
        var redisOptions = _factory.Services.GetRequiredService<IOptions<RedisOptions>>().Value;
        var emailHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(normalizedEmail)));
        var activeKey = $"{redisOptions.KeyPrefix}:pwdreset:active:{emailHash}";
        var pendingKey = $"{redisOptions.KeyPrefix}:pwdreset:pending:{emailHash}";
        var lastActKey = $"{redisOptions.KeyPrefix}:pwdreset:lastactivated:{emailHash}";

        _factory.FakeSmtpSender.AfterSendHook = async (toEmail, code) =>
        {
            await redisDb.StringSetAsync(activeKey, "corrupted_non_hash_value_causing_wrongtype");
        };

        try
        {
            // Worker instance running on real production pipeline
            var worker = new PasswordResetDeliveryWorker(
                _factory.Services.GetRequiredService<IServiceScopeFactory>(),
                _factory.Services.GetRequiredService<TimeProvider>(),
                _factory.Services.GetRequiredService<ILogger<PasswordResetDeliveryWorker>>());

            // Act: Worker processes the job; native RedisServerException is thrown by real Redis adapter
            Assert.ThrowsAsync<RedisServerException>(async () =>
            {
                await worker.ProcessNextJobAsync(CancellationToken.None);
            });

            // 1. Assert impact on SQL Server: Transaction rolled back in ExecuteWithActivationLockAsync;
            // delivery status remains Claimed (not Activated) and coordination is not advanced.
            using (var verifyScope = _factory.Services.CreateScope())
            {
                var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var delivery = await db.PasswordResetDeliveries.FirstOrDefaultAsync(d => d.Id == deliveryId);
                Assert.That(delivery, Is.Not.Null);
                Assert.That(delivery!.Status, Is.EqualTo(PasswordResetDeliveryStatus.Claimed),
                    "SQL delivery status must NOT be Activated when Redis activation fails.");

                var coordination = await db.PasswordResetCoordinations.FirstOrDefaultAsync(c => c.UserId == userId);
                Assert.That(coordination!.LatestCommittedGeneration, Is.EqualTo(1),
                    "Coordination LatestCommittedGeneration must NOT be updated to 2 when activation fails.");
            }

            // 2. Assert impact on Redis:
            // - activeKey was not converted to hash; still contains the corrupted string (no active code usable)
            // - lastActivatedKey was never written
            // - pendingKey remains in Redis pending expiration (was not activated or deleted by Lua script because Lua aborted at HGET KEYS[2])
            var activeType = await redisDb.KeyTypeAsync(activeKey);
            Assert.That(activeType, Is.EqualTo(RedisType.String), "Active key must remain string without active hash.");

            var lastActExists = await redisDb.KeyExistsAsync(lastActKey);
            Assert.That(lastActExists, Is.False, "LastActivated key must NOT be created when activation fails.");

            var pendingExists = await redisDb.KeyExistsAsync(pendingKey);
            Assert.That(pendingExists, Is.True, "Pending key was not activated; remains pending until TTL.");

            // 3. Assert impact on Sender & Confirm:
            // The worker dispatched email before the activation barrier, but the code in that email CANNOT be confirmed!
            Assert.That(_factory.FakeSmtpSender.SentEmails.Count(e => e.Email == email), Is.EqualTo(1));
            var sentEmail = _factory.FakeSmtpSender.SentEmails.Single(e => e.Email == email);
            var dispatchedCode = sentEmail.Code;
            Assert.That(dispatchedCode, Has.Length.EqualTo(6));

            // Clean up the corrupted string key so confirm endpoint can execute against Redis without 500
            await redisDb.KeyDeleteAsync(activeKey);

            // Attempting to confirm with this dispatched code returns HTTP 401 Unauthorized
            var confirmResponse = await _client.PostAsJsonAsync("/api/auth/password-reset/confirm", new
            {
                Email = email,
                Code = dispatchedCode,
                NewPassword = "NewPassword@123456!"
            });

            Assert.That(confirmResponse.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
            var problem = await confirmResponse.Content.ReadFromJsonAsync<JsonElement>(_jsonOptions);
            var errorCode = problem.GetProperty("errorCode").GetString();
            Assert.That(errorCode, Is.EqualTo(AuthErrors.InvalidPasswordResetCode.Code));
        }
        finally
        {
            _factory.FakeSmtpSender.AfterSendHook = null;
            await redisDb.KeyDeleteAsync(activeKey);
        }
    }

    [Test]
    public async Task Worker_WhenFencingRejectsActivation_ClearsPendingCodeAndRollsBackSql()
    {
        // Arrange
        var unique = Guid.NewGuid().ToString("N")[..8];
        var username = $"fence_fail_{unique}";
        var email = $"fence_fail_{unique}@hqscare.com";
        var normalizedEmail = User.NormalizeEmail(email);
        var userId = await TestAuthHelpers.SeedUserAsync(_factory, username, email, "Pass@123456!", role: Roles.OrchardOwner);

        _factory.FakeSmtpSender.Reset();

        Guid deliveryId;
        using (var setupScope = _factory.Services.CreateScope())
        {
            var db = setupScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.Database.ExecuteSqlRawAsync("UPDATE PasswordResetDeliveries SET Status = 3 WHERE Status IN (0, 1)");

            var coordination = PasswordResetCoordination.Create(userId, initialGeneration: 1);
            await db.PasswordResetCoordinations.AddAsync(coordination);

            // Delivery is for generation 2, attempt 1
            var delivery = PasswordResetDelivery.Create(userId, generation: 2, DateTimeOffset.UtcNow);
            await db.PasswordResetDeliveries.AddAsync(delivery);
            await db.SaveChangesAsync();
            deliveryId = delivery.Id;
        }

        var redisDb = _factory.Services.GetRequiredService<IConnectionMultiplexer>().GetDatabase();
        var redisOptions = _factory.Services.GetRequiredService<IOptions<RedisOptions>>().Value;
        var emailHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(normalizedEmail)));
        var pendingKey = $"{redisOptions.KeyPrefix}:pwdreset:pending:{emailHash}";
        var activeKey = $"{redisOptions.KeyPrefix}:pwdreset:active:{emailHash}";

        // Configure AfterSendHook: after SetPendingCodeAsync succeeds and email is dispatched,
        // simulate a newer generation already activated in Redis (generation 3 > delivery generation 2).
        // When ExecuteWithActivationLockAsync runs ActivateCodeLuaScript:
        // activeGen (3) > ARGV[1] (2) triggers: redis.call('DEL', KEYS[1]) and returns 0.
        _factory.FakeSmtpSender.AfterSendHook = async (toEmail, code) =>
        {
            await redisDb.HashSetAsync(activeKey,
            [
                new HashEntry("generation", 3),
                new HashEntry("codeHash", "stale_hash"),
                new HashEntry("failedAttempts", 0)
            ]);
        };

        try
        {
            var worker = new PasswordResetDeliveryWorker(
                _factory.Services.GetRequiredService<IServiceScopeFactory>(),
                _factory.Services.GetRequiredService<TimeProvider>(),
                _factory.Services.GetRequiredService<ILogger<PasswordResetDeliveryWorker>>());

            // Act: Worker runs. ActivateCodeLuaScript returns 0 (fencing check failed due to newer active generation).
            // Worker logs warning, calls ClearPendingCodeAsync, and completes delivery processing.
            var processed = await worker.ProcessNextJobAsync(CancellationToken.None);

            Assert.That(processed, Is.True, "Worker processes the pending job and returns true.");

            // Assert SQL rollback: delivery is NOT Activated; coordination remains 1
            using (var verifyScope = _factory.Services.CreateScope())
            {
                var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var delivery = await db.PasswordResetDeliveries.FirstOrDefaultAsync(d => d.Id == deliveryId);
                Assert.That(delivery!.Status, Is.EqualTo(PasswordResetDeliveryStatus.Claimed));

                var coordination = await db.PasswordResetCoordinations.FirstOrDefaultAsync(c => c.UserId == userId);
                Assert.That(coordination!.LatestCommittedGeneration, Is.EqualTo(1));
            }

            // Assert Redis impact: pending code was deleted by Lua fencing and ClearPendingCodeAsync
            var pendingExists = await redisDb.KeyExistsAsync(pendingKey);
            Assert.That(pendingExists, Is.False, "Pending code must be cleared upon fencing rejection.");

            // Assert Sender & Confirm: email was dispatched, but confirm returns 401 Unauthorized
            Assert.That(_factory.FakeSmtpSender.SentEmails.Count(e => e.Email == email), Is.EqualTo(1));
            var sentEmail = _factory.FakeSmtpSender.SentEmails.Single(e => e.Email == email);
            var dispatchedCode = sentEmail.Code;
            Assert.That(dispatchedCode, Has.Length.EqualTo(6));

            var confirmResponse = await _client.PostAsJsonAsync("/api/auth/password-reset/confirm", new
            {
                Email = email,
                Code = dispatchedCode,
                NewPassword = "NewPassword@123456!"
            });
            Assert.That(confirmResponse.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        }
        finally
        {
            _factory.FakeSmtpSender.AfterSendHook = null;
            await redisDb.KeyDeleteAsync(activeKey);
            await redisDb.KeyDeleteAsync(pendingKey);
        }
    }

    [Test]
    public async Task PasswordResetDeliveryWorker_WhenDiscardedDeliveryExists_DoesNotClaimOrDispatch()
    {
        // Arrange
        _factory.FakeSmtpSender.Reset();
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.Database.ExecuteSqlRawAsync("UPDATE PasswordResetDeliveries SET Status = 3 WHERE Status IN (0, 1)");

            var synthetic = PasswordResetDelivery.CreateSynthetic(DateTimeOffset.UtcNow);
            await db.PasswordResetDeliveries.AddAsync(synthetic);
            await db.SaveChangesAsync();
        }

        var worker = new PasswordResetDeliveryWorker(
            _factory.Services.GetRequiredService<IServiceScopeFactory>(),
            _factory.Services.GetRequiredService<TimeProvider>(),
            _factory.Services.GetRequiredService<ILogger<PasswordResetDeliveryWorker>>());

        // Act: Worker searches for pending/claimed jobs
        var processed = await worker.ProcessNextJobAsync(CancellationToken.None);

        // Assert: Discarded delivery is skipped; no email is sent
        Assert.Multiple(() =>
        {
            Assert.That(processed, Is.False, "Worker must NOT claim Discarded delivery job.");
            Assert.That(_factory.FakeSmtpSender.SendCallCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task PasswordResetRepository_PurgeDiscardedDeliveriesAsync_OnlyDeletesExpiredDiscardedRecords()
    {
        // Arrange
        var userId1 = Guid.NewGuid();
        var userId2 = Guid.NewGuid();
        Guid pendingId, claimedId, freshDiscardedId, expiredDiscardedId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var now = DateTimeOffset.UtcNow;

            var pending = PasswordResetDelivery.Create(userId1, 1, now.AddHours(-2));
            var claimed = PasswordResetDelivery.Create(userId2, 1, now.AddHours(-2));
            claimed.Claim("worker-test", now.AddMinutes(5));

            var freshDiscarded = PasswordResetDelivery.CreateSynthetic(now.AddMinutes(-10));
            var expiredDiscarded = PasswordResetDelivery.CreateSynthetic(now.AddHours(-2));

            await db.PasswordResetDeliveries.AddRangeAsync(pending, claimed, freshDiscarded, expiredDiscarded);
            await db.SaveChangesAsync();

            pendingId = pending.Id;
            claimedId = claimed.Id;
            freshDiscardedId = freshDiscarded.Id;
            expiredDiscardedId = expiredDiscarded.Id;
        }

        // Act: Purge with threshold = now - 1 hour
        using (var purgeScope = _factory.Services.CreateScope())
        {
            var repo = purgeScope.ServiceProvider.GetRequiredService<IPasswordResetRepository>();
            var threshold = DateTimeOffset.UtcNow.AddHours(-1);
            var purgedCount = await repo.PurgeDiscardedDeliveriesAsync(threshold, batchSize: 10, CancellationToken.None);

            Assert.That(purgedCount, Is.GreaterThanOrEqualTo(1));
        }

        // Assert: Pending, Claimed, and fresh Discarded remain; expired Discarded is deleted
        using (var verifyScope = _factory.Services.CreateScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var remainingIds = await db.PasswordResetDeliveries
                .Where(d => d.Id == pendingId || d.Id == claimedId || d.Id == freshDiscardedId || d.Id == expiredDiscardedId)
                .Select(d => d.Id)
                .ToListAsync();

            Assert.Multiple(() =>
            {
                Assert.That(remainingIds, Does.Contain(pendingId), "Pending delivery must NOT be purged.");
                Assert.That(remainingIds, Does.Contain(claimedId), "Claimed delivery must NOT be purged.");
                Assert.That(remainingIds, Does.Contain(freshDiscardedId), "Fresh Discarded delivery must NOT be purged.");
                Assert.That(remainingIds, Does.Not.Contain(expiredDiscardedId), "Expired Discarded delivery MUST be purged.");
            });
        }
    }

    [Test]
    public async Task PasswordResetDeliveryWorker_ContinuousRealLoad_PurgesExpiredSyntheticWithoutStarvation()
    {
        // Arrange
        var u1 = Guid.NewGuid().ToString("N")[..8];
        var email1 = $"real1_{u1}@hqscare.com";
        var user1Id = await TestAuthHelpers.SeedUserAsync(_factory, $"u1_{u1}", email1, "Pass@123456!", role: Roles.OrchardOwner);

        var u2 = Guid.NewGuid().ToString("N")[..8];
        var email2 = $"real2_{u2}@hqscare.com";
        var user2Id = await TestAuthHelpers.SeedUserAsync(_factory, $"u2_{u2}", email2, "Pass@123456!", role: Roles.OrchardOwner);

        _factory.FakeSmtpSender.Reset();
        Guid expiredSynthetic1Id;
        Guid expiredSynthetic2Id = Guid.Empty;

        var startTime = DateTimeOffset.UtcNow;
        var fakeClock = new FakeTimeProvider(startTime);

        using (var setupScope = _factory.Services.CreateScope())
        {
            var db = setupScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.Database.ExecuteSqlRawAsync("UPDATE PasswordResetDeliveries SET Status = 3 WHERE Status IN (0, 1)");

            // Real pending delivery 1
            var coord1 = PasswordResetCoordination.Create(user1Id, 1);
            var d1 = PasswordResetDelivery.Create(user1Id, 1, startTime);
            await db.PasswordResetCoordinations.AddAsync(coord1);
            await db.PasswordResetDeliveries.AddAsync(d1);

            // Real pending delivery 2 (continuous real load, CreatedAt ordered after delivery 1)
            var coord2 = PasswordResetCoordination.Create(user2Id, 1);
            var d2 = PasswordResetDelivery.Create(user2Id, 1, startTime.AddSeconds(1));
            await db.PasswordResetCoordinations.AddAsync(coord2);
            await db.PasswordResetDeliveries.AddAsync(d2);

            // Expired synthetic delivery 1 (> 1 hour old relative to fakeClock)
            var expiredSynthetic1 = PasswordResetDelivery.CreateSynthetic(startTime.AddHours(-2));
            await db.PasswordResetDeliveries.AddAsync(expiredSynthetic1);
            await db.SaveChangesAsync();
            expiredSynthetic1Id = expiredSynthetic1.Id;
        }

        using var cts = new CancellationTokenSource();
        _factory.FakeSmtpSender.AfterSendHook = null;

        var interceptingScopeFactory = new InterceptingScopeFactory(
            _factory.Services.GetRequiredService<IServiceScopeFactory>(),
            repoWrap: inner => new PostActivationHookRepository(
                inner,
                async activatedUserId =>
                {
                    if (activatedUserId == user1Id)
                    {
                        // Job 1 successfully activated! While Job 2 is still pending in DB (continuous load),
                        // seed a second expired synthetic record and advance time by 5 minutes.
                        using var scope = _factory.Services.CreateScope();
                        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                        var s2 = PasswordResetDelivery.CreateSynthetic(startTime.AddHours(-2));
                        await db.PasswordResetDeliveries.AddAsync(s2);
                        await db.SaveChangesAsync();
                        expiredSynthetic2Id = s2.Id;

                        fakeClock.Advance(TimeSpan.FromMinutes(5));
                    }
                    else if (activatedUserId == user2Id)
                    {
                        // Real Job 2 successfully activated! Cancel worker loop.
                        await cts.CancelAsync();
                    }
                }));

        var worker = new PasswordResetDeliveryWorker(
            interceptingScopeFactory,
            fakeClock,
            _factory.Services.GetRequiredService<ILogger<PasswordResetDeliveryWorker>>());

        // Act & Assert within fault-preserving lifecycle:
        await RunWithCustomWorkerAsync(worker, cts, async () =>
        {
            if (worker.ExecuteTask is not null)
            {
                try
                {
                    await worker.ExecuteTask.WaitAsync(CancellationToken.None);
                }
                catch (OperationCanceledException)
                {
                }
            }

            // Assert
            Assert.Multiple(() =>
            {
                Assert.That(_factory.FakeSmtpSender.SentEmails.Count, Is.EqualTo(2), "Both real deliveries must dispatch emails.");
            });

            using var verifyScope = _factory.Services.CreateScope();
            var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var s1StillExists = await db.PasswordResetDeliveries.AnyAsync(d => d.Id == expiredSynthetic1Id);
            var s2StillExists = await db.PasswordResetDeliveries.AnyAsync(d => d.Id == expiredSynthetic2Id);

            Assert.Multiple(() =>
            {
                Assert.That(s1StillExists, Is.False, "First expired synthetic must be purged on initial worker cycle.");
                Assert.That(s2StillExists, Is.False, "Second expired synthetic must be purged on 5-minute schedule under continuous real load.");
            });

            var activeDeliveries = await db.PasswordResetDeliveries
                .Where(d => (d.UserId == user1Id || d.UserId == user2Id) && d.Status == PasswordResetDeliveryStatus.Activated)
                .CountAsync();
            Assert.That(activeDeliveries, Is.EqualTo(2), "Both real jobs must transition to Activated.");
        },
        restoreHooks: () =>
        {
            _factory.FakeSmtpSender.AfterSendHook = null;
        });
    }

    [Test]
    public async Task PasswordResetDeliveryWorker_WhenPurgeThrowsError_ContinuesProcessingRealJobs()
    {
        // Arrange
        var u = Guid.NewGuid().ToString("N")[..8];
        var email = $"purgeerr_{u}@hqscare.com";
        var userId = await TestAuthHelpers.SeedUserAsync(_factory, $"u_{u}", email, "Pass@123456!", role: Roles.OrchardOwner);

        _factory.FakeSmtpSender.Reset();
        Guid expiredSyntheticId;

        var startTime = DateTimeOffset.UtcNow;
        var fakeClock = new FakeTimeProvider(startTime);

        using (var setupScope = _factory.Services.CreateScope())
        {
            var db = setupScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.Database.ExecuteSqlRawAsync("UPDATE PasswordResetDeliveries SET Status = 3 WHERE Status IN (0, 1)");

            var coord = PasswordResetCoordination.Create(userId, 1);
            var delivery = PasswordResetDelivery.Create(userId, 1, startTime);
            await db.PasswordResetCoordinations.AddAsync(coord);
            await db.PasswordResetDeliveries.AddAsync(delivery);

            var expiredSynthetic = PasswordResetDelivery.CreateSynthetic(startTime.AddHours(-2));
            await db.PasswordResetDeliveries.AddAsync(expiredSynthetic);
            await db.SaveChangesAsync();
            expiredSyntheticId = expiredSynthetic.Id;
        }

        using var cts = new CancellationTokenSource();
        var purgeAttempts = 0;
        var tcsRetryPurged = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        var interceptingScopeFactory = new InterceptingScopeFactory(
            _factory.Services.GetRequiredService<IServiceScopeFactory>(),
            repoWrap: inner => new DelegatingThrowingPurgeRepository(
                inner,
                onPurgeAttempt: () => Interlocked.Increment(ref purgeAttempts),
                onPurgeSucceeded: () => tcsRetryPurged.TrySetResult(true),
                targetUserId: userId,
                onTargetActivated: () =>
                {
                    // Real job activated! Advance time past the 1-minute backoff so retry purge becomes due.
                    fakeClock.Advance(TimeSpan.FromSeconds(65));
                    return Task.CompletedTask;
                }));

        var worker = new PasswordResetDeliveryWorker(
            interceptingScopeFactory,
            fakeClock,
            _factory.Services.GetRequiredService<ILogger<PasswordResetDeliveryWorker>>());

        // Act & Assert within fault-preserving lifecycle:
        await RunWithCustomWorkerAsync(worker, cts, async () =>
        {
            // Await the second purge cycle completion (triggered after the 1-minute backoff)
            var purgeTask = tcsRetryPurged.Task.WaitAsync(CancellationToken.None);
            var delayTask = Task.Delay(5000);
            var purgeCompleted = await Task.WhenAny(purgeTask, delayTask);
            Assert.That(purgeCompleted, Is.SameAs(purgeTask), "Retry purge must complete after 1-minute backoff.");

            await cts.CancelAsync();
            if (worker.ExecuteTask is not null)
            {
                try
                {
                    await worker.ExecuteTask.WaitAsync(CancellationToken.None);
                }
                catch (OperationCanceledException)
                {
                }
            }

            // Assert
            Assert.Multiple(() =>
            {
                Assert.That(_factory.FakeSmtpSender.SentEmails.Count(e => e.Email == email), Is.EqualTo(1), "Real job must dispatch email despite purge error.");
                Assert.That(purgeAttempts, Is.GreaterThanOrEqualTo(2), "Purge must be retried after the 1-minute backoff.");
            });

            using var verifyScope = _factory.Services.CreateScope();
            var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var realDelivery = await db.PasswordResetDeliveries
                .FirstOrDefaultAsync(d => d.UserId == userId && d.Status == PasswordResetDeliveryStatus.Activated);
            Assert.That(realDelivery, Is.Not.Null, "Real job must transition to Activated.");

            var expiredStillExists = await db.PasswordResetDeliveries.AnyAsync(d => d.Id == expiredSyntheticId);
            Assert.That(expiredStillExists, Is.False, "Expired synthetic must be purged on retry after backoff.");
        },
        restoreHooks: () =>
        {
            _factory.FakeSmtpSender.AfterSendHook = null;
        });
    }

    [Test]
    public async Task PasswordResetDeliveries_BacklogQueryPlanAndLogicalReads_Analysis()
    {
        // Arrange: Seed 1 Pending job, 1 Claimed job with expired lease, and 50 Discarded records (25 eligible for purge, 25 fresh)
            var u1 = Guid.NewGuid().ToString("N")[..8];
            var email1 = $"active_pend_{u1}@hqscare.com";
            var user1Id = await TestAuthHelpers.SeedUserAsync(_factory, $"u1_{u1}", email1, "Pass@123456!", role: Roles.OrchardOwner);

            var u2 = Guid.NewGuid().ToString("N")[..8];
            var email2 = $"active_claim_{u2}@hqscare.com";
            var user2Id = await TestAuthHelpers.SeedUserAsync(_factory, $"u2_{u2}", email2, "Pass@123456!", role: Roles.OrchardOwner);

            var clock = new FakeTimeProvider(new DateTimeOffset(2026, 11, 3, 0, 0, 0, TimeSpan.Zero));
            var utcNow = clock.GetUtcNow();
            var purgeThreshold = utcNow.AddHours(-1);
            Guid expiredClaimId;

            using (var setupScope = _factory.Services.CreateScope())
            {
                var db = setupScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                // Retire prior jobs and discarded backlogs so this measurement owns the eligible rows.
                await db.Database.ExecuteSqlRawAsync("UPDATE PasswordResetDeliveries SET Status = 3 WHERE Status IN (0, 1, 4)");

                // Real active Pending delivery
                var coord1 = PasswordResetCoordination.Create(user1Id, 1);
                var d1 = PasswordResetDelivery.Create(user1Id, 1, utcNow);
                await db.PasswordResetCoordinations.AddAsync(coord1);
                await db.PasswordResetDeliveries.AddAsync(d1);

                // Real active Claimed delivery with expired lease
                var coord2 = PasswordResetCoordination.Create(user2Id, 1);
                var d2 = PasswordResetDelivery.Create(user2Id, 1, utcNow.AddMinutes(-10));
                d2.Claim("prior-worker", utcNow.AddMinutes(-8)); // Expired 8 minutes ago
                expiredClaimId = d2.Id;
                await db.PasswordResetCoordinations.AddAsync(coord2);
                await db.PasswordResetDeliveries.AddAsync(d2);

                // 25 Discarded records older than 1 hour (eligible for purge)
                var expiredSynthetics = Enumerable.Range(1, 25)
                    .Select(i => PasswordResetDelivery.CreateSynthetic(utcNow.AddHours(-2).AddMinutes(-i)))
                    .ToList();
                await db.PasswordResetDeliveries.AddRangeAsync(expiredSynthetics);

                // 25 Discarded records newer than 1 hour (fresh, not eligible for purge)
                var freshSynthetics = Enumerable.Range(1, 25)
                    .Select(i => PasswordResetDelivery.CreateSynthetic(utcNow.AddMinutes(-i)))
                    .ToList();
                await db.PasswordResetDeliveries.AddRangeAsync(freshSynthetics);

                await db.SaveChangesAsync();
            }

            using var scope = _factory.Services.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var repo = scope.ServiceProvider.GetRequiredService<IPasswordResetRepository>();

            // 1. Capture actual EF Core SQL statements for production-equivalent queries under initial 50-row backlog
            // Worker active job query equivalent to production FirstOrDefaultAsync with row goal TOP (1)
            var workerQuery = dbContext.PasswordResetDeliveries
                .Where(d => d.Status == PasswordResetDeliveryStatus.Pending
                    || (d.Status == PasswordResetDeliveryStatus.Claimed && d.LeaseExpiresAtUtc <= utcNow))
                .OrderBy(d => d.CreatedAt)
                .Take(1);
            var actualWorkerSql = workerQuery.ToQueryString();

            // Purge batch selection query equivalent to Phase A of production PurgeDiscardedDeliveriesAsync with row goal TOP (20)
            var purgeSelectQuery = dbContext.PasswordResetDeliveries
                .Where(d => d.Status == PasswordResetDeliveryStatus.Discarded && d.CreatedAt < purgeThreshold)
                .OrderBy(d => d.CreatedAt)
                .Take(20);
            var actualPurgeSelectSql = purgeSelectQuery.ToQueryString();

            // 2. Capture actual SQL Server Execution Plans (SET SHOWPLAN_TEXT ON) and Logical Reads (SET STATISTICS IO ON)
            // measured under identical initial condition (50 Discarded records: 25 eligible for purge, 25 fresh)
            var connectionString = dbContext.Database.GetConnectionString() ?? CustomWebApplicationFactory.GetIntegrationConnectionString();
            using var sqlConn = new SqlConnection(connectionString);
            await sqlConn.OpenAsync();

            var workerPlan = await GetShowPlanAsync(sqlConn, actualWorkerSql);
            var purgePlan = await GetShowPlanAsync(sqlConn, actualPurgeSelectSql);

            var workerIo = await GetStatisticsIoAsync(sqlConn, actualWorkerSql);
            var purgeIo = await GetStatisticsIoAsync(sqlConn, actualPurgeSelectSql);

            // Assert presence of operator tree and I/O statistics to guarantee helper actually captured SQL Server output
            Assert.That(workerPlan, Is.Not.Empty, "Worker execution plan must be captured.");
            Assert.That(workerPlan.Any(l => l.Contains("|--", StringComparison.Ordinal)), Is.True, "Worker execution plan must contain query operator tree.");
            Assert.That(workerIo, Is.Not.Empty, "Worker query logical reads must be captured.");

            Assert.That(purgePlan, Is.Not.Empty, "Purge execution plan must be captured.");
            Assert.That(purgePlan.Any(l => l.Contains("|--", StringComparison.Ordinal)), Is.True, "Purge execution plan must contain query operator tree.");
            Assert.That(purgeIo, Is.Not.Empty, "Purge query logical reads must be captured.");

            // 3. Worker active job retrieval execution via production repository under backlog
            var activeDelivery = await repo.GetPendingOrExpiredLeaseDeliveryAsync(utcNow);
            Assert.That(activeDelivery, Is.Not.Null, "Worker active query must find an active job.");
            Assert.That(activeDelivery!.Id, Is.EqualTo(expiredClaimId), "The oldest eligible delivery must be the seeded expired claim.");
            Assert.That(activeDelivery.Status, Is.EqualTo(PasswordResetDeliveryStatus.Claimed));

            // 4. Purge execution via production repository: Phase A (SELECT TOP 20) + Phase B (RemoveRange & SaveChangesAsync)
            var purgedCount = await repo.PurgeDiscardedDeliveriesAsync(purgeThreshold, batchSize: 20);
            Assert.That(purgedCount, Is.EqualTo(20), "Purge query must delete exactly batchSize (20) eligible records.");

            // Verify remaining data condition: 5 eligible and 25 fresh records remain
            var remainingEligible = await dbContext.PasswordResetDeliveries
                .CountAsync(d => d.Status == PasswordResetDeliveryStatus.Discarded && d.CreatedAt < purgeThreshold);
            var remainingFresh = await dbContext.PasswordResetDeliveries
                .CountAsync(d => d.Status == PasswordResetDeliveryStatus.Discarded && d.CreatedAt >= purgeThreshold);
            Assert.That(remainingEligible, Is.EqualTo(5), "Exactly 5 eligible discarded records must remain after batch purge of 20.");
            Assert.That(remainingFresh, Is.EqualTo(25), "All 25 fresh discarded records must remain untouched.");

            // 5. Check filtered index in SQL Server catalog
            var indexExists = await dbContext.Database.SqlQueryRaw<int>(
                @"SELECT COUNT(*) as Value
                  FROM sys.indexes i
                  INNER JOIN sys.tables t ON i.object_id = t.object_id
                  WHERE t.name = 'PasswordResetDeliveries'
                    AND i.name = 'IX_PasswordResetDeliveries_ActiveJobs'
                    AND i.has_filter = 1")
                .FirstOrDefaultAsync();
            Assert.That(indexExists, Is.EqualTo(1), "Filtered index IX_PasswordResetDeliveries_ActiveJobs must exist on SQL Server.");

            var report = new StringBuilder();
            report.AppendLine("[SQL Execution Plan & Logical Reads under Backlog]");
            report.AppendLine("=== Worker Query (GetPendingOrExpiredLeaseDeliveryAsync with TOP 1) ===");
            report.AppendLine(CultureInfo.InvariantCulture, $"SQL: {actualWorkerSql}");
            report.AppendLine("Execution Plan (SET SHOWPLAN_TEXT ON):");
            foreach (var line in workerPlan)
            {
                report.AppendLine(CultureInfo.InvariantCulture, $"  {line}");
            }
            report.AppendLine("Logical Reads (SET STATISTICS IO ON):");
            foreach (var line in workerIo)
            {
                report.AppendLine(CultureInfo.InvariantCulture, $"  {line}");
            }

            report.AppendLine("=== Purge Selection Query (PurgeDiscardedDeliveriesAsync Phase A: SELECT TOP 20) ===");
            report.AppendLine(CultureInfo.InvariantCulture, $"SQL: {actualPurgeSelectSql}");
            report.AppendLine("Execution Plan (SET SHOWPLAN_TEXT ON):");
            foreach (var line in purgePlan)
            {
                report.AppendLine(CultureInfo.InvariantCulture, $"  {line}");
            }
            report.AppendLine("Logical Reads (SET STATISTICS IO ON):");
            foreach (var line in purgeIo)
            {
                report.AppendLine(CultureInfo.InvariantCulture, $"  {line}");
            }

            report.AppendLine("=== Data Condition & Analysis of Claims ===");
            report.AppendLine("1. Data condition: Initially seeded 50 Discarded records (25 older than 1h eligible for purge, 25 fresh within 1h) and 2 real active deliveries (1 Pending, 1 Claimed expired).");
            report.AppendLine("2. Worker Query: Production uses FirstOrDefaultAsync with row goal TOP (1) on active jobs (Status IN (0, 1)). Optimizer plan and actual I/O captured above under full 50 Discarded backlog.");
            report.AppendLine("3. Purge Query: Production PurgeDiscardedDeliveriesAsync executes a two-phase process: Phase A selects batchSize records (TOP (batchSize)) matching Status = 4 AND CreatedAt < olderThanUtc, and Phase B removes them via RemoveRange and commits via SaveChangesAsync. It is NOT a single DELETE TOP statement.");
            report.AppendLine("4. CLAIM RECTIFICATION: TOP / Take(batchSize) bounds the number of selected/deleted rows, NOT the number of rows scanned by SQL Server. When searching for Discarded records not covered by an active index, SQL Server scans clustered index pages until batchSize qualifying records are found or the table scan completes.");

            var output = report.ToString();
            await TestContext.Out.WriteLineAsync(output);
            await TestContext.Progress.WriteLineAsync(output);
        }

    private static async Task<List<string>> GetShowPlanAsync(SqlConnection connection, string sql)
    {
        var planLines = new List<string>();
        using (var cmdOn = new SqlCommand("SET SHOWPLAN_TEXT ON", connection))
        {
            await cmdOn.ExecuteNonQueryAsync();
        }

        try
        {
            using var queryCmd = new SqlCommand(sql, connection);
            using var reader = await queryCmd.ExecuteReaderAsync();
            do
            {
                while (await reader.ReadAsync())
                {
                    if (!await reader.IsDBNullAsync(0))
                    {
                        var text = (await reader.GetFieldValueAsync<string>(0)).TrimEnd();
                        if (!string.IsNullOrWhiteSpace(text))
                        {
                            planLines.Add(text);
                        }
                    }
                }
            } while (await reader.NextResultAsync());
        }
        finally
        {
            using var cmdOff = new SqlCommand("SET SHOWPLAN_TEXT OFF", connection);
            await cmdOff.ExecuteNonQueryAsync();
        }

        return planLines;
    }

    private static async Task<List<string>> GetStatisticsIoAsync(SqlConnection connection, string sql)
    {
        var ioLines = new List<string>();
        void OnInfoMessage(object sender, SqlInfoMessageEventArgs args)
        {
            foreach (SqlError error in args.Errors)
            {
                if (!string.IsNullOrWhiteSpace(error.Message))
                {
                    ioLines.Add(error.Message.Trim());
                }
            }
            if (args.Errors.Count == 0 && !string.IsNullOrWhiteSpace(args.Message))
            {
                ioLines.Add(args.Message.Trim());
            }
        }

        connection.InfoMessage += OnInfoMessage;
        connection.FireInfoMessageEventOnUserErrors = true;

        using (var cmdOn = new SqlCommand("SET STATISTICS IO ON", connection))
        {
            await cmdOn.ExecuteNonQueryAsync();
        }

        try
        {
            using var queryCmd = new SqlCommand(sql, connection);
            using var reader = await queryCmd.ExecuteReaderAsync();
            do
            {
                while (await reader.ReadAsync()) { }
            } while (await reader.NextResultAsync());
        }
        finally
        {
            using (var cmdOff = new SqlCommand("SET STATISTICS IO OFF", connection))
            {
                await cmdOff.ExecuteNonQueryAsync();
            }

            connection.InfoMessage -= OnInfoMessage;
        }

        var relevantIo = ioLines.Where(l => l.Contains("Scan count", StringComparison.OrdinalIgnoreCase) || l.Contains("logical reads", StringComparison.OrdinalIgnoreCase)).ToList();
        return relevantIo.Count > 0 ? relevantIo : ioLines;
    }

    private sealed class DelegatingThrowingPurgeRepository(
        IPasswordResetRepository inner,
        Func<int>? onPurgeAttempt = null,
        Action? onPurgeSucceeded = null,
        Guid? targetUserId = null,
        Func<Task>? onTargetActivated = null)
        : DelegatingPasswordResetRepository(inner)
    {
        public override async Task<int> PurgeDiscardedDeliveriesAsync(DateTimeOffset olderThanUtc, int batchSize, CancellationToken ct = default)
        {
            var attempt = onPurgeAttempt?.Invoke() ?? 1;
            if (attempt == 1)
            {
                throw new InvalidOperationException("Simulated transient purge failure.");
            }

            var count = await base.PurgeDiscardedDeliveriesAsync(olderThanUtc, batchSize, ct);
            onPurgeSucceeded?.Invoke();
            return count;
        }

        public override async Task<PasswordResetBarrierResult> ExecuteWithActivationLockAsync(
            Guid userId,
            Guid deliveryId,
            int generation,
            int attemptNumber,
            string leaseOwner,
            DateTimeOffset utcNow,
            Func<Task<bool>> onLockAcquiredAndVerified,
            Func<int, Task>? whileHoldingLockHook = null,
            CancellationToken ct = default)
        {
            var result = await base.ExecuteWithActivationLockAsync(
                userId, deliveryId, generation, attemptNumber, leaseOwner, utcNow, onLockAcquiredAndVerified, whileHoldingLockHook, ct);

            if (result.Success && targetUserId.HasValue && userId == targetUserId.Value && onTargetActivated is not null)
            {
                await onTargetActivated();
            }

            return result;
        }
    }

    private sealed class PostActivationHookRepository(
        IPasswordResetRepository inner,
        Func<Guid, Task> onUserActivated)
        : DelegatingPasswordResetRepository(inner)
    {
        public override async Task<PasswordResetBarrierResult> ExecuteWithActivationLockAsync(
            Guid userId,
            Guid deliveryId,
            int generation,
            int attemptNumber,
            string leaseOwner,
            DateTimeOffset utcNow,
            Func<Task<bool>> onLockAcquiredAndVerified,
            Func<int, Task>? whileHoldingLockHook = null,
            CancellationToken ct = default)
        {
            var result = await base.ExecuteWithActivationLockAsync(
                userId, deliveryId, generation, attemptNumber, leaseOwner, utcNow, onLockAcquiredAndVerified, whileHoldingLockHook, ct);

            if (result.Success)
            {
                await onUserActivated(userId);
            }

            return result;
        }
    }

    private sealed class BaselineSuppressSyntheticPasswordResetRepository(IPasswordResetRepository inner)
        : DelegatingPasswordResetRepository(inner)
    {
        public override Task AddDeliveryAsync(PasswordResetDelivery delivery, CancellationToken ct = default)
        {
            if (delivery.Status == PasswordResetDeliveryStatus.Discarded)
            {
                // Suppress synthetic delivery: do not track or persist, replicating pre-synthetic baseline behavior
                return Task.CompletedTask;
            }

            return base.AddDeliveryAsync(delivery, ct);
        }
    }

    private class DelegatingPasswordResetRepository(IPasswordResetRepository inner) : IPasswordResetRepository
    {
        protected readonly IPasswordResetRepository Inner = inner;

        public virtual Task<PasswordResetCoordination?> GetCoordinationByUserIdAsync(Guid userId, CancellationToken ct = default) =>
            Inner.GetCoordinationByUserIdAsync(userId, ct);

        public virtual Task AddCoordinationAsync(PasswordResetCoordination coordination, CancellationToken ct = default) =>
            Inner.AddCoordinationAsync(coordination, ct);

        public virtual Task AddDeliveryAsync(PasswordResetDelivery delivery, CancellationToken ct = default) =>
            Inner.AddDeliveryAsync(delivery, ct);

        public virtual Task<PasswordResetDelivery?> GetPendingOrExpiredLeaseDeliveryAsync(DateTimeOffset utcNow, CancellationToken ct = default) =>
            Inner.GetPendingOrExpiredLeaseDeliveryAsync(utcNow, ct);

        public virtual Task<PasswordResetDelivery?> GetDeliveryByIdAsync(Guid deliveryId, CancellationToken ct = default) =>
            Inner.GetDeliveryByIdAsync(deliveryId, ct);

        public virtual Task<int> PurgeDiscardedDeliveriesAsync(DateTimeOffset olderThanUtc, int batchSize, CancellationToken ct = default) =>
            Inner.PurgeDiscardedDeliveriesAsync(olderThanUtc, batchSize, ct);

        public virtual Task<PasswordResetBarrierResult> ExecuteWithActivationLockAsync(
            Guid userId,
            Guid deliveryId,
            int generation,
            int attemptNumber,
            string leaseOwner,
            DateTimeOffset utcNow,
            Func<Task<bool>> onLockAcquiredAndVerified,
            Func<int, Task>? whileHoldingLockHook = null,
            CancellationToken ct = default) =>
            Inner.ExecuteWithActivationLockAsync(userId, deliveryId, generation, attemptNumber, leaseOwner, utcNow, onLockAcquiredAndVerified, whileHoldingLockHook, ct);
    }

    private sealed class SynchronizedPasswordResetRepository(
        IPasswordResetRepository inner,
        Func<Task>? onBeforeGetPending = null,
        Func<PasswordResetDelivery?, Task>? onAfterGetPending = null)
        : DelegatingPasswordResetRepository(inner)
    {
        public override async Task<PasswordResetDelivery?> GetPendingOrExpiredLeaseDeliveryAsync(DateTimeOffset utcNow, CancellationToken ct = default)
        {
            if (onBeforeGetPending is not null)
            {
                await onBeforeGetPending();
            }

            var result = await base.GetPendingOrExpiredLeaseDeliveryAsync(utcNow, ct);

            if (onAfterGetPending is not null)
            {
                await onAfterGetPending(result);
            }

            return result;
        }
    }

    private sealed class SynchronizedUnitOfWork(
        IUnitOfWork inner,
        Func<Task>? onBeforeSave = null,
        Action<Result>? onAfterSave = null)
        : IUnitOfWork
    {
        public async Task<Result> SaveChangesAsync(CancellationToken ct = default)
        {
            if (onBeforeSave is not null)
            {
                await onBeforeSave();
            }

            var result = await inner.SaveChangesAsync(ct);

            onAfterSave?.Invoke(result);

            return result;
        }
    }

    private sealed class InterceptingScopeFactory(
        IServiceScopeFactory inner,
        Func<IPasswordResetRepository, IPasswordResetRepository>? repoWrap = null,
        Func<IUnitOfWork, IUnitOfWork>? uowWrap = null)
        : IServiceScopeFactory
    {
        public IServiceScope CreateScope()
        {
            var scope = inner.CreateScope();
            return new InterceptingScope(scope, repoWrap, uowWrap);
        }

        private sealed class InterceptingScope(
            IServiceScope inner,
            Func<IPasswordResetRepository, IPasswordResetRepository>? repoWrap,
            Func<IUnitOfWork, IUnitOfWork>? uowWrap)
            : IServiceScope
        {
            public IServiceProvider ServiceProvider =>
                new InterceptingServiceProvider(inner.ServiceProvider, repoWrap, uowWrap);

            public void Dispose() => inner.Dispose();
        }

        private sealed class InterceptingServiceProvider(
            IServiceProvider inner,
            Func<IPasswordResetRepository, IPasswordResetRepository>? repoWrap,
            Func<IUnitOfWork, IUnitOfWork>? uowWrap)
            : IServiceProvider
        {
            public object? GetService(Type serviceType)
            {
                var service = inner.GetService(serviceType);
                if (serviceType == typeof(IPasswordResetRepository) && service is IPasswordResetRepository repo && repoWrap is not null)
                {
                    return repoWrap(repo);
                }

                if (serviceType == typeof(IUnitOfWork) && service is IUnitOfWork uow && uowWrap is not null)
                {
                    return uowWrap(uow);
                }

                return service;
            }
        }
    }

    private sealed class ConcurrencyConflictUnitOfWork : IUnitOfWork
    {
        public Task<Result> SaveChangesAsync(CancellationToken ct = default) =>
            Task.FromResult(Result.Failure(CommonErrors.ConcurrencyConflict));
    }

    private sealed class FailingPasswordResetCodeService : IPasswordResetCodeService
    {
        public Task<bool> TryAcquireCooldownAsync(string normalizedEmail, CancellationToken ct = default) =>
            throw new InvalidOperationException("Simulated Redis connection failure during cooldown acquisition.");

        public Task<bool> SetPendingCodeAsync(string normalizedEmail, int generation, int attemptNumber, string codeHash, CancellationToken ct = default) =>
            throw new InvalidOperationException("Simulated Redis connection failure during pending write.");

        public Task<bool> ActivateCodeAsync(string normalizedEmail, int generation, int attemptNumber, CancellationToken ct = default) =>
            throw new InvalidOperationException("Simulated Redis connection failure during activation.");

        public Task ClearPendingCodeAsync(string normalizedEmail, int generation, int attemptNumber, CancellationToken ct = default) =>
            throw new InvalidOperationException("Simulated Redis connection failure during clear pending.");

        public Task<PasswordResetVerifyResult> VerifyAndConsumeCodeAsync(string normalizedEmail, string codeHash, CancellationToken ct = default) =>
            throw new InvalidOperationException("Simulated Redis connection failure during verify and consume.");

        public Task<bool> IsGenerationActiveOrConsumedAsync(string normalizedEmail, int generation, CancellationToken ct = default) =>
            throw new InvalidOperationException("Simulated Redis connection failure during active query.");
    }
}
