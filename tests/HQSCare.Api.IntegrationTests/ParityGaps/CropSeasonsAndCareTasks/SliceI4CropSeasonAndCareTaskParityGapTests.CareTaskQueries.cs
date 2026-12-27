using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json;
using HQSCare.Api.Controllers;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.CareTasks.Contracts;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.ParityGaps;

public sealed partial class SliceI4CropSeasonAndCareTaskParityGapTests
{
    [Test]
    public async Task IT_CTK_001_GetPaged_ConjunctionAndSingleFiltersDefaultPageSizeSummaryFieldsAndSqlCheck()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId, seedSeason: true, applyCarePlan: true);
        var matchDate = new DateOnly(2026, 11, 15);

        Guid secondSeasonId;
        Guid secondStageId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zone = await db.Zones.SingleAsync(z => z.Id == env.ZoneId);
            var lc2 = VarietyLifecycle.Create(env.OrchardId, env.SecondaryVarietyId, new DateOnly(2026, 1, 1)).Value;
            var ls2 = lc2.AddLifecycleStage(1, "Other Stage").Value;
            var ss2 = ls2.AddSeasonalStage(1, "Other Seasonal").Value;
            db.VarietyLifecycles.Add(lc2);

            var secondSeason = CropSeason.Create(env.ZoneId, env.SecondaryVarietyId, ls2.Id, lc2.Id, ss2.Id,
                "Second Season", new DateOnly(2026, 11, 1), new DateOnly(2027, 5, 15), lc2, zone).Value;
            secondSeason.ApplyCarePlan(TimeProvider.System.GetVietnamToday());
            db.CropSeasons.Add(secondSeason);

            var finding = Finding.Create(env.OrchardId, matchDate, InspectionScope.Zone, "Leaf curl",
                affectedZoneId: env.ZoneId, affectedZone: zone).Value;
            var corrective = CareTask.CreateCorrective(env.OrchardId, finding.Id, "Apply spray",
                CareTaskTargetScope.Zone, matchDate, finding: finding, targetZoneId: env.ZoneId, targetZone: zone).Value;
            db.Findings.Add(finding);
            db.CareTasks.Add(corrective);

            await db.SaveChangesAsync();
            secondSeasonId = secondSeason.Id;
            secondStageId = secondSeason.Stages.Single().Id;
        }

        var matchedTaskId = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, matchDate, CareTaskStatus.Scheduled,
            toolQuantity: 1m, expectedCareId: env.RecurringExpectedCareId);
        await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, matchDate, CareTaskStatus.InProgress);
        await SeedRoutineTaskAsync(env, CareTaskTargetScope.Row, matchDate, CareTaskStatus.Scheduled);
        await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, matchDate.AddDays(10), CareTaskStatus.Scheduled);
        await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, matchDate, CareTaskStatus.Scheduled,
            cropSeasonId: secondSeasonId, cropSeasonStageId: secondStageId);

        var conjunctionUrl = $"/api/care-tasks?memberOrchardId={env.OrchardId}&status=Scheduled&taskType=RoutineCare" +
                             $"&zoneId={env.ZoneId}&cropSeasonId={env.CropSeasonId}&fromDate=2026-11-14&toDate=2026-11-16";
        var conjCapture = await _interceptor.CaptureSqlAsync(() => _client.GetAsync(conjunctionUrl));
        Assert.That(conjCapture.Response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var conjPaged = (await conjCapture.Response.Content.ReadFromJsonAsync<PaginatedList<CareTaskSummaryResponse>>(_jsonOptions))!;

        // Single-dimension filters + default PageSize = 10 check
        var defaultResp = await _client.GetAsync($"/api/care-tasks?memberOrchardId={env.OrchardId}");
        var defaultPaged = (await defaultResp.Content.ReadFromJsonAsync<PaginatedList<CareTaskSummaryResponse>>(_jsonOptions))!;
        var statusOnlyResp = await _client.GetAsync($"/api/care-tasks?memberOrchardId={env.OrchardId}&status=InProgress");
        var statusOnlyPaged = (await statusOnlyResp.Content.ReadFromJsonAsync<PaginatedList<CareTaskSummaryResponse>>(_jsonOptions))!;
        var typeOnlyResp = await _client.GetAsync($"/api/care-tasks?memberOrchardId={env.OrchardId}&taskType=Corrective");
        var typeOnlyPaged = (await typeOnlyResp.Content.ReadFromJsonAsync<PaginatedList<CareTaskSummaryResponse>>(_jsonOptions))!;

        Assert.Multiple(() =>
        {
            Assert.That(conjPaged.Items, Has.Count.EqualTo(1));
            var item = conjPaged.Items[0];
            Assert.That(item.Id, Is.EqualTo(matchedTaskId));
            Assert.That(item.Status, Is.EqualTo(CareTaskStatus.Scheduled));
            Assert.That(item.TaskType, Is.EqualTo(CareTaskType.RoutineCare));
            Assert.That(item.ExecutionDate, Is.EqualTo(matchDate));
            Assert.That(item.CropSeasonName, Is.Not.Null.And.Not.Empty);
            Assert.That(item.CropSeasonStageName, Is.EqualTo("Flowering"));
            Assert.That(item.TargetDescription, Is.Not.Null.And.Not.Empty);
            Assert.That(item.PlannedResourceCount, Is.EqualTo(1));
            Assert.That(Convert.FromBase64String(item.RowVersion), Has.Length.EqualTo(8));

            Assert.That(conjCapture.WriteCommands, Is.Empty);
            Assert.That(conjCapture.ReadCommands.Any(sql => sql.Contains("SELECT *", StringComparison.OrdinalIgnoreCase)), Is.False);

            Assert.That(defaultPaged.Metadata.PageSize, Is.EqualTo(10));
            Assert.That(statusOnlyPaged.Items.All(i => i.Status == CareTaskStatus.InProgress), Is.True);
            Assert.That(statusOnlyPaged.Items, Has.Count.EqualTo(1));
            Assert.That(typeOnlyPaged.Items.All(i => i.TaskType == CareTaskType.Corrective), Is.True);
            Assert.That(typeOnlyPaged.Items, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task IT_CTK_003_IsOverdue_ComputedAcrossStatusesIsOverdueOnlyFalseAndGetById()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId, seedSeason: true, applyCarePlan: true);
        var today = TimeProvider.System.GetVietnamToday();

        var pastScheduledId = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today.AddDays(-1), CareTaskStatus.Scheduled);
        var pastInProgressId = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today.AddDays(-2), CareTaskStatus.InProgress);
        var todayScheduledId = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today, CareTaskStatus.Scheduled);
        var pastCompletedId = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today.AddDays(-1), CareTaskStatus.Completed);
        var pastVerifiedId = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today.AddDays(-1), CareTaskStatus.Verified);
        var pastCancelledId = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today.AddDays(-1), CareTaskStatus.Cancelled);

        var onlyTrueResp = await _client.GetAsync($"/api/care-tasks?memberOrchardId={env.OrchardId}&isOverdueOnly=true");
        var onlyTrue = (await onlyTrueResp.Content.ReadFromJsonAsync<PaginatedList<CareTaskSummaryResponse>>(_jsonOptions))!;

        var onlyFalseResp = await _client.GetAsync($"/api/care-tasks?memberOrchardId={env.OrchardId}&isOverdueOnly=false");
        var onlyFalse = (await onlyFalseResp.Content.ReadFromJsonAsync<PaginatedList<CareTaskSummaryResponse>>(_jsonOptions))!;

        Guid[] allIds = [pastScheduledId, pastInProgressId, todayScheduledId, pastCompletedId, pastVerifiedId, pastCancelledId];
        var detailById = new Dictionary<Guid, CareTaskDetailResponse>();
        foreach (var id in allIds)
        {
            var resp = await _client.GetAsync($"/api/care-tasks/{id}");
            Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            detailById[id] = (await resp.Content.ReadFromJsonAsync<CareTaskDetailResponse>(_jsonOptions))!;
        }

        Guid[] expectedOverdueIds = [pastScheduledId, pastInProgressId];

        Assert.Multiple(() =>
        {
            Assert.That(onlyTrue.Items.Select(t => t.Id).ToArray(),
                Is.EquivalentTo(expectedOverdueIds));
            Assert.That(onlyTrue.Items.All(t => t.IsOverdue), Is.True);
            Assert.That(onlyFalse.Items, Has.Count.EqualTo(6));

            Assert.That(detailById[pastScheduledId].IsOverdue, Is.True);
            Assert.That(detailById[pastInProgressId].IsOverdue, Is.True);
            Assert.That(detailById[todayScheduledId].IsOverdue, Is.False);
            Assert.That(detailById[pastCompletedId].IsOverdue, Is.False);
            Assert.That(detailById[pastVerifiedId].IsOverdue, Is.False);
            Assert.That(detailById[pastCancelledId].IsOverdue, Is.False);
        });
    }

    [Test]
    public async Task IT_CTK_004_IsOverdue_FlipsAtExactVietnamMidnightOneSecondStep165959To170000Utc()
    {
        var clock = new SettableTimeProvider(new DateTimeOffset(2026, 10, 31, 16, 59, 50, TimeSpan.Zero));
        await using var baseFactory = CreateIsolatedClockBaseFactory(clock);
        await using var hostFactory = CreateIsolatedClockHostFactory(baseFactory, clock);
        using var client = hostFactory.CreateClient();

        var (token, _, _, _, ownerId) = await client.CreateAndLoginUserAsync(baseFactory, Roles.OrchardOwner);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(baseFactory, ownerId, seedSeason: true, applyCarePlan: true,
            startDate: new DateOnly(2026, 10, 1), endDate: new DateOnly(2027, 5, 1));
        var taskId = await SeedRoutineTaskAsync(baseFactory, env, CareTaskTargetScope.Zone, new DateOnly(2026, 10, 31));

        // 16:59:59Z -> 23:59:59 UTC+7 on 2026-10-31 => NOT overdue
        clock.SetUtcNow(new DateTimeOffset(2026, 10, 31, 16, 59, 59, TimeSpan.Zero));
        var pagedBefore = (await (await client.GetAsync($"/api/care-tasks?memberOrchardId={env.OrchardId}")).Content
            .ReadFromJsonAsync<PaginatedList<CareTaskSummaryResponse>>(_jsonOptions))!;
        var detailBefore = (await (await client.GetAsync($"/api/care-tasks/{taskId}")).Content
            .ReadFromJsonAsync<CareTaskDetailResponse>(_jsonOptions))!;

        // +1 second -> 17:00:00Z -> 00:00:00 UTC+7 on 2026-11-01 => OVERDUE
        clock.SetUtcNow(new DateTimeOffset(2026, 10, 31, 17, 0, 0, TimeSpan.Zero));
        var pagedAfter = (await (await client.GetAsync($"/api/care-tasks?memberOrchardId={env.OrchardId}")).Content
            .ReadFromJsonAsync<PaginatedList<CareTaskSummaryResponse>>(_jsonOptions))!;
        var detailAfter = (await (await client.GetAsync($"/api/care-tasks/{taskId}")).Content
            .ReadFromJsonAsync<CareTaskDetailResponse>(_jsonOptions))!;

        Assert.Multiple(() =>
        {
            Assert.That(pagedBefore.Items.Single(t => t.Id == taskId).IsOverdue, Is.False);
            Assert.That(detailBefore.IsOverdue, Is.False);
            Assert.That(pagedAfter.Items.Single(t => t.Id == taskId).IsOverdue, Is.True);
            Assert.That(detailAfter.IsOverdue, Is.True);
        });
    }

    [Test]
    public async Task IT_CTK_005_GetPaged_Enforces401Auth403BothRoles404Masking400ValidationAndZeroWrites()
    {
        var (tokenA, _, _, _, ownerAId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (_, _, _, _, ownerBId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var envA = await SeedEnvironmentAsync(ownerAId, seedSeason: false);
        var envB = await SeedEnvironmentAsync(ownerBId, seedSeason: false);
        var adminToken = await _client.GetAdminTokenAsync(_factory);
        var (coopToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);

        var capture = await _interceptor.CaptureActionSqlAsync(async () =>
        {
            _client.DefaultRequestHeaders.Authorization = null;
            await AssertProblemDetailsAsync(await _client.GetAsync($"/api/care-tasks?memberOrchardId={envA.OrchardId}"),
                HttpStatusCode.Unauthorized, "Auth.Unauthorized");

            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
            await AssertProblemDetailsAsync(await _client.GetAsync($"/api/care-tasks?memberOrchardId={envA.OrchardId}"),
                HttpStatusCode.Forbidden, "Auth.Forbidden");

            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", coopToken);
            await AssertProblemDetailsAsync(await _client.GetAsync($"/api/care-tasks?memberOrchardId={envA.OrchardId}"),
                HttpStatusCode.Forbidden, "Auth.Forbidden");

            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenA);
            await AssertProblemDetailsAsync(await _client.GetAsync($"/api/care-tasks?memberOrchardId={envB.OrchardId}"),
                HttpStatusCode.NotFound, "MemberOrchard.NotFound");
            await AssertProblemDetailsAsync(await _client.GetAsync($"/api/care-tasks?memberOrchardId={Guid.NewGuid()}"),
                HttpStatusCode.NotFound, "MemberOrchard.NotFound");

            await AssertValidationProblemAsync(await _client.GetAsync("/api/care-tasks"),
                "memberOrchardId", "CareTask.MemberOrchardId.Required");
            await AssertValidationProblemAsync(await _client.GetAsync($"/api/care-tasks?memberOrchardId={Guid.Empty}"),
                "memberOrchardId", "CareTask.MemberOrchardId.Required");
            await AssertModelBindingTypeMismatchAsync(await _client.GetAsync("/api/care-tasks?memberOrchardId=not-a-guid"),
                "memberOrchardId");
            await AssertValidationProblemAsync(await _client.GetAsync($"/api/care-tasks?memberOrchardId={envA.OrchardId}&pageNumber=0"),
                "pageNumber", "Common.PageNumber.OutOfRange");
            await AssertValidationProblemAsync(await _client.GetAsync($"/api/care-tasks?memberOrchardId={envA.OrchardId}&pageSize=101"),
                "pageSize", "Common.PageSize.OutOfRange");
            await AssertValidationProblemAsync(
                await _client.GetAsync($"/api/care-tasks?memberOrchardId={envA.OrchardId}&fromDate=2026-12-10&toDate=2026-12-01"),
                "fromDate", "CareTask.FromDate.GreaterThanToDate");
            await AssertModelBindingTypeMismatchAsync(
                await _client.GetAsync($"/api/care-tasks?memberOrchardId={envA.OrchardId}&status=BadValue"),
                "status");
            await AssertModelBindingTypeMismatchAsync(
                await _client.GetAsync($"/api/care-tasks?memberOrchardId={envA.OrchardId}&taskType=BadType"),
                "taskType");
        });

        Assert.That(capture.WriteCommands, Is.Empty);
    }

    [Test]
    public async Task IT_CTK_006_GetById_HydratesDetailDtoShortageFormulasAndExcludesSensitiveAndSummaryColumns()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // Seed pool with ToolSprayer = 3, MaterialFertilizer = 7m
        var env = await SeedEnvironmentAsync(ownerId, toolStock: 3, materialStock: 7m, seedSeason: true, applyCarePlan: true);
        var tomorrow = TimeProvider.System.GetVietnamToday().AddDays(1);
        var now = TimeProvider.System.GetUtcNow();

        // Companion task reserves 5m material so pool Reserved = 10m while target task own Reserved = 5m
        await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, tomorrow.AddDays(1), materialQuantity: 5m);

        Guid targetTaskId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zone = await db.Zones.SingleAsync(z => z.Id == env.ZoneId);
            var season = await db.CropSeasons.Include(s => s.Zone).Include(s => s.Stages).SingleAsync(s => s.Id == env.CropSeasonId);
            var stage = season.Stages.Single(s => s.Id == env.CropSeasonStageId);
            var expectedCare = await db.ExpectedCares.SingleAsync(ec => ec.Id == env.RecurringExpectedCareId);
            expectedCare.UpdateDate(tomorrow);
            var tool = await db.InventoryItems.SingleAsync(i => i.Id == env.ToolItemId);
            var material = await db.InventoryItems.SingleAsync(i => i.Id == env.MaterialItemId);

            var taskResult = CareTask.CreateRoutine(
                env.OrchardId, season.Id, stage.Id, CareTaskTargetScope.Zone, tomorrow,
                CareTaskExecutionMethod.Worker, season, stage,
                expectedCareId: expectedCare.Id, expectedCare: expectedCare,
                targetZoneId: zone.Id, targetZone: zone,
                workInstructions: "Spray evenly", notes: "Note text", cycleIntervalDays: 14);
            Assert.That(taskResult.IsSuccess, Is.True, () => $"Care task fixture rejected: {taskResult.Error.Code}");
            var task = taskResult.Value;

            Assert.That(task.AddPlannedResource(tool, 5m, now).IsSuccess, Is.True);
            Assert.That(task.AddPlannedResource(material, 5m, now).IsSuccess, Is.True);
            Assert.That(task.ActivateInvitation($"hash_{Guid.NewGuid():N}", "protected-token-secret").IsSuccess, Is.True);

            var audit = ChangeHistory.Create("CareTask", task.Id, "Create", "Status", null, "{}", null, ownerId, ActorType.User, now, "203.0.113.55");
            db.CareTasks.Add(task);
            db.ChangeHistories.Add(audit);
            await db.SaveChangesAsync();
            targetTaskId = task.Id;
        }

        var resp = await _client.GetAsync($"/api/care-tasks/{targetTaskId}");
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var rawJson = await resp.Content.ReadAsStringAsync();
        var detail = JsonSerializer.Deserialize<CareTaskDetailResponse>(rawJson, _jsonOptions)!;
        using var doc = JsonDocument.Parse(rawJson);
        var root = doc.RootElement;

        var toolDto = detail.Resources.Single(r => r.InventoryItemId == env.ToolItemId);
        var matDto = detail.Resources.Single(r => r.InventoryItemId == env.MaterialItemId);

        Assert.Multiple(() =>
        {
            Assert.That(detail.MemberOrchardId, Is.EqualTo(env.OrchardId));
            Assert.That(detail.TargetZoneId, Is.EqualTo(env.ZoneId));
            Assert.That(detail.TargetRowId, Is.Null);
            Assert.That(detail.TargetPlantId, Is.Null);
            Assert.That(detail.SpecificPlantIds, Is.Empty);
            Assert.That(detail.CropSeasonId, Is.EqualTo(env.CropSeasonId));
            Assert.That(detail.CropSeasonStageId, Is.EqualTo(env.CropSeasonStageId));
            Assert.That(detail.ExpectedCareId, Is.EqualTo(env.RecurringExpectedCareId));
            Assert.That(detail.FindingId, Is.Null);
            Assert.That(detail.ChosenTreatment, Is.Null);
            Assert.That(detail.WorkInstructions, Is.EqualTo("Spray evenly"));
            Assert.That(detail.Notes, Is.EqualTo("Note text"));
            Assert.That(detail.CycleIntervalDays, Is.EqualTo(14));
            Assert.That(detail.IsOverdue, Is.False);
            Assert.That(Convert.FromBase64String(detail.RowVersion), Has.Length.EqualTo(8));

            Assert.That(toolDto.PlannedQuantity, Is.EqualTo(5m));
            Assert.That(toolDto.ReservedQuantity, Is.EqualTo(3m));
            Assert.That(toolDto.IsShortage, Is.True);
            Assert.That(toolDto.ShortageQuantity, Is.EqualTo(2m));

            Assert.That(matDto.PlannedQuantity, Is.EqualTo(5m));
            Assert.That(matDto.ReservedQuantity, Is.EqualTo(5m));
            Assert.That(matDto.IsShortage, Is.True);
            Assert.That(matDto.ShortageQuantity, Is.EqualTo(3m));

            Assert.That(root.TryGetProperty("invitationTokenHash", out _), Is.False);
            Assert.That(root.TryGetProperty("invitationProtectedToken", out _), Is.False);
            Assert.That(root.TryGetProperty("clientIp", out _), Is.False);
            Assert.That(root.TryGetProperty("assignedWorkers", out _), Is.False);
            Assert.That(root.TryGetProperty("completionPayload", out _), Is.False);
            Assert.That(root.TryGetProperty("cropSeasonName", out _), Is.False);
            Assert.That(root.TryGetProperty("cropSeasonStageName", out _), Is.False);
            Assert.That(root.TryGetProperty("targetDescription", out _), Is.False);
        });
    }

    [Test]
    public async Task IT_CTK_007_GetById_Enforces401Auth403Roles404Masking400EmptyGuidAndNonGuid404()
    {
        var (tokenA, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (_, _, _, _, ownerBId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var envB = await SeedEnvironmentAsync(ownerBId, seedSeason: true, applyCarePlan: true);
        var foreignTaskId = await SeedRoutineTaskAsync(envB, CareTaskTargetScope.Zone, TimeProvider.System.GetVietnamToday().AddDays(1));

        var adminToken = await _client.GetAdminTokenAsync(_factory);
        var (coopToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);

        var capture = await _interceptor.CaptureActionSqlAsync(async () =>
        {
            _client.DefaultRequestHeaders.Authorization = null;
            await AssertProblemDetailsAsync(await _client.GetAsync($"/api/care-tasks/{foreignTaskId}"),
                HttpStatusCode.Unauthorized, "Auth.Unauthorized");

            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
            await AssertProblemDetailsAsync(await _client.GetAsync($"/api/care-tasks/{foreignTaskId}"),
                HttpStatusCode.Forbidden, "Auth.Forbidden");

            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", coopToken);
            await AssertProblemDetailsAsync(await _client.GetAsync($"/api/care-tasks/{foreignTaskId}"),
                HttpStatusCode.Forbidden, "Auth.Forbidden");

            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenA);
            await AssertProblemDetailsAsync(await _client.GetAsync($"/api/care-tasks/{foreignTaskId}"),
                HttpStatusCode.NotFound, "CareTask.NotFound");
            await AssertProblemDetailsAsync(await _client.GetAsync($"/api/care-tasks/{Guid.NewGuid()}"),
                HttpStatusCode.NotFound, "CareTask.NotFound");
            await AssertValidationProblemAsync(await _client.GetAsync($"/api/care-tasks/{Guid.Empty}"),
                "id", "CareTask.Id.Required");
            await AssertProblemDetailsAsync(await _client.GetAsync("/api/care-tasks/not-a-guid"),
                HttpStatusCode.NotFound, "Common.EndpointNotFound");
        });

        Assert.That(capture.WriteCommands, Is.Empty);
    }

    [Test]
    public async Task IT_CTK_008_MultiScopeProjectionSameOwnerOrchardIsolationAndOpenApiCareTaskContract()
    {
        var (tokenA, _, _, _, ownerAId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (_, _, _, _, ownerBId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenA);

        var primaryEnv = await SeedEnvironmentAsync(ownerAId, seedSeason: true, applyCarePlan: true, seedSecondPlantInZone: true);
        var foreignEnv = await SeedEnvironmentAsync(ownerBId, seedSeason: true, applyCarePlan: true);

        var tomorrow = TimeProvider.System.GetVietnamToday().AddDays(1);
        var rowTaskId = await SeedRoutineTaskAsync(primaryEnv, CareTaskTargetScope.Row, tomorrow);
        var plantTaskId = await SeedRoutineTaskAsync(primaryEnv, CareTaskTargetScope.Plant, tomorrow);
        var specificTaskId = await SeedRoutineTaskAsync(primaryEnv, CareTaskTargetScope.SpecificPlants, tomorrow);
        var foreignTaskId = await SeedRoutineTaskAsync(foreignEnv, CareTaskTargetScope.Zone, tomorrow);

        var listCapture = await _interceptor.CaptureSqlAsync(() =>
            _client.GetAsync($"/api/care-tasks?memberOrchardId={primaryEnv.OrchardId}&pageSize=50"));
        var listPaged = (await listCapture.Response.Content.ReadFromJsonAsync<PaginatedList<CareTaskSummaryResponse>>(_jsonOptions))!;

        var rowDetail = (await (await _client.GetAsync($"/api/care-tasks/{rowTaskId}")).Content.ReadFromJsonAsync<CareTaskDetailResponse>(_jsonOptions))!;
        var plantDetail = (await (await _client.GetAsync($"/api/care-tasks/{plantTaskId}")).Content.ReadFromJsonAsync<CareTaskDetailResponse>(_jsonOptions))!;
        var specificDetail = (await (await _client.GetAsync($"/api/care-tasks/{specificTaskId}")).Content.ReadFromJsonAsync<CareTaskDetailResponse>(_jsonOptions))!;

        var openApiResp = await _client.GetAsync("/openapi/v1.json");
        Assert.That(openApiResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var openApiDoc = JsonDocument.Parse(await openApiResp.Content.ReadAsStringAsync());
        var opsById = CollectOperationsById(openApiDoc.RootElement.GetProperty("paths"));
        var controllerAuth = typeof(CareTasksController).GetCustomAttribute<AuthorizeAttribute>();

        Guid[] expectedPrimaryTaskIds = [rowTaskId, plantTaskId, specificTaskId];
        Guid[] expectedSpecificPlantIds = [primaryEnv.PlantId, primaryEnv.SecondPlantId!.Value];

        Assert.Multiple(() =>
        {
            Assert.That(listCapture.WriteCommands, Is.Empty);
            Assert.That(listPaged.Items.Select(t => t.Id).ToArray(),
                Is.EquivalentTo(expectedPrimaryTaskIds));
            Assert.That(listPaged.Items.Any(t => t.Id == foreignTaskId), Is.False);
            Assert.That(listPaged.Items.All(t => !string.IsNullOrWhiteSpace(t.TargetDescription)), Is.True);

            Assert.That(rowDetail.TargetRowId, Is.EqualTo(primaryEnv.RowId));
            Assert.That(plantDetail.TargetPlantId, Is.EqualTo(primaryEnv.PlantId));
            Assert.That(specificDetail.TargetZoneId, Is.EqualTo(primaryEnv.ZoneId));
            Assert.That(specificDetail.SpecificPlantIds, Is.EquivalentTo(expectedSpecificPlantIds));

            Assert.That(controllerAuth?.Roles, Is.EqualTo(Roles.OrchardOwner));
            foreach (var opId in _careTaskOperations)
            {
                Assert.That(opsById.ContainsKey(opId), Is.True, $"Missing CareTasks operation {opId}");
                var op = opsById[opId];
                Assert.That(op.TryGetProperty("security", out var sec), Is.True);
                Assert.That(sec.GetArrayLength(), Is.GreaterThan(0));
                AssertErrorResponsesUseProblemJson(op);
            }
        });
    }
}
