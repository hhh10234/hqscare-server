using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Auth.Contracts;
using HQSCare.Application.Features.Users.Contracts;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Persistence;

[TestFixture]
public class ProfileUpdatePersistenceIntegrationTests
{
    private static readonly JsonSerializerOptions JsonOptions = TestJsonOptions.CaseInsensitive;
    private static readonly string[] ProfileAuditFields = ["FullName", "PhoneNumber"];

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
    public async Task UpdateProfile_WhenVersionIsStale_ReturnsConflict409AndDoesNotCorruptRow()
    {
        // Arrange: Seed and login as orchard owner
        var (token, _, _, _) = await _client.CreateAndLoginCustomerAsync(_factory);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var initialGet = await _client.GetAsync("/api/account/me");
        var initialProfile = await initialGet.Content.ReadFromJsonAsync<UserProfileResponse>(JsonOptions);
        Assert.That(initialProfile, Is.Not.Null);

        // Request 1: Updates FullName successfully
        var update1 = new
        {
            FullName = "First Update Winner",
            PhoneNumber = "0911223344",
            RowVersion = initialProfile!.RowVersion
        };
        var response1 = await _client.PutAsJsonAsync("/api/account/me", update1);
        Assert.That(response1.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // Request 2: Concurrent/stale request sends initial RowVersion
        var update2 = new
        {
            FullName = "Second Update Loser",
            PhoneNumber = "0955667788",
            RowVersion = initialProfile.RowVersion
        };
        var response2 = await _client.PutAsJsonAsync("/api/account/me", update2);
        Assert.That(response2.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));

        var conflictBody = await response2.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(conflictBody);
        Assert.That(doc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ConcurrencyConflict"));

        // Verify in DB: Winner's changes persist; loser's changes were not applied; only 1 ChangeHistory entry exists
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var userInDb = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == initialProfile.Id);
        Assert.Multiple(() =>
        {
            Assert.That(userInDb, Is.Not.Null);
            Assert.That(userInDb!.FullName, Is.EqualTo("First Update Winner"));
            Assert.That(userInDb.PhoneNumber, Is.EqualTo("0911223344"));
        });

        var changeHistories = await db.ChangeHistories.AsNoTracking()
            .Where(ch => ch.EntityType == "User" && ch.EntityId == initialProfile.Id)
            .ToListAsync();
        Assert.That(changeHistories, Has.Count.EqualTo(1), "Only the successful update should write a ChangeHistory record.");
    }

