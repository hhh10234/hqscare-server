using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.FruitTypes.Commands.CreateFruitType;
using HQSCare.Application.Features.FruitTypes.Contracts;
#if !NAME_KEY_DROP
using HQSCare.Application.Features.Varieties;
#endif
using HQSCare.Application.Features.Varieties.Commands.CreateVariety;
using HQSCare.Application.Features.Varieties.Contracts;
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
#if !NAME_KEY_DROP
        var persistedCode = await ReadLegacyCodeAsync(created.Id);
#endif
        using var snapshot = JsonDocument.Parse(history.NewValues!);
        Assert.Multiple(() =>
        {
            Assert.That(created.FruitTypeId, Is.EqualTo(parent.Id));
            Assert.That(created.Name, Is.EqualTo(name));
            Assert.That(created.Description, Is.EqualTo("Description"));
#if NAME_KEY_DROP
            Assert.That(snapshot.RootElement.TryGetProperty("Code", out _), Is.False);
            Assert.That(snapshot.RootElement.GetProperty("FruitTypeId").GetGuid(), Is.EqualTo(parent.Id));
            Assert.That(snapshot.RootElement.GetProperty("Name").GetString(), Is.EqualTo(name));
#else
            Assert.That(persistedCode, Does.Match("^VARIETY_[0-9A-F]{32}$"));
            Assert.That(snapshot.RootElement.GetProperty("Code").GetString(), Is.EqualTo(persistedCode));
#endif
        });
    }

    [Test]
    public async Task NameOptions_WhenOwnerSearches_FiltersNameAndParentWithoutExposingCode()
    {
        var parent = await CreateParentAsync();
        var otherParent = await CreateParentAsync();
#if NAME_KEY_DROP
        var marker = Guid.NewGuid().ToString("N");
        await CreateAsync(NewCommand(parent.Id) with { Description = marker });
#else
        var codeOnly = await CreateAsync(NewCommand(parent.Id));
        var marker = (await ReadLegacyCodeAsync(codeOnly.Id))[8..];
#endif
        var first = await CreateAsync(NewCommand(parent.Id) with { Name = $"A {marker}" });
        var second = await CreateAsync(NewCommand(parent.Id) with { Name = $"B {marker}" });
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
    public async Task Create_WhenValid_PersistsNameGeneratedCodeAndActorHistory()
    {
        var parent = await CreateParentAsync();
        var command = NewCommand(parent.Id);
        var created = await CreateAsync(command with
        {
            Name = $" {command.Name} ",
            Description = " Description "
        });

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
#if !NAME_KEY_DROP
        var persistedCode = await ReadLegacyCodeAsync(created.Id);
#endif
        var history = await db.ChangeHistories.AsNoTracking()
            .SingleAsync(h => h.EntityId == created.Id && h.EntityType == nameof(Variety));
        var actorId = await db.Users.Where(u => u.Username == _factory.SeedAdminUsername)
            .Select(u => u.Id).SingleAsync();
        using var snapshot = JsonDocument.Parse(history.NewValues!);

        Assert.Multiple(() =>
        {
#if !NAME_KEY_DROP
            Assert.That(persistedCode, Does.Match("^VARIETY_[0-9A-F]{32}$"));
#endif
            Assert.That(created.Name, Is.EqualTo(command.Name));
            Assert.That(created.Description, Is.EqualTo("Description"));
            Assert.That(created.FruitTypeId, Is.EqualTo(parent.Id));
            Assert.That(created.FruitTypeName, Is.EqualTo(parent.Name));
            Assert.That(created.Status, Is.EqualTo(MasterDataStatus.Active));
            Assert.That(history.Action, Is.EqualTo("Create"));
            Assert.That(history.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(history.ChangedBy, Is.EqualTo(actorId));
#if NAME_KEY_DROP
            Assert.That(snapshot.RootElement.TryGetProperty("Code", out _), Is.False);
            Assert.That(snapshot.RootElement.GetProperty("Name").GetString(), Is.EqualTo(command.Name));
#else
            Assert.That(snapshot.RootElement.GetProperty("Code").GetString(), Is.EqualTo(persistedCode));
#endif
            Assert.That(snapshot.RootElement.GetProperty("FruitTypeId").GetGuid(), Is.EqualTo(parent.Id));
        });
    }

    [Test]
    public async Task Create_WhenNameIsTaken_RejectsWithinParentOnlyWithoutDisclosingCode()
    {
        var parent = await CreateParentAsync();
        var otherParent = await CreateParentAsync();
        var original = await CreateAsync(NewCommand(parent.Id));
#if !NAME_KEY_DROP
        var originalCode = await ReadLegacyCodeAsync(original.Id);
#endif
        await SetStatusAsync(original, false);
        var duplicate = new CreateVarietyCommand(parent.Id, $" {original.Name} ", null);

        using var conflict = await _client.PostAsJsonAsync(Route, duplicate);
        var detail = await AssertProblemAsync(conflict, HttpStatusCode.Conflict, "Variety.NameAlreadyExists");
#if NAME_KEY_DROP
        Assert.That(detail, Does.Contain(original.Name));
        Assert.That((await GetAsync(original.Id)).Status, Is.EqualTo(MasterDataStatus.Inactive));
#else
        Assert.That(detail, Does.Contain(original.Name).And.Not.Contain(originalCode));
#endif

        var other = await CreateAsync(duplicate with { FruitTypeId = otherParent.Id });
        Assert.Multiple(() =>
        {
            Assert.That(other.FruitTypeId, Is.EqualTo(otherParent.Id));
            Assert.That(other.Name, Is.EqualTo(original.Name));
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
        Assert.That(await db.Varieties.AnyAsync(v => v.Name == command.Name), Is.False);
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
            h.NewValues != null && h.NewValues.Contains(command.Name)), Is.False);
    }

#if NAME_KEY_DROP
    [TestCase(false)]
    [TestCase(true)]
    public async Task Create_WhenRequestsRace_EnforcesNameUniquenessWithinParent(bool sameName)
    {
        var parent = await CreateParentAsync();
        var gate = new CreateGate();
        using var factory = _factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            var descriptor = services.Single(s => s.ServiceType == typeof(IVarietyRepository));
            services.Replace(ServiceDescriptor.Scoped<IVarietyRepository>(provider => new GatedRepository(
                (IVarietyRepository)ActivatorUtilities.CreateInstance(provider, descriptor.ImplementationType!), gate)));
        }));
        using var client = factory.CreateClient();
        await AuthenticateAsync(client);
        var command = NewCommand(parent.Id);
        var competing = sameName
            ? command with { Name = $" {command.Name.ToUpperInvariant()} " }
            : NewCommand(parent.Id);

        var responses = await Task.WhenAll(client.PostAsJsonAsync(Route, command), client.PostAsJsonAsync(Route, competing));
        using var first = responses[0];
        using var second = responses[1];
        HttpStatusCode[] expected = [HttpStatusCode.Created, sameName ? HttpStatusCode.Conflict : HttpStatusCode.Created];
        Assert.That(responses.Select(r => r.StatusCode), Is.EquivalentTo(expected));
        var winners = new List<Guid>();
        foreach (var response in responses.Where(r => r.StatusCode == HttpStatusCode.Created))
        {
            winners.Add(await ReadCreatedAsync(response));
        }

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persisted = await db.Varieties.AsNoTracking().Where(v => v.FruitTypeId == parent.Id).ToListAsync();
        Assert.That(persisted.Select(v => v.Id), Is.EquivalentTo(winners));
        if (sameName)
        {
            var detail = await AssertProblemAsync(responses.Single(r => r.StatusCode == HttpStatusCode.Conflict),
                HttpStatusCode.Conflict, "Variety.NameAlreadyExists");
            Assert.That(detail, Does.Contain(persisted.Single().Name));
        }
        else
        {
            string[] expectedNames = [command.Name, competing.Name];
            Assert.That(persisted.Select(v => v.Name), Is.EquivalentTo(expectedNames));
        }

        var actor = await db.Users.SingleAsync(u => u.Username == _factory.SeedAdminUsername);
        var parentMarker = parent.Id.ToString();
        var history = await db.ChangeHistories.AsNoTracking().Where(h => h.EntityType == nameof(Variety) &&
            h.Action == "Create" && h.NewValues != null && h.NewValues.Contains(parentMarker)).ToListAsync();
        Assert.That(history.Select(h => h.EntityId), Is.EquivalentTo(winners));
        foreach (var entry in history)
        {
            using var snapshot = JsonDocument.Parse(entry.NewValues!);
            Assert.That(entry.ChangedBy, Is.EqualTo(actor.Id));
            Assert.That(entry.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(snapshot.RootElement.GetProperty("FruitTypeId").GetGuid(), Is.EqualTo(parent.Id));
            Assert.That(snapshot.RootElement.GetProperty("Name").GetString(),
                Is.EqualTo(persisted.Single(v => v.Id == entry.EntityId).Name));
            Assert.That(snapshot.RootElement.TryGetProperty("Code", out _), Is.False);
        }
    }
