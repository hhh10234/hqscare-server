using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using HQSCare.Api.Controllers;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.VarietyLifecycles.Commands.CreateVarietyLifecycle;
using HQSCare.Application.Features.VarietyLifecycles.DTOs;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using HQSCare.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using NetTopologySuite.Geometries;
using NUnit.Framework;
using Serilog.Core;
using Serilog.Events;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public sealed class VarietyLifecycleIntegrationTests
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly TestExceptionCapturingLoggerProvider _diagnosticLoggerProvider = new();
    private DiagnosticWebApplicationFactory _factory = null!;
    private HttpClient _client = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        _factory = new DiagnosticWebApplicationFactory(_diagnosticLoggerProvider);
    }

    [SetUp]
    public void SetUp()
    {
        _diagnosticLoggerProvider.Clear();
        _client = _factory.CreateClient();
    }

    [TearDown]
    public void TearDown()
    {
        if (TestContext.CurrentContext.Result.Outcome.Status == NUnit.Framework.Interfaces.TestStatus.Failed && _diagnosticLoggerProvider.LastException != null)
        {
            TestContext.Out.WriteLine($"[TEST_FAILURE_DIAGNOSTIC] {_diagnosticLoggerProvider.FormatDiagnostic()}");
        }
        _client.Dispose();
    }

    [OneTimeTearDown]
    public async Task OneTimeTearDownAsync()
    {
        await _factory.DisposeAsync();
    }

    [Test]
    public async Task Endpoints_WhenUnauthenticated_Return401()
    {
        var postResp = await _client.PostAsJsonAsync("/api/variety-lifecycles", new { });
        Assert.That(postResp.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        var putResp = await _client.PutAsJsonAsync($"/api/variety-lifecycles/{Guid.NewGuid()}", new { });
        Assert.That(putResp.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        var getByIdResp = await _client.GetAsync($"/api/variety-lifecycles/{Guid.NewGuid()}");
        Assert.That(getByIdResp.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        var getCurrentResp = await _client.GetAsync($"/api/variety-lifecycles/current?varietyId={Guid.NewGuid()}");
        Assert.That(getCurrentResp.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        var getPagedResp = await _client.GetAsync("/api/variety-lifecycles");
        Assert.That(getPagedResp.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        var getVersionsResp = await _client.GetAsync($"/api/variety-lifecycles/{Guid.NewGuid()}/versions");
        Assert.That(getVersionsResp.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task Endpoints_WhenForbiddenRole_Return403()
    {
        var adminToken = await _client.GetAdminTokenAsync(_factory);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var postResp = await _client.PostAsJsonAsync("/api/variety-lifecycles", new { });
        Assert.That(postResp.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));

        var putResp = await _client.PutAsJsonAsync($"/api/variety-lifecycles/{Guid.NewGuid()}", new { });
        Assert.That(putResp.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));

        var getByIdResp = await _client.GetAsync($"/api/variety-lifecycles/{Guid.NewGuid()}");
        Assert.That(getByIdResp.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));

        var getCurrentResp = await _client.GetAsync($"/api/variety-lifecycles/current?varietyId={Guid.NewGuid()}");
        Assert.That(getCurrentResp.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));

        var getPagedResp = await _client.GetAsync("/api/variety-lifecycles");
        Assert.That(getPagedResp.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));

        var getVersionsResp = await _client.GetAsync($"/api/variety-lifecycles/{Guid.NewGuid()}/versions");
        Assert.That(getVersionsResp.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task Create_ValidPayload_Returns201AndLocationAndCommittedRowVersion()
    {
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var (orchardId, varietyId, itemId) = await SeedOrchardAndVarietyAsync(userId);

        var command = new CreateVarietyLifecycleCommand(
            varietyId,
            new DateOnly(2026, 11, 7),
            [CreateValidStageInput(itemId)]);

        var response = await _client.PostAsJsonAsync("/api/variety-lifecycles", command);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        var created = await response.Content.ReadFromJsonAsync<CreateVarietyLifecycleResponseDto>(JsonOptions);
        Assert.That(created, Is.Not.Null);
        Assert.That(created!.VarietyId, Is.EqualTo(varietyId));
        Assert.That(created.Version, Is.EqualTo(1));
        Assert.That(created.IsCurrent, Is.True);
        Assert.That(created.RowVersion, Is.Not.Null.And.Not.Empty);

        var rowVersionBytes = Convert.FromBase64String(created.RowVersion);
        Assert.That(rowVersionBytes, Has.Length.EqualTo(8));

        var location = response.Headers.Location?.ToString();
        Assert.That(location, Is.EqualTo($"/api/variety-lifecycles/{created.Id}"));

        // Verify committed-token equality with persisted SQL rowVersion and ChangeHistory recorded atomically
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var persistedLifecycle = await db.VarietyLifecycles
            .AsNoTracking()
            .FirstOrDefaultAsync(l => l.Id == created.Id);
        Assert.That(persistedLifecycle, Is.Not.Null);
        var expectedRowVersion = Convert.ToBase64String(persistedLifecycle!.RowVersion);
        Assert.That(created.RowVersion, Is.EqualTo(expectedRowVersion));

        var history = await db.ChangeHistories
            .FirstOrDefaultAsync(h => h.EntityId == created.Id && h.Action == "Create");
        Assert.That(history, Is.Not.Null);
        Assert.That(history!.EntityType, Is.EqualTo("VarietyLifecycle"));
        Assert.That(history.ChangedBy, Is.EqualTo(userId));
    }

    [Test]
    public async Task Create_DuplicateActiveLifecycle_Returns409Conflict()
    {
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var (orchardId, varietyId, itemId) = await SeedOrchardAndVarietyAsync(userId);

        var command = new CreateVarietyLifecycleCommand(
            varietyId,
            new DateOnly(2026, 11, 7),
            [CreateValidStageInput(itemId)]);

        var response1 = await _client.PostAsJsonAsync("/api/variety-lifecycles", command);
        Assert.That(response1.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        var response2 = await _client.PostAsJsonAsync("/api/variety-lifecycles", command);
        Assert.That(response2.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
    }

    [Test]
    public async Task Update_HistoricalRouteGuard_Returns409Conflict()
    {
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var (orchardId, varietyId, itemId) = await SeedOrchardAndVarietyAsync(userId);

        // 1. Create v1
        var createCmd = new CreateVarietyLifecycleCommand(
            varietyId,
            new DateOnly(2026, 1, 1),
            [CreateValidStageInput(itemId)]);
        var createResp = await _client.PostAsJsonAsync("/api/variety-lifecycles", createCmd);
        Assert.That(createResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var v1 = (await createResp.Content.ReadFromJsonAsync<CreateVarietyLifecycleResponseDto>(JsonOptions))!;

        // 2. Update v1 -> creates v2
        var updateCmd1 = new UpdateVarietyLifecycleRequest(
            new DateOnly(2026, 6, 1),
            v1.RowVersion,
            "Creating version 2",
            [CreateValidStageInput(itemId)]);
        var updateResp1 = await _client.PutAsJsonAsync($"/api/variety-lifecycles/{v1.Id}", updateCmd1);
        Assert.That(updateResp1.StatusCode, Is.EqualTo(HttpStatusCode.OK),
            () => $"Update v1 -> v2 failed. Diagnostic: {_diagnosticLoggerProvider.FormatDiagnostic()}");

        // 3. Attempting to update historical v1 again must be rejected with 409 CannotUpdateHistoricalVersion
        var getV1 = await _client.GetAsync($"/api/variety-lifecycles/{v1.Id}");
        var v1Detail = (await getV1.Content.ReadFromJsonAsync<VarietyLifecycleDetailDto>(JsonOptions))!;
        Assert.That(v1Detail.IsCurrent, Is.False);

        var updateCmdHistorical = new UpdateVarietyLifecycleRequest(
            new DateOnly(2026, 7, 1),
            v1Detail.RowVersion, // Even with fresh rowVersion of historical version
            "Branching from historical version",
            [CreateValidStageInput(itemId)]);
        var updateRespHistorical = await _client.PutAsJsonAsync($"/api/variety-lifecycles/{v1.Id}", updateCmdHistorical);
        Assert.That(updateRespHistorical.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
    }

    [Test]
    public async Task Update_ConcurrencyConflict_WhenRowVersionMismatch_Returns409()
    {
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var (orchardId, varietyId, itemId) = await SeedOrchardAndVarietyAsync(userId);

        var createCmd = new CreateVarietyLifecycleCommand(
            varietyId,
            new DateOnly(2026, 1, 1),
            [CreateValidStageInput(itemId)]);
        var createResp = await _client.PostAsJsonAsync("/api/variety-lifecycles", createCmd);
        var v1 = (await createResp.Content.ReadFromJsonAsync<CreateVarietyLifecycleResponseDto>(JsonOptions))!;

        var staleToken = Convert.ToBase64String([9, 9, 9, 9, 9, 9, 9, 9]);
        var updateCmd = new UpdateVarietyLifecycleRequest(
            new DateOnly(2026, 6, 1),
            staleToken,
            "Stale update attempt",
            [CreateValidStageInput(itemId)]);

        var response = await _client.PutAsJsonAsync($"/api/variety-lifecycles/{v1.Id}", updateCmd);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
    }

    [Test]
    public async Task Update_EffectiveDatePrecedesCurrent_Returns400()
    {
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var (orchardId, varietyId, itemId) = await SeedOrchardAndVarietyAsync(userId);

        var createCmd = new CreateVarietyLifecycleCommand(
            varietyId,
            new DateOnly(2026, 6, 1),
            [CreateValidStageInput(itemId)]);
        var createResp = await _client.PostAsJsonAsync("/api/variety-lifecycles", createCmd);
        var v1 = (await createResp.Content.ReadFromJsonAsync<CreateVarietyLifecycleResponseDto>(JsonOptions))!;

        var updateCmd = new UpdateVarietyLifecycleRequest(
            new DateOnly(2026, 5, 31), // before current effectiveDate
            v1.RowVersion,
            "Preceding date",
            [CreateValidStageInput(itemId)]);

        var response = await _client.PutAsJsonAsync($"/api/variety-lifecycles/{v1.Id}", updateCmd);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task SequentialVersionTransition_V1_V2_V3_SucceedsWithCorrectTokensAndQueries()
    {
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var (orchardId, varietyId, itemId) = await SeedOrchardAndVarietyAsync(userId);

        // 1. Create Version 1
        var createCmd = new CreateVarietyLifecycleCommand(
            varietyId,
            new DateOnly(2026, 1, 1),
            [CreateValidStageInput(itemId)]);
        var createResp = await _client.PostAsJsonAsync("/api/variety-lifecycles", createCmd);
        Assert.That(createResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var v1 = (await createResp.Content.ReadFromJsonAsync<CreateVarietyLifecycleResponseDto>(JsonOptions))!;
        Assert.That(v1.Version, Is.EqualTo(1));
        Assert.That(v1.IsCurrent, Is.True);

        using (var verifyScope1 = _factory.Services.CreateScope())
        {
            var dbVerify = verifyScope1.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var persistedV1 = await dbVerify.VarietyLifecycles.AsNoTracking().FirstOrDefaultAsync(l => l.Id == v1.Id);
            Assert.That(persistedV1, Is.Not.Null);
            Assert.That(v1.RowVersion, Is.EqualTo(Convert.ToBase64String(persistedV1!.RowVersion)));
        }

        // 2. Update to Version 2
        var updateCmd1 = new UpdateVarietyLifecycleRequest(
            new DateOnly(2026, 6, 1),
            v1.RowVersion,
            "Upgrade to V2",
            [CreateValidStageInput(itemId)]);
        var updateResp1 = await _client.PutAsJsonAsync($"/api/variety-lifecycles/{v1.Id}", updateCmd1);
        Assert.That(updateResp1.StatusCode, Is.EqualTo(HttpStatusCode.OK),
            () => $"Update v1 -> v2 failed. Diagnostic: {_diagnosticLoggerProvider.FormatDiagnostic()}");
        var v2 = (await updateResp1.Content.ReadFromJsonAsync<VarietyLifecycleDetailDto>(JsonOptions))!;
        Assert.That(v2.Version, Is.EqualTo(2));
        Assert.That(v2.IsCurrent, Is.True);
        Assert.That(v2.Id, Is.Not.EqualTo(v1.Id));

        using (var verifyScope2 = _factory.Services.CreateScope())
        {
            var dbVerify = verifyScope2.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var persistedV2 = await dbVerify.VarietyLifecycles.AsNoTracking().FirstOrDefaultAsync(l => l.Id == v2.Id);
            Assert.That(persistedV2, Is.Not.Null);
            Assert.That(v2.RowVersion, Is.EqualTo(Convert.ToBase64String(persistedV2!.RowVersion)));
        }

        // 3. Update to Version 3 using v2's committed rowVersion
        var updateCmd2 = new UpdateVarietyLifecycleRequest(
            new DateOnly(2026, 11, 1),
            v2.RowVersion,
            "Upgrade to V3",
            [CreateValidStageInput(itemId)]);
        var updateResp2 = await _client.PutAsJsonAsync($"/api/variety-lifecycles/{v2.Id}", updateCmd2);
        Assert.That(updateResp2.StatusCode, Is.EqualTo(HttpStatusCode.OK),
            () => $"Update v2 -> v3 failed. Diagnostic: {_diagnosticLoggerProvider.FormatDiagnostic()}");
        var v3 = (await updateResp2.Content.ReadFromJsonAsync<VarietyLifecycleDetailDto>(JsonOptions))!;
        Assert.That(v3.Version, Is.EqualTo(3));
        Assert.That(v3.IsCurrent, Is.True);

        using (var verifyScope3 = _factory.Services.CreateScope())
        {
            var dbVerify = verifyScope3.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var persistedV3 = await dbVerify.VarietyLifecycles.AsNoTracking().FirstOrDefaultAsync(l => l.Id == v3.Id);
            Assert.That(persistedV3, Is.Not.Null);
            Assert.That(v3.RowVersion, Is.EqualTo(Convert.ToBase64String(persistedV3!.RowVersion)));
        }

        // 4. Query current by variety -> returns V3
        var currentResp = await _client.GetAsync($"/api/variety-lifecycles/current?varietyId={varietyId}");
        Assert.That(currentResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var current = (await currentResp.Content.ReadFromJsonAsync<VarietyLifecycleDetailDto>(JsonOptions))!;
        Assert.That(current.Id, Is.EqualTo(v3.Id));
        Assert.That(current.Version, Is.EqualTo(3));
        Assert.That(current.IsCurrent, Is.True);

        // 5. Query version history -> returns all 3 versions sorted DESC
        var versionsResp = await _client.GetAsync($"/api/variety-lifecycles/{v3.Id}/versions");
        Assert.That(versionsResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var versions = (await versionsResp.Content.ReadFromJsonAsync<List<VarietyLifecycleVersionDto>>(JsonOptions))!;
        Assert.That(versions, Has.Count.EqualTo(3));
        Assert.That(versions[0].Version, Is.EqualTo(3));
        Assert.That(versions[0].IsCurrent, Is.True);
        Assert.That(versions[1].Version, Is.EqualTo(2));
        Assert.That(versions[1].IsCurrent, Is.False);
        Assert.That(versions[2].Version, Is.EqualTo(1));
        Assert.That(versions[2].IsCurrent, Is.False);

        // 6. Query paged summary -> returns V3
        lock (_factory.PublicationInterceptor.ExecutedCommands)
        {
            _factory.PublicationInterceptor.ExecutedCommands.Clear();
        }

        var pagedResp = await _client.GetAsync("/api/variety-lifecycles?pageNumber=1&pageSize=10");
        Assert.That(pagedResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var paged = (await pagedResp.Content.ReadFromJsonAsync<PaginatedList<VarietyLifecycleSummaryDto>>(JsonOptions))!;
        Assert.That(paged.Items, Has.Count.GreaterThanOrEqualTo(1));
        var summary = paged.Items.FirstOrDefault(s => s.VarietyId == varietyId);
        Assert.That(summary, Is.Not.Null);
        Assert.That(summary!.CurrentVersion, Is.EqualTo(3));

        List<string> capturedCommands;
        lock (_factory.PublicationInterceptor.ExecutedCommands)
        {
            capturedCommands = [.. _factory.PublicationInterceptor.ExecutedCommands];
        }

        var pagedQueryCommand = capturedCommands
            .FirstOrDefault(cmd =>
                cmd.Contains("VarietyLifecycles", StringComparison.OrdinalIgnoreCase) &&
                cmd.Contains("OFFSET", StringComparison.OrdinalIgnoreCase) &&
                cmd.Contains("FETCH", StringComparison.OrdinalIgnoreCase));

        Assert.That(pagedQueryCommand, Is.Not.Null, "Expected a paged SQL query on VarietyLifecycles with OFFSET/FETCH.");
        Assert.That(pagedQueryCommand, Does.Not.Contain("SELECT *"), "SQL query must not use SELECT *.");
        Assert.That(pagedQueryCommand, Does.Not.Match(@"SELECT\s+\[?\w+\]?\.\*"), "SQL query must not use table alias wildcard (e.g. [v].*).");
        Assert.That(pagedQueryCommand, Does.Contain("OFFSET").And.Contain("FETCH"), "SQL query must contain OFFSET/FETCH for pagination.");

        await TestContext.Out.WriteLineAsync($"[SQL Proof] Paged VarietyLifecycles query: {pagedQueryCommand}");

        // 7. Verify ChangeHistory recorded with Action == "Update" and satisfies CK_ChangeHistories_Action
        using var auditScope = _factory.Services.CreateScope();
        var auditDb = auditScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var v2Audit = await auditDb.ChangeHistories.FirstOrDefaultAsync(h => h.EntityId == v2.Id && h.Action == "Update");
        Assert.That(v2Audit, Is.Not.Null);
        Assert.That(v2Audit!.Reason, Is.EqualTo("Upgrade to V2"));
        Assert.That(v2Audit.ChangedBy, Is.EqualTo(userId));
        var v3Audit = await auditDb.ChangeHistories.FirstOrDefaultAsync(h => h.EntityId == v3.Id && h.Action == "Update");
        Assert.That(v3Audit, Is.Not.Null);
        Assert.That(v3Audit!.Reason, Is.EqualTo("Upgrade to V3"));
        Assert.That(v3Audit.ChangedBy, Is.EqualTo(userId));
    }

    [Test]
    public async Task MultiTenancy_OtherOrchardAccess_Returns404NotFound()
    {
        // Owner 1 creates lifecycle
        var (token1, _, _, _, user1) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token1);
        var (_, varietyId1, itemId1) = await SeedOrchardAndVarietyAsync(user1);

        var createCmd = new CreateVarietyLifecycleCommand(
            varietyId1,
            new DateOnly(2026, 1, 1),
            [CreateValidStageInput(itemId1)]);
        var createResp = await _client.PostAsJsonAsync("/api/variety-lifecycles", createCmd);
        var created = (await createResp.Content.ReadFromJsonAsync<CreateVarietyLifecycleResponseDto>(JsonOptions))!;

        // Owner 2 tries to access Owner 1's lifecycle -> 404
        var (token2, _, _, _, user2) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token2);
        await SeedOrchardAndVarietyAsync(user2);

        var getResp = await _client.GetAsync($"/api/variety-lifecycles/{created.Id}");
        Assert.That(getResp.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));

        var updateCmd = new UpdateVarietyLifecycleRequest(
            new DateOnly(2026, 2, 1),
            created.RowVersion,
            "Illegal update",
            [CreateValidStageInput(itemId1)]);
        var putResp = await _client.PutAsJsonAsync($"/api/variety-lifecycles/{created.Id}", updateCmd);
        Assert.That(putResp.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));

        var versionsResp = await _client.GetAsync($"/api/variety-lifecycles/{created.Id}/versions");
        Assert.That(versionsResp.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task Create_ConcurrentRequests_OnlyOneSucceedsAndOtherReturns409Conflict()
    {
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (orchardId, varietyId, itemId) = await SeedOrchardAndVarietyAsync(userId);

        var gate = new LifecycleConcurrencyGate();
        using var gatedFactory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
            {
                var descriptor = services.Single(s => s.ServiceType == typeof(IVarietyLifecycleRepository));
                services.Replace(ServiceDescriptor.Scoped<IVarietyLifecycleRepository>(provider =>
                {
                    var inner = (IVarietyLifecycleRepository)ActivatorUtilities.CreateInstance(provider, descriptor.ImplementationType!);
                    return new GatedVarietyLifecycleRepository(inner, createGate: gate);
                }));
            }));

        using var client1 = gatedFactory.CreateClient();
        using var client2 = gatedFactory.CreateClient();
        client1.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        client2.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var command = new CreateVarietyLifecycleCommand(
            varietyId,
            new DateOnly(2026, 11, 7),
            [CreateValidStageInput(itemId)]);

        Task<HttpResponseMessage>[] requests =
        [
            client1.PostAsJsonAsync("/api/variety-lifecycles", command),
            client2.PostAsJsonAsync("/api/variety-lifecycles", command)
        ];

        var responses = await Task.WhenAll(requests);
        using var resp1 = responses[0];
        using var resp2 = responses[1];

        HttpStatusCode[] expectedStatuses = [HttpStatusCode.Created, HttpStatusCode.Conflict];
        Assert.That(responses.Select(r => r.StatusCode), Is.EquivalentTo(expectedStatuses));

        var conflictResp = responses.Single(r => r.StatusCode == HttpStatusCode.Conflict);
        using var problem = JsonDocument.Parse(await conflictResp.Content.ReadAsStringAsync());
        Assert.That(problem.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("VarietyLifecycle.ActiveLifecycleAlreadyExists"));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var lifecycles = await db.VarietyLifecycles
            .Where(vl => vl.MemberOrchardId == orchardId && vl.VarietyId == varietyId)
            .ToListAsync();
        Assert.That(lifecycles, Has.Count.EqualTo(1));
        Assert.That(lifecycles[0].Version, Is.EqualTo(1));
        Assert.That(lifecycles[0].IsCurrent, Is.True);
    }

    [Test]
    public async Task Update_ConcurrentRequests_OnlyOneSucceedsAndOtherReturns409Conflict()
    {
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var (orchardId, varietyId, itemId) = await SeedOrchardAndVarietyAsync(userId);

        var createCmd = new CreateVarietyLifecycleCommand(
            varietyId,
            new DateOnly(2026, 1, 1),
            [CreateValidStageInput(itemId)]);
        var createResp = await _client.PostAsJsonAsync("/api/variety-lifecycles", createCmd);
        var v1 = (await createResp.Content.ReadFromJsonAsync<CreateVarietyLifecycleResponseDto>(JsonOptions))!;

        var gate = new LifecycleConcurrencyGate();
        using var gatedFactory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
            {
                var descriptor = services.Single(s => s.ServiceType == typeof(IVarietyLifecycleRepository));
                services.Replace(ServiceDescriptor.Scoped<IVarietyLifecycleRepository>(provider =>
                {
                    var inner = (IVarietyLifecycleRepository)ActivatorUtilities.CreateInstance(provider, descriptor.ImplementationType!);
                    return new GatedVarietyLifecycleRepository(inner, updateGate: gate);
                }));
            }));

        using var client1 = gatedFactory.CreateClient();
        using var client2 = gatedFactory.CreateClient();
        client1.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        client2.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var updateCmd1 = new UpdateVarietyLifecycleRequest(
            new DateOnly(2026, 6, 1),
            v1.RowVersion,
            "Concurrent race attempt 1",
            [CreateValidStageInput(itemId)]);
        var updateCmd2 = new UpdateVarietyLifecycleRequest(
            new DateOnly(2026, 7, 1),
            v1.RowVersion,
            "Concurrent race attempt 2",
            [CreateValidStageInput(itemId)]);

        Task<HttpResponseMessage>[] requests =
        [
            client1.PutAsJsonAsync($"/api/variety-lifecycles/{v1.Id}", updateCmd1),
            client2.PutAsJsonAsync($"/api/variety-lifecycles/{v1.Id}", updateCmd2)
        ];

        var responses = await Task.WhenAll(requests);
        using var resp1 = responses[0];
        using var resp2 = responses[1];

        HttpStatusCode[] expectedStatuses = [HttpStatusCode.OK, HttpStatusCode.Conflict];
        Assert.That(responses.Select(r => r.StatusCode), Is.EquivalentTo(expectedStatuses),
            () => $"Concurrent update failed. Diagnostic: {_diagnosticLoggerProvider.FormatDiagnostic()}");

        var conflictResp = responses.Single(r => r.StatusCode == HttpStatusCode.Conflict);
        using var problem = JsonDocument.Parse(await conflictResp.Content.ReadAsStringAsync());
        Assert.That(problem.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ConcurrencyConflict"));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var currentLifecycles = await db.VarietyLifecycles
            .Where(vl => vl.MemberOrchardId == orchardId && vl.VarietyId == varietyId && vl.IsCurrent)
            .ToListAsync();
        Assert.That(currentLifecycles, Has.Count.EqualTo(1));
        Assert.That(currentLifecycles[0].Version, Is.EqualTo(2));
    }

    [Test]
    public async Task HistoricalReferencePreservation_WhenUpdated_V1RemainsIntactAndUnchanged()
    {
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var (orchardId, varietyId, itemId) = await SeedOrchardAndVarietyAsync(userId);

        var createCmd = new CreateVarietyLifecycleCommand(
            varietyId,
            new DateOnly(2026, 1, 1),
            [
                new CreateLifecycleStageInput
                {
                    StageOrder = 1,
                    StageName = "V1 Kiến thiết cơ bản",
                    TechnicalGuidance = "Kỹ thuật v1",
                    SeasonalStages =
                    [
                        new CreateSeasonalStageInput
                        {
                            StageOrder = 1,
                            StageName = "V1 Mùa thuận",
                            CareActions =
                            [
                                new CreateCareActionInput
                                {
                                    CareType = "Watering",
                                    Recurrence = "Recurring",
                                    CycleIntervalDays = 7,
                                    Instructions = "Tưới nước v1",
                                    DefaultInventoryItemId = itemId,
                                    DefaultQuantity = 5.0m
                                }
                            ]
                        }
                    ]
                }
            ]);
        var createResp = await _client.PostAsJsonAsync("/api/variety-lifecycles", createCmd);
        var v1 = (await createResp.Content.ReadFromJsonAsync<CreateVarietyLifecycleResponseDto>(JsonOptions))!;

        // Retrieve V1 entity and child IDs from database to attach actual CropSeason and SeasonalCarePlan references
        Guid v1StageId;
        Guid v1SeasonalStageId;
        Guid v1CareActionId;
        Guid seasonId;
        Guid carePlanId;

        using (var setupScope = _factory.Services.CreateScope())
        {
            var db = setupScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var v1Db = await db.VarietyLifecycles
                .Include(vl => vl.Stages)
                    .ThenInclude(s => s.SeasonalStages)
                        .ThenInclude(ss => ss.CareActions)
                .SingleAsync(vl => vl.Id == v1.Id);

            var v1Stage = v1Db.Stages.Single();
            var v1SeasonalStage = v1Stage.SeasonalStages.Single();
            var v1CareAction = v1SeasonalStage.CareActions.Single();

            v1StageId = v1Stage.Id;
            v1SeasonalStageId = v1SeasonalStage.Id;
            v1CareActionId = v1CareAction.Id;

            var polygon = new Polygon(new LinearRing(
            [
                new Coordinate(106.6, 10.8),
                new Coordinate(106.7, 10.8),
                new Coordinate(106.7, 10.9),
                new Coordinate(106.6, 10.9),
                new Coordinate(106.6, 10.8)
            ])) { SRID = Zone.SridWgs84 };

            var zoneLegacyCode = ($"Z-{Guid.NewGuid():N}"[..20]).Trim().ToUpperInvariant();
            var zone = Zone.Create(orchardId, "Khu thử nghiệm", polygon);
            db.Zones.Add(zone);
            db.Entry(zone).Property<string>("ZoneCode").CurrentValue = zoneLegacyCode;
            await db.SaveChangesAsync();

            var seasonResult = CropSeason.Create(
                zone.Id,
                varietyId,
                v1StageId,
                v1.Id,
                v1SeasonalStageId,
                "Vụ mùa 2026",
                new DateOnly(2026, 1, 1),
                new DateOnly(2026, 12, 31),
                v1Db,
                zone);
            Assert.That(seasonResult.IsSuccess, Is.True);
            var season = seasonResult.Value;

            var planResult = season.ApplyCarePlan(v1Db, new DateOnly(2026, 1, 2));
            Assert.That(planResult.IsSuccess, Is.True);
            var carePlan = planResult.Value;

            db.CropSeasons.Add(season);
            await db.SaveChangesAsync();
            seasonId = season.Id;
            carePlanId = carePlan.Id;
        }

        // Update to V2 with a distinct payload (different stage name, instructions, quantity, days)
        var updateCmd = new UpdateVarietyLifecycleRequest(
            new DateOnly(2026, 7, 1),
            v1.RowVersion,
            "Cập nhật quy trình V2 năng suất cao",
            [
                new CreateLifecycleStageInput
                {
                    StageOrder = 1,
                    StageName = "V2 Kinh doanh rộ",
                    TechnicalGuidance = "Kỹ thuật v2 cải tiến",
                    SeasonalStages =
                    [
                        new CreateSeasonalStageInput
                        {
                            StageOrder = 1,
                            StageName = "V2 Mùa mưa",
                            CareActions =
                            [
                                new CreateCareActionInput
                                {
                                    CareType = "Fertilizing",
                                    Recurrence = "Recurring",
                                    CycleIntervalDays = 14,
                                    Instructions = "Bón phân hữu cơ vi sinh v2",
                                    DefaultInventoryItemId = itemId,
                                    DefaultQuantity = 10.0m
                                }
                            ]
                        }
                    ]
                }
            ]);
        var updateResp = await _client.PutAsJsonAsync($"/api/variety-lifecycles/{v1.Id}", updateCmd);
        Assert.That(updateResp.StatusCode, Is.EqualTo(HttpStatusCode.OK),
            () => $"Update to v2 failed. Diagnostic: {_diagnosticLoggerProvider.FormatDiagnostic()}");
        var v2Detail = (await updateResp.Content.ReadFromJsonAsync<VarietyLifecycleDetailDto>(JsonOptions))!;
        Assert.That(v2Detail.Version, Is.EqualTo(2));
        Assert.That(v2Detail.IsCurrent, Is.True);
        Assert.That(v2Detail.Id, Is.Not.EqualTo(v1.Id));

        // Read V1 detail via API -> returns historical state
        var getV1Resp = await _client.GetAsync($"/api/variety-lifecycles/{v1.Id}");
        Assert.That(getV1Resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var v1Detail = (await getV1Resp.Content.ReadFromJsonAsync<VarietyLifecycleDetailDto>(JsonOptions))!;
        Assert.That(v1Detail.Id, Is.EqualTo(v1.Id));
        Assert.That(v1Detail.Version, Is.EqualTo(1));
        Assert.That(v1Detail.IsCurrent, Is.False);
        Assert.That(v1Detail.Stages[0].StageName, Is.EqualTo("V1 Kiến thiết cơ bản"));
        Assert.That(v1Detail.Stages[0].SeasonalStages[0].StageName, Is.EqualTo("V1 Mùa thuận"));
        Assert.That(v1Detail.Stages[0].SeasonalStages[0].CareActions[0].Instructions, Is.EqualTo("Tưới nước v1"));

        // Verify database persistence: V1 child IDs and content unchanged, V2 has distinct new IDs, references intact
        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var v1DbCheck = await verifyDb.VarietyLifecycles
            .Include(vl => vl.Stages)
                .ThenInclude(s => s.SeasonalStages)
                    .ThenInclude(ss => ss.CareActions)
            .AsNoTracking()
            .SingleAsync(vl => vl.Id == v1.Id);

        Assert.That(v1DbCheck.IsCurrent, Is.False);
        Assert.That(v1DbCheck.Version, Is.EqualTo(1));
        Assert.That(v1DbCheck.Stages.Single().Id, Is.EqualTo(v1StageId));
        Assert.That(v1DbCheck.Stages.Single().StageName, Is.EqualTo("V1 Kiến thiết cơ bản"));
        Assert.That(v1DbCheck.Stages.Single().SeasonalStages.Single().Id, Is.EqualTo(v1SeasonalStageId));
        Assert.That(v1DbCheck.Stages.Single().SeasonalStages.Single().StageName, Is.EqualTo("V1 Mùa thuận"));
        Assert.That(v1DbCheck.Stages.Single().SeasonalStages.Single().CareActions.Single().Id, Is.EqualTo(v1CareActionId));
        Assert.That(v1DbCheck.Stages.Single().SeasonalStages.Single().CareActions.Single().Instructions, Is.EqualTo("Tưới nước v1"));

        var v2DbCheck = await verifyDb.VarietyLifecycles
            .Include(vl => vl.Stages)
                .ThenInclude(s => s.SeasonalStages)
                    .ThenInclude(ss => ss.CareActions)
            .AsNoTracking()
            .SingleAsync(vl => vl.Id == v2Detail.Id);

        Assert.That(v2DbCheck.IsCurrent, Is.True);
        Assert.That(v2DbCheck.Version, Is.EqualTo(2));
        Assert.That(v2DbCheck.Stages.Single().Id, Is.Not.EqualTo(v1StageId));
        Assert.That(v2DbCheck.Stages.Single().StageName, Is.EqualTo("V2 Kinh doanh rộ"));
        Assert.That(v2DbCheck.Stages.Single().SeasonalStages.Single().Id, Is.Not.EqualTo(v1SeasonalStageId));
        Assert.That(v2DbCheck.Stages.Single().SeasonalStages.Single().StageName, Is.EqualTo("V2 Mùa mưa"));
        Assert.That(v2DbCheck.Stages.Single().SeasonalStages.Single().CareActions.Single().Id, Is.Not.EqualTo(v1CareActionId));
        Assert.That(v2DbCheck.Stages.Single().SeasonalStages.Single().CareActions.Single().Instructions, Is.EqualTo("Bón phân hữu cơ vi sinh v2"));

        var seasonCheck = await verifyDb.CropSeasons.AsNoTracking().SingleAsync(s => s.Id == seasonId);
        Assert.That(seasonCheck.BaselineLifecycleId, Is.EqualTo(v1.Id));
        Assert.That(seasonCheck.CurrentLifecycleStageId, Is.EqualTo(v1StageId));
        Assert.That(seasonCheck.InitialSeasonalStageId, Is.EqualTo(v1SeasonalStageId));

        var carePlanCheck = await verifyDb.SeasonalCarePlans.AsNoTracking().SingleAsync(cp => cp.Id == carePlanId);
        Assert.That(carePlanCheck.CropSeasonId, Is.EqualTo(seasonId));
        Assert.That(carePlanCheck.AppliedLifecycleVersion, Is.EqualTo(1));
    }

    [Test]
    public async Task Update_WhenHistoryFails_RollsBackEntireTransactionCleanly()
    {
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var (orchardId, varietyId, itemId) = await SeedOrchardAndVarietyAsync(userId);

        var createCmd = new CreateVarietyLifecycleCommand(
            varietyId,
            new DateOnly(2026, 1, 1),
            [CreateValidStageInput(itemId)]);
        var createResp = await _client.PostAsJsonAsync("/api/variety-lifecycles", createCmd);
        var v1 = (await createResp.Content.ReadFromJsonAsync<CreateVarietyLifecycleResponseDto>(JsonOptions))!;

        int stageCountBefore;
        int seasonalStageCountBefore;
        int careActionCountBefore;
        int auditCountBefore;
        Guid v1StageIdBefore;
        List<Guid> versionUpdateAuditsBefore;

        using (var preScope = _factory.Services.CreateScope())
        {
            var db = preScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var v1Db = await db.VarietyLifecycles
                .Include(vl => vl.Stages)
                    .ThenInclude(s => s.SeasonalStages)
                        .ThenInclude(ss => ss.CareActions)
                .AsNoTracking()
                .SingleAsync(vl => vl.Id == v1.Id);

            stageCountBefore = v1Db.Stages.Count;
            seasonalStageCountBefore = v1Db.Stages.SelectMany(s => s.SeasonalStages).Count();
            careActionCountBefore = v1Db.Stages.SelectMany(s => s.SeasonalStages).SelectMany(ss => ss.CareActions).Count();
            v1StageIdBefore = v1Db.Stages.First().Id;
            auditCountBefore = await db.ChangeHistories.CountAsync(h => h.EntityId == v1.Id);
            versionUpdateAuditsBefore = await db.ChangeHistories
                .Where(h => h.Action == "Update" && h.ChangedBy == userId)
                .Select(h => h.Id)
                .ToListAsync();
        }

        var loggerProvider = new TestExceptionCapturingLoggerProvider();
        using var failingFactory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<ILoggerProvider>(loggerProvider);
                services.AddSingleton<ILogEventSink>(loggerProvider);
                services.Replace(ServiceDescriptor.Scoped<IChangeHistoryRepository, InvalidActorHistoryRepository>());
            }));

        using var client = failingFactory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var updateCmd = new UpdateVarietyLifecycleRequest(
            new DateOnly(2026, 6, 1),
            v1.RowVersion,
            "This update will rollback",
            [CreateValidStageInput(itemId)]);

        var response = await client.PutAsJsonAsync($"/api/variety-lifecycles/{v1.Id}", updateCmd);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));

        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(problem.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Common.UnexpectedError"));

        Assert.That(loggerProvider.LastException, Is.Not.Null);
        var baseEx = loggerProvider.LastException!.GetBaseException();
        Assert.That(baseEx, Is.InstanceOf<Microsoft.Data.SqlClient.SqlException>());
        Assert.That(baseEx.Message, Does.Contain("FK_ChangeHistories_Users_ChangedBy"));

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var lifecycles = await verifyDb.VarietyLifecycles
            .Where(vl => vl.MemberOrchardId == orchardId && vl.VarietyId == varietyId)
            .ToListAsync();
        Assert.That(lifecycles, Has.Count.EqualTo(1));
        Assert.That(lifecycles[0].Id, Is.EqualTo(v1.Id));
        Assert.That(lifecycles[0].IsCurrent, Is.True);
        Assert.That(lifecycles[0].Version, Is.EqualTo(1));

        var v1After = await verifyDb.VarietyLifecycles
            .Include(vl => vl.Stages)
                .ThenInclude(s => s.SeasonalStages)
                    .ThenInclude(ss => ss.CareActions)
            .AsNoTracking()
            .SingleAsync(vl => vl.Id == v1.Id);

        Assert.That(v1After.Stages, Has.Count.EqualTo(stageCountBefore));
        Assert.That(v1After.Stages.SelectMany(s => s.SeasonalStages).Count(), Is.EqualTo(seasonalStageCountBefore));
        Assert.That(v1After.Stages.SelectMany(s => s.SeasonalStages).SelectMany(ss => ss.CareActions).Count(), Is.EqualTo(careActionCountBefore));
        Assert.That(v1After.Stages.First().Id, Is.EqualTo(v1StageIdBefore));

        var auditCountAfter = await verifyDb.ChangeHistories.CountAsync(h => h.EntityId == v1.Id);
        Assert.That(auditCountAfter, Is.EqualTo(auditCountBefore));

        var v2LifecycleCount = await verifyDb.VarietyLifecycles.CountAsync(vl => vl.MemberOrchardId == orchardId && vl.VarietyId == varietyId && vl.Version == 2);
        Assert.That(v2LifecycleCount, Is.EqualTo(0));

        var versionUpdateAuditsAfter = await verifyDb.ChangeHistories
            .Where(h => h.Action == "Update" && h.ChangedBy == userId)
            .Select(h => h.Id)
            .ToListAsync();
        Assert.That(versionUpdateAuditsAfter, Is.EquivalentTo(versionUpdateAuditsBefore));
    }

    [Test]
    public async Task Update_WithInventoryItemReference_PopulatesUnitMetadataMatchingGetDetail()
    {
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var (orchardId, varietyId, _) = await SeedOrchardAndVarietyAsync(userId);

        Guid distinctItemId;
        string distinctItemName = $"Special NPK {Guid.NewGuid():N}"[..30];
        string distinctUnitCode = $"U_{Guid.NewGuid():N}"[..10].ToUpperInvariant();
        string distinctUnitName = $"Pack {Guid.NewGuid():N}"[..25];

        // Seed distinct unit and inventory item in an isolated scope that is immediately disposed
        using (var seedScope = _factory.Services.CreateScope())
        {
            var seedDb = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var unit = Unit.Create(distinctUnitCode, distinctUnitName);
            seedDb.Units.Add(unit);

            var item = InventoryItem.CreateConsumableMaterial(
                orchardId,
                distinctItemName,
                unit.Id).Value;
            seedDb.InventoryItems.Add(item);
            await seedDb.SaveChangesAsync();

            distinctItemId = item.Id;
        }

        // 1. Create V1 via POST
        var createCmd = new CreateVarietyLifecycleCommand(
            varietyId,
            new DateOnly(2026, 1, 1),
            [CreateValidStageInput()]);

        var postResp = await client.PostAsJsonAsync("/api/variety-lifecycles", createCmd);
        Assert.That(postResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var v1 = (await postResp.Content.ReadFromJsonAsync<CreateVarietyLifecycleResponseDto>(JsonOptions))!;

        // 2. Query V1 GET to obtain fresh committed rowVersion
        var getV1Resp = await client.GetAsync($"/api/variety-lifecycles/{v1.Id}");
        Assert.That(getV1Resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var v1Detail = (await getV1Resp.Content.ReadFromJsonAsync<VarietyLifecycleDetailDto>(JsonOptions))!;

        // 3. PUT V2 referencing the distinct inventory item with quantity 3.75
        var updateCmd = new UpdateVarietyLifecycleRequest(
            new DateOnly(2026, 7, 1),
            v1Detail.RowVersion,
            "Update with inventory item unit metadata",
            [
                new CreateLifecycleStageInput
                {
                    StageOrder = 1,
                    StageName = "Vegetative",
                    TechnicalGuidance = "Apply special fertilizer",
                    SeasonalStages =
                    [
                        new CreateSeasonalStageInput
                        {
                            StageOrder = 1,
                            StageName = "Early vegetative",
                            CareActions =
                            [
                                new CreateCareActionInput
                                {
                                    CareType = "Fertilizing",
                                    Recurrence = "OneTime",
                                    Milestone = "Day 14",
                                    Instructions = "Apply evenly around base",
                                    DefaultInventoryItemId = distinctItemId,
                                    DefaultQuantity = 3.7500m
                                }
                            ]
                        }
                    ]
                }
            ]);

        var putResp = await client.PutAsJsonAsync($"/api/variety-lifecycles/{v1.Id}", updateCmd);
        Assert.That(putResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var putDetail = (await putResp.Content.ReadFromJsonAsync<VarietyLifecycleDetailDto>(JsonOptions))!;

        var putAction = putDetail.Stages[0].SeasonalStages[0].CareActions[0];
        Assert.That(putAction.DefaultInventoryItemId, Is.EqualTo(distinctItemId));
        Assert.That(putAction.DefaultItemName, Is.EqualTo(distinctItemName));
        Assert.That(putAction.UnitCode, Is.EqualTo(distinctUnitCode));
        Assert.That(putAction.UnitName, Is.EqualTo(distinctUnitName));
        Assert.That(putAction.DefaultQuantity, Is.EqualTo(3.7500m));

        // 4. Verify GET detail matches PUT response metadata exactly
        var getV2Resp = await client.GetAsync($"/api/variety-lifecycles/{putDetail.Id}");
        Assert.That(getV2Resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var getDetail = (await getV2Resp.Content.ReadFromJsonAsync<VarietyLifecycleDetailDto>(JsonOptions))!;
        var getAction = getDetail.Stages[0].SeasonalStages[0].CareActions[0];

        Assert.That(getAction.DefaultInventoryItemId, Is.EqualTo(distinctItemId));
        Assert.That(getAction.DefaultItemName, Is.EqualTo(distinctItemName));
        Assert.That(getAction.UnitCode, Is.EqualTo(distinctUnitCode));
        Assert.That(getAction.UnitName, Is.EqualTo(distinctUnitName));
        Assert.That(getAction.DefaultQuantity, Is.EqualTo(3.7500m));
    }

    [Test]
    public async Task Update_MissingRowVersion_Returns400ProblemDetailsWithRowVersionRequired()
    {
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var (orchardId, varietyId, itemId) = await SeedOrchardAndVarietyAsync(userId);

        var createCmd = new CreateVarietyLifecycleCommand(
            varietyId,
            new DateOnly(2026, 11, 7),
            [CreateValidStageInput(itemId)]);
        var createResp = await _client.PostAsJsonAsync("/api/variety-lifecycles", createCmd);
        Assert.That(createResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var created = (await createResp.Content.ReadFromJsonAsync<CreateVarietyLifecycleResponseDto>(JsonOptions))!;

        var updateReq = new UpdateVarietyLifecycleRequest(
            new DateOnly(2026, 12, 1),
            string.Empty,
            "Missing rowVersion",
            [CreateValidStageInput(itemId)]);

        var updateResp = await _client.PutAsJsonAsync($"/api/variety-lifecycles/{created.Id}", updateReq);
        Assert.That(updateResp.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(updateResp.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));

        var problem = await updateResp.Content.ReadFromJsonAsync<JsonElement>();
        var problemString = problem.ToString();
        Assert.That(problemString, Does.Contain(VarietyLifecycleValidationCodes.RowVersionRequired));
        Assert.That(problemString, Does.Not.Contain(VarietyLifecycleValidationCodes.RowVersionInvalid));
    }

    [Test]
    public async Task Update_MalformedRowVersion_Returns400ProblemDetailsWithRowVersionInvalid()
    {
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var (orchardId, varietyId, itemId) = await SeedOrchardAndVarietyAsync(userId);

        var createCmd = new CreateVarietyLifecycleCommand(
            varietyId,
            new DateOnly(2026, 11, 7),
            [CreateValidStageInput(itemId)]);
        var createResp = await _client.PostAsJsonAsync("/api/variety-lifecycles", createCmd);
        Assert.That(createResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var created = (await createResp.Content.ReadFromJsonAsync<CreateVarietyLifecycleResponseDto>(JsonOptions))!;

        var updateReq = new UpdateVarietyLifecycleRequest(
            new DateOnly(2026, 12, 1),
            "not-valid-base64!",
            "Malformed rowVersion",
            [CreateValidStageInput(itemId)]);

        var updateResp = await _client.PutAsJsonAsync($"/api/variety-lifecycles/{created.Id}", updateReq);
        Assert.That(updateResp.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(updateResp.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));

        var problem = await updateResp.Content.ReadFromJsonAsync<JsonElement>();
        var problemString = problem.ToString();
        Assert.That(problemString, Does.Contain(VarietyLifecycleValidationCodes.RowVersionInvalid));
    }

    [Test]
    public async Task Create_InvalidNestedInputs_Returns400ProblemDetailsWithExpectedErrorCodes()
    {
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var (orchardId, varietyId, itemId) = await SeedOrchardAndVarietyAsync(userId);

        // Case 1: decimal.MaxValue in DefaultQuantity -> must return 400 (not 500 OverflowException!)
        var maxDecimalStage = CreateValidStageInput(itemId, decimal.MaxValue);

        var cmdMaxDecimal = new CreateVarietyLifecycleCommand(varietyId, new DateOnly(2026, 11, 7), [maxDecimalStage]);
        var respMaxDecimal = await _client.PostAsJsonAsync("/api/variety-lifecycles", cmdMaxDecimal);
        Assert.That(respMaxDecimal.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(respMaxDecimal.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        var probMax = (await respMaxDecimal.Content.ReadFromJsonAsync<JsonElement>()).ToString();
        Assert.That(probMax, Does.Contain(VarietyLifecycleValidationCodes.DefaultQuantityInvalid));
        Assert.That(probMax, Does.Not.Contain(VarietyLifecycleValidationCodes.DefaultQuantityScalePrecision));

        // Case 2: scale precision exceeded (5 decimal places) -> returns 400
        var precisionStage = CreateValidStageInput(itemId, 1.12345m);

        var cmdPrecision = new CreateVarietyLifecycleCommand(varietyId, new DateOnly(2026, 11, 7), [precisionStage]);
        var respPrecision = await _client.PostAsJsonAsync("/api/variety-lifecycles", cmdPrecision);
        Assert.That(respPrecision.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        var probPrecision = (await respPrecision.Content.ReadFromJsonAsync<JsonElement>()).ToString();
        Assert.That(probPrecision, Does.Contain(VarietyLifecycleValidationCodes.DefaultQuantityScalePrecision));

        // Case 3: null element in SeasonalStages -> returns 400
        var nullElementStage = new CreateLifecycleStageInput
        {
            StageOrder = 1,
            StageName = "Stage 1",
            SeasonalStages = [null!]
        };
        var cmdNullElement = new CreateVarietyLifecycleCommand(varietyId, new DateOnly(2026, 11, 7), [nullElementStage]);
        var respNullElement = await _client.PostAsJsonAsync("/api/variety-lifecycles", cmdNullElement);
        Assert.That(respNullElement.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        var probNull = (await respNullElement.Content.ReadFromJsonAsync<JsonElement>()).ToString();
        Assert.That(probNull, Does.Contain(VarietyLifecycleValidationCodes.SeasonalStagesElementRequired));
    }

    [Test]
    public async Task Create_WithCrossOrchardInventoryItem_Returns404MaskingNotFound()
    {
        var (token1, _, _, _, user1) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (token2, _, _, _, user2) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);

        var (orchard1, variety1, item1) = await SeedOrchardAndVarietyAsync(user1);
        var (orchard2, variety2, item2Foreign) = await SeedOrchardAndVarietyAsync(user2);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token1);

        // User 1 tries to reference User 2's inventory item
        var command = new CreateVarietyLifecycleCommand(
            variety1,
            new DateOnly(2026, 11, 7),
            [CreateValidStageInput(item2Foreign)]);

        var response = await _client.PostAsJsonAsync("/api/variety-lifecycles", command);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));

        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        var problemString = problem.ToString();
        Assert.That(problemString, Does.Contain(InventoryItemErrors.NotFoundCode));
    }

    [Test]
    public async Task OpenApiContract_UpdateVarietyLifecycleRequest_ReasonIsNotRequired()
    {
        var response = await _client.GetAsync("/openapi/v1.json");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        var schemas = json.GetProperty("components").GetProperty("schemas");
        Assert.That(schemas.TryGetProperty("UpdateVarietyLifecycleRequest", out var requestSchema), Is.True);

        Assert.That(requestSchema.TryGetProperty("required", out var requiredArray), Is.True);
        var requiredFields = requiredArray.EnumerateArray().Select(e => e.GetString()!).ToList();

        Assert.That(requiredFields, Does.Contain("effectiveDate"));
        Assert.That(requiredFields, Does.Contain("rowVersion"));
        Assert.That(requiredFields, Does.Contain("stages"));
        Assert.That(requiredFields, Does.Not.Contain("reason"),
            "UpdateVarietyLifecycleRequest.reason must NOT be marked required in OpenAPI per SPEC §4/5");
    }

    private sealed class DiagnosticWebApplicationFactory(TestExceptionCapturingLoggerProvider loggerProvider)
        : CustomWebApplicationFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<ILoggerProvider>(loggerProvider);
                services.AddSingleton<ILogEventSink>(loggerProvider);
            });
        }
    }

    private sealed class LifecycleConcurrencyGate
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

    private sealed class GatedVarietyLifecycleRepository(
        IVarietyLifecycleRepository inner,
        LifecycleConcurrencyGate? createGate = null,
        LifecycleConcurrencyGate? updateGate = null) : IVarietyLifecycleRepository
    {
        public Task<VarietyLifecycle?> GetByIdAsync(Guid id, CancellationToken ct = default)
            => inner.GetByIdAsync(id, ct);

        public async Task<VarietyLifecycle?> GetWithStagesByIdAsync(Guid id, CancellationToken ct = default)
        {
            var match = await inner.GetWithStagesByIdAsync(id, ct);
            if (updateGate != null)
            {
                await updateGate.WaitAsync(ct);
            }
            return match;
        }

        public async Task<VarietyLifecycle?> GetCurrentByOrchardAndVarietyAsync(Guid memberOrchardId, Guid varietyId, CancellationToken ct = default)
        {
            var match = await inner.GetCurrentByOrchardAndVarietyAsync(memberOrchardId, varietyId, ct);
            if (createGate != null)
            {
                await createGate.WaitAsync(ct);
            }
            return match;
        }

        public Task<bool> ExistsVersionAsync(Guid memberOrchardId, Guid varietyId, int version, CancellationToken ct = default)
            => inner.ExistsVersionAsync(memberOrchardId, varietyId, version, ct);

        public Task AddAsync(VarietyLifecycle lifecycle, CancellationToken ct = default)
            => inner.AddAsync(lifecycle, ct);

        public void SetOriginalRowVersion(VarietyLifecycle lifecycle, byte[] rowVersion)
            => inner.SetOriginalRowVersion(lifecycle, rowVersion);
    }

    private sealed class TestExceptionCapturingLoggerProvider : ILoggerProvider, ILogEventSink
    {
        private readonly List<Exception> _exceptions = [];
        private readonly object _lock = new();

        public void Emit(LogEvent logEvent)
        {
            if (logEvent.Exception != null)
            {
                RecordException(logEvent.Exception);
                var baseEx = logEvent.Exception.GetBaseException();
                var sqlNumber = (baseEx as Microsoft.Data.SqlClient.SqlException)?.Number;
                TestContext.Out.WriteLine($"[DIAGNOSTIC_SINK] Exception={logEvent.Exception.GetType().FullName}: {logEvent.Exception.Message} | Inner={logEvent.Exception.InnerException?.GetType().FullName}: {logEvent.Exception.InnerException?.Message} | Base={baseEx.GetType().FullName}: {baseEx.Message} | SqlNumber={sqlNumber}");
                TestContext.Out.WriteLine($"[DIAGNOSTIC_SINK] Stack={logEvent.Exception.StackTrace}");
            }
        }

        public Exception? LastException
        {
            get
            {
                lock (_lock)
                {
                    return _exceptions.LastOrDefault();
                }
            }
        }

        public IReadOnlyList<Exception> AllExceptions
        {
            get
            {
                lock (_lock)
                {
                    return _exceptions.ToList();
                }
            }
        }

        public void Clear()
        {
            lock (_lock)
            {
                _exceptions.Clear();
            }
        }

        public void RecordException(Exception ex)
        {
            lock (_lock)
            {
                _exceptions.Add(ex);
            }
        }

        public string FormatDiagnostic()
        {
            lock (_lock)
            {
                if (_exceptions.Count == 0)
                {
                    return "No server exception was logged.";
                }

                var last = _exceptions.Last();
                var baseEx = last.GetBaseException();
                var sqlEx = baseEx as Microsoft.Data.SqlClient.SqlException;
                var sqlNumber = sqlEx?.Number;
                return $"Type={last.GetType().FullName} | Message={last.Message} | InnerType={last.InnerException?.GetType().FullName} | InnerMessage={last.InnerException?.Message} | BaseType={baseEx.GetType().FullName} | BaseMessage={baseEx.Message} | SqlNumber={sqlNumber} | Stack={last.StackTrace}";
            }
        }

        public ILogger CreateLogger(string categoryName) => new TestExceptionLogger(this);

        public void Dispose() { }

        private sealed class TestExceptionLogger(TestExceptionCapturingLoggerProvider provider) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Error;
            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                if (exception != null)
                {
                    provider.RecordException(exception);
                    var baseEx = exception.GetBaseException();
                    var sqlNumber = (baseEx as Microsoft.Data.SqlClient.SqlException)?.Number;
                    TestContext.Out.WriteLine($"[DIAGNOSTIC_LOGGER] Exception={exception.GetType().FullName}: {exception.Message} | Inner={exception.InnerException?.GetType().FullName}: {exception.InnerException?.Message} | Base={baseEx.GetType().FullName}: {baseEx.Message} | SqlNumber={sqlNumber}");
                    TestContext.Out.WriteLine($"[DIAGNOSTIC_LOGGER] Stack={exception.StackTrace}");
                }
            }
        }
    }

    private sealed class InvalidActorHistoryRepository(ApplicationDbContext context) : IChangeHistoryRepository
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

    private async Task<(Guid OrchardId, Guid VarietyId, Guid ItemId)> SeedOrchardAndVarietyAsync(Guid ownerId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var orchardLegacyCode = $"ORC-{Guid.NewGuid():N}"[..20].Trim().ToUpperInvariant();
        var orchard = MemberOrchard.Create(
            $"Owner Orchard {Guid.NewGuid():N}"[..30],
            "123 Farm Rd",
            ownerId: ownerId);
        db.MemberOrchards.Add(orchard);
        db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = orchardLegacyCode;

        var fruitType = FruitType.Create($"Fruit-{Guid.NewGuid():N}");
        db.FruitTypes.Add(fruitType);
        db.Entry(fruitType).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT-{Guid.NewGuid():N}");

        var variety = Variety.Create(
            fruitType.Id,
            $"Variety-{Guid.NewGuid():N}",
            "Description");
        db.Varieties.Add(variety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VAR-{Guid.NewGuid():N}");

        var unit = Unit.Create($"U-{Guid.NewGuid():N}", $"Unit-{Guid.NewGuid():N}");
        db.Units.Add(unit);

        var item = InventoryItem.CreateConsumableMaterial(
            orchard.Id,
            "Organic Fertilizer",
            unit.Id).Value;
        db.InventoryItems.Add(item);

        await db.SaveChangesAsync();

        return (orchard.Id, variety.Id, item.Id);
    }

    private static CreateLifecycleStageInput CreateValidStageInput(Guid? itemId = null, decimal? defaultQuantity = null) =>
        new()
        {
            StageOrder = 1,
            StageName = "Vegetative",
            TechnicalGuidance = "Monitor water levels",
            SeasonalStages =
            [
                new CreateSeasonalStageInput
                {
                    StageOrder = 1,
                    StageName = "Early vegetative",
                    CareActions =
                    [
                        new CreateCareActionInput
                        {
                            CareType = "Watering",
                            Recurrence = "Recurring",
                            CycleIntervalDays = 7,
                            Milestone = null,
                            Instructions = "Irrigate 10L per tree",
                            DefaultInventoryItemId = itemId,
                            DefaultQuantity = defaultQuantity ?? (itemId.HasValue ? 2.5m : null)
                        }
                    ]
                }
            ]
        };
}