    [Test]
    public async Task UpdateProfile_WhenAnotherWriterCommitsAfterLoad_ReturnsConflictAndRollsBackAudit()
    {
        var interceptor = new ProfileSaveInterceptor();
        using var factory = new ProfileTestFactory(interceptor);
        using var client = factory.CreateClient();
        var (token, _, _, _, userId) = await client.CreateAndLoginUserAsync(factory, Roles.CooperativeRepresentative);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var before = await client.GetFromJsonAsync<UserProfileResponse>("/api/account/me", JsonOptions);
        Assert.That(before, Is.Not.Null);

        interceptor.BeforeProfileSave = async context =>
        {
            Assert.That(context.Entry(context.Users.Local.Single(u => u.Id == userId)).State, Is.EqualTo(EntityState.Modified));
            using var winningScope = factory.Services.CreateScope();
            var winningDb = winningScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var winner = await winningDb.Users.SingleAsync(u => u.Id == userId);
            winner.UpdateProfile("Concurrent Winner", null);
            await winningDb.SaveChangesAsync();
        };

        var response = await client.PutAsJsonAsync("/api/account/me", new
        {
            FullName = "Concurrent Loser",
            PhoneNumber = (string?)null,
            before!.RowVersion
        });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(problem.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ConcurrencyConflict"));
        Assert.That(interceptor.ProfileSaveObserved, Is.True);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persisted = await db.Users.AsNoTracking().SingleAsync(u => u.Id == userId);
        Assert.Multiple(() =>
        {
            Assert.That(persisted.FullName, Is.EqualTo("Concurrent Winner"));
            Assert.That(persisted.RowVersion, Is.Not.EqualTo(before.RowVersion));
        });
        Assert.That(await db.ChangeHistories.CountAsync(h => h.EntityId == userId), Is.Zero);
    }

    [Test]
    public async Task UpdateProfile_WhenAuditInsertViolatesForeignKey_RollsBackProfileAndAudit()
    {
        var interceptor = new ProfileSaveInterceptor();
        using var factory = new ProfileTestFactory(interceptor);
        using var client = factory.CreateClient();
        var (token, _, _, _, userId) = await client.CreateAndLoginUserAsync(factory, Roles.CooperativeRepresentative);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var before = await client.GetFromJsonAsync<UserProfileResponse>("/api/account/me", JsonOptions);
        Assert.That(before, Is.Not.Null);
        interceptor.BeforeProfileSave = context =>
        {
            // A missing audit actor forces a real SQL FK failure without changing the schema.
            var audit = context.ChangeTracker.Entries<ChangeHistory>().Single(e => e.State == EntityState.Added);
            audit.Property(h => h.ChangedBy).CurrentValue = Guid.NewGuid();
            return Task.CompletedTask;
        };

        var response = await client.PutAsJsonAsync("/api/account/me", new
        {
            FullName = "Must Roll Back",
            PhoneNumber = (string?)null,
            before!.RowVersion
        });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
        Assert.That(response.Content.Headers.ContentType!.MediaType, Is.EqualTo("application/problem+json"));
        Assert.That(interceptor.ProfileSaveObserved, Is.True);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persisted = await db.Users.AsNoTracking().SingleAsync(u => u.Id == userId);
        Assert.Multiple(() =>
        {
            Assert.That(persisted.FullName, Is.EqualTo(before.FullName));
            Assert.That(persisted.PhoneNumber, Is.EqualTo(before.PhoneNumber));
            Assert.That(persisted.RowVersion, Is.EqualTo(before.RowVersion));
        });
        Assert.That(await db.ChangeHistories.CountAsync(h => h.EntityId == userId), Is.Zero);
    }

    [Test]
    public async Task GetMyProfile_SqlProjection_DoesNotSelectCredentialColumns()
    {
        var capture = new ProfileCommandInterceptor();
        using var factory = new ProfileTestFactory(capture);
        using var client = factory.CreateClient();
        var (token, _, _, _, userId) = await client.CreateAndLoginUserAsync(factory, Roles.CooperativeRepresentative);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        capture.Commands.Clear();
        var profile = await client.GetFromJsonAsync<UserProfileResponse>("/api/account/me", JsonOptions);
        Assert.That(profile, Is.Not.Null);
        Assert.That(profile!.Id, Is.EqualTo(userId));
        var userQueries = capture.Commands.Where(c => c.Contains("[Users]", StringComparison.Ordinal)).ToList();
        var sql = userQueries.Single(c => c.Contains("[MemberOrchards]", StringComparison.Ordinal));
        Assert.Multiple(() =>
        {
            Assert.That(sql, Does.Contain("[RowVersion]"));
            Assert.That(sql, Does.Contain("[MemberOrchards]"));
            Assert.That(userQueries, Has.All.Not.Contains("[PasswordHash]"));
            Assert.That(userQueries, Has.All.Not.Contains("[RefreshTokens]"));
            Assert.That(profile.OrchardId, Is.Null);
            Assert.That(profile.OrchardName, Is.Null);
            Assert.That(profile.OrchardAddress, Is.Null);
        });
    }

    [Test]
    public async Task UpdateProfile_WhenNoOp_ReturnsOkWithoutAuditOrRowVersionBump()
    {
        // Arrange
        var (token, _, _, _) = await _client.CreateAndLoginCustomerAsync(_factory);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var initialGet = await _client.GetAsync("/api/account/me");
        var initialProfile = await initialGet.Content.ReadFromJsonAsync<UserProfileResponse>(JsonOptions);
        Assert.That(initialProfile, Is.Not.Null);

        // Act: Send identical values (no-op)
        var noOpRequest = new
        {
            FullName = initialProfile!.FullName,
            PhoneNumber = initialProfile.PhoneNumber,
            RowVersion = initialProfile.RowVersion
        };
        var response = await _client.PutAsJsonAsync("/api/account/me", noOpRequest);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // Assert: RowVersion in DB remains exactly the same
        var afterGet = await _client.GetAsync("/api/account/me");
        var afterProfile = await afterGet.Content.ReadFromJsonAsync<UserProfileResponse>(JsonOptions);
        Assert.Multiple(() =>
        {
            Assert.That(afterProfile, Is.Not.Null);
            Assert.That(afterProfile!.RowVersion, Is.EqualTo(initialProfile.RowVersion));
        });

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var changeHistories = await db.ChangeHistories.AsNoTracking()
            .Where(ch => ch.EntityType == "User" && ch.EntityId == initialProfile.Id)
            .ToListAsync();
        Assert.That(changeHistories, Is.Empty, "No ChangeHistory record should be generated for a no-op update.");
    }

    [Test]
    public async Task GetMyProfile_DirectSqlProjection_ReturnsOrchardAddressAndMasksCredentials()
    {
        // Arrange: Seed an orchard owner user and associate a MemberOrchard with an address
        var unique = Guid.NewGuid().ToString("N")[..8];
        var username = $"orchard_owner_{unique}";
        var email = $"orchard_{unique}@hqscare.com";
        var password = "SecurePassword123!";
        var orchardAddress = "123 Fruit Valley Road, Ben Tre";
        var orchardName = "Green Orchard Co";

        var userId = await TestAuthHelpers.SeedUserAsync(
            _factory,
            username,
            email,
            password,
            fullName: "Orchard Master",
            phoneNumber: "0933445566",
            role: Roles.OrchardOwner);

        Guid orchardId;
        using (var setupScope = _factory.Services.CreateScope())
        {
            var db = setupScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var uow = setupScope.ServiceProvider.GetRequiredService<IUnitOfWork>();

            var orchardLegacyCode = $"ORCH_{unique}".Trim().ToUpperInvariant();
            var orchard = MemberOrchard.Create(
                orchardName: orchardName,
                address: orchardAddress,
                approximateArea: 5000m,
                contactInformation: null,
                ownerId: userId);

            db.MemberOrchards.Add(orchard);
            db.Entry(orchard).SetLegacyCatalogCode("OrchardCode", orchardLegacyCode);
            var saveResult = await uow.SaveChangesAsync(CancellationToken.None);
            Assert.That(saveResult.IsSuccess, Is.True);
            orchardId = orchard.Id;
        }

        // Login
        var loginResponse = await _client.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = password });
        var authData = await loginResponse.Content.ReadFromJsonAsync<AuthResponse>(JsonOptions);
        Assert.That(authData, Is.Not.Null);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", authData!.AccessToken);