#else
    [Test]
    public async Task Create_WhenInternalAllocatorCollides_CommitsOneVarietyAndAuditWithoutDisclosingCode()
    {
        var parent = await CreateParentAsync();
        var gate = new CreateGate();
        var collisionCode = $"VARIETY_{Guid.NewGuid():N}".ToUpperInvariant();
        using var factory = _factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            var descriptor = services.Last(s => s.ServiceType == typeof(IVarietyLegacyCodes));
            services.RemoveAll<IVarietyLegacyCodes>();
            services.AddScoped<IVarietyLegacyCodes>(provider =>
            {
                var inner = descriptor.ImplementationFactory is not null
                    ? (IVarietyLegacyCodes)descriptor.ImplementationFactory(provider)
                    : (IVarietyLegacyCodes)ActivatorUtilities.CreateInstance(
                        provider, descriptor.ImplementationType!);
                return new GatedLegacyCodes(inner, gate, collisionCode);
            });
        }));
        using var client = factory.CreateClient();
        await AuthenticateAsync(client);
        var command = NewCommand(parent.Id);
        var competing = NewCommand(parent.Id);

        var responses = await Task.WhenAll(client.PostAsJsonAsync(Route, command), client.PostAsJsonAsync(Route, competing));
        using var first = responses[0];
        using var second = responses[1];
        HttpStatusCode[] expected = [HttpStatusCode.Created, HttpStatusCode.Conflict];
        Assert.That(responses.Select(r => r.StatusCode), Is.EquivalentTo(expected));
        var winner = await ReadCreatedAsync(responses.Single(r => r.StatusCode == HttpStatusCode.Created));
        var detail = await AssertProblemAsync(responses.Single(r => r.StatusCode == HttpStatusCode.Conflict),
            HttpStatusCode.Conflict, "Common.UniqueConstraintViolation");

        Assert.That(await ReadLegacyCodeAsync(winner), Is.EqualTo(collisionCode));
        Assert.That(detail, Does.Not.Contain(collisionCode));
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await db.Varieties.CountAsync(v => v.FruitTypeId == parent.Id), Is.EqualTo(1));
        var auditIds = await db.ChangeHistories.AsNoTracking().Where(h => h.EntityType == nameof(Variety) &&
            h.Action == "Create" && h.NewValues != null &&
            (h.NewValues.Contains(command.Name) || h.NewValues.Contains(competing.Name)))
            .Select(h => h.EntityId).ToListAsync();
        Assert.That(auditIds, Is.EqualTo(new[] { winner }));
    }
