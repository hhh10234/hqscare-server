using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using HQSCare.Api.Controllers;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Features.MemberOrchards.DTOs;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Repositories;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class MemberOrchardUpdateIntegrationTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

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

    private async Task AuthenticateAsync()
    {
        var token = await _client.GetAdminTokenAsync(_factory);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    private async Task<MemberOrchard> SeedAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var orchardLegacyCode = $"UPDATE_{Guid.NewGuid():N}".Trim().ToUpperInvariant();
        var orchard = MemberOrchard.Create("Original", "Address", 100m, "Contact");
        db.MemberOrchards.Add(orchard);
        db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = orchardLegacyCode;
        await db.SaveChangesAsync();
        return orchard;
    }

    private async Task<MemberOrchardDetailDto> GetDetailAsync(Guid id)
    {
        using var response = await _client.GetAsync($"/api/member-orchards/{id}");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var detail = await response.Content.ReadFromJsonAsync<MemberOrchardDetailDto>(JsonOptions);
        Assert.That(detail, Is.Not.Null);
        Assert.That(detail!.RowVersion, Has.Length.EqualTo(8));
        return detail;
    }

    [Test]
    public async Task Information_WhenValid_PersistsUpdateAndHistoryWithFreshVersion()
    {
        await AuthenticateAsync();
        var orchard = await SeedAsync();
        var original = await GetDetailAsync(orchard.Id);
        var updatedName = $"Updated {orchard.Id:N}";
        var request = new UpdateMemberOrchardInformationRequest(
            $" {updatedName} ", " Updated Address ", 250.1234m, " ", original.RowVersion);

        using var response = await _client.PutAsJsonAsync($"/api/member-orchards/{orchard.Id}", request);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await response.Content.ReadAsStringAsync(), Is.Empty);
        var updated = await GetDetailAsync(orchard.Id);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persistedCode = await db.MemberOrchards.AsNoTracking()
            .Where(o => o.Id == orchard.Id)
            .Select(o => EF.Property<string>(o, "OrchardCode"))
            .SingleAsync();
        var history = await db.ChangeHistories.AsNoTracking()
            .SingleAsync(h => h.EntityId == orchard.Id && h.Action == "Update");
        var actor = await db.Users.AsNoTracking()
            .SingleAsync(u => u.Username == _factory.SeedAdminUsername);
        Assert.Multiple(() =>
        {
            Assert.That(updated.OrchardName, Is.EqualTo(updatedName));
            Assert.That(updated.Address, Is.EqualTo("Updated Address"));
            Assert.That(updated.ApproximateArea, Is.EqualTo(250.1234m));
            Assert.That(updated.ContactInformation, Is.Null);
            Assert.That(updated.OrchardCode, Is.EqualTo(original.OrchardCode));
            Assert.That(persistedCode, Is.EqualTo(original.OrchardCode));
            Assert.That(updated.Status, Is.EqualTo(original.Status));
            Assert.That(updated.RowVersion, Is.Not.EqualTo(original.RowVersion));
            Assert.That(history.ChangedBy, Is.EqualTo(actor.Id));
            Assert.That(history.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(history.ChangedAt.Offset, Is.EqualTo(TimeSpan.Zero));
        });
        using var before = JsonDocument.Parse(history.OldValues!);
        using var after = JsonDocument.Parse(history.NewValues!);
        Assert.That(before.RootElement.GetProperty("OrchardName").GetString(), Is.EqualTo("Original"));
        Assert.That(after.RootElement.GetProperty("OrchardName").GetString(), Is.EqualTo(updatedName));
    }

    [TestCase("boundaryPolygon", "null")]
    [TestCase("boundaryPolygon", "{}")]
    [TestCase("BoundaryPolygon", "[]")]
    [TestCase("BOUNDARYPOLYGON", "true")]
    public async Task Information_WhenBoundaryPropertyIsPresent_Returns403WithoutChanges(
        string propertyName, string boundaryJson)
    {
        await AuthenticateAsync();
        var orchard = await SeedAsync();
        var original = await GetDetailAsync(orchard.Id);
        Dictionary<string, object?> request = new()
        {
            ["orchardName"] = "Forbidden update",
            ["address"] = "New address",
            ["approximateArea"] = 200m,
            ["contactInformation"] = "New contact",
            ["rowVersion"] = original.RowVersion,
            [propertyName] = JsonSerializer.Deserialize<JsonElement>(boundaryJson)
        };

        using var response = await _client.PutAsJsonAsync($"/api/member-orchards/{orchard.Id}", request);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(problem.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Orchard.BoundaryModificationForbidden"));
        Assert.That(problem.RootElement.GetProperty("traceId").GetString(), Is.Not.Empty);
        var unchanged = await GetDetailAsync(orchard.Id);
        Assert.Multiple(() =>
        {
            Assert.That(unchanged.OrchardName, Is.EqualTo(original.OrchardName));
            Assert.That(unchanged.Address, Is.EqualTo(original.Address));
            Assert.That(unchanged.ApproximateArea, Is.EqualTo(original.ApproximateArea));
            Assert.That(unchanged.ContactInformation, Is.EqualTo(original.ContactInformation));
            Assert.That(unchanged.RowVersion, Is.EqualTo(original.RowVersion));
        });
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await db.ChangeHistories.CountAsync(h => h.EntityId == orchard.Id), Is.Zero);
        Assert.That((await db.MemberOrchards.AsNoTracking().SingleAsync(o => o.Id == orchard.Id)).Boundary, Is.Null);
    }

    [Test]
    public async Task Status_WhenToggled_RequiresDeactivationReasonAndRecordsBothTransitions()
    {
        await AuthenticateAsync();
        var orchard = await SeedAsync();
        var original = await GetDetailAsync(orchard.Id);

        using var deactivated = await _client.PutAsJsonAsync(
            $"/api/member-orchards/{orchard.Id}/status",
            new UpdateMemberOrchardStatusRequest(false, original.RowVersion, " Maintenance "));

        Assert.That(deactivated.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var inactive = await GetDetailAsync(orchard.Id);
        Assert.Multiple(() =>
        {
            Assert.That(inactive.Status, Is.EqualTo(OrchardStatus.Inactive));
            Assert.That(inactive.OrchardCode, Is.EqualTo(original.OrchardCode));
        });
        using var activated = await _client.PutAsJsonAsync(
            $"/api/member-orchards/{orchard.Id}/status",
            new UpdateMemberOrchardStatusRequest(true, inactive.RowVersion));
        Assert.That(activated.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var active = await GetDetailAsync(orchard.Id);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persisted = await db.MemberOrchards.AsNoTracking()
            .Where(o => o.Id == orchard.Id)
            .Select(o => new { o.Status, OrchardCode = EF.Property<string>(o, "OrchardCode") })
            .SingleAsync();
        Assert.Multiple(() =>
        {
            Assert.That(active.Status, Is.EqualTo(OrchardStatus.Active));
            Assert.That(active.OrchardCode, Is.EqualTo(original.OrchardCode));
            Assert.That(persisted.Status, Is.EqualTo(OrchardStatus.Active));
            Assert.That(persisted.OrchardCode, Is.EqualTo(original.OrchardCode));
        });
        var history = await db.ChangeHistories.AsNoTracking()
            .Where(h => h.EntityId == orchard.Id).ToListAsync();
        Assert.That(history, Has.Count.EqualTo(2));
        Assert.That(history.All(h => h.Action == "StatusChange"), Is.True);
        Assert.That(history.Count(h => h.Reason == "Maintenance"), Is.EqualTo(1));
        Assert.That(history.Count(h => h.Reason == null), Is.EqualTo(1));
    }

    [Test]
    public async Task Status_WhenRequestedStateAlreadySet_Returns409WithoutHistory()
    {
        await AuthenticateAsync();
        var orchard = await SeedAsync();
        var detail = await GetDetailAsync(orchard.Id);

        using var response = await _client.PutAsJsonAsync(
            $"/api/member-orchards/{orchard.Id}/status",
            new UpdateMemberOrchardStatusRequest(true, detail.RowVersion));

        await AssertProblemAsync(response, HttpStatusCode.Conflict, "MemberOrchard.AlreadyActive");
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await db.ChangeHistories.AnyAsync(h => h.EntityId == orchard.Id), Is.False);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public async Task Status_WhenDeactivatingWithoutReason_Returns400WithoutChanges(string? reason)
    {
        await AuthenticateAsync();
        var orchard = await SeedAsync();
        var original = await GetDetailAsync(orchard.Id);

        using var response = await _client.PutAsJsonAsync(
            $"/api/member-orchards/{orchard.Id}/status",
            new UpdateMemberOrchardStatusRequest(false, original.RowVersion, reason));

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "Common.ValidationFailed");
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var errors = problem.RootElement.GetProperty("validationErrors").EnumerateArray();
        Assert.That(errors.Any(error => error.GetProperty("field").GetString() == "reason" &&
            error.GetProperty("code").GetString() == "MemberOrchard.Reason.Required"), Is.True);
        var unchanged = await GetDetailAsync(orchard.Id);
        Assert.That(unchanged.Status, Is.EqualTo(original.Status));
        Assert.That(unchanged.RowVersion, Is.EqualTo(original.RowVersion));
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await db.ChangeHistories.AnyAsync(h => h.EntityId == orchard.Id), Is.False);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Status_WhenReasonTooLong_Returns400WithoutChanges(bool active)
    {
        await AuthenticateAsync();
        var orchard = await SeedAsync();
        var original = await GetDetailAsync(orchard.Id);

        using var response = await _client.PutAsJsonAsync(
            $"/api/member-orchards/{orchard.Id}/status",
            new UpdateMemberOrchardStatusRequest(active, original.RowVersion, new string('R', 501)));

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "Common.ValidationFailed");
        Assert.That((await GetDetailAsync(orchard.Id)).RowVersion, Is.EqualTo(original.RowVersion));
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await db.ChangeHistories.AnyAsync(h => h.EntityId == orchard.Id), Is.False);
    }

    [Test]
    public async Task Information_WhenNameUsedByAnotherOrchard_UpdatesAndRecordsHistory()
    {
        await AuthenticateAsync();
        var first = await SeedAsync();
        var second = await SeedAsync();
        var sharedName = $"Shared {first.Id:N}";
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var stored = await db.MemberOrchards.SingleAsync(o => o.Id == first.Id);
            stored.UpdateDetails(sharedName, stored.Address, stored.ApproximateArea, stored.ContactInformation);
            await db.SaveChangesAsync();
        }
        var detail = await GetDetailAsync(second.Id);

        using var response = await _client.PutAsJsonAsync($"/api/member-orchards/{second.Id}",
            new UpdateMemberOrchardInformationRequest(
                sharedName, detail.Address, detail.ApproximateArea, detail.ContactInformation, detail.RowVersion));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That((await GetDetailAsync(second.Id)).OrchardName, Is.EqualTo(sharedName));
        using var verificationScope = _factory.Services.CreateScope();
        var verificationDb = verificationScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await verificationDb.MemberOrchards.CountAsync(o => o.OrchardName == sharedName), Is.EqualTo(2));
        Assert.That(await verificationDb.ChangeHistories.CountAsync(h => h.EntityId == second.Id), Is.EqualTo(1));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Updates_WhenVersionStale_Return409WithoutExtraHistory(bool status)
    {
        await AuthenticateAsync();
        var orchard = await SeedAsync();
        var original = await GetDetailAsync(orchard.Id);
        var winnerName = $"Winner {orchard.Id:N}";
        using var first = await _client.PutAsJsonAsync(
            $"/api/member-orchards/{orchard.Id}",
            new UpdateMemberOrchardInformationRequest(winnerName, "Address", 100m, "Contact", original.RowVersion));
        Assert.That(first.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var stale = status
            ? await _client.PutAsJsonAsync($"/api/member-orchards/{orchard.Id}/status",
                new UpdateMemberOrchardStatusRequest(false, original.RowVersion, " Maintenance "))
            : await _client.PutAsJsonAsync($"/api/member-orchards/{orchard.Id}",
                new UpdateMemberOrchardInformationRequest("Loser", "Address", 100m, null, original.RowVersion));

        await AssertProblemAsync(stale, HttpStatusCode.Conflict, "Common.ConcurrencyConflict");
        var detail = await GetDetailAsync(orchard.Id);
        Assert.That(detail.OrchardName, Is.EqualTo(winnerName));
        Assert.That(detail.Status, Is.EqualTo(OrchardStatus.Active));
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await db.ChangeHistories.CountAsync(h => h.EntityId == orchard.Id), Is.EqualTo(1));
    }

    [Test]
    public async Task Status_WhenIsActiveOmitted_Returns400AndPreservesStatus()
    {
        await AuthenticateAsync();
        var orchard = await SeedAsync();
        var detail = await GetDetailAsync(orchard.Id);

        using var response = await _client.PutAsJsonAsync(
            $"/api/member-orchards/{orchard.Id}/status", new { detail.RowVersion });

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "Common.ValidationFailed");
        Assert.That((await GetDetailAsync(orchard.Id)).Status, Is.EqualTo(OrchardStatus.Active));
    }

    [Test]
    public async Task Endpoints_WhenMissingOrchard_Return404()
    {
        await AuthenticateAsync();
        var id = Guid.NewGuid();
        using var get = await _client.GetAsync($"/api/member-orchards/{id}");
        using var information = await _client.PutAsJsonAsync($"/api/member-orchards/{id}",
            new UpdateMemberOrchardInformationRequest("Name", "Address", null, null, new byte[8]));
        using var status = await _client.PutAsJsonAsync($"/api/member-orchards/{id}/status",
            new UpdateMemberOrchardStatusRequest(false, new byte[8], "Maintenance"));

        await AssertProblemAsync(get, HttpStatusCode.NotFound, "MemberOrchard.NotFound");
        await AssertProblemAsync(information, HttpStatusCode.NotFound, "MemberOrchard.NotFound");
        await AssertProblemAsync(status, HttpStatusCode.NotFound, "MemberOrchard.NotFound");
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Endpoints_WhenAnonymousOrOrchardOwner_RejectAccess(bool authenticated)
    {
        if (authenticated)
        {
            var user = await _client.RegisterAndLoginUserAsync(_factory);
            _client.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", user.Auth.AccessToken);
        }
        var id = Guid.NewGuid();
        using var get = await _client.GetAsync($"/api/member-orchards/{id}");
        using var information = await _client.PutAsJsonAsync($"/api/member-orchards/{id}",
            new UpdateMemberOrchardInformationRequest("Name", "Address", null, null, new byte[8]));
        using var status = await _client.PutAsJsonAsync($"/api/member-orchards/{id}/status",
            new UpdateMemberOrchardStatusRequest(false, new byte[8], "Maintenance"));

        var expectedStatus = authenticated ? HttpStatusCode.Forbidden : HttpStatusCode.Unauthorized;
        Assert.Multiple(() =>
        {
            Assert.That(get.StatusCode, Is.EqualTo(expectedStatus));
            Assert.That(information.StatusCode, Is.EqualTo(expectedStatus));
            Assert.That(status.StatusCode, Is.EqualTo(expectedStatus));
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Updates_WhenHistoryInsertFails_RollBackEntity(bool status)
    {
        await AuthenticateAsync();
        var orchard = await SeedAsync();
        var original = await GetDetailAsync(orchard.Id);
        using var factory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
                services.Replace(ServiceDescriptor.Scoped<IChangeHistoryRepository, InvalidActorHistoryRepository>())));
        using var client = factory.CreateClient();
        var token = await client.GetAdminTokenAsync(_factory);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var response = status
            ? await client.PutAsJsonAsync($"/api/member-orchards/{orchard.Id}/status",
                new UpdateMemberOrchardStatusRequest(false, original.RowVersion, " Maintenance "))
            : await client.PutAsJsonAsync($"/api/member-orchards/{orchard.Id}",
                new UpdateMemberOrchardInformationRequest("Should Roll Back", "Address", 100m, null, original.RowVersion));

        await AssertProblemAsync(response, HttpStatusCode.InternalServerError, "Common.UnexpectedError");
        var unchanged = await GetDetailAsync(orchard.Id);
        Assert.That(unchanged.OrchardName, Is.EqualTo(original.OrchardName));
        Assert.That(unchanged.Status, Is.EqualTo(original.Status));
        Assert.That(unchanged.RowVersion, Is.EqualTo(original.RowVersion));
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await db.ChangeHistories.AnyAsync(h => h.EntityId == orchard.Id), Is.False);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Updates_WhenConcurrent_OnlyOneCommitsWithOneHistory(bool status)
    {
        await AuthenticateAsync();
        var orchard = await SeedAsync();
        var original = await GetDetailAsync(orchard.Id);
        var gate = new UpdateGate();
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
        using var first = factory.CreateClient();
        using var second = factory.CreateClient();
        var token = await first.GetAdminTokenAsync(_factory);
        first.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        second.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var route = $"/api/member-orchards/{orchard.Id}" + (status ? "/status" : string.Empty);
        Task<HttpResponseMessage>[] requests = status
            ? [
                first.PutAsJsonAsync(route, new UpdateMemberOrchardStatusRequest(false, original.RowVersion, " Maintenance ")),
                second.PutAsJsonAsync(route, new UpdateMemberOrchardStatusRequest(false, original.RowVersion, " Maintenance "))
              ]
            : [
                first.PutAsJsonAsync(route,
                    new UpdateMemberOrchardInformationRequest($"First {orchard.Id:N}", "Address", 100m, null, original.RowVersion)),
                second.PutAsJsonAsync(route,
                    new UpdateMemberOrchardInformationRequest($"Second {orchard.Id:N}", "Address", 100m, null, original.RowVersion))
              ];

        var responses = await Task.WhenAll(requests);
        using var firstResponse = responses[0];
        using var secondResponse = responses[1];

        HttpStatusCode[] expectedStatuses = [HttpStatusCode.OK, HttpStatusCode.Conflict];
        Assert.That(responses.Select(r => r.StatusCode), Is.EquivalentTo(expectedStatuses));
        await AssertProblemAsync(responses.Single(r => r.StatusCode == HttpStatusCode.Conflict),
            HttpStatusCode.Conflict, "Common.ConcurrencyConflict");
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await db.ChangeHistories.CountAsync(h => h.EntityId == orchard.Id), Is.EqualTo(1));
        var current = await GetDetailAsync(orchard.Id);
        Assert.That(current.RowVersion, Is.Not.EqualTo(original.RowVersion));
        if (status)
        {
            Assert.That(current.Status, Is.EqualTo(OrchardStatus.Inactive));
        }
    }

    private sealed class UpdateGate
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
        IMemberOrchardRepository inner, UpdateGate gate) : IMemberOrchardRepository
    {
        public void SetOriginalRowVersion(MemberOrchard orchard, byte[] rowVersion)
            => inner.SetOriginalRowVersion(orchard, rowVersion);

        public Task<MemberOrchard?> GetByPlantIdAsync(Guid plantId, CancellationToken ct = default)
            => inner.GetByPlantIdAsync(plantId, ct);

        public Task<MemberOrchard?> GetByPlantPositionIdAsync(Guid plantPositionId, CancellationToken ct = default)
            => inner.GetByPlantPositionIdAsync(plantPositionId, ct);

        public Task<MemberOrchard?> GetByOwnerIdAsync(Guid ownerId, CancellationToken ct = default)
            => inner.GetByOwnerIdAsync(ownerId, ct);

        public async Task<MemberOrchard?> GetForUpdateAsync(
            Guid id, byte[] originalRowVersion, CancellationToken ct = default)
        {
            var orchard = await inner.GetForUpdateAsync(id, originalRowVersion, ct);
            await gate.WaitAsync(ct);
            return orchard;
        }

        public Task<MemberOrchard?> GetByIdAsync(Guid id, CancellationToken ct = default)
            => inner.GetByIdAsync(id, ct);
    }

    private static async Task AssertProblemAsync(
        HttpResponseMessage response, HttpStatusCode status, string errorCode)
    {
        Assert.That(response.StatusCode, Is.EqualTo(status));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(body.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(errorCode));
    }

    private sealed class InvalidActorHistoryRepository(ApplicationDbContext context) : IChangeHistoryRepository
    {
        public async Task AddAsync(ChangeHistory history, CancellationToken ct = default)
        {
            var invalid = ChangeHistory.Create(
                history.EntityType, history.EntityId, history.Action, history.ChangedFields,
                history.OldValues, history.NewValues, history.Reason, Guid.NewGuid(),
                history.ActorType, history.ChangedAt);
            await context.ChangeHistories.AddAsync(invalid, ct);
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
