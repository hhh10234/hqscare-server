using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
#if !NAME_KEY_DROP
using HQSCare.Application.Common.Helpers;
#endif
using HQSCare.Application.Features.MemberOrchards.Commands.RegisterMemberOrchard;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Repositories;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class RegisterMemberOrchardIntegrationTests
{
    private const string Endpoint = "/api/member-orchards-register";
    private CustomWebApplicationFactory _factory = null!;
    private HttpClient _client = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp() => _factory = new CustomWebApplicationFactory();

    [SetUp]
    public void SetUp() => _client = _factory.CreateClient();

    [TearDown]
    public void TearDown() => _client.Dispose();

    [OneTimeTearDown]
    public void OneTimeTearDown() => _factory.Dispose();

    private async Task<RegisterMemberOrchardCommand> CreateCommandAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var suffix = Guid.NewGuid().ToString("N");
        var owner = User.Create($"reg_{suffix}", $"{suffix}@example.com", "hash", "Selected Owner",
            "09" + Random.Shared.NextInt64(1_000_000_000_000).ToString("D12", System.Globalization.CultureInfo.InvariantCulture), Roles.OrchardOwner);
        db.Users.Add(owner);
        await db.SaveChangesAsync();
        return new RegisterMemberOrchardCommand($" Test Orchard {suffix} ", " Test Address ", 1250.1234m, " ", owner.Id);
    }

    private async Task AuthenticateRepresentativeAsync()
    {
        var token = await _client.GetAdminTokenAsync(_factory);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    [TestCase("provided")]
    [TestCase("omitted")]
    [TestCase("null")]
    public async Task Register_WhenValid_PersistsAssignedOrchardAndActorHistory(string codeInput)
    {
        await AuthenticateRepresentativeAsync();
        var command = await CreateCommandAsync();
        _client.DefaultRequestHeaders.Add("Origin", "http://localhost:4200");

        var obsoleteCode = $"REG_{Guid.NewGuid():N}".ToUpperInvariant();
        using var response = codeInput == "omitted"
            ? await _client.PostAsJsonAsync(Endpoint, command)
            : await _client.PostAsJsonAsync(Endpoint, new
            {
                OrchardCode = codeInput == "null" ? null : obsoleteCode,
                command.OrchardName,
                command.Address,
                command.ApproximateArea,
                command.ContactInformation,
                command.TargetOwnerId
            });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var orchardId = body.RootElement.GetProperty("id").GetGuid();
        Assert.That(response.Headers.Location?.ToString(), Is.EqualTo($"/api/member-orchards/{orchardId}"));
        Assert.That(response.Headers.GetValues("Access-Control-Expose-Headers").Single(), Does.Contain("Location"));
        using var detailResponse = await _client.GetAsync(response.Headers.Location);
        Assert.That(detailResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var detail = JsonDocument.Parse(await detailResponse.Content.ReadAsStringAsync());
        Assert.That(detail.RootElement.GetProperty("id").GetGuid(), Is.EqualTo(orchardId));
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var orchard = await db.MemberOrchards.SingleAsync(o => o.Id == orchardId);
#if !NAME_KEY_DROP
        var orchardCode = db.Entry(orchard).Property<string>("OrchardCode").CurrentValue;
#endif
        var history = await db.ChangeHistories.AsNoTracking()
            .SingleAsync(h => h.EntityType == nameof(MemberOrchard) && h.EntityId == orchardId);
        var representative = await db.Users.AsNoTracking()
            .SingleAsync(u => u.Username == _factory.SeedAdminUsername);

        Assert.Multiple(() =>
        {
            Assert.That(body.RootElement.TryGetProperty("orchardCode", out _), Is.False);
            Assert.That(detail.RootElement.TryGetProperty("orchardCode", out _), Is.False);
            using var snapshot = JsonDocument.Parse(history.NewValues!);
            var orchardSnapshot = snapshot.RootElement.GetProperty("Orchard");
            Assert.That(orchardSnapshot.GetProperty("Id").GetGuid(), Is.EqualTo(orchardId));
            Assert.That(orchardSnapshot.GetProperty("OrchardName").GetString(), Is.EqualTo(command.OrchardName.Trim()));
            Assert.That(snapshot.RootElement.GetProperty("TargetOwnerId").GetGuid(), Is.EqualTo(command.TargetOwnerId));
#if NAME_KEY_DROP
            Assert.That(orchardSnapshot.TryGetProperty("OrchardCode", out _), Is.False);
#else
            Assert.That(orchardCode, Does.Match("^BRIDGED_[0-9A-F]{32}$").And.Not.EqualTo(obsoleteCode));
            Assert.That(orchardSnapshot.GetProperty("OrchardCode").GetString(), Is.EqualTo(orchardCode));
#endif
            Assert.That(orchard.OrchardName, Is.EqualTo(command.OrchardName.Trim()));
            Assert.That(orchard.Address, Is.EqualTo("Test Address"));
            Assert.That(orchard.ApproximateArea, Is.EqualTo(command.ApproximateArea));
            Assert.That(orchard.ContactInformation, Is.Null);
            Assert.That(orchard.OwnerId, Is.EqualTo(command.TargetOwnerId));
            Assert.That(orchard.Boundary, Is.Null);
            Assert.That(orchard.Status, Is.EqualTo(OrchardStatus.Active));
            Assert.That(history.Action, Is.EqualTo("Create"));
            Assert.That(history.ChangedBy, Is.EqualTo(representative.Id));
            Assert.That(history.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(history.ChangedAt.Offset, Is.EqualTo(TimeSpan.Zero));
            Assert.That(body.RootElement.GetProperty("status").GetString(), Is.EqualTo("Active"));
        });
    }

    [Test]
    public async Task Register_WhenOwnerAlreadyAssigned_Returns409WithoutExtraHistory()
    {
        await AuthenticateRepresentativeAsync();
        var command = await CreateCommandAsync();
        using var first = await _client.PostAsJsonAsync(Endpoint, command);
        Assert.That(first.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        using var duplicate = await _client.PostAsJsonAsync(
            Endpoint, command with { OrchardName = $"Other {Guid.NewGuid():N}" });

        Assert.That(duplicate.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        using var problem = JsonDocument.Parse(await duplicate.Content.ReadAsStringAsync());
        Assert.That(problem.RootElement.GetProperty("errorCode").GetString(),
            Is.EqualTo("MemberOrchard.OwnerAlreadyAssigned"));
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var orchard = await db.MemberOrchards.AsNoTracking()
            .SingleAsync(o => o.OwnerId == command.TargetOwnerId);
        Assert.That(await db.ChangeHistories.CountAsync(
            h => h.EntityType == nameof(MemberOrchard) && h.EntityId == orchard.Id), Is.EqualTo(1));
    }

#if NAME_KEY_DROP || NAME_KEY_ENFORCE
    [Test]
    public async Task Register_WhenNormalizedNameMatchesForDifferentOwner_ReturnsConflictWithoutExtraHistory()
    {
        await AuthenticateRepresentativeAsync();
        var original = await CreateCommandAsync();
        var duplicate = (await CreateCommandAsync()) with
        {
            OrchardName = original.OrchardName.Trim().ToUpperInvariant().Replace(" ", "  ", StringComparison.Ordinal)
        };
        using var created = await _client.PostAsJsonAsync(Endpoint, original);
        Assert.That(created.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        using var body = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
        var orchardId = body.RootElement.GetProperty("id").GetGuid();

        using var conflict = await _client.PostAsJsonAsync(Endpoint, duplicate);
        Assert.That(conflict.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        using var problem = JsonDocument.Parse(await conflict.Content.ReadAsStringAsync());
        Assert.That(problem.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("MemberOrchard.NameAlreadyExists"));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var orchards = await db.MemberOrchards.AsNoTracking()
            .Where(o => o.OwnerId == original.TargetOwnerId || o.OwnerId == duplicate.TargetOwnerId).ToListAsync();
        Assert.That(orchards, Has.Count.EqualTo(1));
        Assert.That(orchards.Single().Id, Is.EqualTo(orchardId));
        Assert.That(orchards.Single().OrchardName, Is.EqualTo(original.OrchardName.Trim()));
        var audit = await db.ChangeHistories.AsNoTracking()
            .Where(h => h.EntityType == nameof(MemberOrchard) && h.Action == "Create" && h.NewValues != null
                && (h.NewValues.Contains(original.TargetOwnerId.ToString()) || h.NewValues.Contains(duplicate.TargetOwnerId.ToString())))
            .ToListAsync();
        Assert.That(audit, Has.Count.EqualTo(1));
        Assert.That(audit.Single().EntityId, Is.EqualTo(orchardId));
    }
#else
    [Test]
    public async Task Register_WhenNameDuplicateAndCodeDifferent_CreatesBothOrchards()
    {
        await AuthenticateRepresentativeAsync();
        var original = await CreateCommandAsync();
        using var first = await _client.PostAsJsonAsync(Endpoint, original);
        Assert.That(first.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        using var duplicate = await _client.PostAsJsonAsync(
            Endpoint, (await CreateCommandAsync()) with { OrchardName = original.OrchardName });
        Assert.That(duplicate.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var name = original.OrchardName.Trim();
        var orchards = await db.MemberOrchards.AsNoTracking()
            .Where(o => o.OrchardName == name)
            .Select(o => EF.Property<string>(o, "OrchardCode")).ToListAsync();
        Assert.That(orchards, Has.Count.EqualTo(2));
        Assert.That(orchards.Distinct().Count(), Is.EqualTo(2));
    }
#endif

    [Test]
    public async Task Register_WhenAnonymous_Returns401()
    {
        using var response = await _client.PostAsJsonAsync(Endpoint, await CreateCommandAsync());
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task Register_WhenOrchardOwner_Returns403()
    {
        var user = await _client.RegisterAndLoginUserAsync(_factory);
        _client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", user.Auth.AccessToken);

        using var response = await _client.PostAsJsonAsync(Endpoint, await CreateCommandAsync());

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task Register_WhenRequiredFieldsMissing_ReturnsValidationProblem()
    {
        await AuthenticateRepresentativeAsync();

        using var response = await _client.PostAsJsonAsync(Endpoint, new { });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var codes = problem.RootElement.GetProperty("validationErrors").EnumerateArray()
            .Select(e => e.GetProperty("code").GetString()).ToArray();
        string[] expectedCodes =
        [
            "MemberOrchard.TargetOwnerId.Required",
            "MemberOrchard.OrchardName.Required",
            "MemberOrchard.Address.Required"
        ];
        Assert.That(codes, Is.EquivalentTo(expectedCodes));
    }

    [Test]
    public async Task Register_WhenHistoryInsertFails_RollsBackOrchard()
    {
        using var factory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
                services.Replace(ServiceDescriptor.Scoped<IChangeHistoryRepository, InvalidActorHistoryRepository>())));
        using var client = factory.CreateClient();
        var token = await client.GetAdminTokenAsync(_factory);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var command = await CreateCommandAsync();

        using var response = await client.PostAsJsonAsync(Endpoint, command);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await db.MemberOrchards.AnyAsync(o => o.OwnerId == command.TargetOwnerId), Is.False);
    }

    [Test]
    public async Task Register_WhenSameOwnerRaces_PersistsOnlyOneOrchardAndHistory()
    {
        var gate = new RegistrationGate();
        using var factory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
            {
                var descriptor = services.Single(s => s.ServiceType == typeof(IMemberOrchardRepository));
                services.Replace(ServiceDescriptor.Scoped<IMemberOrchardRepository>(provider =>
                {
                    var inner = (IMemberOrchardRepository)ActivatorUtilities.CreateInstance(
                        provider, descriptor.ImplementationType!);
                    return new GatedOrchardRepository(inner, gate);
                }));
            }));
        using var firstClient = factory.CreateClient();
        using var secondClient = factory.CreateClient();
        var token = await firstClient.GetAdminTokenAsync(_factory);
        firstClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        secondClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var command = await CreateCommandAsync();

        var secondCommand = command with { OrchardName = $"Other {Guid.NewGuid():N}" };
        Task<HttpResponseMessage>[] requests =
        [
            firstClient.PostAsJsonAsync(Endpoint, command),
            secondClient.PostAsJsonAsync(Endpoint, secondCommand)
        ];
        var responses = await Task.WhenAll(requests);
        using var firstResponse = responses[0];
        using var secondResponse = responses[1];

        HttpStatusCode[] expectedStatuses = [HttpStatusCode.Created, HttpStatusCode.Conflict];
        Assert.That(responses.Select(r => r.StatusCode), Is.EquivalentTo(expectedStatuses));
        var conflict = responses.Single(r => r.StatusCode == HttpStatusCode.Conflict);
        using var problem = JsonDocument.Parse(await conflict.Content.ReadAsStringAsync());
        Assert.That(problem.RootElement.GetProperty("errorCode").GetString(),
            Is.EqualTo("Common.UniqueConstraintViolation"));
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var orchard = await db.MemberOrchards.AsNoTracking().SingleAsync(o => o.OwnerId == command.TargetOwnerId);
        Assert.That(await db.MemberOrchards.CountAsync(o => o.OwnerId == orchard.OwnerId), Is.EqualTo(1));
        Assert.That(await db.ChangeHistories.CountAsync(h => h.EntityId == orchard.Id), Is.EqualTo(1));
    }

    [TestCase("missing", HttpStatusCode.NotFound, "User.NotFound")]
    [TestCase("deleted", HttpStatusCode.NotFound, "User.NotFound")]
    [TestCase("wrong-role", HttpStatusCode.NotFound, "User.NotFound")]
    [TestCase("inactive", HttpStatusCode.Conflict, "MemberOrchard.OwnerInactive")]
    [TestCase("assigned", HttpStatusCode.Conflict, "MemberOrchard.OwnerAlreadyAssigned")]
    public async Task Register_WhenTargetIneligible_ReturnsProblemAndDoesNotCreateOrchard(
        string state, HttpStatusCode status, string errorCode)
    {
        await AuthenticateRepresentativeAsync();
        var command = await CreateCommandAsync();
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var owner = await db.Users.SingleAsync(u => u.Id == command.TargetOwnerId);
            switch (state)
            {
                case "missing":
                    command = command with { TargetOwnerId = Guid.NewGuid() };
                    break;
                case "deleted":
                    var actor = await db.Users.SingleAsync(u => u.Username == _factory.SeedAdminUsername);
                    owner.SoftDelete(actor.Id, DateTimeOffset.UnixEpoch);
                    break;
                case "wrong-role":
                    var representative = await db.Users.SingleAsync(u => u.Username == _factory.SeedAdminUsername);
                    command = command with { TargetOwnerId = representative.Id };
                    break;
                case "inactive":
                    owner.Deactivate(DateTimeOffset.UnixEpoch);
                    break;
                case "assigned":
                    var orchard = MemberOrchard.Create($"Old {owner.Id:N}", "Address", ownerId: owner.Id);
                    db.MemberOrchards.Add(orchard);
#if !NAME_KEY_DROP
                    db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = LegacyCatalogCode.Normalize($"OLD_{Guid.NewGuid():N}");
#endif
                    break;
            }
            await db.SaveChangesAsync();
        }
        using var response = await _client.PostAsJsonAsync(Endpoint, command);
        Assert.That(response.StatusCode, Is.EqualTo(status));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(problem.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(errorCode));
        using var checkScope = _factory.Services.CreateScope();
        var checkDb = checkScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var name = command.OrchardName.Trim();
        Assert.That(await checkDb.MemberOrchards.AnyAsync(o => o.OrchardName == name), Is.False);
        Assert.That(await checkDb.ChangeHistories.AnyAsync(h => h.EntityType == nameof(MemberOrchard)
            && h.NewValues != null && h.NewValues.Contains(name)), Is.False);
    }

    private sealed class RegistrationGate
    {
        private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _arrivals;

        public async Task WaitAsync(CancellationToken ct)
        {
            if (Interlocked.Increment(ref _arrivals) == 2)
            {
                _ready.SetResult();
            }

            await _ready.Task.WaitAsync(TimeSpan.FromSeconds(10), ct);
        }
    }

    private sealed class GatedOrchardRepository(
        IMemberOrchardRepository inner,
        RegistrationGate gate) : IMemberOrchardRepository
    {
#if NAME_KEY_DROP
        public Task AddAsync(MemberOrchard orchard, CancellationToken ct) => inner.AddAsync(orchard, ct);
#endif

        public void SetOriginalRowVersion(MemberOrchard orchard, byte[] rowVersion)
            => inner.SetOriginalRowVersion(orchard, rowVersion);

        public Task<MemberOrchard?> GetByPlantIdAsync(Guid plantId, CancellationToken ct = default)
            => inner.GetByPlantIdAsync(plantId, ct);

        public Task<MemberOrchard?> GetByPlantPositionIdAsync(Guid plantPositionId, CancellationToken ct = default)
            => inner.GetByPlantPositionIdAsync(plantPositionId, ct);

        public Task<MemberOrchard?> GetForUpdateAsync(
            Guid id, byte[] originalRowVersion, CancellationToken ct = default)
            => inner.GetForUpdateAsync(id, originalRowVersion, ct);

        public Task<MemberOrchard?> GetByIdAsync(Guid id, CancellationToken ct = default)
            => inner.GetByIdAsync(id, ct);

        public async Task<MemberOrchard?> GetByOwnerIdAsync(Guid ownerId, CancellationToken ct = default)
        {
            var match = await inner.GetByOwnerIdAsync(ownerId, ct);
            await gate.WaitAsync(ct);
            return match;
        }
    }

    private sealed class InvalidActorHistoryRepository(ApplicationDbContext context)
        : IChangeHistoryRepository
    {
        public async Task AddAsync(ChangeHistory history, CancellationToken ct = default)
        {
            var invalidHistory = ChangeHistory.Create(
                history.EntityType, history.EntityId, history.Action,
                history.ChangedFields, history.OldValues, history.NewValues,
                history.Reason, Guid.NewGuid(), history.ActorType, history.ChangedAt);
            await context.ChangeHistories.AddAsync(invalidHistory, ct);
        }

        public async Task AddRangeAsync(IEnumerable<ChangeHistory> histories, CancellationToken ct = default)
        {
            foreach (var history in histories)
            {
                await AddAsync(history, ct);
            }
        }
    }
}
