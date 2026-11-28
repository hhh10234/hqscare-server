using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using HQSCare.Api.Controllers;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.FruitTypes.Commands.CreateFruitType;
using HQSCare.Application.Features.FruitTypes.DTOs;
using HQSCare.Application.Features.Varieties;
using HQSCare.Application.Features.Varieties.Commands.CreateVariety;
using HQSCare.Application.Features.Varieties.DTOs;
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
public class VarietiesIntegrationTests
{
    private const string Route = "/api/varieties";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };
    private CustomWebApplicationFactory _factory = null!;
    private HttpClient _client = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp() => _factory = new CustomWebApplicationFactory();

    [SetUp]
    public async Task SetUp()
    {
        _client = _factory.CreateClient();
        await AuthenticateAsync(_client);
    }

    [TearDown]
    public void TearDown() => _client.Dispose();

    [OneTimeTearDown]
    public void OneTimeTearDown() => _factory.Dispose();

    [Test]
    public async Task CreateByName_WhenValid_ReturnsLegacyLocationAndPersistsLinkAndAudit()
    {
        var parent = await CreateParentAsync();
        var name = $"Variety {Guid.NewGuid():N}";
        using var response = await _client.PostAsJsonAsync($"{Route}/by-name", new
        {
            FruitTypeId = parent.Id,
            Name = $" {name} ",
            Description = " Description "
        });
        var created = await GetAsync(await ReadCreatedAsync(response));
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var history = await db.ChangeHistories.AsNoTracking().SingleAsync(h => h.EntityId == created.Id &&
            h.EntityType == nameof(Variety) && h.Action == "Create");
        using var snapshot = JsonDocument.Parse(history.NewValues!);
        Assert.Multiple(() =>
        {
            Assert.That(created.FruitTypeId, Is.EqualTo(parent.Id));
            Assert.That(created.Name, Is.EqualTo(name));
            Assert.That(created.Description, Is.EqualTo("Description"));
            Assert.That(created.Code, Does.Match("^VARIETY_[0-9A-F]{32}$"));
            Assert.That(snapshot.RootElement.GetProperty("Code").GetString(), Is.EqualTo(created.Code));
        });
    }

    [Test]
    public async Task NameOptions_WhenOwnerSearches_FiltersNameAndParentWithoutExposingCode()
    {
        var parent = await CreateParentAsync();
        var otherParent = await CreateParentAsync();
        var marker = Guid.NewGuid().ToString("N");
        var first = await CreateAsync(NewCommand(parent.Id) with { Name = $"A {marker}" });
        var second = await CreateAsync(NewCommand(parent.Id) with { Name = $"B {marker}" });
        await CreateAsync(NewCommand(parent.Id) with { Code = $"CODE_{marker}", Name = "Code-only match" });
        await CreateAsync(NewCommand(otherParent.Id) with { Name = first.Name });
        using var owner = _factory.CreateClient();
        var account = await owner.RegisterAndLoginUserAsync(_factory);
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", account.Auth.AccessToken);

        for (var page = 1; page <= 2; page++)
        {
            using var response = await owner.GetAsync(
                $"{Route}/name-options?searchTerm={marker}&fruitTypeId={parent.Id}&pageNumber={page}&pageSize=1");
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var item = payload.RootElement.GetProperty("items").EnumerateArray().Single();
            var expected = page == 1 ? first : second;
            Assert.Multiple(() =>
            {
                Assert.That(payload.RootElement.GetProperty("metadata").GetProperty("totalCount").GetInt32(), Is.EqualTo(2));
                Assert.That(item.GetProperty("id").GetGuid(), Is.EqualTo(expected.Id));
                Assert.That(item.GetProperty("fruitTypeId").GetGuid(), Is.EqualTo(parent.Id));
                Assert.That(item.GetProperty("name").GetString(), Is.EqualTo(expected.Name));
                Assert.That(item.GetProperty("rowVersion").GetBytesFromBase64(), Is.EqualTo(expected.RowVersion));
                Assert.That(item.TryGetProperty("code", out _), Is.False);
            });
        }

        using var denied = await owner.PostAsJsonAsync($"{Route}/by-name", new { FruitTypeId = parent.Id, Name = "Forbidden" });
        Assert.That(denied.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task Create_WhenValid_PersistsNormalizedCodeAndActorHistory()
    {
        var parent = await CreateParentAsync();
        var command = NewCommand(parent.Id);
        var created = await CreateAsync(command with
        {
            Code = $" {command.Code.ToLowerInvariant()} ",
            Name = $" {command.Name} ",
            Description = " Description "
        });

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persistedCode = await db.Varieties.AsNoTracking().Where(v => v.Id == created.Id)
            .Select(v => EF.Property<string>(v, "Code")).SingleAsync();
        var history = await db.ChangeHistories.AsNoTracking()
            .SingleAsync(h => h.EntityId == created.Id && h.EntityType == nameof(Variety));
        var actorId = await db.Users.Where(u => u.Username == _factory.SeedAdminUsername)
            .Select(u => u.Id).SingleAsync();
        using var snapshot = JsonDocument.Parse(history.NewValues!);

        Assert.Multiple(() =>
        {
            Assert.That(created.Code, Is.EqualTo(command.Code));
            Assert.That(persistedCode, Is.EqualTo(command.Code));
            Assert.That(created.Name, Is.EqualTo(command.Name));
            Assert.That(created.Description, Is.EqualTo("Description"));
            Assert.That(created.FruitTypeId, Is.EqualTo(parent.Id));
            Assert.That(created.FruitTypeName, Is.EqualTo(parent.Name));
            Assert.That(created.Status, Is.EqualTo(MasterDataStatus.Active));
            Assert.That(history.Action, Is.EqualTo("Create"));
            Assert.That(history.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(history.ChangedBy, Is.EqualTo(actorId));
            Assert.That(snapshot.RootElement.GetProperty("Code").GetString(), Is.EqualTo(command.Code));
            Assert.That(snapshot.RootElement.GetProperty("FruitTypeId").GetGuid(), Is.EqualTo(parent.Id));
        });
    }

    [Test]
    public async Task Create_WhenCodeAndNameAreTaken_CodeConflictWinsWithinParentOnly()
    {
        var parent = await CreateParentAsync();
        var otherParent = await CreateParentAsync();
        var original = await CreateAsync(NewCommand(parent.Id));
        var retired = await SetStatusAsync(original, false);
        var duplicate = new CreateVarietyCommand(parent.Id, $" {original.Code.ToLowerInvariant()} ",
            $" {original.Name} ", null);

        using var codeConflict = await _client.PostAsJsonAsync(Route, duplicate);
        var codeDetail = await AssertProblemAsync(codeConflict, HttpStatusCode.Conflict, "Variety.CodeAlreadyExists");
        Assert.That(codeDetail, Is.EqualTo(CodeConflictDetail(retired)));

        var differentCode = NewCommand(parent.Id).Code;
        using var nameConflict = await _client.PostAsJsonAsync(Route, duplicate with { Code = differentCode });
        var nameDetail = await AssertProblemAsync(nameConflict, HttpStatusCode.Conflict, "Variety.NameAlreadyExists");
        Assert.That(nameDetail, Is.EqualTo(
            $"Variety name '{original.Name}' is already used by variety with code '{original.Code}' in this fruit type. Please enter a different name."));

        var other = await CreateAsync(duplicate with { FruitTypeId = otherParent.Id });
        Assert.Multiple(() =>
        {
            Assert.That(other.FruitTypeId, Is.EqualTo(otherParent.Id));
            Assert.That(other.Code, Is.EqualTo(original.Code));
        });
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await db.Varieties.CountAsync(v => v.FruitTypeId == parent.Id), Is.EqualTo(1));
    }

    [Test]
    public async Task Create_WhenParentDoesNotExist_ReturnsFruitTypeNotFoundWithoutPersistingVariety()
    {
        var command = NewCommand(Guid.NewGuid());
        using var response = await _client.PostAsJsonAsync(Route, command);
        await AssertProblemAsync(response, HttpStatusCode.NotFound, "FruitType.NotFound");

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await db.Varieties.AnyAsync(v => EF.Property<string>(v, "Code") == command.Code), Is.False);
    }

    [Test]
    public async Task Create_WhenHistoryInsertFails_RollsBackVarietyAndAudit()
    {
        var parent = await CreateParentAsync();
        var command = NewCommand(parent.Id);
        using var factory = _factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.Replace(ServiceDescriptor.Scoped<IChangeHistoryRepository, InvalidHistoryRepository>())));
        using var client = factory.CreateClient();
        await AuthenticateAsync(client);

        using var response = await client.PostAsJsonAsync(Route, command);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await db.Varieties.AnyAsync(v => v.FruitTypeId == parent.Id), Is.False);
        Assert.That(await db.ChangeHistories.AnyAsync(h => h.EntityType == nameof(Variety) &&
            h.NewValues != null && h.NewValues.Contains(command.Code)), Is.False);
    }

    [Test]
    public async Task Create_WhenSameCodeRacesWithinParent_CommitsOneVarietyAndAudit()
    {
        var parent = await CreateParentAsync();
        var gate = new CreateGate();
        using var factory = _factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            var descriptor = services.Single(s => s.ServiceType == typeof(IVarietyLegacyCodes));
            services.Replace(ServiceDescriptor.Scoped<IVarietyLegacyCodes>(provider => new GatedLegacyCodes(
                (IVarietyLegacyCodes)ActivatorUtilities.CreateInstance(provider, descriptor.ImplementationType!), gate)));
        }));
        using var client = factory.CreateClient();
        await AuthenticateAsync(client);
        var command = NewCommand(parent.Id);
        var competing = NewCommand(parent.Id) with { Code = command.Code.ToLowerInvariant() };

        var responses = await Task.WhenAll(client.PostAsJsonAsync(Route, command), client.PostAsJsonAsync(Route, competing));
        using var first = responses[0];
        using var second = responses[1];
        HttpStatusCode[] expected = [HttpStatusCode.Created, HttpStatusCode.Conflict];
        Assert.That(responses.Select(r => r.StatusCode), Is.EquivalentTo(expected));
        var winner = await ReadCreatedAsync(responses.Single(r => r.StatusCode == HttpStatusCode.Created));
        var detail = await AssertProblemAsync(responses.Single(r => r.StatusCode == HttpStatusCode.Conflict),
            HttpStatusCode.Conflict, "Variety.CodeAlreadyExists");

        var persisted = await GetAsync(winner);
        Assert.That(persisted.Code, Is.EqualTo(command.Code));
        Assert.That(detail, Is.EqualTo(CodeConflictDetail(persisted)));
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await db.Varieties.CountAsync(v => v.FruitTypeId == parent.Id), Is.EqualTo(1));
        var auditIds = await db.ChangeHistories.AsNoTracking().Where(h => h.EntityType == nameof(Variety) &&
            h.Action == "Create" && h.NewValues != null && h.NewValues.Contains(command.Code))
            .Select(h => h.EntityId).ToListAsync();
        Assert.That(auditIds, Is.EqualTo(new[] { winner }));
    }

    [Test]
    public async Task Update_WhenRenamed_PreservesPersistedCodeAndLegacyAuditShape()
    {
        var parent = await CreateParentAsync();
        var original = await CreateAsync(NewCommand(parent.Id) with { Description = "Original description" });
        var name = $"Renamed {Guid.NewGuid():N}";
        using var updated = await _client.PutAsJsonAsync($"{Route}/{original.Id}",
            new UpdateVarietyRequest($" {name} ", " ", original.RowVersion));
        Assert.That(updated.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await updated.Content.ReadAsStringAsync(), Is.Empty);
        using var stale = await _client.PutAsJsonAsync($"{Route}/{original.Id}",
            new UpdateVarietyRequest(original.Name, original.Description, original.RowVersion));
        await AssertProblemAsync(stale, HttpStatusCode.Conflict, "Common.ConcurrencyConflict");

        var current = await GetAsync(original.Id);
        await AssertPersistedCodeAndStatusAsync(current.Id, original.Code, MasterDataStatus.Active);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var history = await db.ChangeHistories.AsNoTracking().SingleAsync(h => h.EntityId == current.Id &&
            h.EntityType == nameof(Variety) && h.Action == "Update");
        using var before = JsonDocument.Parse(history.OldValues!);
        using var after = JsonDocument.Parse(history.NewValues!);

        Assert.Multiple(() =>
        {
            Assert.That(current.Name, Is.EqualTo(name));
            Assert.That(current.Description, Is.Null);
            Assert.That(current.Code, Is.EqualTo(original.Code));
            Assert.That(current.FruitTypeId, Is.EqualTo(parent.Id));
            Assert.That(current.RowVersion, Is.Not.EqualTo(original.RowVersion));
            Assert.That(history.ChangedFields, Is.EqualTo("Name,Description"));
            Assert.That(before.RootElement.GetProperty("Name").GetString(), Is.EqualTo(original.Name));
            Assert.That(after.RootElement.GetProperty("Name").GetString(), Is.EqualTo(name));
            Assert.That(before.RootElement.TryGetProperty("Code", out _), Is.False);
            Assert.That(after.RootElement.TryGetProperty("Code", out _), Is.False);
        });
    }

    [Test]
    public async Task Status_WhenRetiredAndReactivated_PreservesPersistedCodeAndRecordsTransitions()
    {
        var parent = await CreateParentAsync();
        var original = await CreateAsync(NewCommand(parent.Id));
        var retired = await SetStatusAsync(original, false);
        Assert.Multiple(() =>
        {
            Assert.That(retired.Status, Is.EqualTo(MasterDataStatus.Inactive));
            Assert.That(retired.Code, Is.EqualTo(original.Code));
            Assert.That(retired.RowVersion, Is.Not.EqualTo(original.RowVersion));
        });
        await AssertPersistedCodeAndStatusAsync(retired.Id, original.Code, MasterDataStatus.Inactive);
        using var repeated = await _client.PutAsJsonAsync($"{Route}/{retired.Id}/status",
            new UpdateVarietyStatusRequest(false, retired.RowVersion));
        await AssertProblemAsync(repeated, HttpStatusCode.Conflict, "Variety.AlreadyInactive");

        var active = await SetStatusAsync(retired, true);
        Assert.Multiple(() =>
        {
            Assert.That(active.Status, Is.EqualTo(MasterDataStatus.Active));
            Assert.That(active.Code, Is.EqualTo(original.Code));
            Assert.That(active.RowVersion, Is.Not.EqualTo(retired.RowVersion));
        });
        await AssertPersistedCodeAndStatusAsync(active.Id, original.Code, MasterDataStatus.Active);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var changes = await db.ChangeHistories.AsNoTracking().Where(h => h.EntityId == active.Id &&
            h.EntityType == nameof(Variety) && h.Action == "StatusChange").ToListAsync();
        var transitions = changes.Select(h => (ReadAuditStatus(h.OldValues!), ReadAuditStatus(h.NewValues!))).ToArray();
        (string Before, string After)[] expected = [("Active", "Inactive"), ("Inactive", "Active")];
        Assert.That(transitions, Is.EquivalentTo(expected));
    }

    [Test]
    public async Task List_WhenSearchingLegacyCode_FiltersParentAndStatusAndSortsByName()
    {
        var parent = await CreateParentAsync();
        var otherParent = await CreateParentAsync();
        var marker = Guid.NewGuid().ToString("N").ToUpperInvariant();
        var second = await CreateAsync(new CreateVarietyCommand(parent.Id, $"A_{marker}", "Beta", null));
        var first = await CreateAsync(new CreateVarietyCommand(parent.Id, $"Z_{marker}", "Alpha", null));
        var retired = await CreateAsync(new CreateVarietyCommand(parent.Id, $"R_{marker}", "Retired", null));
        await SetStatusAsync(retired, false);
        await CreateAsync(new CreateVarietyCommand(otherParent.Id, first.Code, "Other parent", null));
        await CreateAsync(NewCommand(parent.Id));

        using var response = await _client.GetAsync(
            $"{Route}?searchTerm={marker}&status=Active&fruitTypeId={parent.Id}&pageNumber=1&pageSize=2");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var page = await response.Content.ReadFromJsonAsync<PaginatedList<VarietyDto>>(JsonOptions);
        Assert.That(page, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(page!.Metadata.TotalCount, Is.EqualTo(2));
            Assert.That(page.Items.Select(v => (v.Id, v.Code)),
                Is.EqualTo(new[] { (first.Id, first.Code), (second.Id, second.Code) }));
        });
    }

    private static CreateVarietyCommand NewCommand(Guid parentId) =>
        new(parentId, $"V_{Guid.NewGuid():N}".ToUpperInvariant(), $"Variety {Guid.NewGuid():N}", null);

    private async Task<(Guid Id, string Name)> CreateParentAsync()
    {
        var command = new CreateFruitTypeCommand($"FT_{Guid.NewGuid():N}", $"Fruit {Guid.NewGuid():N}", null);
        using var response = await _client.PostAsJsonAsync("/api/fruit-types", command);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var created = await response.Content.ReadFromJsonAsync<CreateFruitTypeResponseDto>();
        Assert.That(created, Is.Not.Null);
        return (created!.Id, command.Name);
    }

    private async Task<VarietyDto> CreateAsync(CreateVarietyCommand command)
    {
        using var response = await _client.PostAsJsonAsync(Route, command);
        return await GetAsync(await ReadCreatedAsync(response));
    }

    private static async Task<Guid> ReadCreatedAsync(HttpResponseMessage response)
    {
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var created = await response.Content.ReadFromJsonAsync<CreateVarietyResponseDto>();
        Assert.That(created, Is.Not.Null);
        Assert.That(response.Headers.Location?.ToString(), Is.EqualTo($"{Route}/{created!.Id}"));
        return created.Id;
    }

    private async Task<VarietyDto> GetAsync(Guid id)
    {
        using var response = await _client.GetAsync($"{Route}/{id}");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var detail = await response.Content.ReadFromJsonAsync<VarietyDto>(JsonOptions);
        Assert.That(detail, Is.Not.Null);
        Assert.That(detail!.RowVersion, Has.Length.EqualTo(8));
        return detail;
    }

    private async Task<VarietyDto> SetStatusAsync(VarietyDto original, bool active)
    {
        using var response = await _client.PutAsJsonAsync($"{Route}/{original.Id}/status",
            new UpdateVarietyStatusRequest(active, original.RowVersion));
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await response.Content.ReadAsStringAsync(), Is.Empty);
        return await GetAsync(original.Id);
    }

    private async Task AssertPersistedCodeAndStatusAsync(Guid id, string code, MasterDataStatus status)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persisted = await db.Varieties.AsNoTracking().Where(v => v.Id == id)
            .Select(v => new { Code = EF.Property<string>(v, "Code"), v.Status }).SingleAsync();
        Assert.Multiple(() =>
        {
            Assert.That(persisted.Code, Is.EqualTo(code));
            Assert.That(persisted.Status, Is.EqualTo(status));
        });
    }

    private async Task AuthenticateAsync(HttpClient client)
    {
        var token = await client.GetAdminTokenAsync(_factory);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    private static async Task<string> AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.That(response.StatusCode, Is.EqualTo(status));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(body.RootElement.GetProperty("status").GetInt32(), Is.EqualTo((int)status));
        Assert.That(body.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(code));
        Assert.That(body.RootElement.GetProperty("traceId").GetString(), Is.Not.Empty);
        return body.RootElement.GetProperty("detail").GetString()!;
    }

    private static string CodeConflictDetail(VarietyDto existing) =>
        $"Variety code '{existing.Code}' is already used by variety '{existing.Name}' in this fruit type. Please enter a different code.";

    private static string ReadAuditStatus(string snapshot)
    {
        using var document = JsonDocument.Parse(snapshot);
        return document.RootElement.GetProperty("Status").GetString()!;
    }

    private sealed class CreateGate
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

    private sealed class GatedLegacyCodes(IVarietyLegacyCodes inner, CreateGate gate) : IVarietyLegacyCodes
    {
        public Task<string?> FindNameByCodeAsync(Guid fruitTypeId, string code, CancellationToken ct) =>
            inner.FindNameByCodeAsync(fruitTypeId, code, ct);

        public Task<VarietyNameMatch?> FindByNameAsync(Guid fruitTypeId, string name, Guid? excludedId, CancellationToken ct) =>
            inner.FindByNameAsync(fruitTypeId, name, excludedId, ct);

        public async Task AddAsync(Variety variety, string code, bool discloseCodeOnConflict, CancellationToken ct)
        {
            await gate.WaitAsync(ct);
            await inner.AddAsync(variety, code, discloseCodeOnConflict, ct);
        }
    }

    private sealed class InvalidHistoryRepository(ApplicationDbContext context) : IChangeHistoryRepository
    {
        public async Task AddAsync(ChangeHistory history, CancellationToken ct = default)
        {
            var invalid = ChangeHistory.Create(history.EntityType, history.EntityId, history.Action, history.ChangedFields,
                history.OldValues, history.NewValues, history.Reason, Guid.NewGuid(), history.ActorType, history.ChangedAt);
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
