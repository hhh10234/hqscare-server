using System.Collections.Concurrent;
using System.Data;
using System.Data.Common;
using System.Diagnostics;
using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using HQSCare.Api.Errors;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.CareTasks.Contracts;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.WorkerPortal;
using HQSCare.Application.Features.WorkerPortal.Common;
using HQSCare.Application.Features.WorkerPortal.Contracts;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using HQSCare.Domain.ValueObjects;
using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Persistence.Repositories;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;
using HQSCare.Application.Features.WorkerPortal.Validation;

namespace HQSCare.Api.IntegrationTests.Controllers;

/// <summary>
/// End-to-end integration tests for Worker Portal Slice 57B (W6-W10 operational reads/progress updates,
/// W14-W19 Int64 completion history and subresources, StrictJson guards, C2 60s fixed-window rate limits,
/// read-pin snapshot/lock lifecycle, publication and two-phase cleanup SQL coordinators, chunked export fencing,
/// and deferred-effect fault isolation). Covers IT-WPT-015..021, IT-WPT-031..033, IT-WPT-035..038,
/// IT-WPT-042, and IT-WPT-045..054.
/// </summary>
[TestFixture]
public sealed class WorkerPortalOpsAndHistoryIntegrationTests
{
    private static readonly DateTimeOffset _baseUtc = new(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);

    private FakeTimeProvider _timeProvider = null!;
    private PortalOpsCoordinationHarness _harness = null!;
    private InMemoryPortalLoggerProvider _logProvider = null!;
    private CustomWebApplicationFactory _baseFactory = null!;
    private WebApplicationFactoryWithOverrides _factory = null!;
    private HttpClient _client = null!;
    private IDisposable? _diagnosticSubscription;

    [SetUp]
    public void SetUp()
    {
        _timeProvider = new FakeTimeProvider(_baseUtc);
        _harness = new PortalOpsCoordinationHarness();
        _logProvider = new InMemoryPortalLoggerProvider();
        (_baseFactory, _factory) = CreateIsolatedFactory(_timeProvider, _harness, _logProvider);
        _client = _factory.CreateClient();
        _diagnosticSubscription = DiagnosticListener.AllListeners.Subscribe(new EfCommandObserver(_harness));
    }

    [TearDown]
    public async Task TearDown()
    {
        _diagnosticSubscription?.Dispose();
        _client.Dispose();
        await _factory.DisposeAsync();
        await _baseFactory.DisposeAsync();
        _logProvider.Dispose();
    }

    #region IT-WPT-015..021: Task Detail, Progress Updates, Inventory Isolation & Terminal Revocation (W6-W8)

    [Test]
    public async Task IT_WPT_015_GetWorkerTaskDetail_EnforcesAllowlistOmitsFinancialFieldsAndPreserves1000CharNotes()
    {
        var thousandCharNote = new string('N', 1000);
        var (orchardId, ownerId, _, _, taskId, initialRv) = await SeedTaskAsync(
            CareTaskExecutionMethod.Worker,
            workInstructions: "Weed Zone 1",
            notes: thousandCharNote,
            seedLaborAndResourceValuation: true);

        var (workerToken, _, _) = await JoinNewWorkerViaPortalAsync(taskId, "Nguyen Van Detail", "0901001001");

        using var req = new HttpRequestMessage(HttpMethod.Get, $"/api/worker-portal/tasks/{taskId}");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        using var resp = await _client.SendAsync(req);

        var rawBody = await resp.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(rawBody);
        var root = doc.RootElement;
        var propertyNames = root.EnumerateObject().Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
        var dto = JsonSerializer.Deserialize<WorkerTaskDetailResponse>(rawBody, TestJsonOptions.CaseInsensitive);

        AssertSecurityHeaders(resp);
        Assert.Multiple(() =>
        {
            Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(resp.Headers.TryGetValues("X-Task-RowVersion", out var headerRvs), Is.True);
            Assert.That(dto, Is.Not.Null);
            Assert.That(dto!.Id, Is.EqualTo(taskId));
            Assert.That(dto.WorkInstructions, Is.EqualTo("Weed Zone 1"));
            Assert.That(dto.Notes, Is.EqualTo(thousandCharNote));
            Assert.That(dto.Notes!.Length, Is.EqualTo(1000));
            Assert.That(dto.RowVersion, Is.EqualTo(headerRvs!.Single()));
            Assert.That(dto.Target, Is.Not.Null);

            string[] allowlist =
            [
                "id", "taskType", "status", "executionDate", "startedAt",
                "workInstructions", "notes", "reworkReason", "rowVersion", "target"
            ];
            Assert.That(propertyNames, Is.EquivalentTo(allowlist));

            string[] forbidden =
            [
                "totalLaborCost", "laborCostNote", "plannedLaborCost", "actualLaborCost",
                "hourlyRate", "totalCost", "materialValuation", "ownerSecretNotes", "ownerId",
                "assignedWorkers", "memberOrchardId"
            ];
            foreach (var key in forbidden)
            {
                Assert.That(propertyNames.Contains(key), Is.False, $"JSON must omit forbidden key '{key}'.");
            }
        });

        Assert.That(orchardId, Is.Not.EqualTo(Guid.Empty));
    }

    [Test]
    public async Task GetWorkerTaskDetail_WhenTargetIsRow_ReturnsNestedNamesAndIdsWithoutLegacyCode()
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        const string legacyRowCode = "ROW-WORKER-DETAIL";
        var (_, _, _, zoneId, taskId, _) = await SeedTaskAsync(
            CareTaskExecutionMethod.Worker, targetRowLegacyCode: legacyRowCode);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var expected = await db.PlantingRows.AsNoTracking()
            .Where(row => row.ZoneId == zoneId)
#if NAME_KEY_DROP
            .Select(row => new { row.Id, row.RowName, row.Zone!.ZoneName })
#else
            .Select(row => new { row.Id, row.RowName, row.Zone!.ZoneName, Code = EF.Property<string>(row, "RowCode") })
#endif
            .SingleAsync(ct);
#if !NAME_KEY_DROP
        Assert.That(expected.Code, Is.EqualTo(legacyRowCode));
#endif

        var (workerToken, _, _) = await JoinNewWorkerViaPortalAsync(taskId, "Worker Row Detail", "0901001099");
        var rowVersion = await GetLatestTaskRowVersionAsync(taskId);
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/worker-portal/tasks/{taskId}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        using var response = await _client.SendAsync(request, ct);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        AssertSecurityHeaders(response);

