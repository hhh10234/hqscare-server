using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.Controllers;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Auth.DTOs;
using HQSCare.Application.Features.Users.DTOs;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Security;

[TestFixture]
public class OrchardOwnerAccessResetIntegrationTests
{
    [Test]
    public async Task ResetAccess_CommitsAuditAndGate_RevokesOldSession_AndAllowsTemporaryLoginOnce()
    {
        using var factory = new CustomWebApplicationFactory();
        using var representative = factory.CreateClient();
        var (actorToken, _, _, _, actorId) = await representative.CreateAndLoginUserAsync(factory, Roles.CooperativeRepresentative);
        representative.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", actorToken);
        using var owner = factory.CreateClient();
        var (ownerToken, username, _, _, ownerId) = await owner.CreateAndLoginUserAsync(factory, Roles.OrchardOwner);
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
        byte[] rowVersion;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            rowVersion = await db.Users.AsNoTracking().Where(u => u.Id == ownerId).Select(u => u.RowVersion).SingleAsync();
            var attempts = scope.ServiceProvider.GetRequiredService<ILoginAttemptService>();
            for (var i = 0; i < 5; i++)
            {
                await attempts.RecordFailureAsync(username);
            }
            Assert.That(await attempts.IsLockedOutAsync(username), Is.True);
        }