#endif

    [Test]
    public async Task Update_WhenRenamed_PreservesPersistedCodeAndLegacyAuditShape()
    {
        var parent = await CreateParentAsync();
        var original = await CreateAsync(NewCommand(parent.Id) with { Description = "Original description" });
#if !NAME_KEY_DROP
        var originalCode = await ReadLegacyCodeAsync(original.Id);
#endif
        var name = $"Renamed {Guid.NewGuid():N}";
        using var updated = await _client.PutAsJsonAsync($"{Route}/{original.Id}",
            new UpdateVarietyRequest($" {name} ", " ", original.RowVersion));
        Assert.That(updated.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await updated.Content.ReadAsStringAsync(), Is.Empty);
        using var stale = await _client.PutAsJsonAsync($"{Route}/{original.Id}",
            new UpdateVarietyRequest(original.Name, original.Description, original.RowVersion));
        await AssertProblemAsync(stale, HttpStatusCode.Conflict, "Common.ConcurrencyConflict");

        var current = await GetAsync(original.Id);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
#if NAME_KEY_DROP
        await AssertPersistedNameAndStatusAsync(db, current.Id, name, MasterDataStatus.Active);
#else
        await AssertPersistedCodeAndStatusAsync(db, current.Id, originalCode, MasterDataStatus.Active);
#endif
        var history = await db.ChangeHistories.AsNoTracking().SingleAsync(h => h.EntityId == current.Id &&
            h.EntityType == nameof(Variety) && h.Action == "Update");
        using var before = JsonDocument.Parse(history.OldValues!);
        using var after = JsonDocument.Parse(history.NewValues!);

        Assert.Multiple(() =>
        {
            Assert.That(current.Name, Is.EqualTo(name));
            Assert.That(current.Description, Is.Null);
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
#if !NAME_KEY_DROP
        var originalCode = await ReadLegacyCodeAsync(original.Id);
#endif
        var retired = await SetStatusAsync(original, false);
        Assert.Multiple(() =>
        {
            Assert.That(retired.Status, Is.EqualTo(MasterDataStatus.Inactive));
            Assert.That(retired.RowVersion, Is.Not.EqualTo(original.RowVersion));
        });
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
#if NAME_KEY_DROP
        await AssertPersistedNameAndStatusAsync(db, retired.Id, original.Name, MasterDataStatus.Inactive);
#else
        await AssertPersistedCodeAndStatusAsync(db, retired.Id, originalCode, MasterDataStatus.Inactive);
#endif
        using var repeated = await _client.PutAsJsonAsync($"{Route}/{retired.Id}/status",
            new UpdateVarietyStatusRequest(false, retired.RowVersion));
        await AssertProblemAsync(repeated, HttpStatusCode.Conflict, "Variety.AlreadyInactive");

        var active = await SetStatusAsync(retired, true);
        Assert.Multiple(() =>
        {
            Assert.That(active.Status, Is.EqualTo(MasterDataStatus.Active));
            Assert.That(active.RowVersion, Is.Not.EqualTo(retired.RowVersion));
        });
#if NAME_KEY_DROP
        await AssertPersistedNameAndStatusAsync(db, active.Id, original.Name, MasterDataStatus.Active);
#else
        await AssertPersistedCodeAndStatusAsync(db, active.Id, originalCode, MasterDataStatus.Active);
#endif
        var changes = await db.ChangeHistories.AsNoTracking().Where(h => h.EntityId == active.Id &&
            h.EntityType == nameof(Variety) && h.Action == "StatusChange").ToListAsync();
        var transitions = changes.Select(h => (ReadAuditStatus(h.OldValues!), ReadAuditStatus(h.NewValues!))).ToArray();
        (string Before, string After)[] expected = [("Active", "Inactive"), ("Inactive", "Active")];
        Assert.That(transitions, Is.EquivalentTo(expected));
    }

    [Test]
    public async Task List_WhenSearchingName_FiltersParentAndStatusAndSortsByName()
    {
        var parent = await CreateParentAsync();
        var otherParent = await CreateParentAsync();
#if NAME_KEY_DROP
        var marker = Guid.NewGuid().ToString("N");
        await CreateAsync(NewCommand(parent.Id) with { Description = marker });
#else
        var codeOnly = await CreateAsync(NewCommand(parent.Id));
        var marker = (await ReadLegacyCodeAsync(codeOnly.Id))[8..];
#endif
        var second = await CreateAsync(new CreateVarietyCommand(parent.Id, $"Beta {marker}", null));
        var first = await CreateAsync(new CreateVarietyCommand(parent.Id, $"Alpha {marker}", null));
        var retired = await CreateAsync(new CreateVarietyCommand(parent.Id, $"Retired {marker}", null));
        await SetStatusAsync(retired, false);
        await CreateAsync(new CreateVarietyCommand(otherParent.Id, $"Other parent {marker}", null));
        await CreateAsync(NewCommand(parent.Id));

        using var response = await _client.GetAsync(
            $"{Route}?searchTerm={marker}&status=Active&fruitTypeId={parent.Id}&pageNumber=1&pageSize=2");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(payload.RootElement.GetProperty("items").EnumerateArray().All(i => !i.TryGetProperty("code", out _)), Is.True);
        var page = payload.RootElement.Deserialize<PaginatedList<VarietyResponse>>(JsonOptions);
        Assert.That(page, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(page!.Metadata.TotalCount, Is.EqualTo(2));
            Assert.That(page.Items.Select(v => (v.Id, v.Name)),
                Is.EqualTo(new[] { (first.Id, first.Name), (second.Id, second.Name) }));
        });
    }

    private static CreateVarietyCommand NewCommand(Guid parentId) =>
        new(parentId, $"Variety {Guid.NewGuid():N}", null);

    private async Task<(Guid Id, string Name)> CreateParentAsync()
    {
        var command = new CreateFruitTypeCommand($"Fruit {Guid.NewGuid():N}", null);
        using var response = await _client.PostAsJsonAsync("/api/fruit-types", command);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var created = await response.Content.ReadFromJsonAsync<CreateFruitTypeResponse>();
        Assert.That(created, Is.Not.Null);
        return (created!.Id, command.Name);
    }

    private async Task<VarietyResponse> CreateAsync(CreateVarietyCommand command)
    {
        using var response = await _client.PostAsJsonAsync(Route, command);
        return await GetAsync(await ReadCreatedAsync(response));
    }

    private static async Task<Guid> ReadCreatedAsync(HttpResponseMessage response)
    {
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var created = await response.Content.ReadFromJsonAsync<CreateVarietyResponse>();
        Assert.That(created, Is.Not.Null);
        Assert.That(response.Headers.Location?.ToString(), Is.EqualTo($"{Route}/{created!.Id}"));
        return created.Id;
    }

    private async Task<VarietyResponse> GetAsync(Guid id)
    {
        using var response = await _client.GetAsync($"{Route}/{id}");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(payload.RootElement.TryGetProperty("code", out _), Is.False);
        var detail = payload.RootElement.Deserialize<VarietyResponse>(JsonOptions);
        Assert.That(detail, Is.Not.Null);
        Assert.That(detail!.RowVersion, Has.Length.EqualTo(8));
        return detail;
    }

    private async Task<VarietyResponse> SetStatusAsync(VarietyResponse original, bool active)
    {
        using var response = await _client.PutAsJsonAsync($"{Route}/{original.Id}/status",
            new UpdateVarietyStatusRequest(active, original.RowVersion));
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await response.Content.ReadAsStringAsync(), Is.Empty);
        return await GetAsync(original.Id);
    }

