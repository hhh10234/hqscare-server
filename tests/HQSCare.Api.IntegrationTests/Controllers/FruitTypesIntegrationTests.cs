using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Models;
#if !NAME_KEY_DROP
using HQSCare.Application.Features.FruitTypes;
using HQSCare.Application.Common.Helpers;
#endif
using HQSCare.Application.Features.FruitTypes.Commands.CreateFruitType;
using HQSCare.Application.Features.FruitTypes.Contracts;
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
public class FruitTypesIntegrationTests
{
    private const string Route = "/api/fruit-types";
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

    private static CreateFruitTypeCommand NewCommand() =>
        new($"Fruit {Guid.NewGuid():N}", "Description");

    private async Task AuthenticateAsync()
    {
        var token = await _client.GetAdminTokenAsync(_factory);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    private async Task<FruitTypeResponse> CreateAsync(CreateFruitTypeCommand command)
    {
        using var response = await _client.PostAsJsonAsync(Route, command);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var created = await response.Content.ReadFromJsonAsync<CreateFruitTypeResponse>();
        Assert.That(created, Is.Not.Null);
        Assert.That(response.Headers.Location?.ToString(), Is.EqualTo($"{Route}/{created!.Id}"));
        return await GetAsync(created.Id);
    }

    private async Task<FruitTypeResponse> GetAsync(Guid id)
    {
        using var response = await _client.GetAsync($"{Route}/{id}");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(payload.RootElement.TryGetProperty("code", out _), Is.False);
        var detail = payload.RootElement.Deserialize<FruitTypeResponse>(JsonOptions);
        Assert.That(detail, Is.Not.Null);
        Assert.That(detail!.RowVersion, Has.Length.EqualTo(8));
        return detail;
    }

    private static async Task<string> AssertProblemAsync(
        HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.That(response.StatusCode, Is.EqualTo(status));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(body.RootElement.GetProperty("status").GetInt32(), Is.EqualTo((int)status));
        Assert.That(body.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(code));
        Assert.That(body.RootElement.GetProperty("traceId").GetString(), Is.Not.Empty);
        var detail = body.RootElement.GetProperty("detail").GetString();
        Assert.That(detail, Is.Not.Empty);
        return detail!;
    }

    [Test]
    public async Task CreateByName_WhenValid_ReturnsLegacyLocationAndPersistsGeneratedCodeAndAudit()
    {
        var name = $"Fruit {Guid.NewGuid():N}";
        await AuthenticateAsync();
        using var response = await _client.PostAsJsonAsync($"{Route}/by-name", new { Name = $" {name} ", Description = " Description " });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var receipt = await response.Content.ReadFromJsonAsync<CreateFruitTypeResponse>();
        Assert.That(receipt, Is.Not.Null);
        Assert.That(response.Headers.Location?.ToString(), Is.EqualTo($"{Route}/{receipt!.Id}"));
        var created = await GetAsync(receipt.Id);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var history = await db.ChangeHistories.AsNoTracking().SingleAsync(h => h.EntityId == created.Id &&
            h.EntityType == nameof(FruitType) && h.Action == "Create");
#if !NAME_KEY_DROP
        var persistedCode = await ReadLegacyCodeAsync(created.Id);
#endif
        using var snapshot = JsonDocument.Parse(history.NewValues!);
        Assert.Multiple(() =>
        {
            Assert.That(created.Name, Is.EqualTo(name));
            Assert.That(created.Description, Is.EqualTo("Description"));
#if NAME_KEY_DROP
            Assert.That(snapshot.RootElement.TryGetProperty("Code", out _), Is.False);
            Assert.That(snapshot.RootElement.GetProperty("Name").GetString(), Is.EqualTo(name));
#else
            Assert.That(persistedCode, Does.Match("^FRUIT_[0-9A-F]{32}$"));
            Assert.That(snapshot.RootElement.GetProperty("Code").GetString(), Is.EqualTo(persistedCode));
#endif
        });
    }

    [Test]
    public async Task NameOptions_WhenOwnerSearches_MatchesNameButNotLegacyCode()
    {
        await AuthenticateAsync();
#if NAME_KEY_DROP
        var marker = Guid.NewGuid().ToString("N");
        await CreateAsync(NewCommand() with { Description = marker });
#else
        var codeOnly = await CreateAsync(NewCommand());
        var marker = (await ReadLegacyCodeAsync(codeOnly.Id))[6..];
#endif
        var first = await CreateAsync(NewCommand() with { Name = $"A {marker}" });
        var second = await CreateAsync(NewCommand() with { Name = $"B {marker}" });
        using var owner = _factory.CreateClient();
        var account = await owner.RegisterAndLoginUserAsync(_factory);
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", account.Auth.AccessToken);
        using var options = await owner.GetAsync($"{Route}/name-options?searchTerm={marker}&pageSize=2");
        Assert.That(options.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var payload = JsonDocument.Parse(await options.Content.ReadAsStringAsync());
        var items = payload.RootElement.GetProperty("items").EnumerateArray().ToArray();
        Assert.Multiple(() =>
        {
            Assert.That(payload.RootElement.GetProperty("metadata").GetProperty("totalCount").GetInt32(), Is.EqualTo(2));
            Assert.That(items.Select(i => i.GetProperty("id").GetGuid()), Is.EqualTo(new[] { first.Id, second.Id }));
            Assert.That(items.All(i => !i.TryGetProperty("code", out _)), Is.True);
            Assert.That(items.Select(i => i.GetProperty("rowVersion").GetBytesFromBase64()),
                Is.EqualTo(new[] { first.RowVersion, second.RowVersion }));
        });
        using var list = await owner.GetAsync($"{Route}?searchTerm={marker}");
        Assert.That(list.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var listPayload = JsonDocument.Parse(await list.Content.ReadAsStringAsync());
        var listItems = listPayload.RootElement.GetProperty("items").EnumerateArray().ToArray();
        Assert.Multiple(() =>
        {
            Assert.That(listItems.Select(i => i.GetProperty("id").GetGuid()), Is.EqualTo(new[] { first.Id, second.Id }));
            Assert.That(listItems.All(i => !i.TryGetProperty("code", out _)), Is.True);
        });
        using var denied = await owner.PostAsJsonAsync($"{Route}/by-name", new { Name = "Forbidden" });
        Assert.That(denied.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task Create_WhenValid_PersistsNormalizedNameAndHistory()
    {
        await AuthenticateAsync();
        var command = NewCommand();
        var created = await CreateAsync(command with { Name = $" {command.Name} " });

#if !NAME_KEY_DROP
        Assert.That(await ReadLegacyCodeAsync(created.Id), Does.Match("^FRUIT_[0-9A-F]{32}$"));
#endif
        Assert.That(created.Name, Is.EqualTo(command.Name));
        Assert.That(created.Status, Is.EqualTo(MasterDataStatus.Active));
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var history = await db.ChangeHistories.AsNoTracking().SingleAsync(h => h.EntityId == created.Id);
        var actor = await db.Users.SingleAsync(u => u.Username == _factory.SeedAdminUsername);
        Assert.That(history.Action, Is.EqualTo("Create"));
        Assert.That(history.ChangedBy, Is.EqualTo(actor.Id));
        Assert.That(history.EntityType, Is.EqualTo(nameof(FruitType)));
#if NAME_KEY_DROP
        using var snapshot = JsonDocument.Parse(history.NewValues!);
        Assert.That(snapshot.RootElement.GetProperty("Name").GetString(), Is.EqualTo(command.Name));
        Assert.That(snapshot.RootElement.TryGetProperty("Code", out _), Is.False);
#endif
    }

    [Test]
    public async Task Create_WhenNameDuplicate_ReportsExistingInactiveTypeWithoutCode()
    {
        await AuthenticateAsync();
        var original = await CreateAsync(NewCommand());
#if !NAME_KEY_DROP
        var originalCode = await ReadLegacyCodeAsync(original.Id);
#endif
        using var retire = await _client.PutAsJsonAsync($"{Route}/{original.Id}/status",
            new UpdateFruitTypeStatusRequest(false, original.RowVersion));
        Assert.That(retire.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var response = await _client.PostAsJsonAsync(Route, NewCommand() with { Name = $" {original.Name} " });

        var detail = await AssertProblemAsync(response, HttpStatusCode.Conflict, "FruitType.NameAlreadyExists");
#if NAME_KEY_DROP
        Assert.That(detail, Does.Contain(original.Name));
        Assert.That((await GetAsync(original.Id)).Status, Is.EqualTo(MasterDataStatus.Inactive));
#else
        Assert.That(detail, Does.Contain(original.Name).And.Not.Contain(originalCode));
#endif
    }

    [Test]
    public async Task Update_WhenNameDuplicate_ReturnsDetailedConflictAndPreservesData()
    {
        await AuthenticateAsync();
        var first = await CreateAsync(NewCommand());
        var second = await CreateAsync(NewCommand());

        using var duplicate = await _client.PutAsJsonAsync($"{Route}/{first.Id}",
            new UpdateFruitTypeRequest(second.Name, null, first.RowVersion));

        var detail = await AssertProblemAsync(duplicate, HttpStatusCode.Conflict, "FruitType.NameAlreadyExists");
#if NAME_KEY_DROP
        Assert.That(detail, Does.Contain(second.Name));
#else
        Assert.That(detail, Does.Contain(second.Name).And.Not.Contain(await ReadLegacyCodeAsync(second.Id)));
#endif
        Assert.That((await GetAsync(first.Id)).Name, Is.EqualTo(first.Name));
    }

    [Test]
    public async Task Update_WhenValid_ChangesDetailsAndRejectsStaleVersion()
    {
        await AuthenticateAsync();
        var original = await CreateAsync(NewCommand());
#if !NAME_KEY_DROP
        var originalCode = await ReadLegacyCodeAsync(original.Id);
#endif
        var name = $"Updated {Guid.NewGuid():N}";
        using var updated = await _client.PutAsJsonAsync($"{Route}/{original.Id}",
            new UpdateFruitTypeRequest($" {name} ", " ", original.RowVersion));
        Assert.That(updated.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var current = await GetAsync(original.Id);
        Assert.That(current.Name, Is.EqualTo(name));
        Assert.That(current.Description, Is.Null);
        Assert.That(current.RowVersion, Is.Not.EqualTo(original.RowVersion));
        using var stale = await _client.PutAsJsonAsync($"{Route}/{original.Id}",
            new UpdateFruitTypeRequest(original.Name, null, original.RowVersion));
        await AssertProblemAsync(stale, HttpStatusCode.Conflict, "Common.ConcurrencyConflict");

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
#if NAME_KEY_DROP
        var history = await db.ChangeHistories.AsNoTracking().SingleAsync(h =>
            h.EntityType == nameof(FruitType) && h.EntityId == original.Id && h.Action == "Update");
        using var before = JsonDocument.Parse(history.OldValues!);
        using var after = JsonDocument.Parse(history.NewValues!);
        Assert.Multiple(() =>
        {
            Assert.That(before.RootElement.GetProperty("Name").GetString(), Is.EqualTo(original.Name));
            Assert.That(after.RootElement.GetProperty("Name").GetString(), Is.EqualTo(name));
            Assert.That(before.RootElement.TryGetProperty("Code", out _), Is.False);
            Assert.That(after.RootElement.TryGetProperty("Code", out _), Is.False);
        });
#else
        var persistedCode = await db.FruitTypes.AsNoTracking()
            .Where(f => f.Id == original.Id)
            .Select(f => EF.Property<string>(f, "Code"))
            .SingleAsync();
        Assert.That(persistedCode, Is.EqualTo(originalCode));
#endif
    }

    [Test]
    public async Task Status_WhenRetired_PreservesVarietiesAndSupportsReactivation()
    {
        await AuthenticateAsync();
        var original = await CreateAsync(NewCommand());
#if !NAME_KEY_DROP
        var originalCode = await ReadLegacyCodeAsync(original.Id);
#endif
        Guid varietyId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var variety = Variety.Create(original.Id, "Linked Variety");
            db.Varieties.Add(variety);
#if !NAME_KEY_DROP
            db.Entry(variety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"V_{Guid.NewGuid():N}");
#endif
            await db.SaveChangesAsync();
            varietyId = variety.Id;
        }
        using var retired = await _client.PutAsJsonAsync($"{Route}/{original.Id}/status",
            new UpdateFruitTypeStatusRequest(false, original.RowVersion));
        Assert.That(retired.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var inactive = await GetAsync(original.Id);
        Assert.Multiple(() =>
        {
            Assert.That(inactive.Status, Is.EqualTo(MasterDataStatus.Inactive));
        });
        using var repeated = await _client.PutAsJsonAsync($"{Route}/{original.Id}/status",
            new UpdateFruitTypeStatusRequest(false, inactive.RowVersion));
        await AssertProblemAsync(repeated, HttpStatusCode.Conflict, "FruitType.AlreadyInactive");
        using var activated = await _client.PutAsJsonAsync($"{Route}/{original.Id}/status",
            new UpdateFruitTypeStatusRequest(true, inactive.RowVersion));
        Assert.That(activated.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var verificationScope = _factory.Services.CreateScope();
        var verificationDb = verificationScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var persisted = await verificationDb.FruitTypes.AsNoTracking()
            .Where(f => f.Id == original.Id)
#if NAME_KEY_DROP
            .Select(f => new { f.Status, f.Name })
#else
            .Select(f => new { f.Status, Code = EF.Property<string>(f, "Code") })
#endif
            .SingleAsync();
        Assert.Multiple(() =>
        {
            Assert.That(persisted.Status, Is.EqualTo(MasterDataStatus.Active));
#if NAME_KEY_DROP
            Assert.That(persisted.Name, Is.EqualTo(original.Name));
#else
            Assert.That(persisted.Code, Is.EqualTo(originalCode));
#endif
        });
        Assert.That((await verificationDb.Varieties.AsNoTracking().SingleAsync(v => v.Id == varietyId)).Status,
            Is.EqualTo(MasterDataStatus.Active));
        Assert.That(await verificationDb.ChangeHistories.CountAsync(
            h => h.EntityId == original.Id && h.Action == "StatusChange"), Is.EqualTo(2));
    }

    [Test]
    public async Task List_WhenFiltered_UsesPaginationAndStatusWithoutHidingHistory()
    {
        await AuthenticateAsync();
        var marker = Guid.NewGuid().ToString("N");
        var first = await CreateAsync(new CreateFruitTypeCommand($"A {marker}", null));
        var second = await CreateAsync(new CreateFruitTypeCommand($"B {marker}", null));
        using var retire = await _client.PutAsJsonAsync($"{Route}/{second.Id}/status",
            new UpdateFruitTypeStatusRequest(false, second.RowVersion));
        Assert.That(retire.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var response = await _client.GetAsync(
            $"{Route}?searchTerm={marker}&status=Active&pageNumber=1&pageSize=1");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var page = await response.Content.ReadFromJsonAsync<PaginatedList<FruitTypeResponse>>(JsonOptions);
        Assert.That(page, Is.Not.Null);
        Assert.That(page!.Items.Single().Id, Is.EqualTo(first.Id));
        Assert.That(page.Metadata.TotalCount, Is.EqualTo(1));
        Assert.That((await GetAsync(second.Id)).Status, Is.EqualTo(MasterDataStatus.Inactive));
    }

    [Test]
    public async Task OrchardOwner_CanReadButCannotWrite()
    {
        var user = await _client.RegisterAndLoginUserAsync(_factory);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", user.Auth.AccessToken);
        using var list = await _client.GetAsync(Route);
        Assert.That(list.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var write = await _client.PostAsJsonAsync(Route, NewCommand());
        var id = Guid.NewGuid();
        using var update = await _client.PutAsJsonAsync($"{Route}/{id}",
            new UpdateFruitTypeRequest("Name", null, new byte[8]));
        using var status = await _client.PutAsJsonAsync($"{Route}/{id}/status",
            new UpdateFruitTypeStatusRequest(false, new byte[8]));
        Assert.That(write.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(update.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(status.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task MissingFruitType_Returns404ForDetailAndUpdates()
    {
        await AuthenticateAsync();
        var id = Guid.NewGuid();
        using var detail = await _client.GetAsync($"{Route}/{id}");
        using var update = await _client.PutAsJsonAsync($"{Route}/{id}",
            new UpdateFruitTypeRequest("Name", null, new byte[8]));
        using var status = await _client.PutAsJsonAsync($"{Route}/{id}/status",
            new UpdateFruitTypeStatusRequest(false, new byte[8]));
        await AssertProblemAsync(detail, HttpStatusCode.NotFound, "FruitType.NotFound");
        await AssertProblemAsync(update, HttpStatusCode.NotFound, "FruitType.NotFound");
        await AssertProblemAsync(status, HttpStatusCode.NotFound, "FruitType.NotFound");
    }

    [Test]
    public async Task Anonymous_CannotReadOrWrite()
    {
        using var list = await _client.GetAsync(Route);
        using var create = await _client.PostAsJsonAsync(Route, NewCommand());
        Assert.That(list.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(create.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task InvalidInput_ReturnsStableFieldCodes()
    {
        await AuthenticateAsync();
        using var response = await _client.PostAsJsonAsync(Route, new { });
        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "Common.ValidationFailed");
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var codes = body.RootElement.GetProperty("validationErrors").EnumerateArray()
            .Select(e => e.GetProperty("code").GetString()).ToArray();
        string[] expectedCodes = ["FruitType.Name.Required"];
        Assert.That(codes, Is.EquivalentTo(expectedCodes));
    }

    [TestCase("create")]
    [TestCase("update")]
    [TestCase("status")]
    public async Task Writes_WhenHistoryFails_RollBackEntity(string action)
    {
        await AuthenticateAsync();
        var original = await CreateAsync(NewCommand());
        using var factory = _factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.Replace(ServiceDescriptor.Scoped<IChangeHistoryRepository, InvalidHistoryRepository>())));
        using var client = factory.CreateClient();
        var token = await client.GetAdminTokenAsync(_factory);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var command = NewCommand();
        using var response = action switch
        {
            "create" => await client.PostAsJsonAsync(Route, command),
            "update" => await client.PutAsJsonAsync($"{Route}/{original.Id}",
                new UpdateFruitTypeRequest(command.Name, null, original.RowVersion)),
            _ => await client.PutAsJsonAsync($"{Route}/{original.Id}/status",
                new UpdateFruitTypeStatusRequest(false, original.RowVersion))
        };
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
        var unchanged = await GetAsync(original.Id);
        Assert.That(unchanged.RowVersion, Is.EqualTo(original.RowVersion));
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await db.FruitTypes.AnyAsync(f => f.Name == command.Name), Is.False);
        Assert.That(await db.ChangeHistories.CountAsync(h => h.EntityId == original.Id), Is.EqualTo(1));
    }

    [Test]
    public async Task Create_WhenSameNameRaces_ReturnsNameConflictAndCommitsOnlyOneHistory()
    {
        var gate = new CreateGate();
        using var factory = _factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
#if NAME_KEY_DROP
            var descriptor = services.Single(s => s.ServiceType == typeof(IFruitTypeRepository));
            services.Replace(ServiceDescriptor.Scoped<IFruitTypeRepository>(provider => new GatedRepository(
                (IFruitTypeRepository)ActivatorUtilities.CreateInstance(provider, descriptor.ImplementationType!), gate)));
#else
            var descriptor = services.Last(s => s.ServiceType == typeof(IFruitTypeLegacyCodes));
            services.RemoveAll<IFruitTypeLegacyCodes>();
            services.AddScoped<IFruitTypeLegacyCodes>(provider =>
            {
                var inner = descriptor.ImplementationFactory is not null
                    ? (IFruitTypeLegacyCodes)descriptor.ImplementationFactory(provider)
                    : (IFruitTypeLegacyCodes)ActivatorUtilities.CreateInstance(
                        provider, descriptor.ImplementationType!);
                return new GatedRepository(inner, gate);
            });
#endif
        }));
        using var first = factory.CreateClient();
        using var second = factory.CreateClient();
        var token = await first.GetAdminTokenAsync(_factory);
        first.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        second.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var command = NewCommand();
        var competing = command with { Name = $" {command.Name} " };

        Task<HttpResponseMessage>[] requests =
        [
            first.PostAsJsonAsync(Route, command),
            second.PostAsJsonAsync(Route, competing)
        ];
        var responses = await Task.WhenAll(requests);
        using var firstResponse = responses[0];
        using var secondResponse = responses[1];
        HttpStatusCode[] statuses = [HttpStatusCode.Created, HttpStatusCode.Conflict];
        Assert.That(responses.Select(r => r.StatusCode), Is.EquivalentTo(statuses));
        var detail = await AssertProblemAsync(
            responses.Single(r => r.StatusCode == HttpStatusCode.Conflict),
            HttpStatusCode.Conflict, "FruitType.NameAlreadyExists");
        var created = await responses.Single(r => r.StatusCode == HttpStatusCode.Created)
            .Content.ReadFromJsonAsync<CreateFruitTypeResponse>(JsonOptions);
        Assert.That(created, Is.Not.Null);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
#if NAME_KEY_DROP
        var entity = await db.FruitTypes.SingleAsync(f => f.Id == created!.Id);
        Assert.That(detail, Does.Contain(entity.Name));
        Assert.That(await db.FruitTypes.CountAsync(f => f.Name == command.Name), Is.EqualTo(1));
        var history = await db.ChangeHistories.SingleAsync(h => h.EntityType == nameof(FruitType) &&
            h.Action == "Create" && h.NewValues != null && h.NewValues.Contains(command.Name));
        var actor = await db.Users.SingleAsync(u => u.Username == _factory.SeedAdminUsername);
        using var snapshot = JsonDocument.Parse(history.NewValues!);
        Assert.That(history.EntityId, Is.EqualTo(entity.Id));
        Assert.That(history.ChangedBy, Is.EqualTo(actor.Id));
        Assert.That(snapshot.RootElement.TryGetProperty("Code", out _), Is.False);
#else
        var entity = await db.FruitTypes.Where(f => f.Id == created!.Id)
            .Select(f => new { f.Id, f.Name, Code = EF.Property<string>(f, "Code") }).SingleAsync();
        Assert.That(detail, Does.Contain(entity.Name).And.Not.Contain(entity.Code));
        Assert.That(await db.FruitTypes.CountAsync(f => f.Name == command.Name), Is.EqualTo(1));
        Assert.That(await db.ChangeHistories.CountAsync(h => h.EntityId == entity.Id), Is.EqualTo(1));
        Assert.That(await db.ChangeHistories.CountAsync(h =>
            h.EntityType == nameof(FruitType) && h.NewValues != null &&
            EF.Functions.Like(h.NewValues, $"%{entity.Code}%")), Is.EqualTo(1));
#endif
    }

#if !NAME_KEY_DROP
    private async Task<string> ReadLegacyCodeAsync(Guid id)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await db.FruitTypes.AsNoTracking().Where(f => f.Id == id)
            .Select(f => EF.Property<string>(f, "Code")).SingleAsync();
    }
#endif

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
    private sealed class GatedRepository(IFruitTypeRepository inner, CreateGate gate) : IFruitTypeRepository
    {
        public Task<FruitType?> GetForUpdateAsync(Guid id, byte[] originalRowVersion, CancellationToken ct = default)
            => inner.GetForUpdateAsync(id, originalRowVersion, ct);

        public async Task<string?> FindConflictingNameAsync(string name, Guid? excludedId, CancellationToken ct)
        {
            var match = await inner.FindConflictingNameAsync(name, excludedId, ct);
            await gate.WaitAsync(ct);
            return match;
        }

        public Task AddAsync(FruitType fruitType, CancellationToken ct) => inner.AddAsync(fruitType, ct);
    }
#else
    private sealed class GatedRepository(IFruitTypeLegacyCodes inner, CreateGate gate) : IFruitTypeLegacyCodes
    {
        public Task<string?> FindNameByCodeAsync(string code, CancellationToken ct)
            => inner.FindNameByCodeAsync(code, ct);

        public async Task<FruitTypeNameMatch?> FindByNameAsync(string name, Guid? excludedId, CancellationToken ct)
        {
            var match = await inner.FindByNameAsync(name, excludedId, ct);
            await gate.WaitAsync(ct);
            return match;
        }

        public Task AddAsync(FruitType fruitType, string code, bool discloseCodeOnNameConflict, CancellationToken ct)
            => inner.AddAsync(fruitType, code, discloseCodeOnNameConflict, ct);
    }
#endif

    private sealed class InvalidHistoryRepository(ApplicationDbContext context) : IChangeHistoryRepository
    {
        public async Task AddAsync(ChangeHistory history, CancellationToken ct = default)
        {
            var invalid = ChangeHistory.Create(history.EntityType, history.EntityId, history.Action,
                history.ChangedFields, history.OldValues, history.NewValues, history.Reason,
                Guid.NewGuid(), history.ActorType, history.ChangedAt);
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