        // Act: GET /api/account/me
        var response = await _client.GetAsync("/api/account/me");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var responseBody = await response.Content.ReadAsStringAsync();
        var profile = JsonSerializer.Deserialize<UserProfileResponse>(responseBody, JsonOptions);

        Assert.Multiple(() =>
        {
            Assert.That(profile, Is.Not.Null);
            Assert.That(profile!.Id, Is.EqualTo(userId));
            Assert.That(profile.OrchardId, Is.EqualTo(orchardId));
            Assert.That(profile.OrchardName, Is.EqualTo(orchardName));
            Assert.That(profile.OrchardAddress, Is.EqualTo(orchardAddress));
            Assert.That(profile.Role, Is.EqualTo(Roles.OrchardOwner));
            Assert.That(profile.RowVersion, Is.Not.Null.And.Not.Empty);

            // Verify credential masking
            Assert.That(responseBody, Does.Not.Contain("passwordHash"), "Credentials should never be exposed in profile response.");
            Assert.That(responseBody, Does.Not.Contain("refreshTokens"), "Refresh tokens should never be exposed in profile response.");
        });
    }

    [Test]
    public async Task ActorIsolation_CannotViewOrModifyAnotherUsersProfile()
    {
        // Arrange: User A and User B
        var (tokenA, _, _, _, userIdA) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var (tokenB, _, _, _, userIdB) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);

        // Act as User A
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenA);
        var getProfileA = await _client.GetAsync("/api/account/me");
        var profileA = await getProfileA.Content.ReadFromJsonAsync<UserProfileResponse>(JsonOptions);

        Assert.That(profileA, Is.Not.Null);
        Assert.That(profileA!.Id, Is.EqualTo(userIdA));

        // User A updates their profile
        var updateA = new
        {
            FullName = "User A Private Name",
            PhoneNumber = "0900111222",
            RowVersion = profileA.RowVersion
        };
        var updateResponseA = await _client.PutAsJsonAsync("/api/account/me", updateA);
        Assert.That(updateResponseA.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // Act as User B
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenB);
        var getProfileB = await _client.GetAsync("/api/account/me");
        var profileB = await getProfileB.Content.ReadFromJsonAsync<UserProfileResponse>(JsonOptions);

        Assert.Multiple(() =>
        {
            Assert.That(profileB, Is.Not.Null);
            Assert.That(profileB!.Id, Is.EqualTo(userIdB));
            Assert.That(profileB.FullName, Is.Not.EqualTo("User A Private Name"), "User B profile must not be affected by User A update.");
        });
    }

    [Test]
    public async Task UpdateProfile_WithSpoofedFields_ChangesOnlyActorProfileAndRecordsJsonAudit()
    {
        var (token, _, _, _, actorId) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var (_, _, _, _, targetId) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var before = await _client.GetFromJsonAsync<UserProfileResponse>($"/api/account/me?userId={targetId}&targetUserId={targetId}", JsonOptions);
        Assert.That(before!.Id, Is.EqualTo(actorId));
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var targetBefore = await db.Users.AsNoTracking().SingleAsync(u => u.Id == targetId);
        var started = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow();
        var response = await _client.PutAsJsonAsync($"/api/account/me?userId={targetId}&targetUserId={targetId}", new
        {
            FullName = "  JSON \"Profile\" Name  ",
            PhoneNumber = (string?)null,
            before.RowVersion,
            UserId = targetId,
            TargetUserId = targetId,
            CreatedBy = targetId,
            Email = "spoofed@example.test",
            Username = "spoofed_username",
            Role = Roles.OrchardOwner,
            OrchardId = Guid.NewGuid(),
            OrchardName = "Spoofed Orchard",
            OrchardAddress = "Spoofed Address",
            MustChangePassword = true
        });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await response.Content.ReadAsStringAsync(), Is.Empty);
        var after = await _client.GetFromJsonAsync<UserProfileResponse>("/api/account/me", JsonOptions);
        var targetAfter = await db.Users.AsNoTracking().SingleAsync(u => u.Id == targetId);
        Assert.Multiple(() =>
        {
            Assert.That(after!.FullName, Is.EqualTo("JSON \"Profile\" Name"));
            Assert.That(after.Email, Is.EqualTo(before.Email));
            Assert.That(after.Username, Is.EqualTo(before.Username));
            Assert.That(after.Role, Is.EqualTo(before.Role));
            Assert.That(after.OrchardId, Is.EqualTo(before.OrchardId));
            Assert.That(after.OrchardName, Is.EqualTo(before.OrchardName));
            Assert.That(after.OrchardAddress, Is.EqualTo(before.OrchardAddress));
            Assert.That(after.MustChangePassword, Is.False);
            Assert.That(targetAfter.FullName, Is.EqualTo(targetBefore.FullName));
            Assert.That(targetAfter.RowVersion, Is.EqualTo(targetBefore.RowVersion));
        });
        var audit = await db.ChangeHistories.AsNoTracking().SingleAsync(h => h.EntityId == actorId);
        using var oldValues = JsonDocument.Parse(audit.OldValues!);
        using var newValues = JsonDocument.Parse(audit.NewValues!);
        Assert.Multiple(() =>
        {
            Assert.That(audit.ChangedBy, Is.EqualTo(actorId));
            Assert.That(audit.ActorType, Is.EqualTo(HQSCare.Domain.Enums.ActorType.User));
            Assert.That(audit.ChangedAt.Offset, Is.EqualTo(TimeSpan.Zero));
            Assert.That(audit.ChangedAt, Is.GreaterThanOrEqualTo(started));
            Assert.That(audit.ChangedFields, Is.EqualTo("FullName,PhoneNumber"));
            Assert.That(oldValues.RootElement.EnumerateObject().Select(p => p.Name), Is.EqualTo(ProfileAuditFields));
            Assert.That(newValues.RootElement.EnumerateObject().Select(p => p.Name), Is.EqualTo(ProfileAuditFields));
            Assert.That(oldValues.RootElement.GetProperty("FullName").GetString(), Is.EqualTo(before.FullName));
            Assert.That(newValues.RootElement.GetProperty("FullName").GetString(), Is.EqualTo(after!.FullName));
            Assert.That(oldValues.RootElement.GetProperty("PhoneNumber").GetString(), Is.EqualTo(before.PhoneNumber));
            Assert.That(newValues.RootElement.GetProperty("PhoneNumber").ValueKind, Is.EqualTo(JsonValueKind.Null));
        });

        // Even an otherwise identical normalized request must not accept a stale token.
        var staleNoOp = await _client.PutAsJsonAsync("/api/account/me", new { after!.FullName, after.PhoneNumber, before.RowVersion });
        Assert.That(staleNoOp.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        var normalizedNoOp = await _client.PutAsJsonAsync("/api/account/me", new { FullName = $"  {after.FullName}  ", PhoneNumber = "  ", after.RowVersion });
        Assert.That(normalizedNoOp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var final = await _client.GetFromJsonAsync<UserProfileResponse>("/api/account/me", JsonOptions);
        Assert.That(final!.RowVersion, Is.EqualTo(after.RowVersion));
        Assert.That(await db.ChangeHistories.CountAsync(h => h.EntityId == actorId), Is.EqualTo(1));
    }

    [Test]
    public async Task UpdateProfile_PhonePrecheck_RejectsAnotherUsersPhoneAndAcceptsTrimmedOwnPhone()
    {
        var unique = Guid.NewGuid().ToString("N")[..10];
        var ownPhone = "09" + Random.Shared.Next(10000000, 99999999).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var otherPhone = "08" + Random.Shared.Next(10000000, 99999999).ToString(System.Globalization.CultureInfo.InvariantCulture);
        const string password = "ProfilePhonePassword123!";
        var actorId = await TestAuthHelpers.SeedUserAsync(_factory, $"phone_{unique}", $"phone_{unique}@example.test", password, fullName: "Phone Actor", role: Roles.OrchardOwner, phoneNumber: ownPhone);
        await TestAuthHelpers.SeedUserAsync(_factory, $"other_{unique}", $"other_{unique}@example.test", password, fullName: "Other Phone Owner", role: Roles.OrchardOwner, phoneNumber: otherPhone);
        var login = await _client.PostAsJsonAsync("/api/auth/login", new { Identifier = $"phone_{unique}", Password = password });
        var auth = await login.Content.ReadFromJsonAsync<AuthResponse>(JsonOptions);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);
        var before = await _client.GetFromJsonAsync<UserProfileResponse>("/api/account/me", JsonOptions);
        var rejected = await _client.PutAsJsonAsync("/api/account/me", new { FullName = "Rejected Duplicate Phone", PhoneNumber = otherPhone, before!.RowVersion });
        Assert.That(rejected.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        using var problem = JsonDocument.Parse(await rejected.Content.ReadAsStringAsync());
        Assert.That(problem.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("User.PhoneNumberAlreadyExists"));
        var accepted = await _client.PutAsJsonAsync("/api/account/me", new { FullName = "  Phone Actor Renamed  ", PhoneNumber = $"  {ownPhone}  ", before.RowVersion });
        Assert.That(accepted.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var after = await _client.GetFromJsonAsync<UserProfileResponse>("/api/account/me", JsonOptions);
        Assert.Multiple(() =>
        {
            Assert.That(after!.PhoneNumber, Is.EqualTo(ownPhone));
            Assert.That(after.FullName, Is.EqualTo("Phone Actor Renamed"));
        });
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var audit = await db.ChangeHistories.AsNoTracking().SingleAsync(h => h.EntityId == actorId);
        Assert.That(audit.ChangedFields, Is.EqualTo("FullName"));
    }

    private sealed class ProfileTestFactory(IInterceptor interceptor) : CustomWebApplicationFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureServices(services =>
                services.AddDbContext<ApplicationDbContext>(options => options.AddInterceptors(interceptor)));
        }
    }

    private sealed class ProfileSaveInterceptor : SaveChangesInterceptor
    {
        public Func<ApplicationDbContext, Task>? BeforeProfileSave { get; set; }
        public bool ProfileSaveObserved { get; private set; }

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            var context = (ApplicationDbContext)eventData.Context!;
            if (BeforeProfileSave is { } callback
                && context.ChangeTracker.Entries<ChangeHistory>().Any(e => e.State == EntityState.Added))
            {
                BeforeProfileSave = null;
                ProfileSaveObserved = true;
                await callback(context);
            }

            return result;
        }
    }

    private sealed class ProfileCommandInterceptor : DbCommandInterceptor
    {
        public List<string> Commands { get; } = [];

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            Commands.Add(command.CommandText);
            return ValueTask.FromResult(result);
        }
    }
}