#if NAME_KEY_DROP
    private static async Task AssertPersistedNameAndStatusAsync(ApplicationDbContext db, Guid id, string name, MasterDataStatus status)
    {
        var persisted = await db.Varieties.AsNoTracking().Where(v => v.Id == id)
            .Select(v => new { v.Name, v.Status }).SingleAsync();
        Assert.Multiple(() =>
        {
            Assert.That(persisted.Name, Is.EqualTo(name));
            Assert.That(persisted.Status, Is.EqualTo(status));
        });
    }
#else
    private static async Task AssertPersistedCodeAndStatusAsync(ApplicationDbContext db, Guid id, string code, MasterDataStatus status)
    {
        var persisted = await db.Varieties.AsNoTracking().Where(v => v.Id == id)
            .Select(v => new { Code = EF.Property<string>(v, "Code"), v.Status }).SingleAsync();
        Assert.Multiple(() =>
        {
            Assert.That(persisted.Code, Is.EqualTo(code));
            Assert.That(persisted.Status, Is.EqualTo(status));
        });
    }
#endif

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

#if !NAME_KEY_DROP
    private async Task<string> ReadLegacyCodeAsync(Guid id)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await db.Varieties.AsNoTracking().Where(v => v.Id == id)
            .Select(v => EF.Property<string>(v, "Code")).SingleAsync();
    }
