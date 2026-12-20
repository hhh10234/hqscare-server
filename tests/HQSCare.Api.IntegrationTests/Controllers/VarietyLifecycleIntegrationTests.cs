using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.VarietyLifecycles.Commands.CreateVarietyLifecycle;
using HQSCare.Application.Features.VarietyLifecycles.Contracts;
#if !NAME_KEY_DROP
using HQSCare.Application.Common.Helpers;
#endif
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using HQSCare.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using NetTopologySuite.Geometries;
using NUnit.Framework;
using Serilog.Core;
using Serilog.Events;
using HQSCare.Application.Features.VarietyLifecycles.Validation;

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

        using var acknowledgeResp = await _client.PostAsync($"/api/variety-lifecycles/{Guid.NewGuid()}/acknowledge-adoption", null);
        using var exceptionsResp = await _client.GetAsync("/api/variety-lifecycles/exceptions");
        using var reviewResp = await _client.PostAsJsonAsync($"/api/variety-lifecycles/exceptions/{Guid.NewGuid()}/review", new { });
        Assert.Multiple(() =>
        {
            Assert.That(acknowledgeResp.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
            Assert.That(exceptionsResp.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
            Assert.That(reviewResp.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        });
    }

    [Test]
    public async Task Endpoints_WhenForbiddenRole_Return403()
    {
        var (ownerToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var representativeToken = await _client.GetAdminTokenAsync(_factory);
        var lifecycleId = Guid.NewGuid();

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
        using var createResponse = await _client.PostAsJsonAsync("/api/variety-lifecycles", new { });
        using var updateResponse = await _client.PutAsJsonAsync($"/api/variety-lifecycles/{lifecycleId}", new { });
        using var exceptionsResponse = await _client.GetAsync("/api/variety-lifecycles/exceptions");
        using var reviewResponse = await _client.PostAsJsonAsync($"/api/variety-lifecycles/exceptions/{Guid.NewGuid()}/review", new { });

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", representativeToken);
        using var acknowledgeResponse = await _client.PostAsync($"/api/variety-lifecycles/{lifecycleId}/acknowledge-adoption", null);

        Assert.Multiple(() =>
        {
            Assert.That(createResponse.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
            Assert.That(updateResponse.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
            Assert.That(exceptionsResponse.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
            Assert.That(reviewResponse.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
            Assert.That(acknowledgeResponse.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        });
    }

    [Test]
    public async Task Create_ValidPayload_Returns201AndLocationAndCommittedRowVersion()
    {
        var (ownerToken, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (coopToken, _, _, _, coopUserId) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _ = ownerToken;
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", coopToken);

        var (orchardId, varietyId, productId) = await SeedOrchardAndVarietyAsync(ownerId);

        var command = CreateValidPostCommand(varietyId, new DateOnly(2026, 11, 7), [CreateValidStageInput(productId)]);

        var response = await _client.PostAsJsonAsync("/api/variety-lifecycles", command);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        var created = await response.Content.ReadFromJsonAsync<CreateVarietyLifecycleResponse>(JsonOptions);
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
        Assert.That(history.ChangedBy, Is.EqualTo(coopUserId));
    }

    [Test]
    public async Task Create_DuplicateActiveLifecycle_Returns409Conflict()
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (coopToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", coopToken);

        var (_, varietyId, productId) = await SeedOrchardAndVarietyAsync(ownerId);

        var command = CreateValidPostCommand(varietyId, new DateOnly(2026, 11, 7), [CreateValidStageInput(productId)]);

        var response1 = await _client.PostAsJsonAsync("/api/variety-lifecycles", command);
        Assert.That(response1.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        var response2 = await _client.PostAsJsonAsync("/api/variety-lifecycles", command);
        Assert.That(response2.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
    }

    [Test]
    public async Task Update_HistoricalRouteGuard_Returns409Conflict()
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (coopToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", coopToken);

        var (_, varietyId, productId) = await SeedOrchardAndVarietyAsync(ownerId);

        // 1. Create v1
        var createCmd = CreateValidPostCommand(varietyId, new DateOnly(2026, 1, 1), [CreateValidStageInput(productId)]);
        var createResp = await _client.PostAsJsonAsync("/api/variety-lifecycles", createCmd);
        Assert.That(createResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var v1 = (await createResp.Content.ReadFromJsonAsync<CreateVarietyLifecycleResponse>(JsonOptions))!;

        // 2. Update v1 -> creates v2
        var updateCmd1 = CreateValidUpdateRequest(
            new DateOnly(2026, 6, 1),
            v1.RowVersion,
            "Creating version 2",
            [CreateValidStageInput(productId)]);
        var updateResp1 = await _client.PutAsJsonAsync($"/api/variety-lifecycles/{v1.Id}", updateCmd1);
        Assert.That(updateResp1.StatusCode, Is.EqualTo(HttpStatusCode.OK),
            () => $"Update v1 -> v2 failed. Diagnostic: {_diagnosticLoggerProvider.FormatDiagnostic()}");

        // 3. Attempting to update historical v1 again must be rejected with 409 CannotUpdateHistoricalVersion
        var getV1 = await _client.GetAsync($"/api/variety-lifecycles/{v1.Id}");
        var v1Detail = (await getV1.Content.ReadFromJsonAsync<VarietyLifecycleDetailResponse>(JsonOptions))!;
        Assert.That(v1Detail.IsCurrent, Is.False);

        var updateCmdHistorical = CreateValidUpdateRequest(
            new DateOnly(2026, 7, 1),
            v1Detail.RowVersion, // Even with fresh rowVersion of historical version
            "Branching from historical version",
            [CreateValidStageInput(productId)]);
        var updateRespHistorical = await _client.PutAsJsonAsync($"/api/variety-lifecycles/{v1.Id}", updateCmdHistorical);
        Assert.That(updateRespHistorical.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
    }

    [Test]
    public async Task Update_ConcurrencyConflict_WhenRowVersionMismatch_Returns409()
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (coopToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", coopToken);

        var (_, varietyId, productId) = await SeedOrchardAndVarietyAsync(ownerId);

        var createCmd = CreateValidPostCommand(varietyId, new DateOnly(2026, 1, 1), [CreateValidStageInput(productId)]);
        var createResp = await _client.PostAsJsonAsync("/api/variety-lifecycles", createCmd);
        var v1 = (await createResp.Content.ReadFromJsonAsync<CreateVarietyLifecycleResponse>(JsonOptions))!;

        var staleToken = Convert.ToBase64String([9, 9, 9, 9, 9, 9, 9, 9]);
        var updateCmd = CreateValidUpdateRequest(
            new DateOnly(2026, 6, 1),
            staleToken,
            "Stale update attempt",
            [CreateValidStageInput(productId)]);

        var response = await _client.PutAsJsonAsync($"/api/variety-lifecycles/{v1.Id}", updateCmd);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
    }

    [Test]
    public async Task Update_EffectiveDatePrecedesCurrent_Returns400()
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (coopToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", coopToken);

        var (_, varietyId, productId) = await SeedOrchardAndVarietyAsync(ownerId);

        var createCmd = CreateValidPostCommand(varietyId, new DateOnly(2026, 6, 1), [CreateValidStageInput(productId)]);
        var createResp = await _client.PostAsJsonAsync("/api/variety-lifecycles", createCmd);
        var v1 = (await createResp.Content.ReadFromJsonAsync<CreateVarietyLifecycleResponse>(JsonOptions))!;

        var updateCmd = CreateValidUpdateRequest(
            new DateOnly(2026, 5, 31), // before current effectiveDate
            v1.RowVersion,
            "Preceding date",
            [CreateValidStageInput(productId)]);

        var response = await _client.PutAsJsonAsync($"/api/variety-lifecycles/{v1.Id}", updateCmd);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task SequentialVersionTransition_V1_V2_V3_SucceedsWithCorrectTokensAndQueries()
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var (_, varietyId, productId) = await SeedOrchardAndVarietyAsync(ownerId);

        // 1. Create Version 1
        var createCmd = CreateValidPostCommand(varietyId, new DateOnly(2026, 1, 1), [CreateValidStageInput(productId)]);
        var createResp = await _client.PostAsJsonAsync("/api/variety-lifecycles", createCmd);
        Assert.That(createResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var v1 = (await createResp.Content.ReadFromJsonAsync<CreateVarietyLifecycleResponse>(JsonOptions))!;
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
        var updateCmd1 = CreateValidUpdateRequest(
            new DateOnly(2026, 6, 1),
            v1.RowVersion,
            "Upgrade to V2",
            [CreateValidStageInput(productId)]);
        var updateResp1 = await _client.PutAsJsonAsync($"/api/variety-lifecycles/{v1.Id}", updateCmd1);
        Assert.That(updateResp1.StatusCode, Is.EqualTo(HttpStatusCode.OK),
            () => $"Update v1 -> v2 failed. Diagnostic: {_diagnosticLoggerProvider.FormatDiagnostic()}");
        var v2 = (await updateResp1.Content.ReadFromJsonAsync<VarietyLifecycleDetailResponse>(JsonOptions))!;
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
        var updateCmd2 = CreateValidUpdateRequest(
            new DateOnly(2026, 11, 1),
            v2.RowVersion,
            "Upgrade to V3",
            [CreateValidStageInput(productId)]);
        var updateResp2 = await _client.PutAsJsonAsync($"/api/variety-lifecycles/{v2.Id}", updateCmd2);
        Assert.That(updateResp2.StatusCode, Is.EqualTo(HttpStatusCode.OK),
            () => $"Update v2 -> v3 failed. Diagnostic: {_diagnosticLoggerProvider.FormatDiagnostic()}");
        var v3 = (await updateResp2.Content.ReadFromJsonAsync<VarietyLifecycleDetailResponse>(JsonOptions))!;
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
        var current = (await currentResp.Content.ReadFromJsonAsync<VarietyLifecycleDetailResponse>(JsonOptions))!;
        Assert.That(current.Id, Is.EqualTo(v3.Id));
        Assert.That(current.Version, Is.EqualTo(3));
        Assert.That(current.IsCurrent, Is.True);

        // 5. Query version history -> returns all 3 versions sorted DESC
        var versionsResp = await _client.GetAsync($"/api/variety-lifecycles/{v3.Id}/versions");
        Assert.That(versionsResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var versions = (await versionsResp.Content.ReadFromJsonAsync<List<VarietyLifecycleVersionResponse>>(JsonOptions))!;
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

        var pagedResp = await _client.GetAsync($"/api/variety-lifecycles?varietyId={varietyId}&pageNumber=1&pageSize=10");
        Assert.That(pagedResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var paged = (await pagedResp.Content.ReadFromJsonAsync<PaginatedList<VarietyLifecycleSummaryResponse>>(JsonOptions))!;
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
    public async Task MultiTenancy_ExcludedOwnerReadsReturn404AndUpdateReturns403()
    {
        // Cooperative Representative creates a protocol designated only to Orchard 1
        var (_, _, _, _, user1) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (orchard1, varietyId1, productId1) = await SeedOrchardAndVarietyAsync(user1);
        var (coopToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", coopToken);

        var createCmd = CreateValidPostCommand(
            varietyId1,
            new DateOnly(2026, 1, 1),
            [CreateValidStageInput(productId1)],
            scopeType: ProtocolScopeType.DesignatedOrchards,
            designatedOrchardIds: [orchard1]);
        var createResp = await _client.PostAsJsonAsync("/api/variety-lifecycles", createCmd);
        Assert.That(createResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var created = (await createResp.Content.ReadFromJsonAsync<CreateVarietyLifecycleResponse>(JsonOptions))!;

        // Owner 2 (whose orchard is not in DesignatedOrchards) tries to read -> 404, and mutate -> 403 Forbidden
        var (token2, _, _, _, user2) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token2);
        await SeedOrchardAndVarietyAsync(user2);

        var getResp = await _client.GetAsync($"/api/variety-lifecycles/{created.Id}");
        Assert.That(getResp.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));

        var updateCmd = CreateValidUpdateRequest(
            new DateOnly(2026, 2, 1),
            created.RowVersion,
            "Illegal update",
            [CreateValidStageInput(productId1)]);
        var putResp = await _client.PutAsJsonAsync($"/api/variety-lifecycles/{created.Id}", updateCmd);
        Assert.That(putResp.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));

        var versionsResp = await _client.GetAsync($"/api/variety-lifecycles/{created.Id}/versions");
        Assert.That(versionsResp.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task Create_ConcurrentRequests_OnlyOneSucceedsAndOtherReturns409Conflict()
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var (_, varietyId, productId) = await SeedOrchardAndVarietyAsync(ownerId);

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

        var command = CreateValidPostCommand(varietyId, new DateOnly(2026, 11, 7), [CreateValidStageInput(productId)]);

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
            .Where(vl => vl.VarietyId == varietyId)
            .ToListAsync();
        Assert.That(lifecycles, Has.Count.EqualTo(1));
        Assert.That(lifecycles[0].Version, Is.EqualTo(1));
        Assert.That(lifecycles[0].IsCurrent, Is.True);
    }

    [Test]
    public async Task Update_ConcurrentRequests_OnlyOneSucceedsAndOtherReturns409Conflict()
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var (_, varietyId, productId) = await SeedOrchardAndVarietyAsync(ownerId);

        var createCmd = CreateValidPostCommand(varietyId, new DateOnly(2026, 1, 1), [CreateValidStageInput(productId)]);
        var createResp = await _client.PostAsJsonAsync("/api/variety-lifecycles", createCmd);
        var v1 = (await createResp.Content.ReadFromJsonAsync<CreateVarietyLifecycleResponse>(JsonOptions))!;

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

        var updateCmd1 = CreateValidUpdateRequest(
            new DateOnly(2026, 6, 1),
            v1.RowVersion,
            "Concurrent race attempt 1",
            [CreateValidStageInput(productId)]);
        var updateCmd2 = CreateValidUpdateRequest(
            new DateOnly(2026, 7, 1),
            v1.RowVersion,
            "Concurrent race attempt 2",
            [CreateValidStageInput(productId)]);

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
            .Where(vl => vl.VarietyId == varietyId && vl.IsCurrent)
            .ToListAsync();
        Assert.That(currentLifecycles, Has.Count.EqualTo(1));
        Assert.That(currentLifecycles[0].Version, Is.EqualTo(2));
    }

    [TestCase(ProtocolScopeType.AllVarietyOrchards)]
    [TestCase(ProtocolScopeType.DesignatedOrchards)]
    public async Task PublishDraft_WithCurrentRowVersion_PublishesTheSameVersion(ProtocolScopeType scopeType)
    {
        var (draft, orchardId, _, actorId) = await CreateDraftForPublicationAsync(scopeType);
        const string reason = "Publish the reviewed draft";
        var update = CreateDraftPublishRequest(draft, orchardId, reason);
        using var response = await _client.PutAsJsonAsync($"/api/variety-lifecycles/{draft.Id}", update);
        var persisted = await GetLifecycleDetailAsync(draft.Id);

        if (response.StatusCode == HttpStatusCode.Conflict)
        {
            using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var errorCode = problem.RootElement.GetProperty("errorCode").GetString();
            var conflictEntries = _factory.DraftConflictObserver.Entries;
            await TestContext.Out.WriteLineAsync(
                $"PUT {(int)response.StatusCode} {errorCode}; GET status={persisted.Status}, same rowVersion={persisted.RowVersion == draft.RowVersion}; SQL concurrency entries={string.Join(", ", conflictEntries)}");
        }

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var published = (await response.Content.ReadFromJsonAsync<VarietyLifecycleDetailResponse>(JsonOptions))!;
        await AssertDraftPublicationAsync(draft, published, persisted, orchardId, actorId, reason);
    }

    [TestCase(ProtocolScopeType.AllVarietyOrchards)]
    [TestCase(ProtocolScopeType.DesignatedOrchards)]
    public async Task PublishDraft_WithOverlappingWrites_PublishesAndAuditsOnlyTheWinner(ProtocolScopeType scopeType)
    {
        var (draft, orchardId, token, actorId) = await CreateDraftForPublicationAsync(scopeType);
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

        var route = $"/api/variety-lifecycles/{draft.Id}";
        const string reason1 = "Publish draft from the first request";
        const string reason2 = "Publish draft from the second request";
        var first = client1.PutAsJsonAsync(route, CreateDraftPublishRequest(draft, orchardId, reason1));
        var second = client2.PutAsJsonAsync(route, CreateDraftPublishRequest(draft, orchardId, reason2));
        var responses = await Task.WhenAll(first, second);
        using var response1 = responses[0];
        using var response2 = responses[1];
        HttpStatusCode[] expectedStatuses = [HttpStatusCode.OK, HttpStatusCode.Conflict];
        Assert.That(responses.Select(response => response.StatusCode), Is.EquivalentTo(expectedStatuses),
            () => _diagnosticLoggerProvider.FormatDiagnostic());

        var conflict = responses.Single(response => response.StatusCode == HttpStatusCode.Conflict);
        using var problem = JsonDocument.Parse(await conflict.Content.ReadAsStringAsync());
        Assert.That(problem.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ConcurrencyConflict"));
        var success = responses.Single(response => response.StatusCode == HttpStatusCode.OK);
        var published = (await success.Content.ReadFromJsonAsync<VarietyLifecycleDetailResponse>(JsonOptions))!;
        var persisted = await GetLifecycleDetailAsync(draft.Id);
        await AssertDraftPublicationAsync(draft, published, persisted, orchardId, actorId,
            ReferenceEquals(success, response1) ? reason1 : reason2);
    }

    [Test]
    public async Task HistoricalReferencePreservation_WhenUpdated_V1RemainsIntactAndUnchanged()
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var (orchardId, varietyId, productId) = await SeedOrchardAndVarietyAsync(ownerId);

        var v1ActionInput = new CreateCareActionInput
        {
            CareType = "Watering",
            Recurrence = "Recurring",
            CycleIntervalDays = 7,
            Instructions = "Tưới nước v1",
            DefaultInputProductId = productId,
            DefaultQuantity = 5.0m
        };
        var createCmd = CreateValidPostCommand(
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
                            CareActions = [v1ActionInput]
                        }
                    ]
                }
            ]);
        using var createResp = await _client.PostAsJsonAsync("/api/variety-lifecycles", createCmd);
        await AssertHistoricalLifecycleStatusAsync(createResp, HttpStatusCode.Created);
        var v1 = (await createResp.Content.ReadFromJsonAsync<CreateVarietyLifecycleResponse>(JsonOptions))!;

        // Retrieve V1 entity and child IDs from database to attach actual CropSeason and SeasonalCarePlan references
        Guid v1StageId;
        Guid v1SeasonalStageId;
        Guid v1CareActionId;
        string? v1ProductBasis;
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

            Assert.That(v1Db.Status, Is.EqualTo(ProtocolLifecycleStatus.Published));
            Assert.That(v1Db.IsCurrent, Is.True);
            var v1Stage = v1Db.Stages.Single();
            var v1SeasonalStage = v1Stage.SeasonalStages.Single();
            var v1CareAction = v1SeasonalStage.CareActions.Single();

            v1StageId = v1Stage.Id;
            v1SeasonalStageId = v1SeasonalStage.Id;
            v1CareActionId = v1CareAction.Id;
            v1ProductBasis = v1CareAction.ProtocolProductBasis;
            Assert.That(v1ProductBasis, Is.Not.Null.And.Not.Empty);
            Assert.That(v1CareAction.ProtocolProductPhiDays, Is.EqualTo(7));

            var polygon = new Polygon(new LinearRing(
            [
                new Coordinate(106.6, 10.8),
                new Coordinate(106.7, 10.8),
                new Coordinate(106.7, 10.9),
                new Coordinate(106.6, 10.9),
                new Coordinate(106.6, 10.8)
            ]))
            { SRID = Zone.SridWgs84 };

            var zone = Zone.Create(orchardId, "Khu thử nghiệm", polygon);
            db.Zones.Add(zone);
#if !NAME_KEY_DROP
            db.Entry(zone).Property<string>("ZoneCode").CurrentValue = $"Z-{Guid.NewGuid():N}"[..20].ToUpperInvariant();
#endif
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

        var updateRoute = $"/api/variety-lifecycles/{v1.Id}";
        var changedAction = v1ActionInput with
        {
            CareType = "Fertilizing",
            CycleIntervalDays = 14,
            Instructions = "Bón phân hữu cơ vi sinh v2",
            DefaultQuantity = 10.0m
        };
        using var rejectedResp = await _client.PutAsJsonAsync(updateRoute, CreateV2Request(changedAction));
        await AssertHistoricalLifecycleStatusAsync(rejectedResp, HttpStatusCode.Conflict);
        Assert.That(await ReadProblemErrorCodeAsync(rejectedResp), Is.EqualTo(CropSeasonErrors.PhiEvidenceInsufficient.Code));

        var preservedAction = v1ActionInput with { PreHarvestCutoffDays = 8 };
        using var updateResp = await _client.PutAsJsonAsync(updateRoute, CreateV2Request(preservedAction));
        await AssertHistoricalLifecycleStatusAsync(updateResp, HttpStatusCode.OK);
        var v2Detail = (await updateResp.Content.ReadFromJsonAsync<VarietyLifecycleDetailResponse>(JsonOptions))!;
        Assert.That(v2Detail.Version, Is.EqualTo(2));
        Assert.That(v2Detail.IsCurrent, Is.True);
        Assert.That(v2Detail.Id, Is.Not.EqualTo(v1.Id));

        // Read V1 detail via API -> returns historical state
        using var getV1Resp = await _client.GetAsync(updateRoute);
        await AssertHistoricalLifecycleStatusAsync(getV1Resp, HttpStatusCode.OK);
        var v1Detail = (await getV1Resp.Content.ReadFromJsonAsync<VarietyLifecycleDetailResponse>(JsonOptions))!;
        Assert.That(v1Detail.Id, Is.EqualTo(v1.Id));
        Assert.That(v1Detail.Version, Is.EqualTo(1));
        Assert.That(v1Detail.IsCurrent, Is.False);
        Assert.That(v1Detail.Stages[0].StageName, Is.EqualTo("V1 Kiến thiết cơ bản"));
        Assert.That(v1Detail.Stages[0].SeasonalStages[0].StageName, Is.EqualTo("V1 Mùa thuận"));
        var historicAction = v1Detail.Stages[0].SeasonalStages[0].CareActions[0];
        Assert.That(historicAction.Instructions, Is.EqualTo("Tưới nước v1"));
        Assert.That(historicAction.ProtocolProductBasis, Is.EqualTo(v1ProductBasis));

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
        var v1Action = v1DbCheck.Stages.Single().SeasonalStages.Single().CareActions.Single();
        Assert.That(v1Action.Id, Is.EqualTo(v1CareActionId));
        Assert.That(v1Action.Instructions, Is.EqualTo("Tưới nước v1"));
        Assert.That(v1Action.DefaultQuantity, Is.EqualTo(5.0m));
        Assert.That(v1Action.DefaultInputProductId, Is.EqualTo(productId));
        Assert.That(v1Action.ProtocolProductBasis, Is.EqualTo(v1ProductBasis));
        Assert.That(v1Action.PreHarvestCutoffDays, Is.Null);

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
        var v2Action = v2DbCheck.Stages.Single().SeasonalStages.Single().CareActions.Single();
        Assert.That(v2Action.Id, Is.Not.EqualTo(v1CareActionId));
        Assert.That(v2Action.Instructions, Is.EqualTo(v1Action.Instructions));
        Assert.That(v2Action.DefaultQuantity, Is.EqualTo(v1Action.DefaultQuantity));
        Assert.That(v2Action.DefaultInputProductId, Is.EqualTo(v1Action.DefaultInputProductId));
        Assert.That(v2Action.ProtocolProductPhiDays, Is.EqualTo(7));
        Assert.That(v2Action.PreHarvestCutoffDays, Is.EqualTo(8));

        var seasonCheck = await verifyDb.CropSeasons.AsNoTracking().SingleAsync(s => s.Id == seasonId);
        Assert.That(seasonCheck.BaselineLifecycleId, Is.EqualTo(v1.Id));
        Assert.That(seasonCheck.CurrentLifecycleStageId, Is.EqualTo(v1StageId));
        Assert.That(seasonCheck.InitialSeasonalStageId, Is.EqualTo(v1SeasonalStageId));

        var carePlanCheck = await verifyDb.SeasonalCarePlans.AsNoTracking().SingleAsync(cp => cp.Id == carePlanId);
        Assert.That(carePlanCheck.CropSeasonId, Is.EqualTo(seasonId));
        Assert.That(carePlanCheck.AppliedLifecycleVersion, Is.EqualTo(1));

        UpdateVarietyLifecycleRequest CreateV2Request(CreateCareActionInput action) =>
            CreateValidUpdateRequest(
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
                                CareActions = [action]
                            }
                        ]
                    }
                ]);
    }

    private static async Task AssertHistoricalLifecycleStatusAsync(HttpResponseMessage response, HttpStatusCode expectedStatus)
    {
        var errorCode = response.StatusCode == expectedStatus ? null : await ReadProblemErrorCodeAsync(response);
        var request = response.RequestMessage;
        Assert.That(response.StatusCode, Is.EqualTo(expectedStatus),
            $"Response to {request?.Method} {request?.RequestUri?.AbsolutePath} has errorCode {errorCode ?? "unavailable"}.");
    }

    private static async Task<string?> ReadProblemErrorCodeAsync(HttpResponseMessage response)
    {
        if (response.Content.Headers.ContentType?.MediaType != "application/problem+json")
        {
            return null;
        }

        try
        {
            using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            return problem.RootElement.ValueKind == JsonValueKind.Object
                && problem.RootElement.TryGetProperty("errorCode", out var errorCode)
                && errorCode.ValueKind == JsonValueKind.String
                    ? errorCode.GetString()
                    : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    [Test]
    public async Task Update_WhenHistoryFails_RollsBackEntireTransactionCleanly()
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (token, _, _, _, userId) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var (_, varietyId, productId) = await SeedOrchardAndVarietyAsync(ownerId);

        var createCmd = CreateValidPostCommand(varietyId, new DateOnly(2026, 1, 1), [CreateValidStageInput(productId)]);
        var createResp = await _client.PostAsJsonAsync("/api/variety-lifecycles", createCmd);
        var v1 = (await createResp.Content.ReadFromJsonAsync<CreateVarietyLifecycleResponse>(JsonOptions))!;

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

        var updateCmd = CreateValidUpdateRequest(
            new DateOnly(2026, 6, 1),
            v1.RowVersion,
            "This update will rollback",
            [CreateValidStageInput(productId)]);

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
            .Where(vl => vl.VarietyId == varietyId)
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

        var v2LifecycleCount = await verifyDb.VarietyLifecycles.CountAsync(vl => vl.VarietyId == varietyId && vl.Version == 2);
        Assert.That(v2LifecycleCount, Is.EqualTo(0));

        var versionUpdateAuditsAfter = await verifyDb.ChangeHistories
            .Where(h => h.Action == "Update" && h.ChangedBy == userId)
            .Select(h => h.Id)
            .ToListAsync();
        Assert.That(versionUpdateAuditsAfter, Is.EquivalentTo(versionUpdateAuditsBefore));
    }

    [Test]
    public async Task Update_WithInputProductReference_PopulatesVietGapMetadataMatchingGetDetail()
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var (_, varietyId, _) = await SeedOrchardAndVarietyAsync(ownerId);

        Guid distinctProductId;
        string distinctProductName = $"Special NPK {Guid.NewGuid():N}"[..30];
        string distinctRegCode = $"REG-{Guid.NewGuid():N}"[..12].ToUpperInvariant();

        using (var seedScope = _factory.Services.CreateScope())
        {
            var seedDb = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var product = InputProduct.Create(
                distinctProductName,
                "Fertilizer",
                "Bag 25kg",
                registrationCode: distinctRegCode,
                vietGapPermittedStatus: VietGapPermittedStatus.Permitted,
                preHarvestIntervalDays: 14);
            seedDb.InputProducts.Add(product);
            await seedDb.SaveChangesAsync();

            distinctProductId = product.Id;
        }

        // 1. Create V1 via POST
        var createCmd = CreateValidPostCommand(
            varietyId,
            new DateOnly(2026, 1, 1),
            [CreateValidStageInput()]);

        var postResp = await client.PostAsJsonAsync("/api/variety-lifecycles", createCmd);
        Assert.That(postResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var v1 = (await postResp.Content.ReadFromJsonAsync<CreateVarietyLifecycleResponse>(JsonOptions))!;

        // 2. Query V1 GET to obtain fresh committed rowVersion
        var getV1Resp = await client.GetAsync($"/api/variety-lifecycles/{v1.Id}");
        Assert.That(getV1Resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var v1Detail = (await getV1Resp.Content.ReadFromJsonAsync<VarietyLifecycleDetailResponse>(JsonOptions))!;

        // 3. PUT V2 referencing the distinct input product with quantity 3.75
        var updateCmd = CreateValidUpdateRequest(
            new DateOnly(2026, 7, 1),
            v1Detail.RowVersion,
            "Update with input product VietGAP metadata",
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
                                    DefaultInputProductId = distinctProductId,
                                    DefaultQuantity = 3.7500m
                                }
                            ]
                        }
                    ]
                }
            ]);

        var putResp = await client.PutAsJsonAsync($"/api/variety-lifecycles/{v1.Id}", updateCmd);
        Assert.That(putResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var putDetail = (await putResp.Content.ReadFromJsonAsync<VarietyLifecycleDetailResponse>(JsonOptions))!;

        var putAction = putDetail.Stages[0].SeasonalStages[0].CareActions[0];
        Assert.That(putAction.DefaultInputProductId, Is.EqualTo(distinctProductId));
        Assert.That(putAction.DefaultInputProductName, Is.EqualTo(distinctProductName));
        Assert.That(putAction.DefaultInputProductRegistrationCode, Is.EqualTo(distinctRegCode));
        Assert.That(putAction.DefaultInputProductVietGapStatus, Is.EqualTo(VietGapPermittedStatus.Permitted));
        Assert.That(putAction.PreHarvestIntervalDays, Is.EqualTo(14));
        Assert.That(putAction.DefaultQuantity, Is.EqualTo(3.7500m));

        // 4. Verify GET detail matches PUT response metadata exactly
        var getV2Resp = await client.GetAsync($"/api/variety-lifecycles/{putDetail.Id}");
        Assert.That(getV2Resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var getDetail = (await getV2Resp.Content.ReadFromJsonAsync<VarietyLifecycleDetailResponse>(JsonOptions))!;
        var getAction = getDetail.Stages[0].SeasonalStages[0].CareActions[0];

        Assert.That(getAction.DefaultInputProductId, Is.EqualTo(distinctProductId));
        Assert.That(getAction.DefaultInputProductName, Is.EqualTo(distinctProductName));
        Assert.That(getAction.DefaultInputProductRegistrationCode, Is.EqualTo(distinctRegCode));
        Assert.That(getAction.DefaultInputProductVietGapStatus, Is.EqualTo(VietGapPermittedStatus.Permitted));
        Assert.That(getAction.PreHarvestIntervalDays, Is.EqualTo(14));
        Assert.That(getAction.DefaultQuantity, Is.EqualTo(3.7500m));
    }

    [Test]
    public async Task Update_MissingRowVersion_Returns400ProblemDetailsWithRowVersionRequired()
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var (_, varietyId, productId) = await SeedOrchardAndVarietyAsync(ownerId);

        var createCmd = CreateValidPostCommand(varietyId, new DateOnly(2026, 11, 7), [CreateValidStageInput(productId)]);
        var createResp = await _client.PostAsJsonAsync("/api/variety-lifecycles", createCmd);
        Assert.That(createResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var created = (await createResp.Content.ReadFromJsonAsync<CreateVarietyLifecycleResponse>(JsonOptions))!;

        var updateReq = CreateValidUpdateRequest(
            new DateOnly(2026, 12, 1),
            string.Empty,
            "Missing rowVersion",
            [CreateValidStageInput(productId)]);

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
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var (_, varietyId, productId) = await SeedOrchardAndVarietyAsync(ownerId);

        var createCmd = CreateValidPostCommand(varietyId, new DateOnly(2026, 11, 7), [CreateValidStageInput(productId)]);
        var createResp = await _client.PostAsJsonAsync("/api/variety-lifecycles", createCmd);
        Assert.That(createResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var created = (await createResp.Content.ReadFromJsonAsync<CreateVarietyLifecycleResponse>(JsonOptions))!;

        var updateReq = CreateValidUpdateRequest(
            new DateOnly(2026, 12, 1),
            "not-valid-base64!",
            "Malformed rowVersion",
            [CreateValidStageInput(productId)]);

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
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var (_, varietyId, productId) = await SeedOrchardAndVarietyAsync(ownerId);

        // Case 1: decimal.MaxValue in DefaultQuantity -> must return 400 (not 500 OverflowException!)
        var maxDecimalStage = CreateValidStageInput(productId, decimal.MaxValue);

        var cmdMaxDecimal = CreateValidPostCommand(varietyId, new DateOnly(2026, 11, 7), [maxDecimalStage]);
        var respMaxDecimal = await _client.PostAsJsonAsync("/api/variety-lifecycles", cmdMaxDecimal);
        Assert.That(respMaxDecimal.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(respMaxDecimal.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        var probMax = (await respMaxDecimal.Content.ReadFromJsonAsync<JsonElement>()).ToString();
        Assert.That(probMax, Does.Contain(VarietyLifecycleValidationCodes.DefaultQuantityInvalid));
        Assert.That(probMax, Does.Not.Contain(VarietyLifecycleValidationCodes.DefaultQuantityScalePrecision));

        // Case 2: scale precision exceeded (5 decimal places) -> returns 400
        var precisionStage = CreateValidStageInput(productId, 1.12345m);

        var cmdPrecision = CreateValidPostCommand(varietyId, new DateOnly(2026, 11, 7), [precisionStage]);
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
        var cmdNullElement = CreateValidPostCommand(varietyId, new DateOnly(2026, 11, 7), [nullElementStage]);
        var respNullElement = await _client.PostAsJsonAsync("/api/variety-lifecycles", cmdNullElement);
        Assert.That(respNullElement.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        var probNull = (await respNullElement.Content.ReadFromJsonAsync<JsonElement>()).ToString();
        Assert.That(probNull, Does.Contain(VarietyLifecycleValidationCodes.SeasonalStagesElementRequired));
    }

    [Test]
    public async Task Create_WithMissingInputProduct_Returns404NotFound()
    {
        var (_, _, _, _, user1) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (coopToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);

        var (_, variety1, _) = await SeedOrchardAndVarietyAsync(user1);
        var missingProductId = Guid.NewGuid();

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", coopToken);

        // Referencing a non-existent InputProduct returns 404 InputProduct.NotFound
        var command = CreateValidPostCommand(
            variety1,
            new DateOnly(2026, 11, 7),
            [CreateValidStageInput(missingProductId)]);

        var response = await _client.PostAsJsonAsync("/api/variety-lifecycles", command);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));

        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        var problemString = problem.ToString();
        Assert.That(problemString, Does.Contain(InputProductErrors.NotFoundCode));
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
        public DraftSaveConflictObserver DraftConflictObserver { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<ILoggerProvider>(loggerProvider);
                services.AddSingleton<ILogEventSink>(loggerProvider);
                services.AddSingleton<IInterceptor>(DraftConflictObserver);
            });
        }
    }

    private sealed class DraftSaveConflictObserver : SaveChangesInterceptor
    {
        public IReadOnlyList<string> Entries { get; private set; } = [];

        public override ValueTask<InterceptionResult> ThrowingConcurrencyExceptionAsync(
            ConcurrencyExceptionEventData eventData,
            InterceptionResult result,
            CancellationToken cancellationToken = default)
        {
            Entries = eventData.Entries.Select(entry => $"{entry.Metadata.ClrType.Name} ({entry.State})").ToArray();
            return ValueTask.FromResult(result);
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

        public Task<VarietyLifecycle?> GetCurrentByVarietyAsync(Guid varietyId, CancellationToken ct = default)
            => inner.GetCurrentByVarietyAsync(varietyId, ct);

        public async Task<bool> ExistsByVarietyAsync(Guid varietyId, CancellationToken ct = default)
        {
            var exists = await inner.ExistsByVarietyAsync(varietyId, ct);
            if (createGate != null)
            {
                await createGate.WaitAsync(ct);
            }
            return exists;
        }

        public Task<bool> ExistsVersionAsync(Guid varietyId, int version, CancellationToken ct = default)
            => inner.ExistsVersionAsync(varietyId, version, ct);

        public Task<IReadOnlyList<VarietyLifecycle>> GetDueScheduledVersionsAsync(DateOnly todayInVietnam, CancellationToken ct = default)
            => inner.GetDueScheduledVersionsAsync(todayInVietnam, ct);

        public Task AddAsync(VarietyLifecycle lifecycle, CancellationToken ct = default)
            => inner.AddAsync(lifecycle, ct);

        public void TrackDraftStageReplacement(VarietyLifecycle lifecycle)
            => inner.TrackDraftStageReplacement(lifecycle);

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

    private async Task<(Guid OrchardId, Guid VarietyId, Guid InputProductId)> SeedOrchardAndVarietyAsync(Guid ownerId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var orchard = MemberOrchard.Create(
            $"Owner Orchard {Guid.NewGuid():N}"[..30],
            "123 Farm Rd",
            ownerId: ownerId);
        var fruitType = FruitType.Create($"Fruit-{Guid.NewGuid():N}");
        var variety = Variety.Create(
            fruitType.Id,
            $"Variety-{Guid.NewGuid():N}",
            "Description");
        await db.AddRangeAsync(orchard, fruitType, variety);
#if !NAME_KEY_DROP
        db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = $"ORC-{Guid.NewGuid():N}"[..20].ToUpperInvariant();
        db.Entry(fruitType).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT-{Guid.NewGuid():N}");
        db.Entry(variety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VAR-{Guid.NewGuid():N}");
#endif

        var product = InputProduct.Create(
            $"Organic Fertilizer {Guid.NewGuid():N}"[..36],
            "Fertilizer",
            "Bag 25kg",
            registrationCode: $"REG-{Guid.NewGuid():N}"[..12].ToUpperInvariant(),
            vietGapPermittedStatus: VietGapPermittedStatus.Permitted,
            preHarvestIntervalDays: 7);
        db.InputProducts.Add(product);

        await db.SaveChangesAsync();

        return (orchard.Id, variety.Id, product.Id);
    }

    private async Task<(VarietyLifecycleDetailResponse Draft, Guid OrchardId, string Token, Guid ActorId)> CreateDraftForPublicationAsync(
        ProtocolScopeType scopeType)
    {
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (token, _, _, _, actorId) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var seed = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerId);
        var create = CreateValidPostCommand(
            seed.VarietyId,
            PlantSpatialSeeder.VietnamToday(),
            [CreateValidStageInput()],
            scopeType,
            scopeType == ProtocolScopeType.DesignatedOrchards ? [seed.OrchardId] : null) with
        {
            PublishImmediately = false
        };
        using var response = await _client.PostAsJsonAsync("/api/variety-lifecycles", create);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var created = (await response.Content.ReadFromJsonAsync<CreateVarietyLifecycleResponse>(JsonOptions))!;
        var draft = await GetLifecycleDetailAsync(created.Id);
        Assert.Multiple(() =>
        {
            Assert.That(draft.Status, Is.EqualTo(ProtocolLifecycleStatus.Draft));
            Assert.That(draft.Stages, Has.Count.EqualTo(1));
            Assert.That(draft.RowVersion, Is.EqualTo(created.RowVersion).And.Not.Empty);
            Assert.That(draft.Adoptions, Is.Empty);
        });
        return (draft, seed.OrchardId, token, actorId);
    }

    private async Task<VarietyLifecycleDetailResponse> GetLifecycleDetailAsync(Guid id)
    {
        using var response = await _client.GetAsync($"/api/variety-lifecycles/{id}");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        return (await response.Content.ReadFromJsonAsync<VarietyLifecycleDetailResponse>(JsonOptions))!;
    }

    private static UpdateVarietyLifecycleRequest CreateDraftPublishRequest(
        VarietyLifecycleDetailResponse draft, Guid orchardId, string reason) =>
        CreateValidUpdateRequest(draft.EffectiveDate, draft.RowVersion, reason,
            [CreateValidStageInput() with { StageName = "Reviewed vegetative stage" }]) with
        {
            ScopeType = draft.ScopeType,
            DesignatedOrchardIds = draft.ScopeType == ProtocolScopeType.DesignatedOrchards ? [orchardId] : null
        };

    private async Task AssertDraftPublicationAsync(
        VarietyLifecycleDetailResponse draft,
        VarietyLifecycleDetailResponse published,
        VarietyLifecycleDetailResponse persisted,
        Guid orchardId,
        Guid actorId,
        string reason)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var versionIds = await db.VarietyLifecycles
            .Where(lifecycle => lifecycle.VarietyId == draft.VarietyId)
            .Select(lifecycle => lifecycle.Id)
            .ToListAsync();
        var audits = await db.ChangeHistories
            .Where(history => history.EntityId == draft.Id && history.Action == "Update")
            .ToListAsync();
        var notificationCount = await db.Notifications
            .CountAsync(notification => notification.ReferenceRecordId == draft.Id && notification.EventType == "ProtocolPublished");
        Assert.Multiple(() =>
        {
            Assert.That(published.Id, Is.EqualTo(draft.Id));
            Assert.That(published.Version, Is.EqualTo(draft.Version));
            Assert.That(published.Status, Is.EqualTo(ProtocolLifecycleStatus.Published));
            Assert.That(published.RowVersion, Is.EqualTo(persisted.RowVersion).And.Not.EqualTo(draft.RowVersion));
            Assert.That(persisted.Status, Is.EqualTo(ProtocolLifecycleStatus.Published));
            Assert.That(persisted.ScopeType, Is.EqualTo(draft.ScopeType));
            Assert.That(persisted.IsCurrent, Is.True);
            Assert.That(persisted.ApprovedAt, Is.Not.Null);
            Assert.That(persisted.Stages, Has.Count.EqualTo(1));
            Assert.That(persisted.Stages.Single().StageName, Is.EqualTo("Reviewed vegetative stage"));
            Assert.That(persisted.Stages.Single().SeasonalStages.Single().CareActions, Has.Count.EqualTo(1));
            Assert.That(persisted.Adoptions.Select(adoption => adoption.MemberOrchardId), Is.EqualTo(new[] { orchardId }));
            Assert.That(versionIds, Is.EqualTo(new[] { draft.Id }));
            Assert.That(audits, Has.Count.EqualTo(1));
            Assert.That(audits.Single().Reason, Is.EqualTo(reason));
            Assert.That(audits.Single().ChangedBy, Is.EqualTo(actorId));
            Assert.That(notificationCount, Is.EqualTo(1));
        });
    }

    private static CreateVarietyLifecycleCommand CreateValidPostCommand(
        Guid varietyId,
        DateOnly effectiveDate,
        List<CreateLifecycleStageInput> stages,
        ProtocolScopeType scopeType = ProtocolScopeType.AllVarietyOrchards,
        List<Guid>? designatedOrchardIds = null) =>
        new(
            varietyId,
            effectiveDate,
            stages,
            ProtocolCode: $"VG-{Guid.NewGuid():N}"[..16].ToUpperInvariant(),
            ProtocolName: "Cooperative VietGAP Standard Protocol",
            StandardCode: "TCVN 11892-1:2017",
            StandardVersion: "2017",
            TechnicalReference: "MARD Circular 48",
            ScopeType: scopeType,
            DesignatedOrchardIds: designatedOrchardIds,
            PublishImmediately: true,
            ApproverTechnicalTitle: "Chief Agronomist",
            ApproverCredentialRef: "VG-CERT-2026-01");

    private static UpdateVarietyLifecycleRequest CreateValidUpdateRequest(
        DateOnly? effectiveDate,
        string? rowVersion,
        string? reason,
        List<CreateLifecycleStageInput>? stages) =>
        new(
            effectiveDate,
            rowVersion,
            reason,
            stages,
            ProtocolName: "Cooperative VietGAP Updated Protocol",
            StandardCode: "TCVN 11892-1:2017",
            StandardVersion: "2017",
            TechnicalReference: "MARD Circular 48",
            ScopeType: ProtocolScopeType.AllVarietyOrchards,
            DesignatedOrchardIds: null,
            PublishImmediately: true,
            ApproverTechnicalTitle: "Chief Agronomist",
            ApproverCredentialRef: "VG-CERT-2026-02",
            ChangeSummary: reason);

    private static CreateLifecycleStageInput CreateValidStageInput(Guid? inputProductId = null, decimal? defaultQuantity = null) =>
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
                            DefaultInputProductId = inputProductId,
                            DefaultQuantity = defaultQuantity ?? (inputProductId.HasValue ? 2.5m : null)
                        }
                    ]
                }
            ]
        };
}