        var response = await representative.PostAsJsonAsync($"/api/orchard-owners/{ownerId}/reset-access",
            new ResetOrchardOwnerAccessRequest(true, "Owner identity checked", rowVersion));
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(response.Headers.CacheControl?.NoStore, Is.True);
        var reset = await response.Content.ReadFromJsonAsync<ResetOrchardOwnerAccessResponseDto>(TestJsonOptions.CaseInsensitive);
        Assert.That(reset, Is.Not.Null);
        Assert.That(string.IsNullOrWhiteSpace(reset!.TemporaryPassword), Is.False);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var persisted = await db.Users.AsNoTracking().SingleAsync(u => u.Id == ownerId);
            var history = await db.ChangeHistories.AsNoTracking().SingleAsync(h => h.EntityId == ownerId && h.ChangedFields == "Password,MustChangePassword,LockoutStatus");
            var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();
            Assert.Multiple(() =>
            {
                Assert.That(persisted.MustChangePassword, Is.True);
                Assert.That(persisted.HasTemporaryPassword, Is.True);
                Assert.That(persisted.TemporaryPasswordConsumed, Is.False);
                Assert.That(hasher.VerifyHashedPassword(persisted.PasswordHash, reset.TemporaryPassword), Is.Not.EqualTo(PasswordCheckResult.Failed));
                Assert.That(history.ChangedBy, Is.EqualTo(actorId));
                Assert.That(history.Reason, Is.EqualTo("Owner identity checked"));
                Assert.That(history.NewValues?.Contains(reset.TemporaryPassword, StringComparison.Ordinal), Is.False);
                Assert.That(history.NewValues?.Contains(persisted.PasswordHash, StringComparison.Ordinal), Is.False);
            });
            Assert.That(await scope.ServiceProvider.GetRequiredService<ILoginAttemptService>().IsLockedOutAsync(username), Is.False);
        }

        Assert.That((await owner.GetAsync("/api/account/me")).StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        owner.DefaultRequestHeaders.Authorization = null;
        var firstLogin = await owner.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = reset.TemporaryPassword });
        Assert.That(firstLogin.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var auth = await firstLogin.Content.ReadFromJsonAsync<AuthResponseDto>(TestJsonOptions.CaseInsensitive);
        Assert.That(auth, Is.Not.Null);
        Assert.That(auth!.MustChangePassword, Is.True);
        var secondLogin = await owner.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = reset.TemporaryPassword });
        Assert.That(secondLogin.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        Assert.That((await owner.PutAsJsonAsync("/api/account/me", new { FullName = "Not Allowed", PhoneNumber = "0901234567", RowVersion = rowVersion })).StatusCode,
            Is.EqualTo(HttpStatusCode.Forbidden));
        var changed = await owner.PostAsJsonAsync("/api/account/change-password",
            new { CurrentPassword = reset.TemporaryPassword, NewPassword = "PermanentOwnerPassword123!" });
        Assert.That(changed.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var finalScope = factory.Services.CreateScope();
        var finalUser = await finalScope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Users.AsNoTracking().SingleAsync(u => u.Id == ownerId);
        Assert.Multiple(() =>
        {
            Assert.That(finalUser.HasTemporaryPassword, Is.False);
            Assert.That(finalUser.TemporaryPasswordConsumed, Is.False);
            Assert.That(finalUser.MustChangePassword, Is.False);
        });
    }

    [Test]
    public async Task ResetAccess_WhenActorIsOwnerOrAnonymous_DeniesRequestWithoutChangingPassword()
    {
        using var factory = new CustomWebApplicationFactory();
        using var owner = factory.CreateClient();
        var (token, _, _, _, ownerId) = await owner.CreateAndLoginUserAsync(factory, Roles.OrchardOwner);
        byte[] rowVersion;
        string originalHash;
        using (var scope = factory.Services.CreateScope())
        {
            var user = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Users.AsNoTracking().SingleAsync(u => u.Id == ownerId);
            rowVersion = user.RowVersion;
            originalHash = user.PasswordHash;
        }
        var request = new ResetOrchardOwnerAccessRequest(true, "Identity checked", rowVersion);
        var anonymous = await owner.PostAsJsonAsync($"/api/orchard-owners/{ownerId}/reset-access", request);
        Assert.That(anonymous.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var forbidden = await owner.PostAsJsonAsync($"/api/orchard-owners/{ownerId}/reset-access", request);
        Assert.That(forbidden.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        using var checkScope = factory.Services.CreateScope();
        var persisted = await checkScope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Users.AsNoTracking().SingleAsync(u => u.Id == ownerId);
        Assert.That(persisted.PasswordHash == originalHash, Is.True);
        Assert.That(persisted.HasTemporaryPassword, Is.False);
    }

    [Test]
    public async Task ResetAccess_WhenPostCommitUnlockFails_WithholdsCredentialAndAllowsFreshVersionRetry()
    {
        var observation = new UnlockObservation();
        using var factory = new ObservedUnlockFactory(observation);
        using var representative = factory.CreateClient();
        var (actorToken, _, _, _, actorId) = await representative.CreateAndLoginUserAsync(factory, Roles.CooperativeRepresentative);
        representative.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", actorToken);
        using var owner = factory.CreateClient();
        var (ownerToken, username, _, _, ownerId) = await owner.CreateAndLoginUserAsync(factory, Roles.OrchardOwner);
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
        byte[] originalVersion;
        string originalHash;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var user = await db.Users.AsNoTracking().SingleAsync(u => u.Id == ownerId);
            originalVersion = user.RowVersion;
            originalHash = user.PasswordHash;
            var attempts = scope.ServiceProvider.GetRequiredService<ILoginAttemptService>();
            for (var i = 0; i < 5; i++)
            {
                await attempts.RecordFailureAsync(username);
            }
            Assert.That(await attempts.IsLockedOutAsync(username), Is.True);
        }

        observation.BeforeUnlock = async () =>
        {
            // An independent scope proves SQL committed before the failing Redis operation.
            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var user = await db.Users.AsNoTracking().SingleAsync(u => u.Id == ownerId);
            observation.CommittedResetObserved = user.MustChangePassword && user.HasTemporaryPassword &&
                !string.Equals(user.PasswordHash, originalHash, StringComparison.Ordinal);
            observation.CommittedAuditObserved = await db.ChangeHistories.AnyAsync(h =>
                h.EntityId == ownerId && h.ChangedBy == actorId && h.Reason == "First reset attempt");
        };
        observation.FailUnlock = true;

        var failed = await representative.PostAsJsonAsync($"/api/orchard-owners/{ownerId}/reset-access",
            new ResetOrchardOwnerAccessRequest(true, "First reset attempt", originalVersion));
        Assert.Multiple(() =>
        {
            Assert.That(failed.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
            Assert.That(failed.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
            Assert.That(observation.UnlockCalls, Is.EqualTo(1));
            Assert.That(observation.CommittedResetObserved, Is.True);
            Assert.That(observation.CommittedAuditObserved, Is.True);
        });
        using (var problem = JsonDocument.Parse(await failed.Content.ReadAsStringAsync()))
        {
            Assert.That(problem.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Common.UnexpectedError"));
            Assert.That(problem.RootElement.TryGetProperty("temporaryPassword", out _), Is.False);
        }
        Assert.That((await owner.GetAsync("/api/account/me")).StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        byte[] retryVersion;
        string firstResetHash;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var persisted = await db.Users.AsNoTracking().SingleAsync(u => u.Id == ownerId);
            retryVersion = persisted.RowVersion;
            firstResetHash = persisted.PasswordHash;
            Assert.That(retryVersion.SequenceEqual(originalVersion), Is.False);
            Assert.That(await scope.ServiceProvider.GetRequiredService<ILoginAttemptService>().IsLockedOutAsync(username), Is.True);
        }

        observation.FailUnlock = false;
        observation.BeforeUnlock = null;
        var retry = await representative.PostAsJsonAsync($"/api/orchard-owners/{ownerId}/reset-access",
            new ResetOrchardOwnerAccessRequest(true, "Retry after unlock failure", retryVersion));
        Assert.That(retry.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(retry.Headers.CacheControl?.NoStore, Is.True);
        var credential = await retry.Content.ReadFromJsonAsync<ResetOrchardOwnerAccessResponseDto>(TestJsonOptions.CaseInsensitive);
        Assert.That(credential, Is.Not.Null);
        using var finalScope = factory.Services.CreateScope();
        var finalDb = finalScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var finalUser = await finalDb.Users.AsNoTracking().SingleAsync(u => u.Id == ownerId);
        var hasher = finalScope.ServiceProvider.GetRequiredService<IPasswordHasher>();
        Assert.Multiple(() =>
        {
            Assert.That(observation.UnlockCalls, Is.EqualTo(2));
            Assert.That(string.Equals(finalUser.PasswordHash, firstResetHash, StringComparison.Ordinal), Is.False);
            Assert.That(hasher.VerifyHashedPassword(finalUser.PasswordHash, credential!.TemporaryPassword), Is.Not.EqualTo(PasswordCheckResult.Failed));
            Assert.That(finalUser.MustChangePassword, Is.True);
            Assert.That(finalUser.TemporaryPasswordConsumed, Is.False);
        });
        Assert.That(await finalDb.ChangeHistories.CountAsync(h => h.EntityId == ownerId && h.ChangedFields == "Password,MustChangePassword,LockoutStatus"), Is.EqualTo(2));
        Assert.That(await finalScope.ServiceProvider.GetRequiredService<ILoginAttemptService>().IsLockedOutAsync(username), Is.False);
    }

    [Test]
    public async Task LoginReadBeforeReset_WhenResetCommitsFirst_CannotCommitOldPasswordSession()
    {
        using var factory = new CustomWebApplicationFactory();
        using var client = factory.CreateClient();
        var (_, _, _, _, ownerId) = await client.CreateAndLoginUserAsync(factory, Roles.OrchardOwner);
        using var loginScope = factory.Services.CreateScope();
        using var resetScope = factory.Services.CreateScope();
        var loginDb = loginScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var resetDb = resetScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        // Force both paths to read before either commits rather than rely on request timing.
        var loginUser = await loginDb.Users.SingleAsync(u => u.Id == ownerId);
        var resetUser = await resetDb.Users.SingleAsync(u => u.Id == ownerId);
        var oldSession = Guid.NewGuid();
        Assert.That(loginUser.RegisterSuccessfulLogin(oldSession).IsSuccess, Is.True);
        resetUser.SetTemporaryPassword(
            resetScope.ServiceProvider.GetRequiredService<IPasswordHasher>().HashPassword("ReplacementTemporaryPassword123!"),
            resetScope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow());

        await resetDb.SaveChangesAsync();
        var save = await loginScope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync();
        Assert.That(save.IsFailure, Is.True);
        Assert.That(save.Error.Code, Is.EqualTo("Common.ConcurrencyConflict"));
        using var checkScope = factory.Services.CreateScope();
        var persisted = await checkScope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Users.AsNoTracking().SingleAsync(u => u.Id == ownerId);
        Assert.Multiple(() =>
        {
            Assert.That(persisted.LastAuthenticatedSessionId, Is.Not.EqualTo(oldSession));
            Assert.That(persisted.MustChangePassword, Is.True);
            Assert.That(persisted.TemporaryPasswordConsumed, Is.False);
        });
    }

    [Test]
    public async Task TemporaryLogin_WhenTwoContextsReadSameVersion_OnlyOneConsumptionCommits()
    {
        using var factory = new CustomWebApplicationFactory();
        using var client = factory.CreateClient();
        var (_, _, _, _, ownerId) = await client.CreateAndLoginUserAsync(factory, Roles.OrchardOwner);
        using (var setupScope = factory.Services.CreateScope())
        {
            var setupDb = setupScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var user = await setupDb.Users.SingleAsync(u => u.Id == ownerId);
            var hash = setupScope.ServiceProvider.GetRequiredService<IPasswordHasher>().HashPassword("TestTemporaryPassword123!");
            user.SetTemporaryPassword(hash, setupScope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow());
            await setupDb.SaveChangesAsync();
        }

        using var firstScope = factory.Services.CreateScope();
        using var secondScope = factory.Services.CreateScope();
        var firstDb = firstScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var secondDb = secondScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var first = await firstDb.Users.SingleAsync(u => u.Id == ownerId);
        var second = await secondDb.Users.SingleAsync(u => u.Id == ownerId);
        var firstSession = Guid.NewGuid();
        Assert.That(first.RegisterSuccessfulLogin(firstSession).IsSuccess, Is.True);
        Assert.That(second.RegisterSuccessfulLogin(Guid.NewGuid()).IsSuccess, Is.True);

        await firstDb.SaveChangesAsync();
        Assert.That(async () => await secondDb.SaveChangesAsync(), Throws.TypeOf<DbUpdateConcurrencyException>());
        using var checkScope = factory.Services.CreateScope();
        var persisted = await checkScope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Users.AsNoTracking().SingleAsync(u => u.Id == ownerId);
        Assert.That(persisted.LastAuthenticatedSessionId, Is.EqualTo(firstSession));
        Assert.That(persisted.TemporaryPasswordConsumed, Is.True);
    }

    [Test]
    public async Task LoginHttp_WhenResetCommitsBeforeLoginSave_ReturnsConflictWithoutTokens()
    {
        var barrier = new LoginSaveBarrier();
        using var factory = new LoginBarrierFactory(barrier);
        using var representative = factory.CreateClient();
        var (actorToken, _, _, _, _) = await representative.CreateAndLoginUserAsync(factory, Roles.CooperativeRepresentative);
        representative.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", actorToken);
        using var owner = factory.CreateClient();
        var (_, username, _, password, ownerId) = await owner.CreateAndLoginUserAsync(factory, Roles.OrchardOwner);
        byte[] rowVersion;
        using (var scope = factory.Services.CreateScope())
        {
            rowVersion = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Users.AsNoTracking()
                .Where(u => u.Id == ownerId).Select(u => u.RowVersion).SingleAsync();
        }

        barrier.Arm(ownerId);
        var loginTask = owner.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = password });
        HttpResponseMessage loginResponse;
        try
        {
            await barrier.FirstArrived.WaitAsync(TimeSpan.FromSeconds(15));
            var reset = await representative.PostAsJsonAsync($"/api/orchard-owners/{ownerId}/reset-access",
                new ResetOrchardOwnerAccessRequest(true, "Identity checked during login race", rowVersion));
            Assert.That(reset.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }
        finally
        {
            barrier.Release();
            loginResponse = await loginTask.WaitAsync(TimeSpan.FromSeconds(15));
        }
        using (loginResponse)
        {
            Assert.That(loginResponse.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            using var problem = JsonDocument.Parse(await loginResponse.Content.ReadAsStringAsync());
            Assert.That(problem.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ConcurrencyConflict"));
            Assert.That(problem.RootElement.TryGetProperty("accessToken", out _), Is.False);
            Assert.That(problem.RootElement.TryGetProperty("refreshToken", out _), Is.False);
        }
        using var checkScope = factory.Services.CreateScope();
        var persisted = await checkScope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Users.AsNoTracking()
            .Include(u => u.RefreshTokens).SingleAsync(u => u.Id == ownerId);
        Assert.That(persisted.HasTemporaryPassword, Is.True);
        Assert.That(persisted.RefreshTokens.All(t => t.IsRevoked), Is.True);
    }

    [Test]
    public async Task TemporaryLoginHttp_WhenBothRequestsReachSave_OnlyOneReceivesTokens()
    {
        var barrier = new LoginSaveBarrier();
        using var factory = new LoginBarrierFactory(barrier);
        using var firstClient = factory.CreateClient();
        using var secondClient = factory.CreateClient();
        var (_, username, _, _, ownerId) = await firstClient.CreateAndLoginUserAsync(factory, Roles.OrchardOwner);
        const string temporaryPassword = "HttpRaceTemporaryPassword123!";
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var user = await db.Users.Include(u => u.RefreshTokens).SingleAsync(u => u.Id == ownerId);
            user.SetTemporaryPassword(scope.ServiceProvider.GetRequiredService<IPasswordHasher>().HashPassword(temporaryPassword),
                scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow());
            await db.SaveChangesAsync();
        }

        barrier.Arm(ownerId);
        var firstTask = firstClient.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = temporaryPassword });
        Task<HttpResponseMessage>? secondTask = null;
        HttpResponseMessage first;
        HttpResponseMessage? second = null;
        try
        {
            await barrier.FirstArrived.WaitAsync(TimeSpan.FromSeconds(15));
            secondTask = secondClient.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = temporaryPassword });
            await barrier.SecondArrived.WaitAsync(TimeSpan.FromSeconds(15));
        }
        finally
        {
            barrier.Release();
            first = await firstTask.WaitAsync(TimeSpan.FromSeconds(15));
            if (secondTask is not null)
            {
                second = await secondTask.WaitAsync(TimeSpan.FromSeconds(15));
            }
        }
        using (first)
        using (second)
        {
            Assert.That(second, Is.Not.Null);
            Assert.That(first.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(second!.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
            var auth = await first.Content.ReadFromJsonAsync<AuthResponseDto>(TestJsonOptions.CaseInsensitive);
            Assert.That(auth, Is.Not.Null);
            Assert.That(auth!.MustChangePassword, Is.True);
            using var problem = JsonDocument.Parse(await second.Content.ReadAsStringAsync());
            Assert.That(problem.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ConcurrencyConflict"));
            Assert.That(problem.RootElement.TryGetProperty("accessToken", out _), Is.False);
            Assert.That(problem.RootElement.TryGetProperty("refreshToken", out _), Is.False);
        }
        using var checkScope = factory.Services.CreateScope();
        var persisted = await checkScope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Users.AsNoTracking()
            .Include(u => u.RefreshTokens).SingleAsync(u => u.Id == ownerId);
        Assert.That(persisted.TemporaryPasswordConsumed, Is.True);
        Assert.That(persisted.RefreshTokens.Count(t => !t.IsRevoked), Is.EqualTo(1));
    }

    private sealed class LoginSaveBarrier : SaveChangesInterceptor
    {
        private readonly TaskCompletionSource _firstArrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _secondArrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _firstCommitted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private Guid _targetId;
        private Guid _firstContextId;
        private int _arrivals;

        public Task FirstArrived => _firstArrived.Task;
        public Task SecondArrived => _secondArrived.Task;

        public void Arm(Guid targetId) => _targetId = targetId;

        public void Release() => _release.TrySetResult();

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            var context = eventData.Context!;
            // SavingChanges interceptors run before EF's automatic change detection.
            context.ChangeTracker.DetectChanges();
            // Reset does not modify this property; only the target login requests enter the barrier.
            var login = context.ChangeTracker.Entries<User>().Any(e =>
                e.Entity.Id == _targetId && e.Property(u => u.LastAuthenticatedSessionId).IsModified);
            if (!login)
            {
                return result;
            }
            var arrival = Interlocked.Increment(ref _arrivals);
            if (arrival == 1)
            {
                _firstContextId = context.ContextId.InstanceId;
                _firstArrived.TrySetResult();
                await _release.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
            }
            else if (arrival == 2)
            {
                _secondArrived.TrySetResult();
                // Keep both original versions, but deterministically commit the first request first.
                await _firstCommitted.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
            }
            return result;
        }

        public override ValueTask<int> SavedChangesAsync(
            SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
        {
            if (eventData.Context!.ContextId.InstanceId == _firstContextId)
            {
                _firstCommitted.TrySetResult();
            }
            return ValueTask.FromResult(result);
        }
    }

    private sealed class LoginBarrierFactory(LoginSaveBarrier barrier) : CustomWebApplicationFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureServices(services =>
                services.AddDbContext<ApplicationDbContext>(options => options.AddInterceptors(barrier)));
        }
    }

    private sealed class UnlockObservation
    {
        public Func<Task>? BeforeUnlock { get; set; }
        public bool FailUnlock { get; set; }
        public int UnlockCalls { get; set; }
        public bool CommittedResetObserved { get; set; }
        public bool CommittedAuditObserved { get; set; }
    }

    private sealed class ObservedUnlockFactory(UnlockObservation observation) : CustomWebApplicationFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureServices(services =>
            {
                var registration = services.Single(d => d.ServiceType == typeof(ILoginAttemptService));
                services.Remove(registration);
                services.AddScoped<ILoginAttemptService>(provider =>
                {
                    var inner = (ILoginAttemptService)ActivatorUtilities.CreateInstance(provider, registration.ImplementationType!);
                    return new ObservedUnlockService(inner, observation);
                });
            });
        }
    }

    private sealed class ObservedUnlockService(ILoginAttemptService inner, UnlockObservation observation) : ILoginAttemptService
    {
        public int LockoutMinutes => inner.LockoutMinutes;

        public Task<bool> IsLockedOutAsync(string normalizedEmail, CancellationToken ct = default) =>
            inner.IsLockedOutAsync(normalizedEmail, ct);

        public Task<LoginFailureResult> RecordFailureAsync(string normalizedEmail, CancellationToken ct = default) =>
            inner.RecordFailureAsync(normalizedEmail, ct);

        public Task ResetAsync(string normalizedEmail, CancellationToken ct = default) =>
            inner.ResetAsync(normalizedEmail, ct);

        public async Task<bool> TryUnlockAsync(string normalizedEmail, CancellationToken ct = default)
        {
            observation.UnlockCalls++;
            if (observation.BeforeUnlock is { } callback)
            {
                await callback();
            }
            if (observation.FailUnlock)
            {
                throw new StackExchange.Redis.RedisConnectionException(
                    StackExchange.Redis.ConnectionFailureType.UnableToConnect, "Injected post-commit unlock failure.");
            }
            return await inner.TryUnlockAsync(normalizedEmail, ct);
        }
    }
}