#endif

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

#if NAME_KEY_DROP
    private sealed class GatedRepository(IVarietyRepository inner, CreateGate gate) : IVarietyRepository
    {
        public Task<Variety?> GetForUpdateAsync(Guid id, byte[] originalRowVersion, CancellationToken ct = default)
            => inner.GetForUpdateAsync(id, originalRowVersion, ct);

        public async Task<string?> FindConflictingNameAsync(Guid fruitTypeId, string name, Guid? excludedId, CancellationToken ct)
        {
            var match = await inner.FindConflictingNameAsync(fruitTypeId, name, excludedId, ct);
            await gate.WaitAsync(ct);
            return match;
        }

        public Task AddAsync(Variety variety, CancellationToken ct) => inner.AddAsync(variety, ct);
    }
#else
    private sealed class GatedLegacyCodes(IVarietyLegacyCodes inner, CreateGate gate, string collisionCode) : IVarietyLegacyCodes
    {
        public Task<string?> FindNameByCodeAsync(Guid fruitTypeId, string code, CancellationToken ct) =>
            inner.FindNameByCodeAsync(fruitTypeId, code, ct);

        public Task<VarietyNameMatch?> FindByNameAsync(Guid fruitTypeId, string name, Guid? excludedId, CancellationToken ct) =>
            inner.FindByNameAsync(fruitTypeId, name, excludedId, ct);

        public async Task AddAsync(Variety variety, string code, bool discloseCodeOnConflict, CancellationToken ct)
        {
            await gate.WaitAsync(ct);
            Assert.That(code, Does.Match("^VARIETY_[0-9A-F]{32}$"));
            await inner.AddAsync(variety, collisionCode, discloseCodeOnConflict, ct);
        }
    }
#endif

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