        var rawBody = await response.Content.ReadAsStringAsync(ct);
        using var document = JsonDocument.Parse(rawBody);
        var root = document.RootElement;
        var target = root.GetProperty("target");
        string[] targetAllowlist = ["scope", "targetZoneId", "zoneName", "targetRowId", "rowName", "targetPlantId", "plantCode"];
        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("id").GetGuid(), Is.EqualTo(taskId));
            Assert.That(response.Headers.TryGetValues("X-Task-RowVersion", out var versions), Is.True);
            Assert.That(versions?.Single(), Is.EqualTo(rowVersion));
            Assert.That(root.GetProperty("rowVersion").GetString(), Is.EqualTo(rowVersion));
            Assert.That(target.EnumerateObject().Select(property => property.Name), Is.EquivalentTo(targetAllowlist));
            Assert.That(target.GetProperty("scope").GetString(), Is.EqualTo("Row"));
            Assert.That(target.GetProperty("targetZoneId").GetGuid(), Is.EqualTo(zoneId));
            Assert.That(target.GetProperty("zoneName").GetString(), Is.EqualTo(expected.ZoneName));
            Assert.That(target.GetProperty("targetRowId").GetGuid(), Is.EqualTo(expected.Id));
            Assert.That(target.GetProperty("rowName").GetString(), Is.EqualTo(expected.RowName));
            Assert.That(target.GetProperty("targetPlantId").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(target.GetProperty("plantCode").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(rawBody, Does.Not.Contain(legacyRowCode).IgnoreCase);
        });
    }

    [Test]
    public async Task IT_WPT_016_GetWorkerTaskDetail_RejectsRevokedSession401_ForeignTask404_AndWrongSchemeOrPurpose()
    {
        var (_, ownerAId, ownerAToken, _, taskAId, rvA) = await SeedTaskAsync(CareTaskExecutionMethod.Worker);
        var (_, _, _, _, taskBId, _) = await SeedTaskAsync(CareTaskExecutionMethod.Worker);
        var (workerToken, workerSid, rawInviteToken) = await JoinNewWorkerViaPortalAsync(
            taskAId, "Nguyen Van Auth", "0901001002");

        // Foreign taskId -> 404 CareTask.NotFound
        using var foreignReq = new HttpRequestMessage(HttpMethod.Get, $"/api/worker-portal/tasks/{taskBId}");
        foreignReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        using var foreignResp = await _client.SendAsync(foreignReq);
        await AssertProblemErrorAsync(foreignResp, HttpStatusCode.NotFound, CareTaskErrors.NotFoundCode);

        // Wrong role (OrchardOwner JWT) / unauth -> 401 Auth.Unauthorized
        using var ownerReq = new HttpRequestMessage(HttpMethod.Get, $"/api/worker-portal/tasks/{taskAId}");
        ownerReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ownerAToken);
        using var ownerResp = await _client.SendAsync(ownerReq);
        await AssertProblemErrorAsync(ownerResp, HttpStatusCode.Unauthorized, "Auth.Unauthorized");

        using var unauthReq = new HttpRequestMessage(HttpMethod.Get, $"/api/worker-portal/tasks/{taskAId}");
        using var unauthResp = await _client.SendAsync(unauthReq);
        await AssertProblemErrorAsync(unauthResp, HttpStatusCode.Unauthorized, "Auth.Unauthorized");

        // Wrong token purpose (WorkerJoin) -> 403 Auth.Forbidden
        var bootJoin = await BootstrapAsync(rawInviteToken);
        using var wrongPurposeReq = new HttpRequestMessage(HttpMethod.Get, $"/api/worker-portal/tasks/{taskAId}");
        wrongPurposeReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bootJoin.AccessToken);
        using var wrongPurposeResp = await _client.SendAsync(wrongPurposeReq);
        await AssertProblemErrorAsync(wrongPurposeResp, HttpStatusCode.Forbidden, "Auth.Forbidden");

        // Revoked authoritative session in SQL Server -> 401 WorkerPortal.CredentialRejected
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbSession = await db.Set<WorkerPortalSession>().SingleAsync(s => s.Id == workerSid);
            dbSession.Revoke(_timeProvider.GetUtcNow(), "TestSessionRevocation");
            await db.SaveChangesAsync();
        }

        using var revokedReq = new HttpRequestMessage(HttpMethod.Get, $"/api/worker-portal/tasks/{taskAId}");
        revokedReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        using var revokedResp = await _client.SendAsync(revokedReq);
        await AssertProblemErrorAsync(revokedResp, HttpStatusCode.Unauthorized, WorkerPortalErrors.CredentialRejected.Code);
        AssertSecurityHeaders(revokedResp);
    }

    [Test]
    public async Task IT_WPT_017_GetWorkerProgressUpdates_ReturnsPaginatedListSortedByUpdatedAtDescAndIdAsc()
    {
        var (_, ownerId, _, _, taskId, initialRv) = await SeedTaskAsync(CareTaskExecutionMethod.Worker);
        var (workerToken, _, _, workerId) = await JoinNewWorkerWithIdAsync(
            taskId, "Nguyen Van List", "0901001003");

        var seededOrderedIds = new List<Guid>();
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var task = await db.CareTasks.SingleAsync(t => t.Id == taskId);
            task.Start(_baseUtc.AddMinutes(-30));

            var tLatest = _baseUtc.AddMinutes(-5);
            var tMiddle = _baseUtc.AddMinutes(-10);
            var tOldest = _baseUtc.AddMinutes(-20);

            var p1 = task.AddProgress(workerId, tLatest, "Progress latest", ProgressIssue.None).Value;
            var p2 = task.AddProgress(workerId, tMiddle, "Progress mid A", ProgressIssue.MaterialShortage).Value;
            var p3 = task.AddProgress(workerId, tMiddle, "Progress mid B", ProgressIssue.ToolIssue).Value;
            var p4 = task.AddProgress(workerId, tOldest, "Progress old A", ProgressIssue.None).Value;
            var p5 = task.AddProgress(workerId, tOldest, "Progress old B", ProgressIssue.None).Value;
            await db.SaveChangesAsync();

            seededOrderedIds.AddRange(new[] { p1, p2, p3, p4, p5 }
                .OrderByDescending(p => p.UpdateTime)
                .ThenBy(p => new System.Data.SqlTypes.SqlGuid(p.Id))
                .Select(p => p.Id));
        }

        using var page1Req = new HttpRequestMessage(
            HttpMethod.Get,
            $"/api/worker-portal/tasks/{taskId}/progress-updates?pageNumber=1&pageSize=2");
        page1Req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        using var page1Resp = await _client.SendAsync(page1Req);
        var page1 = await page1Resp.Content.ReadFromJsonAsync<PaginatedList<WorkerProgressUpdateItemResponse>>(TestJsonOptions.CaseInsensitive);

        using var page2Req = new HttpRequestMessage(
            HttpMethod.Get,
            $"/api/worker-portal/tasks/{taskId}/progress-updates?pageNumber=2&pageSize=2");
        page2Req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        using var page2Resp = await _client.SendAsync(page2Req);
        var page2 = await page2Resp.Content.ReadFromJsonAsync<PaginatedList<WorkerProgressUpdateItemResponse>>(TestJsonOptions.CaseInsensitive);

        using var pageOutReq = new HttpRequestMessage(
            HttpMethod.Get,
            $"/api/worker-portal/tasks/{taskId}/progress-updates?pageNumber=5&pageSize=2");
        pageOutReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        using var pageOutResp = await _client.SendAsync(pageOutReq);
        var pageOut = await pageOutResp.Content.ReadFromJsonAsync<PaginatedList<WorkerProgressUpdateItemResponse>>(TestJsonOptions.CaseInsensitive);

        AssertSecurityHeaders(page1Resp);
        Assert.Multiple(() =>
        {
            Assert.That(page1Resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(page1!.Items.Select(x => x.Id), Is.EqualTo(seededOrderedIds.Take(2)));
            Assert.That(page1.Metadata.TotalCount, Is.EqualTo(5));
            Assert.That(page1.Metadata.TotalPages, Is.EqualTo(3));
            Assert.That(page1.Metadata.HasPreviousPage, Is.False);
            Assert.That(page1.Metadata.HasNextPage, Is.True);

            Assert.That(page2Resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(page2!.Items.Select(x => x.Id), Is.EqualTo(seededOrderedIds.Skip(2).Take(2)));
            Assert.That(page2.Metadata.HasPreviousPage, Is.True);
            Assert.That(page2.Metadata.HasNextPage, Is.True);

            Assert.That(pageOutResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(pageOut!.Items, Is.Empty);
            Assert.That(pageOut.Metadata.TotalCount, Is.EqualTo(5));
            Assert.That(pageOut.Metadata.HasPreviousPage, Is.True);
            Assert.That(pageOut.Metadata.HasNextPage, Is.False);
        });
    }

    [Test]
    public async Task IT_WPT_018_CreateWorkerProgressUpdate_TransitionsScheduledToInProgress_RecordsAuditAndLeavesInventoryUntouched()
    {
        var (orchardId, ownerId, _, _, taskId, initialRv) = await SeedTaskAsync(CareTaskExecutionMethod.Worker);
        Guid consumableId;
        decimal beforeOnHand;
        decimal beforeReserved;
        decimal beforeAvailable;
        int beforeMovementCount;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var unit = Unit.Create($"KG{Guid.NewGuid():N}"[..12], "Kilogram");
            db.Set<Unit>().Add(unit);
            await db.SaveChangesAsync();

            var item = InventoryItem.CreateConsumableMaterial(orchardId, "NPK 16-16-8", unit.Id).Value;
            item.RecordStockReceipt(10m, 120_000m, _baseUtc.AddDays(-1));
            var task = await db.CareTasks.SingleAsync(t => t.Id == taskId);
            var resOutcome = task.AddPlannedResource(item, 4m, _baseUtc.AddMinutes(-10));
            Assert.That(resOutcome.IsSuccess, Is.True);

            db.Set<InventoryItem>().Add(item);
            await db.SaveChangesAsync();

            consumableId = item.Id;
            beforeOnHand = item.OnHandQuantity;
            beforeReserved = item.ReservedQuantity;
            beforeAvailable = item.AvailableQuantity;
            beforeMovementCount = item.Movements.Count;
        }

        var currentTaskRv = await GetLatestTaskRowVersionAsync(taskId);
        var (workerToken, _, _, workerId) = await JoinNewWorkerWithIdAsync(
            taskId, "Nguyen Van Progress", "0901001004");
        currentTaskRv = await GetLatestTaskRowVersionAsync(taskId);

        using var req = new HttpRequestMessage(HttpMethod.Post, $"/api/worker-portal/tasks/{taskId}/progress-updates");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        req.Content = JsonContent.Create(new
        {
            note = "  Completed weeding rows 1 to 3  ",
            issueFlag = "MaterialShortage",
            rowVersion = currentTaskRv
        });
        using var resp = await _client.SendAsync(req);
        var dto = await resp.Content.ReadFromJsonAsync<WorkerProgressUpdateResponse>(TestJsonOptions.CaseInsensitive);

        AssertSecurityHeaders(resp);
        Assert.Multiple(() =>
        {
            Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
            Assert.That(dto, Is.Not.Null);
            Assert.That(dto!.TaskId, Is.EqualTo(taskId));
            Assert.That(dto.Note, Is.EqualTo("Completed weeding rows 1 to 3"));
            Assert.That(dto.IssueFlag, Is.EqualTo("MaterialShortage"));
            Assert.That(dto.RowVersion, Is.Not.EqualTo(currentTaskRv));
            Assert.That(resp.Headers.Location?.ToString(), Does.Contain($"/api/worker-portal/tasks/{taskId}?progressId={dto.Id}"));
            Assert.That(resp.Headers.TryGetValues("X-Task-RowVersion", out var taskRvs), Is.True);
            Assert.That(taskRvs!.Single(), Is.EqualTo(dto.RowVersion));
        });

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var dbTask = await verifyDb.CareTasks.AsNoTracking().SingleAsync(t => t.Id == taskId);
        var dbProgress = await verifyDb.Set<ProgressUpdate>().AsNoTracking().SingleAsync(p => p.Id == dto!.Id);
        var dbItem = await verifyDb.Set<InventoryItem>().Include(i => i.Movements).AsNoTracking().SingleAsync(i => i.Id == consumableId);
        var workerAudit = await verifyDb.ChangeHistories.AsNoTracking()
            .Where(h => h.ActorType == ActorType.WorkerToken && h.ChangedBy == null && h.EntityId == taskId)
            .ToListAsync();

        Assert.Multiple(() =>
        {
            Assert.That(dbTask.Status, Is.EqualTo(CareTaskStatus.InProgress));
            Assert.That(dbTask.StartedAt, Is.Not.Null);
            Assert.That(dbTask.IsInvitationActive, Is.True);
            Assert.That(dbProgress.WorkerId, Is.EqualTo(workerId));
            Assert.That(dbItem.OnHandQuantity, Is.EqualTo(beforeOnHand));
            Assert.That(dbItem.ReservedQuantity, Is.EqualTo(beforeReserved));
            Assert.That(dbItem.AvailableQuantity, Is.EqualTo(beforeAvailable));
            Assert.That(dbItem.Movements, Has.Count.EqualTo(beforeMovementCount));
            Assert.That(workerAudit, Is.Not.Empty);
        });
    }

    [Test]
    public async Task IT_WPT_019_IT_WPT_020_CreateWorkerProgressUpdate_RejectsStaleRowVersion_InvalidFields_AndStrictJsonViolations()
    {
        var (_, ownerId, _, _, taskId, initialRv) = await SeedTaskAsync(CareTaskExecutionMethod.Worker);
        var (workerToken, _, _) = await JoinNewWorkerViaPortalAsync(
            taskId, "Nguyen Van Validate", "0901001005");
        var currentRv = await GetLatestTaskRowVersionAsync(taskId);
        var staleRv = RowVersionHelper.ToBase64([1, 0, 2, 0, 3, 0, 4, 0]);

        // IT-WPT-019: Stale RowVersion -> 409 Common.ConcurrencyConflict without mutating task or progress updates
        using var staleReq = new HttpRequestMessage(HttpMethod.Post, $"/api/worker-portal/tasks/{taskId}/progress-updates");
        staleReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        staleReq.Content = JsonContent.Create(new { note = "Stale progress", issueFlag = "None", rowVersion = staleRv });
        using var staleResp = await _client.SendAsync(staleReq);
        await AssertProblemErrorAsync(staleResp, HttpStatusCode.Conflict, CommonErrors.ConcurrencyConflict.Code);

        // IT-WPT-020: note > 1000 chars -> 400 WorkerPortal.Note.MaxLength
        using var longNoteReq = new HttpRequestMessage(HttpMethod.Post, $"/api/worker-portal/tasks/{taskId}/progress-updates");
        longNoteReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        longNoteReq.Content = JsonContent.Create(new { note = new string('A', 1001), issueFlag = "None", rowVersion = currentRv });
        using var longNoteResp = await _client.SendAsync(longNoteReq);
        await AssertValidationProblemAsync(longNoteResp, HttpStatusCode.BadRequest, WorkerPortalValidationCodes.NoteMaxLength);

        // Blank note -> 400 WorkerPortal.Note.Required
        using var blankNoteReq = new HttpRequestMessage(HttpMethod.Post, $"/api/worker-portal/tasks/{taskId}/progress-updates");
        blankNoteReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        blankNoteReq.Content = JsonContent.Create(new { note = "   ", issueFlag = "None", rowVersion = currentRv });
        using var blankNoteResp = await _client.SendAsync(blankNoteReq);
        await AssertValidationProblemAsync(blankNoteResp, HttpStatusCode.BadRequest, WorkerPortalValidationCodes.NoteRequired);

        // Invalid string issueFlag -> 400 WorkerPortal.IssueFlag.Invalid; numeric issueFlag rejected
        using var badIssueReq = new HttpRequestMessage(HttpMethod.Post, $"/api/worker-portal/tasks/{taskId}/progress-updates");
        badIssueReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        badIssueReq.Content = JsonContent.Create(new { note = "Valid note", issueFlag = "BrokenTool", rowVersion = currentRv });
        using var badIssueResp = await _client.SendAsync(badIssueReq);
        await AssertValidationProblemAsync(badIssueResp, HttpStatusCode.BadRequest, WorkerPortalValidationCodes.IssueFlagInvalid);

        using var numericIssueReq = new HttpRequestMessage(HttpMethod.Post, $"/api/worker-portal/tasks/{taskId}/progress-updates");
        numericIssueReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        numericIssueReq.Content = new StringContent(
            $"{{\"note\":\"Valid note\",\"issueFlag\":0,\"rowVersion\":\"{currentRv}\"}}",
            Encoding.UTF8,
            "application/json");
        using var numericIssueResp = await _client.SendAsync(numericIssueReq);
        Assert.That(numericIssueResp.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        // StrictJson: duplicate property -> 400 WorkerPortal.DuplicateField; unknown property -> 400 WorkerPortal.UnknownField; > 16 KiB -> 413/400
        using var dupReq = new HttpRequestMessage(HttpMethod.Post, $"/api/worker-portal/tasks/{taskId}/progress-updates");
        dupReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        dupReq.Content = new StringContent(
            $"{{\"note\":\"One\",\"note\":\"Two\",\"issueFlag\":\"None\",\"rowVersion\":\"{currentRv}\"}}",
            Encoding.UTF8,
            "application/json");
        using var dupResp = await _client.SendAsync(dupReq);
        await AssertValidationProblemAsync(dupResp, HttpStatusCode.BadRequest, WorkerPortalApiErrorCodes.DuplicateField);

        const string secretProbe = "secret-unknown-progress-value";
        using var unknownReq = new HttpRequestMessage(HttpMethod.Post, $"/api/worker-portal/tasks/{taskId}/progress-updates");
        unknownReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        unknownReq.Content = new StringContent(
            $"{{\"note\":\"One\",\"issueFlag\":\"None\",\"rowVersion\":\"{currentRv}\",\"internalExtra\":\"{secretProbe}\"}}",
            Encoding.UTF8,
            "application/json");
        using var unknownResp = await _client.SendAsync(unknownReq);
        await AssertValidationProblemAsync(unknownResp, HttpStatusCode.BadRequest, WorkerPortalApiErrorCodes.UnknownField, secretProbe);

        var oversizedNote = new string('X', 16_500);
        using var oversizedReq = new HttpRequestMessage(HttpMethod.Post, $"/api/worker-portal/tasks/{taskId}/progress-updates");
        oversizedReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        oversizedReq.Content = new StringContent(
            $"{{\"note\":\"{oversizedNote}\",\"issueFlag\":\"None\",\"rowVersion\":\"{currentRv}\"}}",
            Encoding.UTF8,
            "application/json");
        using var oversizedResp = await _client.SendAsync(oversizedReq);
        Assert.That(oversizedResp.StatusCode, Is.AnyOf(HttpStatusCode.RequestEntityTooLarge, HttpStatusCode.BadRequest));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var progressCount = await db.Set<ProgressUpdate>().CountAsync(p => p.CareTaskId == taskId);
        Assert.That(progressCount, Is.EqualTo(0));
    }

    [Test]
    public async Task IT_WPT_021_CreateWorkerProgressUpdate_RejectsCompletedAndCancelledTasksWith401CredentialRejectedBeforeDomainGuards()
    {
        // Task A: Completed + SQL session invalidated atomically -> 401 WorkerPortal.CredentialRejected
        var (_, _, _, _, taskAId, _) = await SeedTaskAsync(CareTaskExecutionMethod.Worker);
        var (tokenA, sidA, _) = await JoinNewWorkerViaPortalAsync(taskAId, "Worker Completed", "0901001006");

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbTaskA = await db.CareTasks.SingleAsync(t => t.Id == taskAId);
            dbTaskA.Start(_baseUtc);
            dbTaskA.ReportCompletion(_baseUtc.AddMinutes(5), [Guid.NewGuid()], "Done", null);

            var securityState = await db.Set<WorkerTaskSecurityState>().SingleAsync(s => s.CareTaskId == taskAId);
            securityState.CloseGeneration(_baseUtc.AddMinutes(5));
            var sessionA = await db.Set<WorkerPortalSession>().SingleAsync(s => s.Id == sidA);
            sessionA.Invalidate(_baseUtc.AddMinutes(5), "TaskCompleted");
            await db.SaveChangesAsync();
        }

        var completedTaskRv = await GetLatestTaskRowVersionAsync(taskAId);
        using var completedReq = new HttpRequestMessage(HttpMethod.Post, $"/api/worker-portal/tasks/{taskAId}/progress-updates");
        completedReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokenA);
        completedReq.Content = JsonContent.Create(new { note = "After complete", issueFlag = "None", rowVersion = completedTaskRv });
        using var completedResp = await _client.SendAsync(completedReq);
        await AssertProblemErrorAsync(completedResp, HttpStatusCode.Unauthorized, WorkerPortalErrors.CredentialRejected.Code);

        // Task B: Owner Cancel endpoint atomically invalidates worker sessions -> 401 WorkerPortal.CredentialRejected
        var (_, _, ownerBToken, _, taskBId, _) = await SeedTaskAsync(CareTaskExecutionMethod.Worker);
        var (tokenB, _, _) = await JoinNewWorkerViaPortalAsync(taskBId, "Worker Cancelled", "0901001007");
        var cancelRv = await GetLatestTaskRowVersionAsync(taskBId);

        using var cancelReq = new HttpRequestMessage(HttpMethod.Post, $"/api/care-tasks/{taskBId}/cancel");
        cancelReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ownerBToken);
        cancelReq.Content = JsonContent.Create(new { cancellationReason = "Weather halt", rowVersion = cancelRv });
        using var cancelResp = await _client.SendAsync(cancelReq);
        Assert.That(cancelResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var postCancelRv = await GetLatestTaskRowVersionAsync(taskBId);
        using var cancelledWorkerReq = new HttpRequestMessage(HttpMethod.Post, $"/api/worker-portal/tasks/{taskBId}/progress-updates");
        cancelledWorkerReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokenB);
        cancelledWorkerReq.Content = JsonContent.Create(new { note = "After cancel", issueFlag = "None", rowVersion = postCancelRv });
        using var cancelledWorkerResp = await _client.SendAsync(cancelledWorkerReq);
        await AssertProblemErrorAsync(cancelledWorkerResp, HttpStatusCode.Unauthorized, WorkerPortalErrors.CredentialRejected.Code);
    }

    #endregion

    #region IT-WPT-031..033: Pagination Ceiling, Snapshot Read-Pin Ordering & Resources/Plants Allowlists (W7, W9, W10)

    [Test]
    public async Task IT_WPT_031_OperationalPagedEndpoints_EnforcePageBoundsAnd10000OffsetWindowCeiling()
    {
        var (_, _, _, _, taskId, _) = await SeedTaskAsync(CareTaskExecutionMethod.Worker);
        var (workerToken, _, _) = await JoinNewWorkerViaPortalAsync(taskId, "Worker Paging", "0901001008");

        using var okBoundaryReq = new HttpRequestMessage(
            HttpMethod.Get,
            $"/api/worker-portal/tasks/{taskId}/progress-updates?pageNumber=501&pageSize=20");
        okBoundaryReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        using var okBoundaryResp = await _client.SendAsync(okBoundaryReq);
        var okPage = await okBoundaryResp.Content.ReadFromJsonAsync<PaginatedList<WorkerProgressUpdateItemResponse>>(TestJsonOptions.CaseInsensitive);

        using var exceededProgressReq = new HttpRequestMessage(
            HttpMethod.Get,
            $"/api/worker-portal/tasks/{taskId}/progress-updates?pageNumber=501&pageSize=21");
        exceededProgressReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        using var exceededProgressResp = await _client.SendAsync(exceededProgressReq);

        using var exceededResourcesReq = new HttpRequestMessage(
            HttpMethod.Get,
            $"/api/worker-portal/tasks/{taskId}/resources?pageNumber=501&pageSize=21");
        exceededResourcesReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        using var exceededResourcesResp = await _client.SendAsync(exceededResourcesReq);

        using var exceededPlantsReq = new HttpRequestMessage(
            HttpMethod.Get,
            $"/api/worker-portal/tasks/{taskId}/target-plants?pageNumber=501&pageSize=21");
        exceededPlantsReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        using var exceededPlantsResp = await _client.SendAsync(exceededPlantsReq);

        using var zeroPageReq = new HttpRequestMessage(
            HttpMethod.Get,
            $"/api/worker-portal/tasks/{taskId}/progress-updates?pageNumber=0&pageSize=20");
        zeroPageReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        using var zeroPageResp = await _client.SendAsync(zeroPageReq);

        using var overSizeReq = new HttpRequestMessage(
            HttpMethod.Get,
            $"/api/worker-portal/tasks/{taskId}/progress-updates?pageNumber=1&pageSize=101");
        overSizeReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        using var overSizeResp = await _client.SendAsync(overSizeReq);

        Assert.Multiple(() =>
        {
            Assert.That(okBoundaryResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(okPage!.Metadata.PageNumber, Is.EqualTo(501));
            Assert.That(okPage.Metadata.PageSize, Is.EqualTo(20));
        });

        await AssertValidationProblemAsync(exceededProgressResp, HttpStatusCode.BadRequest, WorkerPortalValidationCodes.PageWindowExceeded);
        await AssertValidationProblemAsync(exceededResourcesResp, HttpStatusCode.BadRequest, WorkerPortalValidationCodes.PageWindowExceeded);
        await AssertValidationProblemAsync(exceededPlantsResp, HttpStatusCode.BadRequest, WorkerPortalValidationCodes.PageWindowExceeded);
        await AssertValidationProblemAsync(zeroPageResp, HttpStatusCode.BadRequest, WorkerPortalValidationCodes.PageNumberOutOfRange);
        await AssertValidationProblemAsync(overSizeResp, HttpStatusCode.BadRequest, WorkerPortalValidationCodes.PageSizeOutOfRange);
    }

    [Test]
    public async Task IT_WPT_032_OperationalListReadPin_AcquiresSecurityLockBeforeBusinessQueries_DisposesBeforeResponse_AndFails503OnTimeout()
    {
        var (_, _, _, _, taskId, _) = await SeedTaskAsync(CareTaskExecutionMethod.Worker);
        var (workerToken, _, _) = await JoinNewWorkerViaPortalAsync(taskId, "Worker ReadPin", "0901001009");

        _harness.ResetObservations();
        using var okReq = new HttpRequestMessage(
            HttpMethod.Get,
            $"/api/worker-portal/tasks/{taskId}/progress-updates?pageNumber=1&pageSize=20");
        okReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        using var okResp = await _client.SendAsync(okReq);
        Assert.That(okResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var events = _harness.SnapshotEvents();
        var beginIndex = events.FindIndex(e => e.StartsWith("TxBegin", StringComparison.Ordinal));
        var lockIndex = events.FindIndex(e =>
            e.StartsWith("AcquireAppLock:", StringComparison.Ordinal) &&
            MatchesLockResource(e, "CareTask_Security", taskId));
        var progressSelectIndex = events.FindIndex(e =>
            e.StartsWith("Sql:", StringComparison.Ordinal) &&
            e.Contains("ProgressUpdates", StringComparison.OrdinalIgnoreCase));
        var commitIndex = events.FindIndex(e => e.StartsWith("TxCommit", StringComparison.Ordinal));
        var disposeIndex = events.FindIndex(e => e.StartsWith("TxDispose", StringComparison.Ordinal));

        Assert.Multiple(() =>
        {
            Assert.That(beginIndex, Is.GreaterThanOrEqualTo(0), "Expected read-pin transaction start.");
            Assert.That(lockIndex, Is.GreaterThan(beginIndex), "CareTask_Security applock must occur inside transaction.");
            Assert.That(progressSelectIndex, Is.GreaterThan(lockIndex), "Decision/paged SELECTs must occur strictly after Security applock.");
            Assert.That(commitIndex, Is.GreaterThan(progressSelectIndex), "Commit must happen after paged query materialization.");
            Assert.That(disposeIndex, Is.GreaterThanOrEqualTo(commitIndex), "Lock/transaction scope must dispose before HTTP call finishes.");
        });

        // Simulate sp_getapplock timeout (-1) -> 503 WorkerPortal.ProjectionUnavailable / CoordinationUnavailable
        _harness.NextAppLockReturnCodes.Enqueue(-1);
        using var timeoutReq = new HttpRequestMessage(
            HttpMethod.Get,
            $"/api/worker-portal/tasks/{taskId}/progress-updates?pageNumber=1&pageSize=20");
        timeoutReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        using var timeoutResp = await _client.SendAsync(timeoutReq);
        var timeoutBody = await timeoutResp.Content.ReadAsStringAsync();

        AssertSecurityHeaders(timeoutResp);
        using var doc = JsonDocument.Parse(timeoutBody);
        var code = doc.RootElement.TryGetProperty("errorCode", out var codeEl) ? codeEl.GetString() : null;
        Assert.Multiple(() =>
        {
            Assert.That(timeoutResp.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
            Assert.That(code, Is.AnyOf(WorkerPortalErrors.ProjectionUnavailable.Code, WorkerPortalErrors.CoordinationUnavailable.Code));
        });
    }

    [Test]
    public async Task IT_WPT_033_GetWorkerResourcesAndTargetPlants_ProjectAllowlistsOrderedDeterministically_AndEnforceTenancy()
    {
        var (_, _, _, orchardId, taskAId, _, orderedItemIds, orderedPlantIds) =
            await SeedSpecificPlantsAndResourcesTaskAsync();
        var (_, _, _, _, taskBId, _) = await SeedTaskAsync(CareTaskExecutionMethod.Worker);
        var (workerToken, _, _) = await JoinNewWorkerViaPortalAsync(taskAId, "Worker ResPlant", "0901001010");

        using var resReq = new HttpRequestMessage(HttpMethod.Get, $"/api/worker-portal/tasks/{taskAId}/resources?pageNumber=1&pageSize=20");
        resReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        using var resResp = await _client.SendAsync(resReq);
        var resRaw = await resResp.Content.ReadAsStringAsync();
        var resPage = JsonSerializer.Deserialize<PaginatedList<WorkerResourceItemResponse>>(resRaw, TestJsonOptions.CaseInsensitive);
        using var resDoc = JsonDocument.Parse(resRaw);
        var firstResourceKeys = resDoc.RootElement.GetProperty("items")[0].EnumerateObject().Select(p => p.Name).ToArray();

        using var plantsReq = new HttpRequestMessage(HttpMethod.Get, $"/api/worker-portal/tasks/{taskAId}/target-plants?pageNumber=1&pageSize=20");
        plantsReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        using var plantsResp = await _client.SendAsync(plantsReq);
        var plantsRaw = await plantsResp.Content.ReadAsStringAsync();
        var plantsPage = JsonSerializer.Deserialize<PaginatedList<WorkerTargetPlantItemResponse>>(plantsRaw, TestJsonOptions.CaseInsensitive);
        using var plantDocument = JsonDocument.Parse(plantsRaw);
        var plantItems = plantDocument.RootElement.GetProperty("items").EnumerateArray().ToArray();

        using var foreignResReq = new HttpRequestMessage(HttpMethod.Get, $"/api/worker-portal/tasks/{taskBId}/resources");
        foreignResReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        using var foreignResResp = await _client.SendAsync(foreignResReq);

        using var foreignPlantReq = new HttpRequestMessage(HttpMethod.Get, $"/api/worker-portal/tasks/{taskBId}/target-plants");
        foreignPlantReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        using var foreignPlantResp = await _client.SendAsync(foreignPlantReq);

        AssertSecurityHeaders(resResp);
        AssertSecurityHeaders(plantsResp);
        string[] expectedResourceKeys = ["inventoryItemId", "name", "unit", "plannedQuantity"];
        string[] expectedPlantKeys = ["plantId", "plantCode", "rowName", "zoneName"];
        string[] expectedPositionNumbers = ["1", "2"];
        Assert.Multiple(() =>
        {
            Assert.That(resResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(resPage!.Items.Select(i => i.InventoryItemId), Is.EqualTo(orderedItemIds));
            Assert.That(firstResourceKeys, Is.EquivalentTo(expectedResourceKeys));
            Assert.That(resRaw, Does.Not.Contain("weightedAverageCost").IgnoreCase);
            Assert.That(resRaw, Does.Not.Contain("availableQuantity").IgnoreCase);
            Assert.That(resRaw, Does.Not.Contain("unitCost").IgnoreCase);

            Assert.That(plantsResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(plantsPage!.Items.Select(p => p.PlantId), Is.EqualTo(orderedPlantIds));
            Assert.That(plantItems.Select(p => p.GetProperty("plantCode").GetString()), Is.EquivalentTo(expectedPositionNumbers));
            foreach (var item in plantItems)
            {
                Assert.That(item.EnumerateObject().Select(p => p.Name), Is.EquivalentTo(expectedPlantKeys));
                Assert.That(item.GetProperty("rowName").GetString(), Is.EqualTo("Row 1"));
                Assert.That(item.GetProperty("zoneName").GetString(), Is.EqualTo("Zone 1"));
            }
            Assert.That(plantsRaw, Does.Not.Contain("coordinates").IgnoreCase);
            Assert.That(plantsRaw, Does.Not.Contain("ownerId").IgnoreCase);
        });

        await AssertProblemErrorAsync(foreignResResp, HttpStatusCode.NotFound, CareTaskErrors.NotFoundCode);
        await AssertProblemErrorAsync(foreignPlantResp, HttpStatusCode.NotFound, CareTaskErrors.NotFoundCode);
        Assert.That(orchardId, Is.Not.EqualTo(Guid.Empty));
    }

    [TestCase(CareTaskTargetScope.Zone)]
    [TestCase(CareTaskTargetScope.Row)]
    [TestCase(CareTaskTargetScope.SpecificPlants)]
    public async Task Rf26_TargetPlants_AppliesVisibilityBeforePaging(CareTaskTargetScope targetScope)
    {
        var (orchardId, _, _, zoneId, originalTaskId, _, _, orderedIds) =
            await SeedSpecificPlantsAndResourcesTaskAsync();
        var historicalPlantId = orderedIds[0];
        var activePlantId = orderedIds[1];
        var today = _timeProvider.GetVietnamToday();
        var taskId = originalTaskId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var historical = await db.Set<Plant>().SingleAsync(plant => plant.Id == historicalPlantId);
            Assert.That(historical.EndPlant(PlantLifecycleStatus.Ended, today, "Replaced after inspection", today).IsSuccess,
                Is.True);

            if (targetScope != CareTaskTargetScope.SpecificPlants)
            {
                var original = await db.CareTasks.SingleAsync(task => task.Id == originalTaskId);
                var zone = await db.Set<Zone>().SingleAsync(item => item.Id == zoneId);
                var row = await db.PlantingRows.SingleAsync(item => item.ZoneId == zoneId);
                var season = await db.CropSeasons.SingleAsync(item => item.Id == original.CropSeasonId);
                var stage = await db.Set<CropSeasonStage>().SingleAsync(item => item.Id == original.CropSeasonStageId);
                var zoneTarget = targetScope == CareTaskTargetScope.Zone;
                var dynamicTask = CareTask.CreateRoutine(orchardId, season.Id, stage.Id, targetScope,
                    today.AddDays(1), CareTaskExecutionMethod.Worker, cropSeason: season, cropSeasonStage: stage,
                    targetZoneId: zoneTarget ? zone.Id : null, targetZone: zoneTarget ? zone : null,
                    targetRowId: zoneTarget ? null : row.Id, targetRow: zoneTarget ? null : row,
                    targetRowZone: zoneTarget ? null : zone).Value;
                db.CareTasks.Add(dynamicTask);
                taskId = dynamicTask.Id;
            }

            await db.SaveChangesAsync();
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var statuses = await db.Set<Plant>().AsNoTracking().Where(plant => orderedIds.Contains(plant.Id))
                .ToDictionaryAsync(plant => plant.Id, plant => plant.LifecycleStatus);
            Assert.That(statuses[historicalPlantId], Is.EqualTo(PlantLifecycleStatus.Ended));
            Assert.That(statuses[activePlantId], Is.EqualTo(PlantLifecycleStatus.Active));
        }

        var (workerToken, _, _) = await JoinNewWorkerViaPortalAsync(taskId, "Worker Plant Visibility", "0901001037");
        using var worker = _factory.CreateClient();
        worker.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        var url = $"/api/worker-portal/tasks/{taskId}/target-plants";
        _harness.ResetObservations();
        using var firstResponse = await worker.GetAsync($"{url}?pageNumber=1&pageSize=1");
        var firstEvents = _harness.SnapshotEvents();

        _harness.ResetObservations();
        using var secondResponse = await worker.GetAsync($"{url}?pageNumber=2&pageSize=1");
        var secondEvents = _harness.SnapshotEvents();
        AssertSecurityHeaders(firstResponse);
        AssertSecurityHeaders(secondResponse);
        Assert.That(firstResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(secondResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var first = await firstResponse.Content.ReadFromJsonAsync<PaginatedList<WorkerTargetPlantItemResponse>>(
            TestJsonOptions.CaseInsensitive);
        var second = await secondResponse.Content.ReadFromJsonAsync<PaginatedList<WorkerTargetPlantItemResponse>>(
            TestJsonOptions.CaseInsensitive);
        var includeHistory = targetScope == CareTaskTargetScope.SpecificPlants;
        Guid[] expectedSecondPage = includeHistory ? [activePlantId] : [];
        Assert.Multiple(() =>
        {
            Assert.That(first!.Metadata.TotalCount, Is.EqualTo(includeHistory ? 2 : 1));
            Assert.That(first.Items.Select(plant => plant.PlantId),
                Is.EqualTo(new[] { includeHistory ? historicalPlantId : activePlantId }));
            Assert.That(second!.Metadata.TotalCount, Is.EqualTo(first.Metadata.TotalCount));
            Assert.That(second.Items.Select(plant => plant.PlantId),
                Is.EqualTo(expectedSecondPage));
        });

        using (Assert.EnterMultipleScope())
        {
            await AssertTargetPlantsSqlAsync(firstEvents, targetScope, pageNumber: 1);
            await AssertTargetPlantsSqlAsync(secondEvents, targetScope, pageNumber: 2);
        }
    }

    private static async Task AssertTargetPlantsSqlAsync(
        List<string> events,
        CareTaskTargetScope targetScope,
        int pageNumber)
    {
        const RegexOptions sqlOptions = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
        const string selectStart = @"\ASql:\s*SELECT\b";
        const string countProjection = @"\s+COUNT\s*\(\s*\*\s*\)\s+FROM\b";
        const string identifier = @"(?:\[[^\]\r\n]+\]|\w+)";
        const string qualifier = identifier + @"\s*\.\s*";
        const string wildcardProjection = @"(?:\bSELECT\s+(?:DISTINCT\s+)?(?:TOP\s*\([^)]*\)\s+)?|,\s*)(?:"
            + qualifier + @")?\*(?=\s*(?:,|\bFROM\b))";
        const string orderBy = @"\bORDER\s+BY\b";
        const string paging = @"\s+OFFSET\s+(?:@\w+|\d+)\s+ROWS?\s+FETCH\s+(?:NEXT|FIRST)\s+"
            + @"(?:@\w+|\d+)\s+ROWS?\s+ONLY\b";
        const string activePredicate = @"\bWHERE\b(?:(?!\b(?:SELECT|WHERE|ORDER\s+BY|OFFSET|FETCH)\b)[\s\S])*?"
            + qualifier + @"\[LifecycleStatus\]\s*=\s*N?'Active'";
        var includeHistory = targetScope == CareTaskTargetScope.SpecificPlants;
        var expectPageQuery = pageNumber == 1 || includeHistory;
        var sourceTable = includeHistory ? "CareTaskPlants" : "Plants";
        var keyColumn = includeHistory ? @"\[PlantId\]" : @"\[(?:Id|PlantId)\]";
        var sourcePattern = $@"\b(?:FROM|JOIN)\s+(?:{qualifier})?(?:\[{sourceTable}\]|{sourceTable}\b)(?=\s|[);]|\z)";
        var selectCommands = events.Where(e => Regex.IsMatch(e, selectStart, sqlOptions)).ToArray();
        var targetCommands = selectCommands.Where(sql => Regex.IsMatch(sql, sourcePattern, sqlOptions)).ToArray();
        var targetQueries = targetCommands.ToLookup(sql => Regex.IsMatch(sql, selectStart + countProjection, sqlOptions));
        var countQueries = targetQueries[true].ToArray();
        var pageQueries = targetQueries[false].ToArray();

        // EF may page a derived SELECT before joining the remaining projected columns.
        var ascendingKeyOrder = $@"{orderBy}\s+(?:{qualifier})?{keyColumn}(?:\s+ASC)?";
        var pageQuery = pageQueries.Length == 1 ? pageQueries[0] : string.Empty;
        var pageWindow = Regex.Match(pageQuery, ascendingKeyOrder + paging, sqlOptions);
        var afterPageWindow = pageQuery[(pageWindow.Index + pageWindow.Length)..];
        var singleCount = countQueries.Length == 1;
        var expectedPageQueries = pageQueries.Length == (expectPageQuery ? 1 : 0);
        var explicitProjection = Regex.IsMatch(pageQuery,
            $@"{selectStart}\s+(?:DISTINCT\s+)?{qualifier}{keyColumn}(?:\s+AS\s+\[PlantId\])?\s*,\s*"
            + $@"{qualifier}\[PositionCode\](?:\s+AS\s+\[PositionCode\])?\s*,\s*"
            + $@"{qualifier}\[RowName\](?:\s+AS\s+\[RowName\])?\s*,\s*"
            + $@"{qualifier}\[ZoneName\](?:\s+AS\s+\[ZoneName\])?\s+FROM\b", sqlOptions);
        var orderedOffsetFetch = pageWindow.Success
            && (!Regex.IsMatch(afterPageWindow, orderBy, sqlOptions)
                || Regex.IsMatch(afterPageWindow, ascendingKeyOrder + @"(?=\s*(?:[,);]|\z))", sqlOptions));
        var noWildcardProjection = !targetCommands.Any(sql => Regex.IsMatch(sql, wildcardProjection, sqlOptions));
        var lifecycleAsExpected = includeHistory
            ? targetCommands.All(sql => !sql.Contains("[LifecycleStatus]", StringComparison.OrdinalIgnoreCase))
            : countQueries.All(sql => Regex.IsMatch(sql, activePredicate, sqlOptions))
                && (!expectPageQuery || pageWindow.Success
                    && Regex.IsMatch(pageQuery[..pageWindow.Index], activePredicate, sqlOptions));

        await TestContext.Out.WriteLineAsync($"RF26_W10_SQL scope={targetScope} page={pageNumber} "
            + $"select_commands={selectCommands.Length} target_commands={targetCommands.Length} "
            + $"count_queries={countQueries.Length} page_queries={pageQueries.Length} "
            + $"offset_fetch_commands={selectCommands.Count(sql => Regex.IsMatch(sql, paging, sqlOptions))} "
            + $"single_count={singleCount} expected_page_queries={expectedPageQueries} "
            + $"explicit_projection={explicitProjection} ordered_offset_fetch={orderedOffsetFetch} "
            + $"no_wildcard_projection={noWildcardProjection} lifecycle_as_expected={lifecycleAsExpected}");

        Assert.Multiple(() =>
        {
            Assert.That(singleCount, Is.True, "W10 must count matching plants once per page request.");
            Assert.That(expectedPageQueries, Is.True, "W10 must fetch one page when its offset is within the count.");
            Assert.That(explicitProjection, Is.EqualTo(expectPageQuery), "W10 must select exactly four target columns when paging.");
            Assert.That(orderedOffsetFetch, Is.EqualTo(expectPageQuery), "W10 must page in ascending plant ID order using OFFSET/FETCH.");
            Assert.That(noWildcardProjection, Is.True, "W10 must avoid wildcard column projection.");
            Assert.That(lifecycleAsExpected, Is.True, "W10 must filter Active before count and paging only for dynamic targets.");
        });
    }

[TestCase(false)]
    [TestCase(true)]
    public async Task Rf29_NotesScalarLoad_MeasuresSameSqlFixtureAndPreservesMutation(bool populated)
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        Guid taskId;
        string ownerToken;
        string rowVersion;
        if (populated)
        {
            (_, _, ownerToken, _, taskId, rowVersion, _, _) = await SeedSpecificPlantsAndResourcesTaskAsync();
        }
        else
        {
            (_, _, ownerToken, _, taskId, rowVersion) = await SeedTaskAsync(CareTaskExecutionMethod.Personal);
        }

        for (var pass = 1; pass <= 3; pass++)
        {
            var detailed = await MeasureCareTaskReadAsync(taskId, CareTaskLoad.Detailed, ct);
            var scalar = await MeasureCareTaskReadAsync(taskId, CareTaskLoad.Scalar, ct);
            Assert.Multiple(() =>
            {
                Assert.That(NotesState(scalar.Task), Is.EqualTo(NotesState(detailed.Task)));
                Assert.That(scalar.Bytes, Is.LessThan(detailed.Bytes));
                Assert.That(scalar.RoundTrips, Is.LessThanOrEqualTo(detailed.RoundTrips));
                Assert.That(scalar.Rows, Is.LessThanOrEqualTo(detailed.Rows));
                if (populated)
                {
                    Assert.That(scalar.Rows, Is.LessThan(detailed.Rows));
                }
            });
            await TestContext.Out.WriteLineAsync($"RF27_NOTES populated={populated} pass={pass} "
                + $"{detailed.FormatMetrics("old")} {scalar.FormatMetrics("scalar")}");
        }

        // Replay separately so result consumption and IO messages stay outside the EF transfer measurements.
        for (var pass = 1; pass <= 3; pass++)
        {
            var detailed = await MeasureCareTaskLogicalReadsAsync(taskId, CareTaskLoad.Detailed, ct);
            var scalar = await MeasureCareTaskLogicalReadsAsync(taskId, CareTaskLoad.Scalar, ct);
            await TestContext.Out.WriteLineAsync($"RF27_NOTES_IO populated={populated} pass={pass} "
                + $"{detailed.FormatMetrics("old")} {scalar.FormatMetrics("scalar")}");
        }

        using var owner = _factory.CreateClient();
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
        const string notes = "Updated after SQL read comparison";
        using var response = await owner.PatchAsJsonAsync($"/api/care-tasks/{taskId}/notes", new { rowVersion, notes }, ct);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var staleResponse = await owner.PatchAsJsonAsync(
            $"/api/care-tasks/{taskId}/notes", new { rowVersion, notes = "Stale notes must not persist" }, ct);
        Assert.That(staleResponse.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        var staleProblem = await staleResponse.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: ct);
        Assert.That(staleProblem.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ConcurrencyConflict"));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var saved = await db.CareTasks.AsNoTracking().SingleAsync(task => task.Id == taskId, ct);
        var audit = await db.ChangeHistories.AsNoTracking()
            .CountAsync(item => item.EntityId == taskId && item.ChangedFields == "Notes", ct);
        Assert.Multiple(() =>
        {
            Assert.That(saved.Notes, Is.EqualTo(notes));
            Assert.That(saved.RowVersion, Is.Not.EqualTo(Convert.FromBase64String(rowVersion)));
            Assert.That(audit, Is.EqualTo(1));
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Rf27_StartLoad_ComparesTrackedDetailedAndExpectedCareReads(bool populated)
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        var taskId = populated
            ? (await SeedSpecificPlantsAndResourcesTaskAsync(includeExpectedCare: true)).TaskId
            : (await SeedTaskAsync(CareTaskExecutionMethod.Personal)).TaskId;

        for (var pass = 1; pass <= 3; pass++)
        {
            var detailedFirst = pass % 2 == 1;
            var first = detailedFirst ? CareTaskLoad.Detailed : CareTaskLoad.Start;
            var second = detailedFirst ? CareTaskLoad.Start : CareTaskLoad.Detailed;
            var firstRead = await MeasureCareTaskReadAsync(taskId, first, ct);
            var secondRead = await MeasureCareTaskReadAsync(taskId, second, ct);
            var (detailed, start) = detailedFirst ? (firstRead, secondRead) : (secondRead, firstRead);
            Assert.Multiple(() =>
            {
                Assert.That(StartState(start.Task), Is.EqualTo(StartState(detailed.Task)));
                Assert.That(start.Task.Id, Is.EqualTo(taskId));
                Assert.That(start.Task.TaskType, Is.EqualTo(CareTaskType.RoutineCare));
                Assert.That(start.Task.Status, Is.EqualTo(CareTaskStatus.Scheduled));
                Assert.That(start.Task.ExecutionMethod, Is.EqualTo(
                    populated ? CareTaskExecutionMethod.Worker : CareTaskExecutionMethod.Personal));
                Assert.That(start.Task.RowVersion, Is.Not.Empty);
                Assert.That(detailed.TaskTracked && start.TaskTracked, Is.True);
                Assert.That(start.OriginalRowVersionMatches, Is.True);
                Assert.That(detailed.ExpectedCareTracked, Is.EqualTo(populated));
                Assert.That(start.ExpectedCareTracked, Is.EqualTo(populated));
                Assert.That(start.Task.ExpectedCareId.HasValue, Is.EqualTo(populated));
                Assert.That(start.Task.ExpectedCare?.Id, Is.EqualTo(start.Task.ExpectedCareId));
                Assert.That(start.Task.ExpectedCareOccurrenceNumber, Is.EqualTo(populated ? (int?)1 : null));
                Assert.That(start.Task.ExpectedCare?.OccurrenceNumber, Is.EqualTo(start.Task.ExpectedCareOccurrenceNumber));
                Assert.That(start.Task.ExpectedCare?.ComplianceStatus,
                    Is.EqualTo(populated ? (ExpectedCareComplianceStatus?)ExpectedCareComplianceStatus.TaskScheduled : null));
                Assert.That(detailed.RoundTrips, Is.EqualTo(1));
                Assert.That(start.RoundTrips, Is.EqualTo(1));
                Assert.That(start.Bytes, Is.LessThan(detailed.Bytes));
                Assert.That(start.Rows, Is.EqualTo(1));
                Assert.That(detailed.Rows, Is.EqualTo(populated ? 4 : 1));
                if (populated)
                {
                    Assert.That(start.Task.ExpectedCare?.CropSeasonStageId, Is.EqualTo(start.Task.CropSeasonStageId));
                    Assert.That(detailed.Task.TargetPlants, Has.Count.EqualTo(2));
                    Assert.That(detailed.Task.Resources, Has.Count.EqualTo(2));
                }
            });

            var order = detailedFirst ? "AB" : "BA";
            await TestContext.Out.WriteLineAsync($"RF27_START populated={populated} pass={pass} order={order} "
                + $"{detailed.FormatMetrics("old")} {start.FormatMetrics("candidate")}");

            var firstIo = await MeasureCareTaskLogicalReadsAsync(taskId, first, ct);
            var secondIo = await MeasureCareTaskLogicalReadsAsync(taskId, second, ct);
            var (detailedIo, startIo) = detailedFirst ? (firstIo, secondIo) : (secondIo, firstIo);
            await TestContext.Out.WriteLineAsync($"RF27_START_IO populated={populated} pass={pass} order={order} "
                + $"{detailedIo.FormatMetrics("old")} {startIo.FormatMetrics("candidate")}");
            Assert.That(startIo.UserReads, Is.LessThan(detailedIo.UserReads));
        }
    }

    [TestCase(null, ExpectedCareComplianceStatus.InProgress)]
    [TestCase(1, ExpectedCareComplianceStatus.InProgress)]
    [TestCase(2, ExpectedCareComplianceStatus.TaskScheduled)]
    public async Task Rf27_Start_WhenLinkedOccurrenceVaries_OnlyUpdatesEligibleExpectedCare(
        int? taskOccurrence, ExpectedCareComplianceStatus expectedCompliance)
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        var (_, ownerId, ownerToken, _, taskId, _, _, _) = await SeedSpecificPlantsAndResourcesTaskAsync(includeExpectedCare: true);
        Guid expectedCareId;
        string rowVersion;
        using (var seedScope = _factory.Services.CreateScope())
        {
            var seedDb = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var seeded = await seedDb.CareTasks.Include(task => task.ExpectedCare).SingleAsync(task => task.Id == taskId, ct);
            Assert.That(seeded.ExpectedCare?.OccurrenceNumber, Is.EqualTo(1));
            Assert.That(seeded.ExpectedCare?.ComplianceStatus, Is.EqualTo(ExpectedCareComplianceStatus.TaskScheduled));
            expectedCareId = seeded.ExpectedCare!.Id;

            // Exercise legacy and mismatched persisted occurrences that the routine factory cannot generate.
            seedDb.Entry(seeded).Property(task => task.ExpectedCareOccurrenceNumber).CurrentValue = taskOccurrence;
            await seedDb.SaveChangesAsync(ct);
            rowVersion = RowVersionHelper.ToBase64(seeded.RowVersion);
        }

        using var ownerClient = _factory.CreateClient();
        ownerClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
        using var response = await ownerClient.PostAsJsonAsync($"/api/care-tasks/{taskId}/start", new StartCareTaskRequest(rowVersion), ct);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var result = await response.Content.ReadFromJsonAsync<CareTaskActionResponse>(TestJsonOptions.CaseInsensitive, ct);
        Assert.That(result, Is.Not.Null);

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var task = await verifyDb.CareTasks.AsNoTracking().Include(item => item.ExpectedCare).SingleAsync(item => item.Id == taskId, ct);
        var audit = await verifyDb.ChangeHistories.AsNoTracking()
            .Where(item => item.EntityId == taskId && item.ChangedFields == "Status,StartedAt").ToListAsync(ct);
        Assert.Multiple(() =>
        {
            Assert.That(result!.Id, Is.EqualTo(taskId));
            Assert.That(result.Status, Is.EqualTo("InProgress"));
            Assert.That(result.StartedAt, Is.Not.Null.And.EqualTo(task.StartedAt));
            Assert.That(result.RowVersion, Is.Not.EqualTo(rowVersion));
            Assert.That(result.RowVersion, Is.EqualTo(RowVersionHelper.ToBase64(task.RowVersion)));
            Assert.That(task.Status, Is.EqualTo(CareTaskStatus.InProgress));
            Assert.That(task.ExpectedCareId, Is.EqualTo(expectedCareId));
            Assert.That(task.ExpectedCareOccurrenceNumber, Is.EqualTo(taskOccurrence));
            Assert.That(task.ExpectedCare?.OccurrenceNumber, Is.EqualTo(1));
            Assert.That(task.ExpectedCare?.ComplianceStatus, Is.EqualTo(expectedCompliance));
            Assert.That(audit.Select(item => (item.Action, item.ChangedBy, item.ActorType)),
                Is.EqualTo(new[] { ("Update", (Guid?)ownerId, ActorType.User) }));
        });
    }

    [Test]
    public async Task Rf27_Start_WhenWorkerCommitFails_ReleasesLockAndRollsBackBeforeRetry()
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        var (_, ownerId, ownerToken, _, taskId, _, _, _) = await SeedSpecificPlantsAndResourcesTaskAsync(includeExpectedCare: true);
        var (workerToken, _, _) = await JoinNewWorkerViaPortalAsync(taskId, "Worker Start", "0901001032");
        var (cooperativeToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_baseFactory, Roles.CooperativeRepresentative);
        var rowVersion = await GetLatestTaskRowVersionAsync(taskId);
        var startPath = $"/api/care-tasks/{taskId}/start";
        var request = new StartCareTaskRequest(rowVersion);
        _harness.ResetObservations();

        using var workerClient = _factory.CreateClient();
        workerClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        using var workerResponse = await workerClient.PostAsJsonAsync(startPath, request, ct);
        Assert.That(workerResponse.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        using var cooperativeClient = _factory.CreateClient();
        cooperativeClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", cooperativeToken);
        using var cooperativeResponse = await cooperativeClient.PostAsJsonAsync(startPath, request, ct);
        Assert.That(cooperativeResponse.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(_harness.AcquiredLockResources, Is.Empty);

        using var ownerClient = _factory.CreateClient();
        ownerClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
        var heldLocksBeforeCommit = 0;
        _harness.BeforeCommitAsyncHook = _ =>
        {
            heldLocksBeforeCommit = _harness.CountActiveLocks(MatchesTaskSecurityLock);
            return Task.CompletedTask;
        };
        _harness.ThrowOnNextCommit = true;
        using var failed = await ownerClient.PostAsJsonAsync(startPath, request, ct);
        await AssertProblemErrorAsync(failed, HttpStatusCode.ServiceUnavailable, WorkerPortalErrors.CommitAmbiguous.Code);

        var (rolledBackTask, rolledBackAudit) = await ReadStartStateAsync();
        Assert.Multiple(() =>
        {
            Assert.That(heldLocksBeforeCommit, Is.EqualTo(1));
            Assert.That(_harness.AcquiredLockResources.Count(MatchesTaskSecurityLock), Is.EqualTo(1));
            Assert.That(_harness.CountActiveLocks(MatchesTaskSecurityLock), Is.Zero);
            Assert.That(_harness.SnapshotEvents(), Does.Contain("TxDispose").And.Not.Contain("TxCommit"));
            Assert.That(rolledBackTask.Status, Is.EqualTo(CareTaskStatus.Scheduled));
            Assert.That(rolledBackTask.StartedAt, Is.Null);
            Assert.That(RowVersionHelper.ToBase64(rolledBackTask.RowVersion), Is.EqualTo(rowVersion));
            Assert.That(rolledBackTask.ExpectedCare?.ComplianceStatus, Is.EqualTo(ExpectedCareComplianceStatus.TaskScheduled));
            Assert.That(rolledBackAudit, Is.Empty);
        });

        _harness.ResetObservations();
        using var retried = await ownerClient.PostAsJsonAsync(startPath, request, ct);
        Assert.That(retried.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var result = await retried.Content.ReadFromJsonAsync<CareTaskActionResponse>(TestJsonOptions.CaseInsensitive, ct);
        Assert.That(result, Is.Not.Null);
        var (startedTask, startedAudit) = await ReadStartStateAsync();
        Assert.Multiple(() =>
        {
            Assert.That(_harness.AcquiredLockResources.Count(MatchesTaskSecurityLock), Is.EqualTo(1));
            Assert.That(_harness.CountActiveLocks(MatchesTaskSecurityLock), Is.Zero);
            Assert.That(_harness.SnapshotEvents(), Does.Contain("TxCommit"));
            Assert.That(startedTask.Status, Is.EqualTo(CareTaskStatus.InProgress));
            Assert.That(startedTask.StartedAt, Is.Not.Null.And.EqualTo(result!.StartedAt));
            Assert.That(startedTask.ExpectedCare?.ComplianceStatus, Is.EqualTo(ExpectedCareComplianceStatus.InProgress));
            Assert.That(result!.RowVersion, Is.Not.EqualTo(rowVersion));
            Assert.That(result.RowVersion, Is.EqualTo(RowVersionHelper.ToBase64(startedTask.RowVersion)));
            Assert.That(startedAudit.Select(item => (item.Action, item.ChangedBy, item.ActorType)),
                Is.EqualTo(new[] { ("Update", (Guid?)ownerId, ActorType.User) }));
        });

        bool MatchesTaskSecurityLock(string resource) => MatchesLockResource(resource, "CareTask_Security", taskId);

        async Task<(CareTask Task, List<ChangeHistory> Audit)> ReadStartStateAsync()
        {
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var task = await db.CareTasks.AsNoTracking().Include(item => item.ExpectedCare).SingleAsync(item => item.Id == taskId, ct);
            var audit = await db.ChangeHistories.AsNoTracking()
                .Where(item => item.EntityId == taskId && item.ChangedFields == "Status,StartedAt").ToListAsync(ct);
            return (task, audit);
        }
    }

    private static (Guid Id, CareTaskStatus Status, string? Notes, string RowVersion) NotesState(CareTask task)
        => (task.Id, task.Status, task.Notes, Convert.ToBase64String(task.RowVersion));

    private static (
        Guid Id, CareTaskType Type, CareTaskStatus Status, CareTaskExecutionMethod? Method, DateOnly? Date, string RowVersion,
        Guid? ExpectedCareId, int? ExpectedOccurrence, Guid? LoadedExpectedCareId, int? LoadedOccurrence,
        ExpectedCareComplianceStatus? Compliance) StartState(CareTask task) => (
        task.Id, task.TaskType, task.Status, task.ExecutionMethod, task.ExecutionDate, Convert.ToBase64String(task.RowVersion),
        task.ExpectedCareId, task.ExpectedCareOccurrenceNumber, task.ExpectedCare?.Id, task.ExpectedCare?.OccurrenceNumber,
        task.ExpectedCare?.ComplianceStatus);

    private async Task<CareTaskClientRead> MeasureCareTaskReadAsync(Guid taskId, CareTaskLoad load, CancellationToken ct)
    {
        using var scope = _factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<ApplicationDbContext>();
        var repository = services.GetRequiredService<ICareTaskRepository>();
        await db.Database.OpenConnectionAsync(ct);
        var connection = (SqlConnection)db.Database.GetDbConnection();
        connection.StatisticsEnabled = true;
        connection.ResetStatistics();

        var started = Stopwatch.GetTimestamp();
        var task = await ReadCareTaskAsync(repository, taskId, load, ct);
        var elapsed = Stopwatch.GetElapsedTime(started);
        Assert.That(task, Is.Not.Null);
        var statistics = connection.RetrieveStatistics();
        var entry = db.Entry(task!);
        return new CareTaskClientRead(task!,
            (long)statistics["BytesReceived"]!, (long)statistics["SelectRows"]!, (long)statistics["ServerRoundtrips"]!, elapsed,
            entry.State == EntityState.Unchanged,
            task!.ExpectedCare is { } expectedCare && db.Entry(expectedCare).State == EntityState.Unchanged,
            entry.Property(item => item.RowVersion).OriginalValue.SequenceEqual(entry.Entity.RowVersion));
    }

    private static Task<CareTask?> ReadCareTaskAsync(
        ICareTaskRepository repository, Guid taskId, CareTaskLoad load, CancellationToken ct)
        => load switch
        {
            CareTaskLoad.Detailed => repository.GetWithDetailsByIdAsync(taskId, ct),
            CareTaskLoad.Scalar => repository.GetByIdAsync(taskId, ct),
            CareTaskLoad.Start => repository.GetForStartAsync(taskId, ct),
            _ => throw new ArgumentOutOfRangeException(nameof(load))
        };

    private async Task<CareTaskLogicalReads> MeasureCareTaskLogicalReadsAsync(Guid taskId, CareTaskLoad load, CancellationToken ct)
    {
        using var scope = _factory.Services.CreateScope();
        using var capture = new CareTaskSelectCapture();
        var fixtureOptions = scope.ServiceProvider.GetRequiredService<DbContextOptions<ApplicationDbContext>>();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>(fixtureOptions).AddInterceptors(capture).Options;
        await using var db = new ApplicationDbContext(options);
        var task = await ReadCareTaskAsync(new CareTaskRepository(db), taskId, load, ct);
        Assert.That(task, Is.Not.Null);
        Assert.That(capture.CommandCount, Is.EqualTo(1), "The diagnostic EF read must issue exactly one reader command.");

        var command = capture.Command;
        if (command is null
            || command.CommandType != CommandType.Text
            || !command.CommandText.AsSpan().TrimStart().StartsWith("SELECT ", StringComparison.OrdinalIgnoreCase)
            || !command.Parameters.Cast<SqlParameter>().Any(parameter =>
                parameter.SqlDbType == SqlDbType.UniqueIdentifier && parameter.Value is Guid id && id == taskId))
        {
            throw new AssertionException("The diagnostic EF read must capture a text SELECT with the fixture ID parameter.");
        }

        var replayOptions = new SqlConnectionStringBuilder(db.Database.GetConnectionString())
        {
            Pooling = false,
            ConnectRetryCount = 0,
            MultipleActiveResultSets = false,
            CurrentLanguage = "us_english"
        };
        await using var connection = new SqlConnection(replayOptions.ConnectionString);
        var statistics = new CareTaskLogicalReads();

        try
        {
            await connection.OpenAsync(ct);
            var sessionId = connection.ServerProcessId;
            command.Connection = connection;
            connection.FireInfoMessageEventOnUserErrors = true;
            connection.InfoMessage += statistics.OnInfoMessage;
            try
            {
                await using var enable = new SqlCommand("SET STATISTICS IO ON", connection);
                await enable.ExecuteNonQueryAsync(ct);

                await using var reader = await command.ExecuteReaderAsync(ct);
                var hasRows = false;
                do
                {
                    while (await reader.ReadAsync(ct))
                    {
                        hasRows = true;
                    }
                }
                while (await reader.NextResultAsync(ct));

                Assert.That(hasRows, Is.True, "The replay must return the fixture row.");
            }
            finally
            {
                try
                {
                    await using var disable = new SqlCommand("SET STATISTICS IO OFF", connection);
                    await disable.ExecuteNonQueryAsync(CancellationToken.None);
                }
                finally
                {
                    connection.InfoMessage -= statistics.OnInfoMessage;
                }
            }

            Assert.That(connection.ServerProcessId, Is.EqualTo(sessionId), "The replay changed SQL sessions.");
        }
        catch (SqlException exception)
        {
            throw new AssertionException($"The diagnostic SELECT replay or cleanup failed (SQL error {exception.Number}).");
        }

        Assert.Multiple(() =>
        {
            Assert.That(statistics.ReportedError, Is.False, "The diagnostic session reported a SQL error.");
            Assert.That(statistics.HasInvalidSample, Is.False, "A STATISTICS IO sample had an unexpected format.");
            Assert.That(statistics.CareTasksReads, Is.GreaterThan(0), "The replay did not report positive CareTasks logical reads.");
            Assert.That(statistics.UserReads, Is.GreaterThan(0), "The replay did not report positive user-table logical reads.");
        });
        return statistics;
    }

    private enum CareTaskLoad
    {
        Detailed,
        Scalar,
        Start
    }

    private sealed record CareTaskClientRead(
        CareTask Task, long Bytes, long Rows, long RoundTrips, TimeSpan Elapsed, bool TaskTracked, bool ExpectedCareTracked,
        bool OriginalRowVersionMatches)
    {
        public string FormatMetrics(string prefix)
            => FormattableString.Invariant(
                $"{prefix}_bytes={Bytes} {prefix}_rows={Rows} {prefix}_roundtrips={RoundTrips} {prefix}_elapsed_ms={Elapsed.TotalMilliseconds:F3}");
    }

    private sealed class CareTaskSelectCapture : DbCommandInterceptor, IDisposable
    {
        public int CommandCount { get; private set; }

        public SqlCommand? Command { get; private set; }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            CommandCount++;
            if (CommandCount == 1 && command is SqlCommand sqlCommand)
            {
                // SqlClient clones the parameter metadata and values before EF disposes the original command.
                var replay = sqlCommand.Clone();
                replay.Transaction = null;
                replay.Connection = null;
                Command = replay;
            }

            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public void Dispose() => Command?.Dispose();
    }

    private sealed class CareTaskLogicalReads
    {
        private const string StatisticsPattern =
            @"^Table '(?<table>[^']+)'\.\s+Scan count [0-9]+,\s+logical reads (?<reads>[0-9]+),.*\blob logical reads (?<lob>[0-9]+)\b";

        public bool ReportedError { get; private set; }
        public bool HasInvalidSample { get; private set; }
        public long CareTasksReads { get; private set; }
        public long UserReads { get; private set; }
        private long WorkReads { get; set; }
        private long UserLobReads { get; set; }
        private long WorkLobReads { get; set; }

        public void OnInfoMessage(object sender, SqlInfoMessageEventArgs args)
        {
            foreach (SqlError error in args.Errors)
            {
                ReportedError |= error.Class > 10;
                AddSamples(error.Message);
            }

            if (args.Errors.Count == 0)
            {
                AddSamples(args.Message);
            }
        }

        private void AddSamples(string message)
        {
            foreach (var line in message.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                if (!line.StartsWith("Table '", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var match = Regex.Match(line, StatisticsPattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                if (!match.Success)
                {
                    HasInvalidSample = true;
                    continue;
                }

                var table = match.Groups["table"].Value;
                var reads = long.Parse(match.Groups["reads"].Value, CultureInfo.InvariantCulture);
                var lob = long.Parse(match.Groups["lob"].Value, CultureInfo.InvariantCulture);
                if (table.Equals("Worktable", StringComparison.OrdinalIgnoreCase)
                    || table.Equals("Workfile", StringComparison.OrdinalIgnoreCase))
                {
                    WorkReads += reads;
                    WorkLobReads += lob;
                }
                else
                {
                    UserReads += reads;
                    UserLobReads += lob;
                    if (table.Equals("CareTasks", StringComparison.OrdinalIgnoreCase))
                    {
                        CareTasksReads += reads;
                    }
                }
            }
        }

        public string FormatMetrics(string prefix)
            => $"{prefix}_logical_reads={UserReads + WorkReads} {prefix}_user_logical_reads={UserReads} {prefix}_work_logical_reads={WorkReads} "
                + $"{prefix}_user_lob_logical_reads={UserLobReads} {prefix}_work_lob_logical_reads={WorkLobReads}";
    }

    #endregion

    #region IT-WPT-035..038: Int64 Projection History, Fencing, Current Null & Text Chunks (W14-W19)

    [Test]
    public async Task IT_WPT_035_GetWorkerCompletionHistory_Seeks25000RowsBeyond10000WindowWithoutSqlOffset()
    {
        var (_, _, _, _, taskId, _) = await SeedTaskAsync(CareTaskExecutionMethod.Worker);
        var (workerToken, _, _, workerId) = await JoinNewWorkerWithIdAsync(
            taskId, "Worker DeepHistory", "0901001011");

        const int totalHistoryRows = 25_000;
        await SeedReadyProjectionWithLargeHistoryAsync(taskId, workerId, totalHistoryRows);
        var currentTaskRv = await GetLatestTaskRowVersionAsync(taskId);

        _harness.ResetObservations();
        using var page1Req = new HttpRequestMessage(
            HttpMethod.Get,
            $"/api/worker-portal/tasks/{taskId}/completion-history?pageNumber=1&pageSize=10");
        page1Req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        using var page1Resp = await _client.SendAsync(page1Req);
        var page1 = await page1Resp.Content.ReadFromJsonAsync<WorkerPortalPaginatedList<WorkerCompletionHistoryItemResponse>>(
            TestJsonOptions.CaseInsensitive);

        Assert.That(page1Resp.Headers.TryGetValues("X-History-RowVersion", out var hdrValues), Is.True);
        var capturedHistoryRv = hdrValues!.Single();
        Assert.That(capturedHistoryRv, Is.EqualTo(currentTaskRv));

        // Deep page with offset = (502 - 1) * 20 = 10,020 > 10,000 must succeed via ordinal-range seek
        _harness.ResetObservations();
        using var deepReq = new HttpRequestMessage(
            HttpMethod.Get,
            $"/api/worker-portal/tasks/{taskId}/completion-history?pageNumber=502&pageSize=20&historyRowVersion={Uri.EscapeDataString(capturedHistoryRv)}");
        deepReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        using var deepResp = await _client.SendAsync(deepReq);
        var deepPage = await deepResp.Content.ReadFromJsonAsync<WorkerPortalPaginatedList<WorkerCompletionHistoryItemResponse>>(
            TestJsonOptions.CaseInsensitive);

        var sqlCommands = _harness.SnapshotEvents()
            .Where(e => e.StartsWith("Sql:", StringComparison.Ordinal))
            .ToList();

        AssertSecurityHeaders(page1Resp);
        AssertSecurityHeaders(deepResp);
        Assert.Multiple(() =>
        {
            Assert.That(page1Resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(page1!.Metadata.TotalCount, Is.EqualTo(totalHistoryRows));
            Assert.That(page1.Metadata.TotalPages, Is.EqualTo(2500));
            Assert.That(page1.Items, Has.Count.EqualTo(10));
            Assert.That(page1.Items[0].HistoryOrdinal, Is.EqualTo(24_999));
            Assert.That(page1.Items[^1].HistoryOrdinal, Is.EqualTo(24_990));

            Assert.That(deepResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(deepPage!.Items, Has.Count.EqualTo(20));
            Assert.That(deepPage.Items[0].HistoryOrdinal, Is.EqualTo(14_979));
            Assert.That(deepPage.Items[^1].HistoryOrdinal, Is.EqualTo(14_960));
            Assert.That(sqlCommands.Any(s => s.Contains("OFFSET", StringComparison.OrdinalIgnoreCase)), Is.False,
                "Completion history must use ordinal range seek, never SQL OFFSET.");
            Assert.That(sqlCommands.Any(s => s.Contains("FETCH NEXT", StringComparison.OrdinalIgnoreCase)), Is.False,
                "Completion history must not emit SQL FETCH NEXT pagination.");
            Assert.That(sqlCommands.Any(s => s.Contains("CareTaskCompletionProjectionRecords", StringComparison.OrdinalIgnoreCase)), Is.True);
        });
    }

    [Test]
    public async Task IT_WPT_036_GetWorkerCompletionHistory_EnforcesHistoryRowVersionOnPageGt1_OutOfRangePage_And409StaleRestart()
    {
        var (_, _, _, _, taskId, _) = await SeedTaskAsync(CareTaskExecutionMethod.Worker);
        var (workerToken, _, _, workerId) = await JoinNewWorkerWithIdAsync(
            taskId, "Worker Fence", "0901001012");

        await SeedReadyProjectionWithLargeHistoryAsync(taskId, workerId, totalHistoryRows: 25);

        using var page1Req = new HttpRequestMessage(
            HttpMethod.Get,
            $"/api/worker-portal/tasks/{taskId}/completion-history?pageNumber=1&pageSize=10");
        page1Req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        using var page1Resp = await _client.SendAsync(page1Req);
        Assert.That(page1Resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var versionV0 = page1Resp.Headers.GetValues("X-History-RowVersion").Single();

        // Missing historyRowVersion on page 2 -> 400 WorkerPortal.HistoryRowVersion.Required
        using var missingReq = new HttpRequestMessage(
            HttpMethod.Get,
            $"/api/worker-portal/tasks/{taskId}/completion-history?pageNumber=2&pageSize=10");
        missingReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        using var missingResp = await _client.SendAsync(missingReq);
        await AssertValidationProblemAsync(missingResp, HttpStatusCode.BadRequest, WorkerPortalValidationCodes.HistoryRowVersionRequired);

        // Malformed 6-byte Base64 -> 400 WorkerPortal.HistoryRowVersion.InvalidFormat
        using var badFmtReq = new HttpRequestMessage(
            HttpMethod.Get,
            $"/api/worker-portal/tasks/{taskId}/completion-history?pageNumber=2&pageSize=10&historyRowVersion=AQIDBAUG");
        badFmtReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        using var badFmtResp = await _client.SendAsync(badFmtReq);
        await AssertValidationProblemAsync(badFmtResp, HttpStatusCode.BadRequest, WorkerPortalValidationCodes.HistoryRowVersionInvalidFormat);

        // Out-of-range page beyond TotalPages still checks version and returns 200 empty + X-History-RowVersion
        using var beyondReq = new HttpRequestMessage(
            HttpMethod.Get,
            $"/api/worker-portal/tasks/{taskId}/completion-history?pageNumber=5&pageSize=10&historyRowVersion={Uri.EscapeDataString(versionV0)}");
        beyondReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        using var beyondResp = await _client.SendAsync(beyondReq);
        var beyondPage = await beyondResp.Content.ReadFromJsonAsync<WorkerPortalPaginatedList<WorkerCompletionHistoryItemResponse>>(
            TestJsonOptions.CaseInsensitive);
        Assert.Multiple(() =>
        {
            Assert.That(beyondResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(beyondPage!.Items, Is.Empty);
            Assert.That(beyondPage.Metadata.TotalCount, Is.EqualTo(25));
            Assert.That(beyondResp.Headers.GetValues("X-History-RowVersion").Single(), Is.EqualTo(versionV0));
        });

        // Rotate task RowVersion via progress update (CompletionRevision stays unchanged -> head remains Ready) -> stale V0 fails with 409 Common.ConcurrencyConflict
        using var progressReq = new HttpRequestMessage(HttpMethod.Post, $"/api/worker-portal/tasks/{taskId}/progress-updates");
        progressReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        progressReq.Content = JsonContent.Create(new { note = "Rotate V0 to V1", issueFlag = "None", rowVersion = versionV0 });
        using var progressResp = await _client.SendAsync(progressReq);
        Assert.That(progressResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        using var stalePage2Req = new HttpRequestMessage(
            HttpMethod.Get,
            $"/api/worker-portal/tasks/{taskId}/completion-history?pageNumber=2&pageSize=10&historyRowVersion={Uri.EscapeDataString(versionV0)}");
        stalePage2Req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        using var stalePage2Resp = await _client.SendAsync(stalePage2Req);
        await AssertProblemErrorAsync(stalePage2Resp, HttpStatusCode.Conflict, CommonErrors.ConcurrencyConflict.Code);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task GetCompletionReads_WhenNoHeadExists_ReturnsEmptyOnlyForUnusedRevisionZero(bool hasOrphanDataset)
    {
        var (_, _, _, _, taskId, _) = await SeedTaskAsync(CareTaskExecutionMethod.Worker);
        var phone = hasOrphanDataset ? "0901001968" : "0901001967";
        var (token, _, _, _) = await JoinNewWorkerWithIdAsync(taskId, "Worker Empty History", phone);
        var version = await GetLatestTaskRowVersionAsync(taskId);
        var route = $"/api/worker-portal/tasks/{taskId}";

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.That(await db.CareTaskCompletionProjectionHeads.AnyAsync(h => h.CareTaskId == taskId), Is.False);
            if (hasOrphanDataset)
            {
                db.CareTaskCompletionDatasets.Add(CareTaskCompletionDataset.CreateBuilding(taskId, 0, _baseUtc));
                await db.SaveChangesAsync();
            }
        }

        async Task<HttpResponseMessage> GetAsync(string suffix)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, route + suffix);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return await _client.SendAsync(request);
        }

        using var current = await GetAsync("/current-completion");
        using var history = await GetAsync("/completion-history");
        if (hasOrphanDataset)
        {
            await AssertProblemErrorAsync(current, HttpStatusCode.ServiceUnavailable, WorkerPortalErrors.ProjectionUnavailable.Code);
            await AssertProblemErrorAsync(history, HttpStatusCode.ServiceUnavailable, WorkerPortalErrors.ProjectionUnavailable.Code);
            return;
        }

        var currentBody = await current.Content.ReadAsStringAsync();
        var historyBody = await history.Content.ReadFromJsonAsync<WorkerPortalPaginatedList<WorkerCompletionHistoryItemResponse>>(
            TestJsonOptions.CaseInsensitive);
        Assert.Multiple(() =>
        {
            Assert.That(current.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(current.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/json"));
            Assert.That(currentBody, Is.EqualTo("null"));
            Assert.That(current.Headers.GetValues("X-History-RowVersion").Single(), Is.EqualTo(version));
            Assert.That(history.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(historyBody!.Items, Is.Empty);
            Assert.That(historyBody.Metadata.TotalCount, Is.Zero);
            Assert.That(history.Headers.GetValues("X-History-RowVersion").Single(), Is.EqualTo(version));
        });

        var staleVersion = Uri.EscapeDataString(Convert.ToBase64String(new byte[8]));
        using var stale = await GetAsync($"/completion-history?pageNumber=2&historyRowVersion={staleVersion}");
        await AssertProblemErrorAsync(stale, HttpStatusCode.Conflict, CommonErrors.ConcurrencyConflict.Code);

        var encodedVersion = Uri.EscapeDataString(version);
        using var page2 = await GetAsync($"/completion-history?pageNumber=2&historyRowVersion={encodedVersion}");
        var page2Body = await page2.Content.ReadFromJsonAsync<WorkerPortalPaginatedList<WorkerCompletionHistoryItemResponse>>(
            TestJsonOptions.CaseInsensitive);
        Assert.Multiple(() =>
        {
            Assert.That(page2.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(page2Body!.Items, Is.Empty);
            Assert.That(page2Body.Metadata.PageNumber, Is.EqualTo(2));
            Assert.That(page2.Headers.GetValues("X-History-RowVersion").Single(), Is.EqualTo(version));
        });

        using var invalidPage = await GetAsync($"/completion-history?pageNumber=9007199254740992&historyRowVersion={encodedVersion}");
        await AssertValidationProblemAsync(invalidPage, HttpStatusCode.BadRequest, WorkerPortalValidationCodes.PageNumberOutOfRange);

        using var photos = await GetAsync($"/current-completion/photos?historyRowVersion={encodedVersion}");
        await AssertProblemErrorAsync(photos, HttpStatusCode.ServiceUnavailable, WorkerPortalErrors.ProjectionUnavailable.Code);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var task = await db.CareTasks.SingleAsync(t => t.Id == taskId);
            db.Entry(task).Property(t => t.CompletionRevision).CurrentValue = 1;
            await db.SaveChangesAsync();
        }

        using var missingCurrent = await GetAsync("/current-completion");
        using var missingHistory = await GetAsync("/completion-history");
        await AssertProblemErrorAsync(missingCurrent, HttpStatusCode.ServiceUnavailable, WorkerPortalErrors.ProjectionUnavailable.Code);
        await AssertProblemErrorAsync(missingHistory, HttpStatusCode.ServiceUnavailable, WorkerPortalErrors.ProjectionUnavailable.Code);
    }

    [Test]
    public async Task IT_WPT_037_GetWorkerCurrentCompletion_ReturnsSummaryOrJsonNull200_AndPhotosSubresourceEnforcesVersionAndMasking()
    {
        var (_, _, _, _, taskAId, _) = await SeedTaskAsync(CareTaskExecutionMethod.Worker);
        var (_, _, _, _, taskBId, _) = await SeedTaskAsync(CareTaskExecutionMethod.Worker);
        var (workerToken, workerSid, _, workerId) = await JoinNewWorkerWithIdAsync(
            taskAId, "Worker Current", "0901001013");

        await SeedReadyRichCurrentCompletionAsync(taskAId, workerId, workerSid, hasCurrent: true);

        using var summaryReq = new HttpRequestMessage(HttpMethod.Get, $"/api/worker-portal/tasks/{taskAId}/current-completion");
        summaryReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        using var summaryResp = await _client.SendAsync(summaryReq);
        var summaryDto = await summaryResp.Content.ReadFromJsonAsync<WorkerCurrentCompletionResponse>(TestJsonOptions.CaseInsensitive);
        var versionV0 = summaryResp.Headers.GetValues("X-History-RowVersion").Single();

        // /current-completion/photos WITHOUT historyRowVersion on page 1 -> 400 WorkerPortal.HistoryRowVersion.Required
        using var photosNoRvReq = new HttpRequestMessage(
            HttpMethod.Get,
            $"/api/worker-portal/tasks/{taskAId}/current-completion/photos?pageNumber=1&pageSize=10");
        photosNoRvReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        using var photosNoRvResp = await _client.SendAsync(photosNoRvReq);
        await AssertValidationProblemAsync(photosNoRvResp, HttpStatusCode.BadRequest, WorkerPortalValidationCodes.HistoryRowVersionRequired);

        // /current-completion/photos WITH valid historyRowVersion -> 200 sorted photoOrdinal ASC
        using var photosOkReq = new HttpRequestMessage(
            HttpMethod.Get,
            $"/api/worker-portal/tasks/{taskAId}/current-completion/photos?historyRowVersion={Uri.EscapeDataString(versionV0)}&pageNumber=1&pageSize=10");
        photosOkReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        using var photosOkResp = await _client.SendAsync(photosOkReq);
        var photosRaw = await photosOkResp.Content.ReadAsStringAsync();
        var photosPage = JsonSerializer.Deserialize<WorkerPortalPaginatedList<WorkerCompletionPhotoItemResponse>>(
            photosRaw, TestJsonOptions.CaseInsensitive);

        // Foreign task -> 404 CareTask.NotFound
        using var foreignCurrentReq = new HttpRequestMessage(HttpMethod.Get, $"/api/worker-portal/tasks/{taskBId}/current-completion");
        foreignCurrentReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        using var foreignCurrentResp = await _client.SendAsync(foreignCurrentReq);
        await AssertProblemErrorAsync(foreignCurrentResp, HttpStatusCode.NotFound, CareTaskErrors.NotFoundCode);

        AssertSecurityHeaders(summaryResp);
        AssertSecurityHeaders(photosOkResp);
        long[] expectedPhotoOrdinals = [0, 1, 2];
        Assert.Multiple(() =>
        {
            Assert.That(summaryResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(summaryDto, Is.Not.Null);
            Assert.That(summaryDto!.PhotoCount, Is.EqualTo(3));
            Assert.That(summaryDto.CompletionNotes, Is.EqualTo(new WorkerCompletionTextDescriptorResponse(false, 2)));
            Assert.That(summaryDto.ReworkReason, Is.EqualTo(new WorkerCompletionTextDescriptorResponse(false, 1)));

            Assert.That(photosOkResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(photosOkResp.Headers.GetValues("X-History-RowVersion").Single(), Is.EqualTo(versionV0));
            Assert.That(photosPage!.Items.Select(p => p.PhotoOrdinal), Is.EqualTo(expectedPhotoOrdinals));
            Assert.That(photosRaw, Does.Not.Contain("sourceOwnerUserId").IgnoreCase);
            Assert.That(photosRaw, Does.Not.Contain("storageKey").IgnoreCase);
        });

        // Subcase B: Ready dataset with HasCurrent == false -> 200 OK with literal JSON "null" (NEVER 204)
        await SeedReadyRichCurrentCompletionAsync(taskAId, workerId, workerSid, hasCurrent: false);
        using var nullCurrentReq = new HttpRequestMessage(HttpMethod.Get, $"/api/worker-portal/tasks/{taskAId}/current-completion");
        nullCurrentReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        using var nullCurrentResp = await _client.SendAsync(nullCurrentReq);
        var nullCurrentBody = (await nullCurrentResp.Content.ReadAsStringAsync()).Trim();

        AssertSecurityHeaders(nullCurrentResp);
        Assert.Multiple(() =>
        {
            Assert.That(nullCurrentResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(nullCurrentBody, Is.EqualTo("null"));
            Assert.That(nullCurrentResp.Headers.GetValues("X-History-RowVersion").Single(), Is.EqualTo(versionV0));
        });
    }

    [Test]
    public async Task IT_WPT_038_GetCurrentCompletionTextChunks_EnforcesScalarBoundaryFieldAllowlist_AndUnready503FailClosed()
    {
        var (_, _, _, _, taskId, _) = await SeedTaskAsync(CareTaskExecutionMethod.Worker);
        var (workerToken, workerSid, _, workerId) = await JoinNewWorkerWithIdAsync(
            taskId, "Worker TextChunks", "0901001014");

        var emojiBoundaryText = new string('B', 2047) + "\U0001F331" + new string('Z', 1000);
        await SeedReadyRichCurrentCompletionAsync(taskId, workerId, workerSid, hasCurrent: true, customNotes: emojiBoundaryText);
        var versionV0 = await GetLatestTaskRowVersionAsync(taskId);

        using var chunksReq = new HttpRequestMessage(
            HttpMethod.Get,
            $"/api/worker-portal/tasks/{taskId}/current-completion/text-chunks?field=completionNotes&historyRowVersion={Uri.EscapeDataString(versionV0)}&pageNumber=1&pageSize=10");
        chunksReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        using var chunksResp = await _client.SendAsync(chunksReq);
        var chunksPage = await chunksResp.Content.ReadFromJsonAsync<WorkerPortalPaginatedList<WorkerCompletionTextChunkResponse>>(
            TestJsonOptions.CaseInsensitive);

        using var invalidFieldReq = new HttpRequestMessage(
            HttpMethod.Get,
            $"/api/worker-portal/tasks/{taskId}/current-completion/text-chunks?field=disallowedInternalField&historyRowVersion={Uri.EscapeDataString(versionV0)}");
        invalidFieldReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        using var invalidFieldResp = await _client.SendAsync(invalidFieldReq);
        await AssertValidationProblemAsync(invalidFieldResp, HttpStatusCode.BadRequest, WorkerPortalValidationCodes.CompletionTextFieldInvalid);

        AssertSecurityHeaders(chunksResp);
        long[] expectedChunkOrdinals = [0, 1];
        Assert.Multiple(() =>
        {
            Assert.That(chunksResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(chunksPage!.Items, Has.Count.EqualTo(2));
            Assert.That(chunksPage.Items.Select(c => c.ChunkOrdinal), Is.EqualTo(expectedChunkOrdinals));
            Assert.That(chunksPage.Items.All(c => c.Text.EnumerateRunes().Count() <= 2048 && IsValidUtf16(c.Text)), Is.True);
            Assert.That(string.Concat(chunksPage.Items.Select(c => c.Text)), Is.EqualTo(emojiBoundaryText));
            Assert.That(chunksResp.Headers.GetValues("X-History-RowVersion").Single(), Is.EqualTo(versionV0));
        });

        // Set ProjectionHead to NotReady -> ALL W14-W19 endpoints fail closed with 503 WorkerPortal.ProjectionUnavailable
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var head = await db.Set<CareTaskCompletionProjectionHead>().SingleAsync(h => h.CareTaskId == taskId);
            head.MarkNotReady(_timeProvider.GetUtcNow());
            await db.SaveChangesAsync();
        }

        string[] projectionRoutes =
        [
            $"/api/worker-portal/tasks/{taskId}/completion-history?pageNumber=1&pageSize=10",
            $"/api/worker-portal/tasks/{taskId}/current-completion",
            $"/api/worker-portal/tasks/{taskId}/current-completion/photos?historyRowVersion={Uri.EscapeDataString(versionV0)}&pageNumber=1&pageSize=10",
            $"/api/worker-portal/tasks/{taskId}/current-completion/text-chunks?field=completionNotes&historyRowVersion={Uri.EscapeDataString(versionV0)}",
            $"/api/worker-portal/tasks/{taskId}/completion-history/0/photos?historyRowVersion={Uri.EscapeDataString(versionV0)}",
            $"/api/worker-portal/tasks/{taskId}/completion-history/0/text-chunks?field=completionNotes&historyRowVersion={Uri.EscapeDataString(versionV0)}"
        ];

        foreach (var route in projectionRoutes)
        {
            using var unreadyReq = new HttpRequestMessage(HttpMethod.Get, route);
            unreadyReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
            using var unreadyResp = await _client.SendAsync(unreadyReq);
            await AssertProblemErrorAsync(unreadyResp, HttpStatusCode.ServiceUnavailable, WorkerPortalErrors.ProjectionUnavailable.Code);
            AssertSecurityHeaders(unreadyResp);
        }
    }

    #endregion

    #region IT-WPT-042 & C2 Rate Limits: Forced RowVersion Race vs Owner Revoke + Fixed-Window Quotas

    [Test]
    public async Task IT_WPT_042_ProgressForcedRowVersionRotationRacingOwnerRevoke_AndC2WorkerOperationalQuotas()
    {
        var (_, _, ownerToken, _, taskId, _) = await SeedTaskAsync(CareTaskExecutionMethod.Worker);
        var (workerToken, workerSid, _) = await JoinNewWorkerViaPortalAsync(
            taskId, "Worker C2Race", "0901001015");

        // Start task to InProgress so progress update must perform forced parent RowVersion rotation
        var preStartRv = await GetLatestTaskRowVersionAsync(taskId);
        using (var firstProgReq = new HttpRequestMessage(HttpMethod.Post, $"/api/worker-portal/tasks/{taskId}/progress-updates"))
        {
            firstProgReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
            firstProgReq.Content = JsonContent.Create(new { note = "Start task", issueFlag = "None", rowVersion = preStartRv });
            using var firstProgResp = await _client.SendAsync(firstProgReq);
            Assert.That(firstProgResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        }

        var v0 = await GetLatestTaskRowVersionAsync(taskId);

        // Stage Owner Revoke holding V0 paused at Security applock while Progress update commits V1
        var ownerEnteredLock = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var workerCommittedV1 = new ManualResetEventSlim(false);

        _harness.OnBeforeAcquireAppLock = resource =>
        {
            if (MatchesLockResource(resource, "CareTask_Security", taskId) && !ownerEnteredLock.Task.IsCompleted)
            {
                ownerEnteredLock.TrySetResult();
                workerCommittedV1.Wait(TimeSpan.FromSeconds(15));
            }
        };

        var ownerRevokeTask = Task.Run(async () =>
        {
            using var ownerClient = _factory.CreateClient();
            ownerClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
            return await ownerClient.PostAsJsonAsync($"/api/care-tasks/{taskId}/worker-invitation/revoke", new { rowVersion = v0 });
        });

        await ownerEnteredLock.Task;
        _harness.OnBeforeAcquireAppLock = null;

        using (var raceProgressReq = new HttpRequestMessage(HttpMethod.Post, $"/api/worker-portal/tasks/{taskId}/progress-updates"))
        {
            raceProgressReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
            raceProgressReq.Content = JsonContent.Create(new { note = "InProgress rotation to V1", issueFlag = "None", rowVersion = v0 });
            using var raceProgressResp = await _client.SendAsync(raceProgressReq);
            Assert.That(raceProgressResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        }

        var v1 = await GetLatestTaskRowVersionAsync(taskId);
        Assert.That(v1, Is.Not.EqualTo(v0));
        workerCommittedV1.Set();

        using var ownerRevokeResp = await ownerRevokeTask;
        await AssertProblemErrorAsync(ownerRevokeResp, HttpStatusCode.Conflict, CommonErrors.ConcurrencyConflict.Code);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbTask = await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == taskId);
            Assert.That(dbTask.IsInvitationActive, Is.True, "Failed Owner revoke must leave invitation active.");
        }

        // A task has one worker. Exercise the independent session on a second task.
        _timeProvider.Advance(TimeSpan.FromSeconds(61));
        var workerQuotaToken = workerToken;
        var (_, _, _, _, otherTask, _) = await SeedTaskAsync(CareTaskExecutionMethod.Worker);
        var (workerOtherToken, otherSid, _) = await JoinNewWorkerViaPortalAsync(
            otherTask, "Worker QuotaB", "0901001017");
        Assert.That(otherSid, Is.Not.EqualTo(workerSid));

        // C2 Progress bucket: 10 / WorkerTask sid / 60s
        var chainRv = v1;
        for (var i = 0; i < 10; i++)
        {
            using var pReq = new HttpRequestMessage(HttpMethod.Post, $"/api/worker-portal/tasks/{taskId}/progress-updates");
            pReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerQuotaToken);
            pReq.Content = JsonContent.Create(new { note = $"Quota step {i + 1}", issueFlag = "None", rowVersion = chainRv });
            using var pResp = await _client.SendAsync(pReq);
            Assert.That(pResp.StatusCode, Is.EqualTo(HttpStatusCode.Created), $"Progress request #{i + 1} must succeed.");
            var pDto = await pResp.Content.ReadFromJsonAsync<WorkerProgressUpdateResponse>(TestJsonOptions.CaseInsensitive);
            chainRv = pDto!.RowVersion;
        }

        using var prog11Req = new HttpRequestMessage(HttpMethod.Post, $"/api/worker-portal/tasks/{taskId}/progress-updates");
        prog11Req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerQuotaToken);
        prog11Req.Content = JsonContent.Create(new { note = "Quota 11 rejected", issueFlag = "None", rowVersion = chainRv });
        using var prog11Resp = await _client.SendAsync(prog11Req);
        await AssertTooManyRequestsWithRetryAfterAsync(prog11Resp);

        // C2 JSON Reads bucket: 30 / WorkerTask sid / 60s
        for (var i = 0; i < 30; i++)
        {
            var url = (i % 2) == 0
                ? $"/api/worker-portal/tasks/{taskId}"
                : $"/api/worker-portal/tasks/{taskId}/progress-updates?pageNumber=1&pageSize=10";
            using var rReq = new HttpRequestMessage(HttpMethod.Get, url);
            rReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerQuotaToken);
            using var rResp = await _client.SendAsync(rReq);
            Assert.That(rResp.StatusCode, Is.EqualTo(HttpStatusCode.OK), $"Read request #{i + 1} must succeed.");
        }

        using var read31Req = new HttpRequestMessage(HttpMethod.Get, $"/api/worker-portal/tasks/{taskId}");
        read31Req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerQuotaToken);
        using var read31Resp = await _client.SendAsync(read31Req);
        await AssertTooManyRequestsWithRetryAfterAsync(read31Resp);

        // The other worker session still has its own budget.
        using var otherSidReq = new HttpRequestMessage(HttpMethod.Get, $"/api/worker-portal/tasks/{otherTask}");
        otherSidReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerOtherToken);
        using var otherSidResp = await _client.SendAsync(otherSidReq);
        Assert.That(otherSidResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // Window reset after 61s
        _timeProvider.Advance(TimeSpan.FromSeconds(61));
        using var afterWindowReq = new HttpRequestMessage(HttpMethod.Get, $"/api/worker-portal/tasks/{taskId}");
        afterWindowReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerQuotaToken);
        using var afterWindowResp = await _client.SendAsync(afterWindowReq);
        Assert.That(afterWindowResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(workerSid, Is.Not.EqualTo(Guid.Empty));
    }

    #endregion

    #region IT-WPT-045..054: SQL Publication/Cleanup/Staging Coordinators, History Subresources & Deferred Isolation

    [Test]
    public async Task IT_WPT_045_PublicationCoordinator_AtomicHeadSwitchAndStaleProgressRacePreservesBusinessState()
    {
        var (_, _, _, _, taskId, _) = await SeedTaskAsync(CareTaskExecutionMethod.Worker);
        var (workerToken, _, _) = await JoinNewWorkerViaPortalAsync(taskId, "Worker Pub", "0901001018");
        var v0Bytes = await GetLatestTaskRowVersionBytesAsync(taskId);

        Guid c0Id;
        Guid c1Id;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var c0 = CareTaskCompletionDataset.CreateBuilding(taskId, 0, _baseUtc);
            c0.Seal();
            c0.ValidateAndMarkValidated("digest-c0", "v1", 0, false);

            var c1 = CareTaskCompletionDataset.CreateBuilding(taskId, 0, _baseUtc.AddMinutes(1));
            c1.Seal();
            c1.ValidateAndMarkValidated("digest-c1", "v1", 0, false);

            var head = CareTaskCompletionProjectionHead.CreateNotReady(taskId, _baseUtc);
            await db.Set<CareTaskCompletionDataset>().AddRangeAsync(c0, c1);
            db.Set<CareTaskCompletionProjectionHead>().Add(head);
            await db.SaveChangesAsync();

            c0Id = c0.Id;
            c1Id = c1.Id;
        }

        // 1) Atomic success switch C0 under Security(task) -> candidate(C0) locks
        _harness.ResetObservations();
        using (var scope = _factory.Services.CreateScope())
        {
            var pubCoordinator = scope.ServiceProvider.GetRequiredService<IWorkerCompletionPublicationCoordinator>();
            var pubRes = await pubCoordinator.PublishValidatedCandidateAsync(
                taskId, c0Id, v0Bytes, expectedCompletionRevision: 0, expectedManifestDigest: "digest-c0", CancellationToken.None);
            Assert.That(pubRes.IsSuccess, Is.True);
        }

        var locks = _harness.AcquiredLockResources.ToList();
        var secIdx = locks.FindIndex(r => MatchesLockResource(r, "CareTask_Security", taskId));
        var candIdx = locks.FindIndex(r => MatchesLockResource(r, "CareTask_CompletionDataset", c0Id));
        Assert.Multiple(() =>
        {
            Assert.That(secIdx, Is.GreaterThanOrEqualTo(0));
            Assert.That(candIdx, Is.GreaterThan(secIdx), "Must acquire Security(task) before candidate(dataset).");
        });

        // 2) Racing Progress update rotates V0 -> V1 while CompletionRevision remains 0 -> publication aborts C1 without overwriting C0 or V1
        using (var progReq = new HttpRequestMessage(HttpMethod.Post, $"/api/worker-portal/tasks/{taskId}/progress-updates"))
        {
            progReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
            progReq.Content = JsonContent.Create(new { note = "Racing progress V1", issueFlag = "None", rowVersion = RowVersionHelper.ToBase64(v0Bytes) });
            using var progResp = await _client.SendAsync(progReq);
            Assert.That(progResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        }

        var v1Bytes = await GetLatestTaskRowVersionBytesAsync(taskId);
        using (var raceScope = _factory.Services.CreateScope())
        {
            var pubCoordinator = raceScope.ServiceProvider.GetRequiredService<IWorkerCompletionPublicationCoordinator>();
            var raceRes = await pubCoordinator.PublishValidatedCandidateAsync(
                taskId, c1Id, v0Bytes, expectedCompletionRevision: 0, expectedManifestDigest: "digest-c1", CancellationToken.None);
            Assert.That(raceRes.IsFailure, Is.True);
        }

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var dbHead = await verifyDb.Set<CareTaskCompletionProjectionHead>().AsNoTracking().SingleAsync(h => h.CareTaskId == taskId);
        var dbC1 = await verifyDb.Set<CareTaskCompletionDataset>().AsNoTracking().SingleAsync(d => d.Id == c1Id);
        var dbTask = await verifyDb.CareTasks.Include(t => t.ProgressUpdates).AsNoTracking().SingleAsync(t => t.Id == taskId);

        Assert.Multiple(() =>
        {
            Assert.That(dbHead.Status, Is.EqualTo(ProjectionHeadStatus.Ready));
            Assert.That(dbHead.ActiveDatasetId, Is.EqualTo(c0Id));
            Assert.That(dbC1.State, Is.EqualTo(CompletionDatasetState.Aborted));
            Assert.That(dbTask.RowVersion, Is.EqualTo(v1Bytes));
            Assert.That(dbTask.CompletionRevision, Is.EqualTo(0L));
            Assert.That(dbTask.ProgressUpdates, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task IT_WPT_046_TwoPhaseCleanupCoordinator_DetachesSupersededUnderSecurityThenPurgesCandidateOnlyWithoutCascade()
    {
        var (_, ownerId, _, _, taskId, _) = await SeedTaskAsync(CareTaskExecutionMethod.Worker);
        Guid activeHeadId;
        Guid priorDatasetId;
        Guid keptAttachmentId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var worker = Worker.Create(await db.CareTasks.Where(t => t.Id == taskId).Select(t => t.MemberOrchardId).SingleAsync(), "Cleanup W", "0901001019", _baseUtc).Value;
            db.Set<Worker>().Add(worker);

            var att = Attachment.Create("CareTask", taskId, FileType.Photo, DocumentKind.CompletionPhoto,
                "https://blob.local/keep.jpg", "keep.jpg", "image/jpeg", 4096, ownerId, ActorType.User, _baseUtc);
            db.Set<Attachment>().Add(att);
            keptAttachmentId = att.Id;

            var active = CareTaskCompletionDataset.CreateBuilding(taskId, 1, _baseUtc);
            active.Seal();
            active.ValidateAndMarkValidated("digest-active", "v1", 0, true);
            active.Publish(taskId, "digest-active", _baseUtc);

            var prior = CareTaskCompletionDataset.CreateBuilding(taskId, 0, _baseUtc.AddMinutes(-10));
            prior.Seal();
            prior.ValidateAndMarkValidated("digest-prior", "v1", 1, false);
            prior.Publish(taskId, "digest-prior", _baseUtc.AddMinutes(-9));

            var head = CareTaskCompletionProjectionHead.CreateNotReady(taskId, _baseUtc);
            head.PublishDataset(active.Id, 1, 0, true, _baseUtc);

            var priorRec = CareTaskCompletionProjectionRecord.CreateHistory(
                prior.Id, 0, _baseUtc.AddMinutes(-12), worker.Id, 1,
                completionNotesIsNull: false, completionNotesChunkCount: 2,
                reworkReasonIsNull: true, reworkReasonChunkCount: 0, null, null);
            var priorPhoto = CareTaskCompletionProjectionPhoto.CreateOwnerPhoto(prior.Id, 0, 0, att.Id, ownerId);
            var priorChunk0 = CareTaskCompletionProjectionTextChunk.Create(prior.Id, 0, "completionNotes", 0, "Chunk 0");
            var priorChunk1 = CareTaskCompletionProjectionTextChunk.Create(prior.Id, 0, "completionNotes", 1, "Chunk 1");

            await db.Set<CareTaskCompletionDataset>().AddRangeAsync(active, prior);
            db.Set<CareTaskCompletionProjectionHead>().Add(head);
            db.Set<CareTaskCompletionProjectionRecord>().Add(priorRec);
            db.Set<CareTaskCompletionProjectionPhoto>().Add(priorPhoto);
            await db.Set<CareTaskCompletionProjectionTextChunk>().AddRangeAsync(priorChunk0, priorChunk1);
            await db.SaveChangesAsync();

            activeHeadId = active.Id;
            priorDatasetId = prior.Id;
        }

        // Cannot detach active head dataset
        using (var scope = _factory.Services.CreateScope())
        {
            var cleanup = scope.ServiceProvider.GetRequiredService<IWorkerCompletionCleanupCoordinator>();
            var pub = scope.ServiceProvider.GetRequiredService<IWorkerCompletionPublicationCoordinator>();
            var activeDetach = await cleanup.DetachSupersededDatasetAsync(taskId, activeHeadId, CancellationToken.None);
            Assert.That(activeDetach.IsFailure, Is.True);

            // Phase 1 detach superseded -> Security(task) -> candidate(priorDataset) -> RetiredDeleting
            _harness.ResetObservations();
            var priorDetach = await cleanup.DetachSupersededDatasetAsync(taskId, priorDatasetId, CancellationToken.None);
            Assert.That(priorDetach.IsSuccess, Is.True);

            var phase1Locks = _harness.AcquiredLockResources.ToList();
            var p1Sec = phase1Locks.FindIndex(r => MatchesLockResource(r, "CareTask_Security", taskId));
            var p1Cand = phase1Locks.FindIndex(r => MatchesLockResource(r, "CareTask_CompletionDataset", priorDatasetId));
            Assert.That(p1Sec, Is.GreaterThanOrEqualTo(0));
            Assert.That(p1Cand, Is.GreaterThan(p1Sec));

            // RetiredDeleting rejects re-publish
            var vBytes = await GetLatestTaskRowVersionBytesAsync(taskId);
            var republish = await pub.PublishValidatedCandidateAsync(taskId, priorDatasetId, vBytes, 1, "digest-prior", CancellationToken.None);
            Assert.That(republish.IsFailure, Is.True);

            // Phase 2 candidate-only bounded purge without holding CareTask_Security lock
            _harness.ResetObservations();
            var totalDeleted = 0;
            for (var step = 0; step < 10; step++)
            {
                var batch = await cleanup.PurgeRetiredDatasetBatchAsync(priorDatasetId, batchSize: 2, CancellationToken.None);
                Assert.That(batch.IsSuccess, Is.True);
                totalDeleted += batch.Value;
                if (batch.Value == 0)
                {
                    break;
                }
            }

            Assert.That(totalDeleted, Is.GreaterThan(0));
            Assert.That(_harness.AcquiredLockResources.Any(r => MatchesLockResource(r, "CareTask_Security", taskId)), Is.False,
                "Phase 2 purge must acquire ONLY candidate dataset lock, never CareTask_Security.");
        }

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Multiple(() =>
        {
            Assert.That(verifyDb.Set<CareTaskCompletionDataset>().Any(d => d.Id == priorDatasetId), Is.False);
            Assert.That(verifyDb.Set<CareTaskCompletionProjectionRecord>().Any(r => r.DatasetId == priorDatasetId), Is.False);
            Assert.That(verifyDb.Set<CareTaskCompletionProjectionPhoto>().Any(p => p.DatasetId == priorDatasetId), Is.False);
            Assert.That(verifyDb.Set<CareTaskCompletionProjectionTextChunk>().Any(c => c.DatasetId == priorDatasetId), Is.False);
            Assert.That(verifyDb.Set<CareTaskCompletionDataset>().Any(d => d.Id == activeHeadId), Is.True);
            Assert.That(verifyDb.CareTasks.Any(t => t.Id == taskId), Is.True);
            Assert.That(verifyDb.Set<Attachment>().Any(a => a.Id == keptAttachmentId), Is.True);
        });
    }

    [Test]
    public async Task IT_WPT_047_ChunkedExportCoordinator_VersionFencesAcrossChunksAndAbortsOnConcurrentProgressV1()
    {
        var (_, ownerId, _, _, taskId, _) = await SeedTaskAsync(CareTaskExecutionMethod.Worker);
        var (workerToken, _, _) = await JoinNewWorkerViaPortalAsync(taskId, "Worker Export", "0901001020");

        // Move task to InProgress so progress updates rotate RowVersion V0 -> V1 while CompletionRevision remains 1
        var curRv = await GetLatestTaskRowVersionAsync(taskId);
        using (var progStartReq = new HttpRequestMessage(HttpMethod.Post, $"/api/worker-portal/tasks/{taskId}/progress-updates"))
        {
            progStartReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
            progStartReq.Content = JsonContent.Create(new { note = "Begin work", issueFlag = "None", rowVersion = curRv });
            using var progStartResp = await _client.SendAsync(progStartReq);
            Assert.That(progStartResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbTask = await db.CareTasks.SingleAsync(t => t.Id == taskId);
            var historyCompletedAt = _baseUtc.AddHours(-1);
            var currentPhoto = Attachment.Create("CareTask", taskId, FileType.Photo, DocumentKind.CompletionPhoto,
                $"https://blob.local/{taskId}/export-current.jpg", "export-current.jpg", "image/jpeg", 1024, ownerId, ActorType.User, _baseUtc);
            var historyPhoto = Attachment.Create("CareTask", taskId, FileType.Photo, DocumentKind.CompletionPhoto,
                $"https://blob.local/{taskId}/export-history.jpg", "export-history.jpg", "image/jpeg", 2048, ownerId, ActorType.User, historyCompletedAt);
            await db.Set<Attachment>().AddRangeAsync(currentPhoto, historyPhoto);

            var payload = new TaskCompletionPayload(
                TaskCompletionRecord.Restore(_baseUtc, null, new string('C', 3000), [currentPhoto.Id]),
                [TaskCompletionRecord.Restore(historyCompletedAt, null, new string('H', 2500), [historyPhoto.Id])]);
            typeof(CareTask).GetProperty(nameof(CareTask.CompletionPayload))!.SetValue(dbTask, payload);
            typeof(CareTask).GetProperty(nameof(CareTask.CompletionRevision))!.SetValue(dbTask, 1L);
            await db.SaveChangesAsync();
        }

        var v0BeforeExport = await GetLatestTaskRowVersionAsync(taskId);
        var hookCalls = 0;
        var lockEventsDuringHook = 0;

        using (var exportScope = _factory.Services.CreateScope())
        {
            var staging = exportScope.ServiceProvider.GetRequiredService<IWorkerCompletionStagingCoordinator>();
            var exportRes = await staging.StageChunkedExportAsync(
                taskId,
                maxChunksPerRead: 1,
                betweenChunksHook: async (_, ct) =>
                {
                    hookCalls++;
                    lockEventsDuringHook = _harness.CountActiveLocks(r => MatchesLockResource(r, "CareTask_Security", taskId));

                    using var concurrentClient = _factory.CreateClient();
                    concurrentClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
                    using var progResp = await concurrentClient.PostAsJsonAsync(
                        $"/api/worker-portal/tasks/{taskId}/progress-updates",
                        new { note = "Concurrent export V1", issueFlag = "None", rowVersion = v0BeforeExport },
                        ct);
                    Assert.That(progResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
                },
                CancellationToken.None);

            Assert.That(exportRes.IsFailure, Is.True);
            Assert.That(exportRes.Error.Code, Is.EqualTo(CommonErrors.ConcurrencyConflict.Code));
        }

        var v1AfterExport = await GetLatestTaskRowVersionAsync(taskId);
        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var datasets = await verifyDb.Set<CareTaskCompletionDataset>().AsNoTracking()
            .Where(d => d.CareTaskId == taskId)
            .ToListAsync();
        var dbTaskFinal = await verifyDb.CareTasks.Include(t => t.ProgressUpdates).AsNoTracking()
            .SingleAsync(t => t.Id == taskId);

        Assert.Multiple(() =>
        {
            Assert.That(hookCalls, Is.EqualTo(1), "The export fence must abort after the first concurrent progress update.");
            Assert.That(lockEventsDuringHook, Is.EqualTo(0), "Chunked export must NOT hold CareTask_Security lock across barrier/I/O.");
            Assert.That(datasets, Is.Not.Empty);
            Assert.That(datasets.All(d => d.State == CompletionDatasetState.Aborted), Is.True);
            Assert.That(v1AfterExport, Is.Not.EqualTo(v0BeforeExport));
            Assert.That(dbTaskFinal.CompletionRevision, Is.EqualTo(1L));
            Assert.That(dbTaskFinal.ProgressUpdates, Has.Count.EqualTo(2));
        });
    }

    [Test]
    public async Task IT_WPT_048_CandidateWriteGuard_RejectsPostValidatedAppendTransitionsAbortedAndBlocksManifestReuse()
    {
        var (_, ownerId, _, _, taskId, _) = await SeedTaskAsync(CareTaskExecutionMethod.Worker);
        Guid candidateId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var worker = Worker.Create(
                await db.CareTasks.Where(t => t.Id == taskId).Select(t => t.MemberOrchardId).SingleAsync(),
                "Guard W", "0901001021", _baseUtc).Value;
            db.Set<Worker>().Add(worker);

            var building = CareTaskCompletionDataset.CreateBuilding(taskId, 0, _baseUtc);
            db.Set<CareTaskCompletionDataset>().Add(building);
            await db.SaveChangesAsync();
            candidateId = building.Id;

            var staging = scope.ServiceProvider.GetRequiredService<IWorkerCompletionStagingCoordinator>();
            var pub = scope.ServiceProvider.GetRequiredService<IWorkerCompletionPublicationCoordinator>();

            var rec = CareTaskCompletionProjectionRecord.CreateCurrent(
                candidateId, _baseUtc, worker.Id, 0,
                completionNotesIsNull: false, completionNotesChunkCount: 1,
                reworkReasonIsNull: true, reworkReasonChunkCount: 0);
            var chunk = CareTaskCompletionProjectionTextChunk.Create(candidateId, -1, "completionNotes", 0, "Staged initial note");

            var appendOk = await staging.AppendStagedBatchAsync(candidateId, [rec], [], [chunk], CancellationToken.None);
            var sealOk = await staging.SealCandidateAsync(candidateId, CancellationToken.None);
            var validateOk = await staging.ValidateCandidateAsync(candidateId, "manifest-ok-v1", "v1", 0, true, CancellationToken.None);
            Assert.Multiple(() =>
            {
                Assert.That(appendOk.IsSuccess, Is.True);
                Assert.That(sealOk.IsSuccess, Is.True);
                Assert.That(validateOk.IsSuccess, Is.True);
            });

            // Illegal write attempt on Validated candidate -> rejected, rows untouched, CAS -> Aborted
            var illegalChunk = CareTaskCompletionProjectionTextChunk.Create(candidateId, -1, "completionNotes", 1, "Illegal late chunk");
            var violationRes = await staging.AppendStagedBatchAsync(candidateId, [], [], [illegalChunk], CancellationToken.None);
            Assert.That(violationRes.IsFailure, Is.True);

            var vBytes = await GetLatestTaskRowVersionBytesAsync(taskId);
            var reusePublish = await pub.PublishValidatedCandidateAsync(taskId, candidateId, vBytes, 0, "manifest-ok-v1", CancellationToken.None);
            Assert.That(reusePublish.IsFailure, Is.True);
        }

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var dbCand = await verifyDb.Set<CareTaskCompletionDataset>().AsNoTracking().SingleAsync(d => d.Id == candidateId);
        var chunkCount = await verifyDb.Set<CareTaskCompletionProjectionTextChunk>().CountAsync(c => c.DatasetId == candidateId);
        var hasReadyHead = await verifyDb.Set<CareTaskCompletionProjectionHead>()
            .AnyAsync(h => h.CareTaskId == taskId && h.Status == ProjectionHeadStatus.Ready);

        Assert.Multiple(() =>
        {
            Assert.That(dbCand.State, Is.EqualTo(CompletionDatasetState.Aborted));
            Assert.That(dbCand.ManifestDigest, Is.EqualTo("manifest-ok-v1"));
            Assert.That(chunkCount, Is.EqualTo(1));
            Assert.That(hasReadyHead, Is.False);
        });
    }

    [Test]
    public async Task IT_WPT_049_IT_WPT_051_HistoryPhotosAndTextChunks_EnforceReadPinAllowlists404And503CorruptionGuard()
    {
        var (_, ownerId, _, _, taskId, _) = await SeedTaskAsync(CareTaskExecutionMethod.Worker);
        var (workerToken, _, _, _) = await JoinNewWorkerWithIdAsync(
            taskId, "Worker HistSub", "0901001022");

        var historyNotes = new string('H', 2047) + "\U0001F331" + new string('E', 500);
        var datasetId = await SeedReadyHistoryWithSubresourcesAsync(taskId, ownerId, historyNotes);
        var versionV0 = await GetLatestTaskRowVersionAsync(taskId);

        // Positive W19 (text-chunks) & W18 (photos) under Security read-pin
        _harness.ResetObservations();
        using var histTextReq = new HttpRequestMessage(
            HttpMethod.Get,
            $"/api/worker-portal/tasks/{taskId}/completion-history/0/text-chunks?field=completionNotes&historyRowVersion={Uri.EscapeDataString(versionV0)}&pageNumber=1&pageSize=10");
        histTextReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        using var histTextResp = await _client.SendAsync(histTextReq);
        var histTextPage = await histTextResp.Content.ReadFromJsonAsync<WorkerPortalPaginatedList<WorkerCompletionTextChunkResponse>>(
            TestJsonOptions.CaseInsensitive);

        var textEvents = _harness.SnapshotEvents();
        var tLock = textEvents.FindIndex(e => MatchesLockResource(e, "CareTask_Security", taskId));
        var tChunkSql = textEvents.FindIndex(e => e.StartsWith("Sql:", StringComparison.Ordinal) && e.Contains("TextChunks", StringComparison.OrdinalIgnoreCase));
        var tDispose = textEvents.FindIndex(e => e.StartsWith("TxDispose", StringComparison.Ordinal));

        using var histPhotosReq = new HttpRequestMessage(
            HttpMethod.Get,
            $"/api/worker-portal/tasks/{taskId}/completion-history/0/photos?historyRowVersion={Uri.EscapeDataString(versionV0)}&pageNumber=1&pageSize=10");
        histPhotosReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        using var histPhotosResp = await _client.SendAsync(histPhotosReq);
        var histPhotosRaw = await histPhotosResp.Content.ReadAsStringAsync();
        var histPhotosPage = JsonSerializer.Deserialize<WorkerPortalPaginatedList<WorkerCompletionPhotoItemResponse>>(
            histPhotosRaw, TestJsonOptions.CaseInsensitive);

        AssertSecurityHeaders(histTextResp);
        AssertSecurityHeaders(histPhotosResp);
        long[] expectedPhotoOrdinals = [0, 1, 2];
        Assert.Multiple(() =>
        {
            Assert.That(tLock, Is.GreaterThanOrEqualTo(0));
            Assert.That(tChunkSql, Is.GreaterThan(tLock));
            Assert.That(tDispose, Is.GreaterThan(tChunkSql));

            Assert.That(histTextResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(histTextPage!.Items, Has.Count.EqualTo(2));
            Assert.That(histTextPage.Items.All(c => c.Text.EnumerateRunes().Count() <= 2048 && IsValidUtf16(c.Text)), Is.True);
            Assert.That(string.Concat(histTextPage.Items.Select(c => c.Text)), Is.EqualTo(historyNotes));
            Assert.That(histTextResp.Headers.GetValues("X-History-RowVersion").Single(), Is.EqualTo(versionV0));

            Assert.That(histPhotosResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(histPhotosPage!.Metadata.TotalCount, Is.EqualTo(3));
            Assert.That(histPhotosPage.Items.Select(p => p.PhotoOrdinal), Is.EqualTo(expectedPhotoOrdinals));
            Assert.That(histPhotosResp.Headers.GetValues("X-History-RowVersion").Single(), Is.EqualTo(versionV0));
            Assert.That(histPhotosRaw, Does.Not.Contain("storageKey").IgnoreCase);
            Assert.That(histPhotosRaw, Does.Not.Contain("sourceOwnerUserId").IgnoreCase);
        });

        // Ordinal > 2^53 - 1 -> 400 WorkerPortal.HistoryOrdinal.Invalid; Out-of-range non-negative ordinal (99 >= head.HistoryCount) -> 404 WorkerPortal.CompletionRecordNotFound
        using var overflowOrdReq = new HttpRequestMessage(
            HttpMethod.Get,
            $"/api/worker-portal/tasks/{taskId}/completion-history/9007199254740992/photos?historyRowVersion={Uri.EscapeDataString(versionV0)}&pageNumber=1&pageSize=10");
        overflowOrdReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        using var overflowOrdResp = await _client.SendAsync(overflowOrdReq);
        await AssertValidationProblemAsync(overflowOrdResp, HttpStatusCode.BadRequest, WorkerPortalValidationCodes.HistoryOrdinalInvalid);

        using var outTextReq = new HttpRequestMessage(
            HttpMethod.Get,
            $"/api/worker-portal/tasks/{taskId}/completion-history/99/text-chunks?field=completionNotes&historyRowVersion={Uri.EscapeDataString(versionV0)}&pageNumber=1&pageSize=10");
        outTextReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        using var outTextResp = await _client.SendAsync(outTextReq);
        await AssertProblemErrorAsync(outTextResp, HttpStatusCode.NotFound, WorkerPortalErrors.CompletionRecordNotFound.Code);

        using var outPhotoReq = new HttpRequestMessage(
            HttpMethod.Get,
            $"/api/worker-portal/tasks/{taskId}/completion-history/99/photos?historyRowVersion={Uri.EscapeDataString(versionV0)}&pageNumber=1&pageSize=10");
        outPhotoReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        using var outPhotoResp = await _client.SendAsync(outPhotoReq);
        await AssertProblemErrorAsync(outPhotoResp, HttpStatusCode.NotFound, WorkerPortalErrors.CompletionRecordNotFound.Code);

        // Corrupt coverage: omit in-range photo & text chunk row while header/record still declares counts -> 503 WorkerPortal.ProjectionUnavailable (NO 404 fallback)
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var chunkToDelete = await db.Set<CareTaskCompletionProjectionTextChunk>()
                .SingleAsync(c => c.DatasetId == datasetId && c.RecordOrdinal == 0 && c.TextField == "completionNotes" && c.ChunkOrdinal == 1);
            var photoToDelete = await db.Set<CareTaskCompletionProjectionPhoto>()
                .SingleAsync(p => p.DatasetId == datasetId && p.RecordOrdinal == 0 && p.PhotoOrdinal == 2);
            db.Remove(chunkToDelete);
            db.Remove(photoToDelete);
            await db.SaveChangesAsync();
        }

        using var corruptTextReq = new HttpRequestMessage(
            HttpMethod.Get,
            $"/api/worker-portal/tasks/{taskId}/completion-history/0/text-chunks?field=completionNotes&historyRowVersion={Uri.EscapeDataString(versionV0)}&pageNumber=1&pageSize=10");
        corruptTextReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        using var corruptTextResp = await _client.SendAsync(corruptTextReq);
        await AssertProblemErrorAsync(corruptTextResp, HttpStatusCode.ServiceUnavailable, WorkerPortalErrors.ProjectionUnavailable.Code);

        using var corruptPhotosReq = new HttpRequestMessage(
            HttpMethod.Get,
            $"/api/worker-portal/tasks/{taskId}/completion-history/0/photos?historyRowVersion={Uri.EscapeDataString(versionV0)}&pageNumber=1&pageSize=10");
        corruptPhotosReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        using var corruptPhotosResp = await _client.SendAsync(corruptPhotosReq);
        await AssertProblemErrorAsync(corruptPhotosResp, HttpStatusCode.ServiceUnavailable, WorkerPortalErrors.ProjectionUnavailable.Code);
    }

    [Test]
    public async Task IT_WPT_050_StagingInFlightBatchVsSeal_SerializesUnderCandidateLockWithoutSecurityInversion()
    {
        var (_, ownerId, _, _, taskId, _) = await SeedTaskAsync(CareTaskExecutionMethod.Worker);
        Guid candidateId;
        Guid workerId;
        Guid attId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var worker = Worker.Create(
                await db.CareTasks.Where(t => t.Id == taskId).Select(t => t.MemberOrchardId).SingleAsync(),
                "Batch Seal W", "0901001023", _baseUtc).Value;
            db.Set<Worker>().Add(worker);
            workerId = worker.Id;

            var att = Attachment.Create("CareTask", taskId, FileType.Photo, DocumentKind.CompletionPhoto,
                "https://blob.local/batch.jpg", "batch.jpg", "image/jpeg", 2048, ownerId, ActorType.User, _baseUtc);
            db.Set<Attachment>().Add(att);
            attId = att.Id;

            var building = CareTaskCompletionDataset.CreateBuilding(taskId, 0, _baseUtc);
            db.Set<CareTaskCompletionDataset>().Add(building);
            await db.SaveChangesAsync();
            candidateId = building.Id;
        }

        var batchHoldEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var sealQueued = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var completionOrder = new ConcurrentQueue<string>();

        _harness.ResetObservations();
        _harness.BeforeCommitAsyncHook = async ct =>
        {
            batchHoldEntered.TrySetResult();
            await sealQueued.Task.WaitAsync(TimeSpan.FromSeconds(15), ct);
            await Task.Delay(150, ct);
        };

        var batchTask = Task.Run(async () =>
        {
            using var scope = _factory.Services.CreateScope();
            var staging = scope.ServiceProvider.GetRequiredService<IWorkerCompletionStagingCoordinator>();
            var rec = CareTaskCompletionProjectionRecord.CreateCurrent(candidateId, _baseUtc, workerId, 1, false, 1, true, 0);
            var photo = CareTaskCompletionProjectionPhoto.CreateOwnerPhoto(candidateId, -1, 0, attId, ownerId);
            var chunk = CareTaskCompletionProjectionTextChunk.Create(candidateId, -1, "completionNotes", 0, "Committed before Seal");
            var res = await staging.AppendStagedBatchAsync(candidateId, [rec], [photo], [chunk], CancellationToken.None);
            completionOrder.Enqueue("Batch");
            return res;
        });

        await batchHoldEntered.Task.WaitAsync(TimeSpan.FromSeconds(15));
        _harness.BeforeCommitAsyncHook = null;

        var sealTask = Task.Run(async () =>
        {
            using var scope = _factory.Services.CreateScope();
            var staging = scope.ServiceProvider.GetRequiredService<IWorkerCompletionStagingCoordinator>();
            sealQueued.TrySetResult();
            var res = await staging.SealCandidateAsync(candidateId, CancellationToken.None);
            completionOrder.Enqueue("Seal");
            return res;
        });

        var batchRes = await batchTask;
        var sealRes = await sealTask;

        // Post-seal batch write attempt must fail without altering staged rows
        using (var postSealScope = _factory.Services.CreateScope())
        {
            var staging = postSealScope.ServiceProvider.GetRequiredService<IWorkerCompletionStagingCoordinator>();
            var lateChunk = CareTaskCompletionProjectionTextChunk.Create(candidateId, -1, "completionNotes", 1, "Late chunk");
            var lateRes = await staging.AppendStagedBatchAsync(candidateId, [], [], [lateChunk], CancellationToken.None);
            Assert.That(lateRes.IsFailure, Is.True);
        }

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var dbCand = await verifyDb.Set<CareTaskCompletionDataset>().AsNoTracking().SingleAsync(d => d.Id == candidateId);
        var savedChunks = await verifyDb.Set<CareTaskCompletionProjectionTextChunk>().CountAsync(c => c.DatasetId == candidateId);
        var savedPhotos = await verifyDb.Set<CareTaskCompletionProjectionPhoto>().CountAsync(p => p.DatasetId == candidateId);

        string[] expectedCompletionOrder = ["Batch", "Seal"];
        Assert.Multiple(() =>
        {
            Assert.That(batchRes.IsSuccess, Is.True);
            Assert.That(sealRes.IsSuccess, Is.True);
            Assert.That(completionOrder.ToArray(), Is.EqualTo(expectedCompletionOrder));
            Assert.That(dbCand.State, Is.EqualTo(CompletionDatasetState.Sealed));
            Assert.That(savedChunks, Is.EqualTo(1));
            Assert.That(savedPhotos, Is.EqualTo(1));
            Assert.That(_harness.AcquiredLockResources.Any(r => MatchesLockResource(r, "CareTask_Security", taskId)), Is.False,
                "Staging batch & seal must not hold CareTask_Security lock.");
        });
    }

    [Test]
    public async Task IT_WPT_052_DeferredEffectsBuffer_IsolatesPostCommitCallbackExceptionAndClearsOnPreCommitRollback()
    {
        var (_, _, _, _, taskId, _) = await SeedTaskAsync(CareTaskExecutionMethod.Worker);
        var (workerToken, _, _) = await JoinNewWorkerViaPortalAsync(taskId, "Worker Deferred", "0901001024");
        var v0 = await GetLatestTaskRowVersionAsync(taskId);

        // 1) Confirmed commit: Callback A throws, Callback B still runs, response stays 201 Created (NOT 503 CommitAmbiguous)
        var callbackBExecuted = false;
        _harness.OnAuditAddBuffer = buffer =>
        {
            buffer.EnqueuePostCommitCallback(_ => throw new InvalidOperationException("Simulated observability sink fault."));
            buffer.EnqueuePostCommitCallback(_ =>
            {
                callbackBExecuted = true;
                return Task.CompletedTask;
            });
        };

        using var okReq = new HttpRequestMessage(HttpMethod.Post, $"/api/worker-portal/tasks/{taskId}/progress-updates");
        okReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        okReq.Content = JsonContent.Create(new { note = "Deferred callback check", issueFlag = "None", rowVersion = v0 });
        using var okResp = await _client.SendAsync(okReq);
        var okDto = await okResp.Content.ReadFromJsonAsync<WorkerProgressUpdateResponse>(TestJsonOptions.CaseInsensitive);
        var v1 = okDto!.RowVersion;

        Assert.Multiple(() =>
        {
            Assert.That(okResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
            Assert.That(v1, Is.Not.EqualTo(v0));
            Assert.That(callbackBExecuted, Is.True, "Callback B must run even when Callback A throws after commit.");
            Assert.That(_logProvider.Messages.Any(m => !m.Contains(workerToken, StringComparison.Ordinal)), Is.True);
        });

        // 2) Pre-commit rollback clears transaction-local buffer without firing deferred callbacks
        var callbackCExecuted = false;
        _harness.OnAuditAddBuffer = buffer =>
        {
            buffer.EnqueuePostCommitCallback(_ =>
            {
                callbackCExecuted = true;
                return Task.CompletedTask;
            });
        };
        _harness.ThrowOnNextAuditAdd = true;

        using var failReq = new HttpRequestMessage(HttpMethod.Post, $"/api/worker-portal/tasks/{taskId}/progress-updates");
        failReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", workerToken);
        failReq.Content = JsonContent.Create(new { note = "Rollback clears callbacks", issueFlag = "None", rowVersion = v1 });
        using var failResp = await _client.SendAsync(failReq);

        Assert.Multiple(() =>
        {
            Assert.That(failResp.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
            Assert.That(callbackCExecuted, Is.False, "Rolled-back transaction must clear deferred callbacks without invoking them.");
        });
    }

    [Test]
    public async Task IT_WPT_053_PublicationCommitUnknownResolution_ResolvesUnderLocksDistinguishingUnprovenVsCommitted()
    {
        var (_, _, _, _, taskId, _) = await SeedTaskAsync(CareTaskExecutionMethod.Worker);
        await JoinNewWorkerViaPortalAsync(taskId, "Worker PubResolve", "0901001025");
        var v0Bytes = await GetLatestTaskRowVersionBytesAsync(taskId);

        Guid c0Id;
        Guid c1Id;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var c0 = CareTaskCompletionDataset.CreateBuilding(taskId, 0, _baseUtc);
            c0.Seal();
            c0.ValidateAndMarkValidated("digest-unk-0", "v1", 0, false);

            var c1 = CareTaskCompletionDataset.CreateBuilding(taskId, 0, _baseUtc.AddMinutes(1));
            c1.Seal();
            c1.ValidateAndMarkValidated("digest-unk-1", "v1", 0, false);

            await db.Set<CareTaskCompletionDataset>().AddRangeAsync(c0, c1);
            db.Set<CareTaskCompletionProjectionHead>().Add(CareTaskCompletionProjectionHead.CreateNotReady(taskId, _baseUtc));
            await db.SaveChangesAsync();
            c0Id = c0.Id;
            c1Id = c1.Id;
        }

        // Branch 1: Transport drop before SQL commit -> CommitAmbiguous -> Resolution returns Unproven without retrying
        _harness.ThrowOnNextCommit = true;
        using (var scope1 = _factory.Services.CreateScope())
        {
            var pub = scope1.ServiceProvider.GetRequiredService<IWorkerCompletionPublicationCoordinator>();
            var ambRes = await pub.PublishValidatedCandidateAsync(taskId, c0Id, v0Bytes, 0, "digest-unk-0", CancellationToken.None);
            Assert.That(ambRes.IsFailure && ambRes.Error.Code == WorkerPortalErrors.CommitAmbiguous.Code, Is.True);

            _harness.ResetObservations();
            var resolvedUnproven = await pub.ResolvePublicationCommitUnknownAsync(taskId, c0Id, CancellationToken.None);
            Assert.Multiple(() =>
            {
                Assert.That(resolvedUnproven.IsSuccess, Is.True);
                Assert.That(resolvedUnproven.Value, Is.EqualTo(PublicationResolutionOutcome.Unproven));
                Assert.That(_harness.AcquiredLockResources.Count(r => MatchesLockResource(r, "CareTask_Security", taskId)), Is.GreaterThanOrEqualTo(1));
                Assert.That(_harness.AcquiredLockResources.Count(r => MatchesLockResource(r, "CareTask_CompletionDataset", c0Id)), Is.GreaterThanOrEqualTo(1));
            });
        }

        // Branch 2: Lost ACK AFTER real SQL commit -> Resolution returns Committed under locks without replay or RowVersion change
        _harness.ThrowAfterInnerCommit = true;
        using (var scope2 = _factory.Services.CreateScope())
        {
            var pub = scope2.ServiceProvider.GetRequiredService<IWorkerCompletionPublicationCoordinator>();
            var ambAfter = await pub.PublishValidatedCandidateAsync(taskId, c1Id, v0Bytes, 0, "digest-unk-1", CancellationToken.None);
            Assert.That(ambAfter.IsFailure && ambAfter.Error.Code == WorkerPortalErrors.CommitAmbiguous.Code, Is.True);

            var resolvedCommitted = await pub.ResolvePublicationCommitUnknownAsync(taskId, c1Id, CancellationToken.None);
            Assert.That(resolvedCommitted.IsSuccess && resolvedCommitted.Value == PublicationResolutionOutcome.Committed, Is.True);
        }

        var v0AfterBytes = await GetLatestTaskRowVersionBytesAsync(taskId);
        Assert.That(v0AfterBytes, Is.EqualTo(v0Bytes), "Publication resolution must not rotate task RowVersion.");
    }

    [Test]
    public async Task IT_WPT_054_TwoPhaseCleanupCommitUnknownResolution_HaltsUnprovenAndResumesConfirmedTerminalPurge()
    {
        var (_, ownerId, _, _, taskId, _) = await SeedTaskAsync(CareTaskExecutionMethod.Worker);
        Guid activeHeadId;
        Guid priorAId;
        Guid priorBId;
        Guid keptAttId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var att = Attachment.Create("CareTask", taskId, FileType.Photo, DocumentKind.CompletionPhoto,
                "https://blob.local/c54.jpg", "c54.jpg", "image/jpeg", 4096, ownerId, ActorType.User, _baseUtc);
            db.Set<Attachment>().Add(att);
            keptAttId = att.Id;

            var active = CareTaskCompletionDataset.CreateBuilding(taskId, 1, _baseUtc);
            active.Seal();
            active.ValidateAndMarkValidated("digest-a54", "v1", 0, false);
            active.Publish(taskId, "digest-a54", _baseUtc);

            var priorA = CareTaskCompletionDataset.CreateBuilding(taskId, 0, _baseUtc.AddMinutes(-20));
            priorA.Seal();
            priorA.ValidateAndMarkValidated("digest-pa", "v1", 0, false);
            priorA.Publish(taskId, "digest-pa", _baseUtc.AddMinutes(-19));

            var priorB = CareTaskCompletionDataset.CreateBuilding(taskId, 0, _baseUtc.AddMinutes(-10));
            priorB.Seal();
            priorB.ValidateAndMarkValidated("digest-pb", "v1", 1, false);
            priorB.Publish(taskId, "digest-pb", _baseUtc.AddMinutes(-9));

            var head = CareTaskCompletionProjectionHead.CreateNotReady(taskId, _baseUtc);
            head.PublishDataset(active.Id, 1, 0, false, _baseUtc);

            var recB = CareTaskCompletionProjectionRecord.CreateHistory(priorB.Id, 0, _baseUtc.AddMinutes(-12), null, 0, false, 1, true, 0, null, null);
            var chunkB0 = CareTaskCompletionProjectionTextChunk.Create(priorB.Id, 0, "completionNotes", 0, "PriorB chunk 0");
            var chunkB1 = CareTaskCompletionProjectionTextChunk.Create(priorB.Id, 0, "completionNotes", 1, "PriorB chunk 1");
            var recB2 = CareTaskCompletionProjectionRecord.CreateHistory(priorB.Id, 1, _baseUtc.AddMinutes(-11), null, 0, false, 1, true, 0, null, null);

            await db.Set<CareTaskCompletionDataset>().AddRangeAsync(active, priorA, priorB);
            db.Set<CareTaskCompletionProjectionHead>().Add(head);
            await db.Set<CareTaskCompletionProjectionRecord>().AddRangeAsync(recB, recB2);
            await db.Set<CareTaskCompletionProjectionTextChunk>().AddRangeAsync(chunkB0, chunkB1);
            await db.SaveChangesAsync();

            activeHeadId = active.Id;
            priorAId = priorA.Id;
            priorBId = priorB.Id;
        }

        // Branch 1: Phase 1 drop BEFORE commit -> priorA remains Published -> Resolution returns Unproven and halts without purge
        _harness.ThrowOnNextCommit = true;
        using (var scope1 = _factory.Services.CreateScope())
        {
            var cleanup = scope1.ServiceProvider.GetRequiredService<IWorkerCompletionCleanupCoordinator>();
            var detachAmb = await cleanup.DetachSupersededDatasetAsync(taskId, priorAId, CancellationToken.None);
            Assert.That(detachAmb.IsFailure && detachAmb.Error.Code == WorkerPortalErrors.CommitAmbiguous.Code, Is.True);

            var res = await cleanup.ResolveAndResumeUnknownCommitAsync(taskId, priorAId, batchSize: 2, CancellationToken.None);
            Assert.That(res.IsSuccess && res.Value == CleanupResolutionOutcome.Unproven, Is.True);
        }

        // Branch 2: Phase 1 lost ACK AFTER SQL commit -> durable RetiredDeleting confirmed under Security->candidate, then Security released before candidate-only Phase 2 purge
        _harness.ThrowAfterInnerCommit = true;
        using (var scope2 = _factory.Services.CreateScope())
        {
            var cleanup = scope2.ServiceProvider.GetRequiredService<IWorkerCompletionCleanupCoordinator>();
            var detachLostAck = await cleanup.DetachSupersededDatasetAsync(taskId, priorBId, CancellationToken.None);
            Assert.That(detachLostAck.IsFailure && detachLostAck.Error.Code == WorkerPortalErrors.CommitAmbiguous.Code, Is.True);

            _harness.ResetObservations();
            var resumeRes = await cleanup.ResolveAndResumeUnknownCommitAsync(taskId, priorBId, batchSize: 2, CancellationToken.None);
            Assert.That(resumeRes.IsSuccess, Is.True);
            Assert.That(resumeRes.Value, Is.AnyOf(CleanupResolutionOutcome.PurgedComplete, CleanupResolutionOutcome.RetiredPendingPurge));

            while (resumeRes.Value == CleanupResolutionOutcome.RetiredPendingPurge)
            {
                resumeRes = await cleanup.ResolveAndResumeUnknownCommitAsync(taskId, priorBId, batchSize: 2, CancellationToken.None);
                Assert.That(resumeRes.IsSuccess, Is.True);
            }

            Assert.That(resumeRes.Value, Is.EqualTo(CleanupResolutionOutcome.PurgedComplete));
        }

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Multiple(() =>
        {
            Assert.That(verifyDb.Set<CareTaskCompletionDataset>().Any(d => d.Id == priorAId && d.State == CompletionDatasetState.Published), Is.True);
            Assert.That(verifyDb.Set<CareTaskCompletionDataset>().Any(d => d.Id == priorBId), Is.False);
            Assert.That(verifyDb.Set<CareTaskCompletionDataset>().Any(d => d.Id == activeHeadId), Is.True);
            Assert.That(verifyDb.CareTasks.Any(t => t.Id == taskId), Is.True);
            Assert.That(verifyDb.Set<Attachment>().Any(a => a.Id == keptAttId), Is.True);
        });
    }

    #endregion

    #region Private Seeders, Assertions & Test Doubles

    private static (CustomWebApplicationFactory BaseFactory, WebApplicationFactoryWithOverrides ConfiguredFactory)
        CreateIsolatedFactory(
            FakeTimeProvider timeProvider,
            PortalOpsCoordinationHarness harness,
            InMemoryPortalLoggerProvider logProvider)
    {
        var baseFactory = new CustomWebApplicationFactory(
            redisKeyPrefix: $"wpt57b-it-{Guid.NewGuid():N}",
            permitLimit: 5000,
            timeProvider: timeProvider);

        var configured = new WebApplicationFactoryWithOverrides(baseFactory, harness, logProvider);
        return (baseFactory, configured);
    }

    private async Task<(Guid OrchardId, Guid OwnerId, string OwnerToken, Guid ZoneId, Guid TaskId, string RowVersion)>
        SeedTaskAsync(
            CareTaskExecutionMethod executionMethod,
            string? workInstructions = "Standard routine instructions",
            string? notes = null,
            bool seedLaborAndResourceValuation = false,
            string? targetRowLegacyCode = null)
    {
        var (ownerToken, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_baseFactory, Roles.OrchardOwner);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(scope.ServiceProvider, ownerId, rowLegacyCode: targetRowLegacyCode,
            asOfDate: _timeProvider.GetVietnamToday());
        var zone = await db.Set<Zone>().SingleAsync(z => z.Id == seeded.ZoneId);
        var targetRow = targetRowLegacyCode is null
            ? null
            : await db.PlantingRows.SingleAsync(row => row.Id == seeded.RowId);

        var today = _timeProvider.GetVietnamToday();

        var lifecycle = VarietyLifecycle.Create(seeded.OrchardId, seeded.VarietyId, today, 1).Value;
        var lStage = lifecycle.AddLifecycleStage(10, "Productive").Value;
        var sStage = lStage.AddSeasonalStage(10, "Flowering").Value;
        db.Set<VarietyLifecycle>().Add(lifecycle);
        await db.SaveChangesAsync();

        var season = CropSeason.Create(zone.Id, seeded.VarietyId, lStage.Id, lifecycle.Id, sStage.Id,
            $"S57B-{Guid.NewGuid():N}"[..16], today, baselineLifecycle: lifecycle, zone: zone).Value;
        var stage = season.AddStage(sStage.Id, 10, "Stage 1", today.AddDays(30)).Value;
        var task = CareTask.CreateRoutine(
            seeded.OrchardId,
            season.Id,
            stage.Id,
            targetRow is null ? CareTaskTargetScope.Zone : CareTaskTargetScope.Row,
            today.AddDays(1),
            executionMethod,
            cropSeason: season,
            cropSeasonStage: stage,
            targetZoneId: targetRow is null ? zone.Id : null,
            targetZone: targetRow is null ? zone : null,
            targetRowId: targetRow?.Id,
            targetRow: targetRow,
            targetRowZone: targetRow is null ? null : zone,
            workInstructions: workInstructions,
            notes: notes).Value;

        if (seedLaborAndResourceValuation)
        {
            var unit = Unit.Create($"UK{Guid.NewGuid():N}"[..10], "Kg");
            db.Set<Unit>().Add(unit);
            await db.SaveChangesAsync();
            var item = InventoryItem.CreateConsumableMaterial(seeded.OrchardId, "Organic Compost", unit.Id).Value;
            item.RecordStockReceipt(5m, 150_000m, _baseUtc.AddDays(-2));
            task.AddPlannedResource(item, 2m, _baseUtc.AddMinutes(-30));
            db.Set<InventoryItem>().Add(item);
        }

        db.Set<CropSeason>().Add(season);
        db.CareTasks.Add(task);
        await db.SaveChangesAsync();

        return (seeded.OrchardId, ownerId, ownerToken, zone.Id, task.Id, RowVersionHelper.ToBase64(task.RowVersion));
    }

    private async Task<(Guid OrchardId, Guid OwnerId, string OwnerToken, Guid ZoneId, Guid TaskId, string RowVersion, Guid[] OrderedItemIds, Guid[] OrderedPlantIds)>
        SeedSpecificPlantsAndResourcesTaskAsync(bool includeExpectedCare = false)
    {
        var (ownerToken, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_baseFactory, Roles.OrchardOwner);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(scope.ServiceProvider, ownerId, asOfDate: _timeProvider.GetVietnamToday());
        var zone = await db.Set<Zone>().FirstAsync(z => z.MemberOrchardId == seeded.OrchardId);
        var row = await db.Set<PlantingRow>().FirstAsync(r => r.ZoneId == zone.Id);
        var plant1 = await db.Set<Plant>()
            .Include(p => p.PlantPosition)
            .ThenInclude(pp => pp!.PlantingRow)
            .FirstAsync(p => p.Id == seeded.PlantId);
        var today = _timeProvider.GetVietnamToday();

        var geom = new NetTopologySuite.Geometries.GeometryFactory(new NetTopologySuite.Geometries.PrecisionModel(), 4326);
        var pos2 = PlantPosition.Create(row.Id, 2, geom.CreatePoint(new NetTopologySuite.Geometries.Coordinate(106.16, 10.16)));
        var plant2 = Plant.Create(pos2.Id, seeded.VarietyId, seeded.PlantingDate, today).Value;

        var lifecycle = VarietyLifecycle.Create(seeded.OrchardId, seeded.VarietyId, today, 1).Value;
        var lStage = lifecycle.AddLifecycleStage(10, "Productive").Value;
        var sStage = lStage.AddSeasonalStage(10, "Flowering").Value;
        var action = includeExpectedCare
            ? sStage.AddCareAction("Inspect fruit", CareActionRecurrence.OneTime, null, "Start",
                enforcementLevel: CareEnforcementLevel.Mandatory).Value
            : null;
        var unitKg = Unit.Create($"UK{Guid.NewGuid():N}"[..10], "Kg");
        var unitPcs = Unit.Create($"UP{Guid.NewGuid():N}"[..10], "Piece");
        db.Set<VarietyLifecycle>().Add(lifecycle);
        db.Set<PlantPosition>().Add(pos2);
        db.Set<Plant>().Add(plant2);
        await db.Set<Unit>().AddRangeAsync(unitKg, unitPcs);
        await db.SaveChangesAsync();

        plant2 = await db.Set<Plant>()
            .Include(p => p.PlantPosition)
            .ThenInclude(pp => pp!.PlantingRow)
            .FirstAsync(p => p.Id == plant2.Id);

        var itemMat = InventoryItem.CreateConsumableMaterial(seeded.OrchardId, "Organic NPK", unitKg.Id).Value;
        itemMat.RecordStockReceipt(10m, 80_000m, _baseUtc.AddDays(-3));
        var itemTool = InventoryItem.CreateReusableTool(seeded.OrchardId, "Pruning Shears", unitPcs.Id).Value;
        await db.Set<InventoryItem>().AddRangeAsync(itemMat, itemTool);

        var season = CropSeason.Create(zone.Id, seeded.VarietyId, lStage.Id, lifecycle.Id, sStage.Id,
            $"SRP-{Guid.NewGuid():N}"[..16], today, baselineLifecycle: lifecycle, zone: zone).Value;
        CropSeasonStage stage;
        ExpectedCare? expectedCare = null;
        if (action is not null)
        {
            var applied = season.ApplyCarePlan(lifecycle, today,
                new Dictionary<Guid, DateOnly> { [action.Id] = today.AddDays(1) }, assignedOwnerUserId: ownerId);
            Assert.That(applied.IsSuccess, Is.True);
            stage = season.Stages.Single();
            expectedCare = stage.ExpectedCares.Single();
            expectedCare.MarkTaskScheduled();
        }
        else
        {
            stage = season.AddStage(sStage.Id, 10, "Stage 1", today.AddDays(30)).Value;
        }

        var task = CareTask.CreateRoutine(
            seeded.OrchardId,
            season.Id,
            stage.Id,
            CareTaskTargetScope.SpecificPlants,
            today.AddDays(1),
            CareTaskExecutionMethod.Worker,
            cropSeason: season,
            cropSeasonStage: stage,
            expectedCareId: expectedCare?.Id,
            expectedCare: expectedCare,
            targetZoneId: zone.Id,
            targetZone: zone,
            specificPlants: [plant1, plant2]).Value;

        var resMat = task.AddPlannedResource(itemMat, 3m, _baseUtc.AddMinutes(-20));
        var resTool = task.AddPlannedResource(itemTool, 2m, _baseUtc.AddMinutes(-20));
        Assert.That(resMat.IsSuccess && resTool.IsSuccess, Is.True);

        db.Set<CropSeason>().Add(season);
        db.CareTasks.Add(task);
        await db.SaveChangesAsync();

        Guid[] rawItems = [itemMat.Id, itemTool.Id];
        Guid[] rawPlants = [plant1.Id, plant2.Id];
        Guid[] orderedItems = [.. rawItems.OrderBy(id => new System.Data.SqlTypes.SqlGuid(id))];
        Guid[] orderedPlants = [.. rawPlants.OrderBy(id => new System.Data.SqlTypes.SqlGuid(id))];
        return (seeded.OrchardId, ownerId, ownerToken, zone.Id, task.Id, RowVersionHelper.ToBase64(task.RowVersion), orderedItems, orderedPlants);
    }

    private async Task<(string WorkerToken, Guid WorkerSid, string RawInviteToken)> JoinNewWorkerViaPortalAsync(
        Guid taskId,
        string workerName,
        string phone)
    {
        var (token, sid, rawInvite, _) = await JoinNewWorkerWithIdAsync(taskId, workerName, phone);
        return (token, sid, rawInvite);
    }

    private async Task<(string WorkerToken, Guid WorkerSid, string RawInviteToken, Guid WorkerId)> JoinNewWorkerWithIdAsync(
        Guid taskId,
        string workerName,
        string phone)
    {
        string rawToken;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var protector = scope.ServiceProvider.GetRequiredService<IWorkerInvitationProtector>();
            var dbTask = await db.CareTasks.SingleAsync(t => t.Id == taskId);
            rawToken = protector.GenerateRawToken();
            var hash = protector.HashToken(rawToken);
            var prot = protector.ProtectToken(taskId, 1, rawToken);
            dbTask.ActivateInvitation(hash, prot);

            if (!await db.Set<WorkerTaskSecurityState>().AnyAsync(s => s.CareTaskId == taskId))
            {
                var root = await db.Set<WorkerSecurityRoot>().FirstOrDefaultAsync();
                if (root is null)
                {
                    root = WorkerSecurityRoot.Create("dep-57b", "epoch-57b", _timeProvider.GetUtcNow());
                    db.Set<WorkerSecurityRoot>().Add(root);
                }

                db.Set<WorkerTaskSecurityState>().Add(WorkerTaskSecurityState.Create(taskId, 1, root.RestoreEpoch, _timeProvider.GetUtcNow()));
            }

            await db.SaveChangesAsync();
        }

        var (token, sid, workerId) = await JoinNewWorkerFromInviteAsync(taskId, rawToken, workerName, phone);
        return (token, sid, rawToken, workerId);
    }

    private async Task<(string WorkerToken, Guid WorkerSid, Guid WorkerId)> JoinNewWorkerFromInviteAsync(
        Guid taskId,
        string rawInviteToken,
        string workerName,
        string phone)
    {
        var boot = await BootstrapAsync(rawInviteToken);
        using var joinClient = _factory.CreateClient();
        joinClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", boot.AccessToken);
        using var joinResp = await joinClient.PostAsJsonAsync(
            $"/api/worker-portal/tasks/{taskId}/join",
            new { name = workerName, phoneNumber = phone });
        Assert.That(joinResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var sessionDto = await joinResp.Content.ReadFromJsonAsync<WorkerJoinSessionResponse>(TestJsonOptions.CaseInsensitive);
        var sid = Guid.Parse(new JwtSecurityTokenHandler { MapInboundClaims = false }
            .ReadJwtToken(sessionDto!.AccessToken).Claims.First(c => c.Type == "sid").Value);
        return (sessionDto.AccessToken, sid, sessionDto.WorkerId);
    }

    private async Task<WorkerBootstrapResponse> BootstrapAsync(string rawToken)
    {
        using var anonClient = _factory.CreateClient();
        using var resp = await anonClient.PostAsJsonAsync("/api/worker-portal/bootstrap", new { invitationToken = rawToken });
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        return (await resp.Content.ReadFromJsonAsync<WorkerBootstrapResponse>(TestJsonOptions.CaseInsensitive))!;
    }

    private async Task SeedReadyProjectionWithLargeHistoryAsync(Guid taskId, Guid workerId, int totalHistoryRows)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var task = await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == taskId);

        var existingHeads = await db.Set<CareTaskCompletionProjectionHead>().Where(h => h.CareTaskId == taskId).ToListAsync();
        db.RemoveRange(existingHeads);
        await db.SaveChangesAsync();

        var dataset = CareTaskCompletionDataset.CreateBuilding(taskId, task.CompletionRevision, _baseUtc);
        dataset.Seal();
        dataset.ValidateAndMarkValidated($"digest-{Guid.NewGuid():N}", "v1", totalHistoryRows, hasCurrent: false);
        dataset.Publish(taskId, dataset.ManifestDigest!, _baseUtc);

        var head = CareTaskCompletionProjectionHead.CreateNotReady(taskId, _baseUtc);
        head.PublishDataset(dataset.Id, task.CompletionRevision, totalHistoryRows, hasCurrent: false, _baseUtc);

        db.Set<CareTaskCompletionDataset>().Add(dataset);
        db.Set<CareTaskCompletionProjectionHead>().Add(head);
        await db.SaveChangesAsync();

        var prevAutoDetect = db.ChangeTracker.AutoDetectChangesEnabled;
        db.ChangeTracker.AutoDetectChangesEnabled = false;
        try
        {
            const int batchSize = 5_000;
            for (var start = 0; start < totalHistoryRows; start += batchSize)
            {
                var end = Math.Min(totalHistoryRows, start + batchSize);
                var batch = new List<CareTaskCompletionProjectionRecord>(end - start);
                for (var ord = start; ord < end; ord++)
                {
                    batch.Add(CareTaskCompletionProjectionRecord.CreateHistory(
                        dataset.Id,
                        ord,
                        _baseUtc.AddMinutes(-(totalHistoryRows - ord)),
                        workerId,
                        photoCount: 0,
                        completionNotesIsNull: true,
                        completionNotesChunkCount: 0,
                        reworkReasonIsNull: true,
                        reworkReasonChunkCount: 0,
                        reworkRequestedAt: null,
                        reworkRequestedByUserId: null));
                }

                await db.Set<CareTaskCompletionProjectionRecord>().AddRangeAsync(batch);
                await db.SaveChangesAsync();
                db.ChangeTracker.Clear();
            }
        }
        finally
        {
            db.ChangeTracker.AutoDetectChangesEnabled = prevAutoDetect;
        }
    }

    private async Task SeedReadyRichCurrentCompletionAsync(
        Guid taskId,
        Guid workerId,
        Guid workerSid,
        bool hasCurrent,
        string? customNotes = null)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var task = await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == taskId);

        var oldHeads = await db.Set<CareTaskCompletionProjectionHead>().Where(h => h.CareTaskId == taskId).ToListAsync();
        db.RemoveRange(oldHeads);
        await db.SaveChangesAsync();

        var dataset = CareTaskCompletionDataset.CreateBuilding(taskId, task.CompletionRevision, _baseUtc);
        dataset.Seal();
        dataset.ValidateAndMarkValidated($"digest-cur-{Guid.NewGuid():N}", "v1", 0, hasCurrent);
        dataset.Publish(taskId, dataset.ManifestDigest!, _baseUtc);

        var head = CareTaskCompletionProjectionHead.CreateNotReady(taskId, _baseUtc);
        head.PublishDataset(dataset.Id, task.CompletionRevision, 0, hasCurrent, _baseUtc);

        db.Set<CareTaskCompletionDataset>().Add(dataset);
        db.Set<CareTaskCompletionProjectionHead>().Add(head);

        if (hasCurrent)
        {
            var attW1 = Attachment.Create("CareTask", taskId, FileType.Photo, DocumentKind.CompletionPhoto,
                "https://blob.local/w1.jpg", "w1.jpg", "image/jpeg", 1024, null, ActorType.WorkerToken, _baseUtc);
            var attW2 = Attachment.Create("CareTask", taskId, FileType.Photo, DocumentKind.CompletionPhoto,
                "https://blob.local/w2.jpg", "w2.jpg", "image/jpeg", 2048, null, ActorType.WorkerToken, _baseUtc);
            var attW3 = Attachment.Create("CareTask", taskId, FileType.Photo, DocumentKind.CompletionPhoto,
                "https://blob.local/w3.jpg", "w3.jpg", "image/jpeg", 3072, null, ActorType.WorkerToken, _baseUtc);
            var generation = await db.WorkerPortalSessions.Where(session => session.Id == workerSid)
                .Select(session => session.InvitationGeneration).SingleAsync();
            await db.Set<Attachment>().AddRangeAsync(attW1, attW2, attW3);
            db.WorkerPhotoBindings.AddRange(new[] { attW1, attW2, attW3 }.Select(attachment =>
                WorkerPhotoBinding.Create(attachment.Id, taskId, workerId, workerSid, generation, _baseUtc)));

            var chunkResult = WorkerCompletionTextChunker.Chunk(customNotes ?? (new string('C', 2047) + "\U0001F331" + "tail")).Value;
            var curRec = CareTaskCompletionProjectionRecord.CreateCurrent(
                dataset.Id,
                _baseUtc,
                workerId,
                photoCount: 3,
                completionNotesIsNull: chunkResult.IsNull,
                completionNotesChunkCount: chunkResult.ChunkCount,
                reworkReasonIsNull: false,
                reworkReasonChunkCount: 1);

            db.Set<CareTaskCompletionProjectionRecord>().Add(curRec);
            await db.Set<CareTaskCompletionProjectionPhoto>().AddRangeAsync(
                CareTaskCompletionProjectionPhoto.CreateWorkerPhoto(dataset.Id, -1, 0, attW1.Id, workerSid),
                CareTaskCompletionProjectionPhoto.CreateWorkerPhoto(dataset.Id, -1, 1, attW2.Id, workerSid),
                CareTaskCompletionProjectionPhoto.CreateWorkerPhoto(dataset.Id, -1, 2, attW3.Id, workerSid));

            foreach (var c in chunkResult.Chunks)
            {
                db.Set<CareTaskCompletionProjectionTextChunk>().Add(
                    CareTaskCompletionProjectionTextChunk.Create(dataset.Id, -1, "completionNotes", c.ChunkOrdinal, c.Text));
            }

            db.Set<CareTaskCompletionProjectionTextChunk>().Add(
                CareTaskCompletionProjectionTextChunk.Create(dataset.Id, -1, "reworkReason", 0, "Inspect lower canopy"));
        }

        await db.SaveChangesAsync();
    }

    private async Task<Guid> SeedReadyHistoryWithSubresourcesAsync(
        Guid taskId,
        Guid ownerId,
        string historyNotes)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var task = await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == taskId);

        var oldHeads = await db.Set<CareTaskCompletionProjectionHead>().Where(h => h.CareTaskId == taskId).ToListAsync();
        db.RemoveRange(oldHeads);
        await db.SaveChangesAsync();

        var dataset = CareTaskCompletionDataset.CreateBuilding(taskId, task.CompletionRevision, _baseUtc);
        dataset.Seal();
        dataset.ValidateAndMarkValidated($"digest-hist-{Guid.NewGuid():N}", "v1", 1, false);
        dataset.Publish(taskId, dataset.ManifestDigest!, _baseUtc);

        var head = CareTaskCompletionProjectionHead.CreateNotReady(taskId, _baseUtc);
        head.PublishDataset(dataset.Id, task.CompletionRevision, 1, false, _baseUtc);

        var att0 = Attachment.Create("CareTask", taskId, FileType.Photo, DocumentKind.CompletionPhoto,
            "https://blob.local/h0.jpg", "h0.jpg", "image/jpeg", 1024, ownerId, ActorType.User, _baseUtc.AddDays(-1));
        var att1 = Attachment.Create("CareTask", taskId, FileType.Photo, DocumentKind.CompletionPhoto,
            "https://blob.local/h1.jpg", "h1.jpg", "image/jpeg", 2048, ownerId, ActorType.User, _baseUtc.AddDays(-1));
        var att2 = Attachment.Create("CareTask", taskId, FileType.Photo, DocumentKind.CompletionPhoto,
            "https://blob.local/h2.jpg", "h2.jpg", "image/jpeg", 3072, ownerId, ActorType.User, _baseUtc.AddDays(-1));

        var chunked = WorkerCompletionTextChunker.Chunk(historyNotes).Value;
        var histRec = CareTaskCompletionProjectionRecord.CreateHistory(
            dataset.Id,
            0,
            _baseUtc.AddDays(-1),
            completedByWorkerId: null,
            photoCount: 3,
            completionNotesIsNull: chunked.IsNull,
            completionNotesChunkCount: chunked.ChunkCount,
            reworkReasonIsNull: false,
            reworkReasonChunkCount: 1,
            reworkRequestedAt: _baseUtc.AddHours(-12),
            reworkRequestedByUserId: ownerId);

        await db.Set<Attachment>().AddRangeAsync(att0, att1, att2);
        db.Set<CareTaskCompletionDataset>().Add(dataset);
        db.Set<CareTaskCompletionProjectionHead>().Add(head);
        db.Set<CareTaskCompletionProjectionRecord>().Add(histRec);
        await db.Set<CareTaskCompletionProjectionPhoto>().AddRangeAsync(
            CareTaskCompletionProjectionPhoto.CreateOwnerPhoto(dataset.Id, 0, 0, att0.Id, ownerId),
            CareTaskCompletionProjectionPhoto.CreateOwnerPhoto(dataset.Id, 0, 1, att1.Id, ownerId),
            CareTaskCompletionProjectionPhoto.CreateOwnerPhoto(dataset.Id, 0, 2, att2.Id, ownerId));

        foreach (var c in chunked.Chunks)
        {
            db.Set<CareTaskCompletionProjectionTextChunk>().Add(
                CareTaskCompletionProjectionTextChunk.Create(dataset.Id, 0, "completionNotes", c.ChunkOrdinal, c.Text));
        }

        db.Set<CareTaskCompletionProjectionTextChunk>().Add(
            CareTaskCompletionProjectionTextChunk.Create(dataset.Id, 0, "reworkReason", 0, "Rework pruning"));

        await db.SaveChangesAsync();
        return dataset.Id;
    }

    private async Task<string> GetLatestTaskRowVersionAsync(Guid taskId)
        => RowVersionHelper.ToBase64(await GetLatestTaskRowVersionBytesAsync(taskId));

    private async Task<byte[]> GetLatestTaskRowVersionBytesAsync(Guid taskId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var task = await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == taskId);
        return task.RowVersion;
    }

    private static bool MatchesLockResource(string resourceName, string prefix, Guid id) =>
        resourceName.Contains(prefix, StringComparison.Ordinal) &&
        (resourceName.Contains(id.ToString("N"), StringComparison.OrdinalIgnoreCase) ||
         resourceName.Contains(id.ToString("D"), StringComparison.OrdinalIgnoreCase));

    private static void AssertSecurityHeaders(HttpResponseMessage response)
    {
        Assert.Multiple(() =>
        {
            Assert.That(response.Headers.CacheControl?.NoStore, Is.True, "Response must include Cache-Control: no-store.");
            Assert.That(response.Headers.TryGetValues("X-Content-Type-Options", out var xcto), Is.True);
            Assert.That(xcto!.Single(), Is.EqualTo("nosniff"));
        });
    }

    private static async Task AssertProblemErrorAsync(
        HttpResponseMessage response,
        HttpStatusCode expectedStatus,
        string expectedErrorCode)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(expectedStatus), $"Expected {(int)expectedStatus} but got {(int)response.StatusCode}: {body}");
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        });

        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;
        var errorCode = root.TryGetProperty("errorCode", out var codeEl) ? codeEl.GetString() : null;
        var traceId = root.TryGetProperty("traceId", out var traceEl) ? traceEl.GetString() : null;

        Assert.Multiple(() =>
        {
            Assert.That(errorCode, Is.EqualTo(expectedErrorCode), $"Body: {body}");
            Assert.That(traceId, Is.Not.Null.And.Not.Empty);
        });
    }

    private static async Task AssertValidationProblemAsync(
        HttpResponseMessage response,
        HttpStatusCode expectedStatus,
        string expectedCode,
        string? secretNotToEcho = null)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(expectedStatus), $"Expected {(int)expectedStatus} but got {(int)response.StatusCode}: {body}");
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
            Assert.That(body, Does.Contain("traceId"));
            Assert.That(body, Does.Contain(expectedCode));
            if (secretNotToEcho is not null)
            {
                Assert.That(body, Does.Not.Contain(secretNotToEcho));
            }
        });
    }

    private static async Task AssertTooManyRequestsWithRetryAfterAsync(HttpResponseMessage response)
    {
        await AssertProblemErrorAsync(response, HttpStatusCode.TooManyRequests, "Common.TooManyRequests");
        AssertSecurityHeaders(response);
        Assert.Multiple(() =>
        {
            Assert.That(response.Headers.TryGetValues("Retry-After", out var values), Is.True);
            Assert.That(int.TryParse(values!.Single(), out var seconds), Is.True);
            Assert.That(seconds, Is.GreaterThanOrEqualTo(1));
        });
    }

    private sealed class WebApplicationFactoryWithOverrides(
        CustomWebApplicationFactory inner,
        PortalOpsCoordinationHarness harness,
        InMemoryPortalLoggerProvider logProvider) : IAsyncDisposable, IDisposable
    {
        private readonly WebApplicationFactory<Program> _configured =
            inner.WithWebHostBuilder(builder =>
            {
                builder.UseSetting("ForwardedHeaders:KnownProxies:0", "127.0.0.1");

                builder.ConfigureAppConfiguration((_, config) =>
                {
                    var keyBytes1 = Convert.ToBase64String(Encoding.UTF8.GetBytes("WorkerJoin-57B-SigningKey-32Byte"));
                    var keyBytes2 = Convert.ToBase64String(Encoding.UTF8.GetBytes("WorkerRecov-57B-SigningKey-32Byt"));
                    var keyBytes3 = Convert.ToBase64String(Encoding.UTF8.GetBytes("WorkerTask-57B-SigningKey-32Byte"));

                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["WorkerJwt:Issuer"] = "HQSCare.WorkerPortal",
                        ["WorkerJwt:WorkerJoin:Audience"] = "HQSCare.WorkerJoin",
                        ["WorkerJwt:WorkerJoin:LifetimeMinutes"] = "5",
                        ["WorkerJwt:WorkerJoin:ActiveKid"] = "join-kid-57b-1",
                        ["WorkerJwt:WorkerJoin:Keys:0:Kid"] = "join-kid-57b-1",
                        ["WorkerJwt:WorkerJoin:Keys:0:Key"] = keyBytes1,
                        ["WorkerJwt:WorkerRecovery:Audience"] = "HQSCare.WorkerRecovery",
                        ["WorkerJwt:WorkerRecovery:LifetimeMinutes"] = "15",
                        ["WorkerJwt:WorkerRecovery:ActiveKid"] = "recovery-kid-57b-1",
                        ["WorkerJwt:WorkerRecovery:Keys:0:Kid"] = "recovery-kid-57b-1",
                        ["WorkerJwt:WorkerRecovery:Keys:0:Key"] = keyBytes2,
                        ["WorkerJwt:WorkerTask:Audience"] = "HQSCare.WorkerTask",
                        ["WorkerJwt:WorkerTask:LifetimeHours"] = "8",
                        ["WorkerJwt:WorkerTask:ActiveKid"] = "task-kid-57b-1",
                        ["WorkerJwt:WorkerTask:Keys:0:Kid"] = "task-kid-57b-1",
                        ["WorkerJwt:WorkerTask:Keys:0:Key"] = keyBytes3
                    });
                });

                builder.ConfigureLogging(logging => logging.AddProvider(logProvider));

                builder.ConfigureServices(services =>
                {
                    services.AddSingleton<Serilog.Core.ILogEventSink>(logProvider);
                    services.AddSingleton<IStartupFilter>(new LocalRemoteIpStartupFilter(IPAddress.Parse("127.0.0.1")));
                    services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
                        .Configure<TimeProvider>((options, tp) =>
                        {
                            options.TokenValidationParameters.LifetimeValidator = (notBefore, expires, _, _) =>
                                expires.HasValue
                                && tp.GetUtcNow().UtcDateTime is var now
                                && now < expires.Value
                                && (!notBefore.HasValue || notBefore.Value <= now);
                        });
                    DecorateService<IWorkerPortalTransactionFactory>(
                        services,
                        (innerFactory, _) => new SpyWorkerPortalTransactionFactory(innerFactory, harness));
                    DecorateService<IChangeHistoryRepository>(
                        services,
                        (innerRepo, sp) => new FaultInjectingChangeHistoryRepository(
                            innerRepo,
                            sp.GetService<IWorkerPortalDeferredEffectsBuffer>(),
                            harness));
                });
            });

        public IServiceProvider Services => _configured.Services;

        public HttpClient CreateClient() => _configured.CreateClient();

        public ValueTask DisposeAsync() => _configured.DisposeAsync();

        public void Dispose() => _configured.Dispose();

        private static void DecorateService<TService>(
            IServiceCollection services,
            Func<TService, IServiceProvider, TService> decorator)
            where TService : class
        {
            var descriptor = services.LastOrDefault(d => d.ServiceType == typeof(TService));
            if (descriptor is null)
            {
                return;
            }

            services.Remove(descriptor);
            services.Add(new ServiceDescriptor(
                typeof(TService),
                sp =>
                {
                    var innerInstance = descriptor.ImplementationInstance as TService
                        ?? (descriptor.ImplementationFactory is not null
                            ? (TService)descriptor.ImplementationFactory(sp)
                            : (TService)ActivatorUtilities.CreateInstance(sp, descriptor.ImplementationType!));
                    return decorator(innerInstance, sp);
                },
                descriptor.Lifetime));
        }
    }

    private sealed class LocalRemoteIpStartupFilter(IPAddress address) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
        {
            return app =>
            {
                app.Use(reqNext => context =>
                {
                    context.Connection.RemoteIpAddress ??= address;
                    return reqNext(context);
                });
                next(app);
            };
        }
    }

    private sealed class PortalOpsCoordinationHarness
    {
        private readonly List<string> _events = [];
        private readonly List<string> _activeLockResources = [];

        public ConcurrentQueue<int> NextAppLockReturnCodes { get; } = new();
        public List<string> AcquiredLockResources { get; } = [];
        public bool ThrowOnNextAuditAdd { get; set; }
        public bool ThrowOnNextCommit { get; set; }
        public bool ThrowAfterInnerCommit { get; set; }
        public Func<CancellationToken, Task>? BeforeCommitAsyncHook { get; set; }
        public Action<string>? OnBeforeAcquireAppLock { get; set; }
        public Action<IWorkerPortalDeferredEffectsBuffer>? OnAuditAddBuffer { get; set; }

        public void RecordEvent(string entry)
        {
            lock (_events)
            {
                _events.Add(entry);
            }
        }

        public List<string> SnapshotEvents()
        {
            lock (_events)
            {
                return [.. _events];
            }
        }

        public void RecordAcquireCall(string resourceName)
        {
            lock (AcquiredLockResources)
            {
                AcquiredLockResources.Add(resourceName);
            }

            RecordEvent($"AcquireAppLock:{resourceName}");
        }

        public void MarkLockHeld(string resourceName)
        {
            lock (_activeLockResources)
            {
                _activeLockResources.Add(resourceName);
            }
        }

        public void ReleaseLocks(IEnumerable<string> resourceNames)
        {
            ArgumentNullException.ThrowIfNull(resourceNames);

            lock (_activeLockResources)
            {
                foreach (var resourceName in resourceNames)
                {
                    _activeLockResources.Remove(resourceName);
                }
            }
        }

        public int CountActiveLocks(Func<string, bool> predicate)
        {
            ArgumentNullException.ThrowIfNull(predicate);

            lock (_activeLockResources)
            {
                return _activeLockResources.Count(predicate);
            }
        }

        public void ResetObservations()
        {
            lock (_events)
            {
                _events.Clear();
            }

            lock (AcquiredLockResources)
            {
                AcquiredLockResources.Clear();
            }

            lock (_activeLockResources)
            {
                _activeLockResources.Clear();
            }

            while (NextAppLockReturnCodes.TryDequeue(out _))
            {
            }

            ThrowOnNextAuditAdd = false;
            ThrowOnNextCommit = false;
            ThrowAfterInnerCommit = false;
            BeforeCommitAsyncHook = null;
            OnBeforeAcquireAppLock = null;
            OnAuditAddBuffer = null;
        }
    }

    private sealed class SpyWorkerPortalTransactionFactory(
        IWorkerPortalTransactionFactory inner,
        PortalOpsCoordinationHarness harness) : IWorkerPortalTransactionFactory
    {
        public async Task<IWorkerPortalTransactionSession> BeginTransactionAsync(CancellationToken ct = default)
        {
            harness.RecordEvent("TxBegin");
            var innerSession = await inner.BeginTransactionAsync(ct);
            return new SpyWorkerPortalTransactionSession(innerSession, harness);
        }
    }

    private sealed class SpyWorkerPortalTransactionSession(
        IWorkerPortalTransactionSession inner,
        PortalOpsCoordinationHarness harness) : IWorkerPortalTransactionSession
    {
        private readonly List<string> _heldResources = [];

        public bool IsTransportConnected => inner.IsTransportConnected;

        public async Task<int> AcquireAppLockAsync(string resourceName, int timeoutMilliseconds, CancellationToken ct = default)
        {
            harness.OnBeforeAcquireAppLock?.Invoke(resourceName);
            harness.RecordAcquireCall(resourceName);

            if (harness.NextAppLockReturnCodes.TryDequeue(out var injectedCode))
            {
                return injectedCode;
            }

            var result = await inner.AcquireAppLockAsync(resourceName, timeoutMilliseconds, ct);
            if (result >= 0)
            {
                lock (_heldResources)
                {
                    _heldResources.Add(resourceName);
                }

                harness.MarkLockHeld(resourceName);
            }

            return result;
        }

        public async Task CommitAsync(CancellationToken ct = default)
        {
            if (harness.BeforeCommitAsyncHook is not null)
            {
                await harness.BeforeCommitAsyncHook(ct);
            }

            if (harness.ThrowOnNextCommit)
            {
                harness.ThrowOnNextCommit = false;
                throw new IOException("Simulated pre-commit transport drop.");
            }

            await inner.CommitAsync(ct);
            ReleaseSessionLocks();
            harness.RecordEvent("TxCommit");

            if (harness.ThrowAfterInnerCommit)
            {
                harness.ThrowAfterInnerCommit = false;
                throw new IOException("Simulated post-commit acknowledgement loss.");
            }
        }

        public async Task RollbackAsync(CancellationToken ct = default)
        {
            harness.RecordEvent("TxRollback");
            try
            {
                await inner.RollbackAsync(ct);
            }
            finally
            {
                ReleaseSessionLocks();
            }
        }

        public async ValueTask DisposeAsync()
        {
            harness.RecordEvent("TxDispose");
            try
            {
                await inner.DisposeAsync();
            }
            finally
            {
                ReleaseSessionLocks();
            }
        }

        private void ReleaseSessionLocks()
        {
            List<string> toRelease;
            lock (_heldResources)
            {
                if (_heldResources.Count == 0)
                {
                    return;
                }

                toRelease = [.. _heldResources];
                _heldResources.Clear();
            }

            harness.ReleaseLocks(toRelease);
        }
    }

    private sealed class FaultInjectingChangeHistoryRepository(
        IChangeHistoryRepository inner,
        IWorkerPortalDeferredEffectsBuffer? deferredBuffer,
        PortalOpsCoordinationHarness harness) : IChangeHistoryRepository
    {
        public Task AddAsync(ChangeHistory history, CancellationToken ct = default)
        {
            if (deferredBuffer is not null && harness.OnAuditAddBuffer is not null)
            {
                var hook = harness.OnAuditAddBuffer;
                harness.OnAuditAddBuffer = null;
                hook(deferredBuffer);
            }

            if (harness.ThrowOnNextAuditAdd)
            {
                harness.ThrowOnNextAuditAdd = false;
                throw new InvalidOperationException("Simulated downstream ChangeHistory persistence failure.");
            }

            return inner.AddAsync(history, ct);
        }

        public Task AddRangeAsync(IEnumerable<ChangeHistory> histories, CancellationToken ct = default)
        {
            if (deferredBuffer is not null && harness.OnAuditAddBuffer is not null)
            {
                var hook = harness.OnAuditAddBuffer;
                harness.OnAuditAddBuffer = null;
                hook(deferredBuffer);
            }

            if (harness.ThrowOnNextAuditAdd)
            {
                harness.ThrowOnNextAuditAdd = false;
                throw new InvalidOperationException("Simulated downstream ChangeHistory batch persistence failure.");
            }

            return inner.AddRangeAsync(histories, ct);
        }
    }

    private sealed class EfCommandObserver(PortalOpsCoordinationHarness harness) : IObserver<DiagnosticListener>
    {
        public void OnCompleted() { }
        public void OnError(Exception error) { }

        public void OnNext(DiagnosticListener listener)
        {
            if (listener.Name == "Microsoft.EntityFrameworkCore")
            {
                listener.Subscribe(new EfCommandListener(harness));
            }
        }

        private sealed class EfCommandListener(PortalOpsCoordinationHarness harness)
            : IObserver<KeyValuePair<string, object?>>
        {
            public void OnCompleted() { }
            public void OnError(Exception error) { }

            public void OnNext(KeyValuePair<string, object?> value)
            {
                if (value.Key == RelationalEventId.CommandExecuting.Name &&
                    value.Value is CommandEventData cmdData)
                {
                    harness.RecordEvent($"Sql:{cmdData.Command.CommandText}");
                }
            }
        }
    }

    private sealed class InMemoryPortalLoggerProvider : ILoggerProvider, Serilog.Core.ILogEventSink
    {
        public ConcurrentQueue<string> Messages { get; } = new();

        public ILogger CreateLogger(string categoryName) => new SinkLogger(Messages);

        public void Emit(Serilog.Events.LogEvent logEvent)
        {
            ArgumentNullException.ThrowIfNull(logEvent);

            var rendered = logEvent.RenderMessage(System.Globalization.CultureInfo.InvariantCulture);
            Messages.Enqueue(logEvent.Exception is null
                ? rendered
                : string.Concat(rendered, " ", logEvent.Exception.ToString()));
        }

        public void Dispose() { }

        private sealed class SinkLogger(ConcurrentQueue<string> messages) : ILogger
        {
            public IDisposable BeginScope<TState>(TState state) where TState : notnull => NullScope.Instance;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                messages.Enqueue(formatter(state, exception));
            }
        }

        private sealed class NullScope : IDisposable
        {
            public static readonly NullScope Instance = new();
            public void Dispose() { }
        }
    }

    private static bool IsValidUtf16(string text)
    {
        var remaining = text.AsSpan();
        while (!remaining.IsEmpty)
        {
            if (Rune.DecodeFromUtf16(remaining, out _, out var consumed) != System.Buffers.OperationStatus.Done || consumed <= 0)
            {
                return false;
            }

            remaining = remaining[consumed..];
        }

        return true;
    }

    #endregion
}
