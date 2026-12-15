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
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Events;
using HQSCare.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Security;

[TestFixture]
public class PasswordChangeGatePersistenceIntegrationTests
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

    [TestCase(false)]
    [TestCase(true)]
    public async Task ChangePassword_ClearGateObservesCommittedSql_AndRedisFailureDoesNotReturnSuccess(bool failClear)
    {
        var observation = new GateObservation { FailClear = failClear };
        using var factory = new ObservedGateFactory(observation);
        using var client = factory.CreateClient();
        var (token, username, _, password, userId) = await client.CreateAndLoginUserAsync(factory, Roles.CooperativeRepresentative);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        const string newPassword = "PostCommitPassword123!";
        observation.BeforeClear = async id =>
        {
            // This scope cannot see the request context's uncommitted tracked entities.
            using var independentScope = factory.Services.CreateScope();
            var db = independentScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var hasher = independentScope.ServiceProvider.GetRequiredService<IPasswordHasher>();
            var user = await db.Users.AsNoTracking().SingleAsync(u => u.Id == id);
            observation.CommittedPasswordObserved = hasher.VerifyHashedPassword(user.PasswordHash, newPassword) != PasswordCheckResult.Failed;
            observation.CommittedAuditObserved = await db.ChangeHistories.AnyAsync(h => h.EntityId == id && h.ChangedFields == "Password");
        };
        using (var scope = factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IPasswordChangeGateService>().SetMustChangePasswordAsync(userId);
        }

        var response = await client.PostAsJsonAsync("/api/account/change-password", new { CurrentPassword = password, NewPassword = newPassword });
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(failClear ? HttpStatusCode.InternalServerError : HttpStatusCode.OK));
            Assert.That(observation.ClearCalls, Is.EqualTo(1));
            Assert.That(observation.CommittedPasswordObserved, Is.True);
            Assert.That(observation.CommittedAuditObserved, Is.True);
        });
        if (failClear)
        {
            Assert.That(response.Content.Headers.ContentType!.MediaType, Is.EqualTo("application/problem+json"));
            using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.That(problem.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Common.UnexpectedError"));
        }

        Assert.That((await client.GetAsync("/api/account/me")).StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        client.DefaultRequestHeaders.Authorization = null;
        var login = await client.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = newPassword });
        Assert.That(login.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var checkScope = factory.Services.CreateScope();
        Assert.That(await checkScope.ServiceProvider.GetRequiredService<IPasswordChangeGateService>().MustChangePasswordAsync(userId), Is.EqualTo(failClear));
    }

    [Test]
    public async Task ChangePassword_WhenAuditInsertFails_KeepsGateAndPasswordButRevokesOldSession()
    {
        var observation = new GateObservation();
        var failure = new PasswordSaveInterceptor { FailAudit = true };
        using var factory = new ObservedGateFactory(observation, failure);
        using var client = factory.CreateClient();
        var (token, username, _, password, userId) = await client.CreateAndLoginUserAsync(factory, Roles.CooperativeRepresentative);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using (var scope = factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IPasswordChangeGateService>().SetMustChangePasswordAsync(userId);
        }

        var response = await client.PostAsJsonAsync("/api/account/change-password", new { CurrentPassword = password, NewPassword = "RejectedPassword123!" });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
        Assert.That(failure.Triggered, Is.True);
        Assert.That(observation.ClearCalls, Is.Zero);
        Assert.That((await client.GetAsync("/api/account/me")).StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        client.DefaultRequestHeaders.Authorization = null;
        var login = await client.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = password });
        Assert.That(login.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var checkScope = factory.Services.CreateScope();
        var db = checkScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await db.ChangeHistories.AnyAsync(h => h.EntityId == userId && h.ChangedFields == "Password"), Is.False);
        Assert.That(await checkScope.ServiceProvider.GetRequiredService<IPasswordChangeGateService>().MustChangePasswordAsync(userId), Is.True);
        Assert.That(observation.ClearCalls, Is.Zero, "A later login save must not dispatch the failed password event.");
    }

    [Test]
    public async Task PasswordSave_WhenCanceledBeforeCommit_DoesNotClearGateOrLeakEventOnSameContextRetry()
    {
        var observation = new GateObservation();
        using var cancellation = new CancellationTokenSource();
        var failure = new PasswordSaveInterceptor { CancelBeforeCommit = cancellation };
        using var factory = new ObservedGateFactory(observation, failure);
        using var client = factory.CreateClient();
        var (_, _, _, _, userId) = await client.CreateAndLoginUserAsync(factory, Roles.CooperativeRepresentative);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var gate = scope.ServiceProvider.GetRequiredService<IPasswordChangeGateService>();
        await gate.SetMustChangePasswordAsync(userId);
        var user = await db.Users.SingleAsync(u => u.Id == userId);
        var originalHash = user.PasswordHash;
        var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow();
        user.ChangePassword(scope.ServiceProvider.GetRequiredService<IPasswordHasher>().HashPassword("CanceledPassword123!"), now);
        user.AddDomainEvent(new UserPasswordChangedDomainEvent(userId, now));
        db.ChangeHistories.Add(ChangeHistory.Create("User", userId, "Update", "Password", null, null, "User password changed", userId, ActorType.User, now));

        Assert.That(async () => await db.SaveChangesAsync(cancellation.Token), Throws.InstanceOf<OperationCanceledException>());
        Assert.That(failure.Triggered, Is.True);
        Assert.That(observation.ClearCalls, Is.Zero);
        db.ChangeTracker.Clear();
        var reloaded = await db.Users.SingleAsync(u => u.Id == userId);
        Assert.That(reloaded.PasswordHash, Is.EqualTo(originalHash));
        reloaded.UpdateProfile("After Canceled Save", reloaded.PhoneNumber);
        await db.SaveChangesAsync();
        Assert.That(observation.ClearCalls, Is.Zero);
        Assert.That(await gate.MustChangePasswordAsync(userId), Is.True);
        Assert.That(await db.ChangeHistories.AnyAsync(h => h.EntityId == userId && h.ChangedFields == "Password"), Is.False);
    }

    [Test]
    public async Task WhenRedisGateIsMissing_PersistedRequirementStillBlocksBusinessRequests()
    {
        var (token, _, _, password, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var user = await db.Users.SingleAsync(u => u.Id == userId);
            user.RequirePasswordChange();
            await db.SaveChangesAsync();
            var gate = scope.ServiceProvider.GetRequiredService<IPasswordChangeGateService>();
            await gate.SetMustChangePasswordAsync(userId);
            // Delete only this user's key through the adapter, never shared Redis state.
            await gate.ClearMustChangePasswordAsync(userId);
        }

        var profileResponse = await _client.GetAsync("/api/account/me");
        Assert.That(profileResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var profile = await profileResponse.Content.ReadFromJsonAsync<UserProfileResponse>(JsonOptions);
        Assert.That(profile, Is.Not.Null);
        Assert.That(profile!.MustChangePassword, Is.True);
        var updateResponse = await _client.PutAsJsonAsync("/api/account/me", new
        {
            FullName = "Blocked Profile Edit",
            PhoneNumber = "0912345678",
            profile.RowVersion
        });
        Assert.That(updateResponse.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));

        var changeResponse = await _client.PostAsJsonAsync("/api/account/change-password", new
        {
            CurrentPassword = password,
            NewPassword = "DurableGatePassword123!"
        });
        Assert.That(changeResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var checkScope = _factory.Services.CreateScope();
        var persisted = await checkScope.ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .Users.AsNoTracking().SingleAsync(u => u.Id == userId);
        Assert.That(persisted.MustChangePassword, Is.False);
        Assert.That(await checkScope.ServiceProvider.GetRequiredService<IPasswordChangeGateService>()
            .MustChangePasswordAsync(userId), Is.False);
    }

    [Test]
    public async Task WhenGateActive_UpdateProfileReturns403Forbidden()
    {
        // Arrange: Create and login a representative
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // Set gate in Redis
        using (var scope = _factory.Services.CreateScope())
        {
            var gateService = scope.ServiceProvider.GetRequiredService<IPasswordChangeGateService>();
            await gateService.SetMustChangePasswordAsync(userId);
        }

        var getResponse = await _client.GetAsync("/api/account/me");
        Assert.That(getResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var profile = await getResponse.Content.ReadFromJsonAsync<UserProfileResponse>(JsonOptions);
        Assert.That(profile, Is.Not.Null);

        // Act: Attempt to update profile while gated
        var updateRequest = new
        {
            FullName = "Gated Update Attempt",
            PhoneNumber = "0912345678",
            RowVersion = profile!.RowVersion
        };
        var updateResponse = await _client.PutAsJsonAsync("/api/account/me", updateRequest);

        // Assert: 403 Forbidden with Auth.Forbidden
        Assert.That(updateResponse.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        var body = await updateResponse.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);
        Assert.That(doc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Auth.Forbidden"));
    }

    [Test]
    public async Task WhenGateActive_GetMyProfileAllowedAndReturnsMustChangePasswordTrue()
    {
        // Arrange
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using (var scope = _factory.Services.CreateScope())
        {
            var gateService = scope.ServiceProvider.GetRequiredService<IPasswordChangeGateService>();
            await gateService.SetMustChangePasswordAsync(userId);
        }

        // Act
        var response = await _client.GetAsync("/api/account/me");

        // Assert: 200 OK, mustChangePassword = true
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var profile = await response.Content.ReadFromJsonAsync<UserProfileResponse>(JsonOptions);
        Assert.Multiple(() =>
        {
            Assert.That(profile, Is.Not.Null);
            Assert.That(profile!.MustChangePassword, Is.True);
        });
    }

    [Test]
    public async Task WhenGateActive_ChangePasswordWithWrongCurrentPassword_ReturnsBadRequestAndGateRemains()
    {
        // Arrange
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using (var scope = _factory.Services.CreateScope())
        {
            var gateService = scope.ServiceProvider.GetRequiredService<IPasswordChangeGateService>();
            await gateService.SetMustChangePasswordAsync(userId);
        }

        // Act: Send wrong current password
        var changeRequest = new
        {
            CurrentPassword = "TotallyWrongPassword999!",
            NewPassword = "ValidNewPassword123!"
        };
        var response = await _client.PostAsJsonAsync("/api/account/change-password", changeRequest);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        var body = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);
        Assert.That(doc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("User.InvalidCurrentPassword"));

        // Verify gate remains in Redis
        using (var scope = _factory.Services.CreateScope())
        {
            var gateService = scope.ServiceProvider.GetRequiredService<IPasswordChangeGateService>();
            var isGated = await gateService.MustChangePasswordAsync(userId);
            Assert.That(isGated, Is.True, "Gate must remain active when password change fails.");
        }
    }

    [Test]
    public async Task WhenGateActive_ChangePasswordWithSameNewPassword_ReturnsBadRequestAndGateRemains()
    {
        // Arrange
        var (token, _, _, password, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using (var scope = _factory.Services.CreateScope())
        {
            var gateService = scope.ServiceProvider.GetRequiredService<IPasswordChangeGateService>();
            await gateService.SetMustChangePasswordAsync(userId);
        }

        // Act: Send new password identical to current password
        var changeRequest = new
        {
            CurrentPassword = password,
            NewPassword = password
        };
        var response = await _client.PostAsJsonAsync("/api/account/change-password", changeRequest);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        var body = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);
        Assert.That(doc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ValidationFailed"));

        // Verify gate remains in Redis
        using (var scope = _factory.Services.CreateScope())
        {
            var gateService = scope.ServiceProvider.GetRequiredService<IPasswordChangeGateService>();
            var isGated = await gateService.MustChangePasswordAsync(userId);
            Assert.That(isGated, Is.True, "Gate must remain active when validation fails.");
        }
    }

    [Test]
    public async Task WhenGateActive_ChangePasswordSuccessful_ClearsGateInRedisPostCommit_AndAllowsSubsequentOperations()
    {
        // Arrange
        var (token, username, _, oldPassword, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using (var scope = _factory.Services.CreateScope())
        {
            var gateService = scope.ServiceProvider.GetRequiredService<IPasswordChangeGateService>();
            await gateService.SetMustChangePasswordAsync(userId);
        }

        var newPassword = "BrandNewSecurePassword123!";
        var changeRequest = new
        {
            CurrentPassword = oldPassword,
            NewPassword = newPassword
        };

        // Act: Change password
        var response = await _client.PostAsJsonAsync("/api/account/change-password", changeRequest);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // Assert: Gate in Redis is cleared post-commit
        using (var scope = _factory.Services.CreateScope())
        {
            var gateService = scope.ServiceProvider.GetRequiredService<IPasswordChangeGateService>();
            var isGated = await gateService.MustChangePasswordAsync(userId);
            Assert.That(isGated, Is.False, "Gate must be cleared from Redis after successful commit.");
        }

        // Assert: Old token is revoked (session revoked on password change)
        var staleCallResponse = await _client.GetAsync("/api/account/me");
        Assert.That(staleCallResponse.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized), "Previous access token should be revoked.");

        // Assert: Login with new password and verify gate is lifted
        _client.DefaultRequestHeaders.Authorization = null;
        var loginResponse = await _client.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = newPassword });
        Assert.That(loginResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var authData = await loginResponse.Content.ReadFromJsonAsync<AuthResponse>(JsonOptions);
        Assert.That(authData, Is.Not.Null);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", authData!.AccessToken);

        var meResponse = await _client.GetAsync("/api/account/me");
        Assert.That(meResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var profile = await meResponse.Content.ReadFromJsonAsync<UserProfileResponse>(JsonOptions);
        Assert.Multiple(() =>
        {
            Assert.That(profile, Is.Not.Null);
            Assert.That(profile!.MustChangePassword, Is.False);
        });

        // Updating profile is now allowed (no longer 403 Forbidden)
        var updateRequest = new
        {
            FullName = "Allowed Representative Update",
            PhoneNumber = "0944556677",
            RowVersion = profile!.RowVersion
        };
        var updateResponse = await _client.PutAsJsonAsync("/api/account/me", updateRequest);
        Assert.That(updateResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    private sealed class GateObservation
    {
        public Func<Guid, Task>? BeforeClear { get; set; }
        public bool FailClear { get; init; }
        public int ClearCalls { get; set; }
        public bool CommittedPasswordObserved { get; set; }
        public bool CommittedAuditObserved { get; set; }
    }

    private sealed class ObservedGateFactory(GateObservation observation, PasswordSaveInterceptor? interceptor = null) : CustomWebApplicationFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureServices(services =>
            {
                var registration = services.Single(d => d.ServiceType == typeof(IPasswordChangeGateService));
                services.Remove(registration);
                services.AddScoped<IPasswordChangeGateService>(provider =>
                {
                    var inner = (IPasswordChangeGateService)ActivatorUtilities.CreateInstance(provider, registration.ImplementationType!);
                    return new ObservedGateService(inner, observation);
                });
                if (interceptor is not null)
                {
                    services.AddDbContext<ApplicationDbContext>(options => options.AddInterceptors(interceptor));
                }
            });
        }
    }

    private sealed class ObservedGateService(IPasswordChangeGateService inner, GateObservation observation) : IPasswordChangeGateService
    {
        public Task SetMustChangePasswordAsync(Guid userId, CancellationToken ct = default) => inner.SetMustChangePasswordAsync(userId, ct);

        public Task<bool> MustChangePasswordAsync(Guid userId, CancellationToken ct = default) => inner.MustChangePasswordAsync(userId, ct);

        public async Task ClearMustChangePasswordAsync(Guid userId, CancellationToken ct = default)
        {
            observation.ClearCalls++;
            if (observation.BeforeClear is { } callback)
            {
                await callback(userId);
            }

            if (observation.FailClear)
            {
                throw new StackExchange.Redis.RedisConnectionException(StackExchange.Redis.ConnectionFailureType.UnableToConnect, "Injected gate clear failure before Redis delete.");
            }

            await inner.ClearMustChangePasswordAsync(userId, ct);
        }
    }

    private sealed class PasswordSaveInterceptor : SaveChangesInterceptor
    {
        public bool FailAudit { get; init; }
        public CancellationTokenSource? CancelBeforeCommit { get; init; }
        public bool Triggered { get; private set; }

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            var audit = eventData.Context!.ChangeTracker.Entries<ChangeHistory>()
                .SingleOrDefault(e => e.State == EntityState.Added && e.Entity.ChangedFields == "Password");
            if (!Triggered && audit is not null)
            {
                Triggered = true;
                if (FailAudit)
                {
                    audit.Property(h => h.ChangedBy).CurrentValue = Guid.NewGuid();
                }

                if (CancelBeforeCommit is { } cancellation)
                {
                    await cancellation.CancelAsync();
                }

                cancellationToken.ThrowIfCancellationRequested();
            }

            return result;
        }
    }
}
