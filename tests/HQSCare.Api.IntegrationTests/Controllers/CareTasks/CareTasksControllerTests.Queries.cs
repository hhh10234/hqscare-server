using System.Data.SqlTypes;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.Auth.Contracts;
using HQSCare.Application.Features.CareTasks.Contracts;
#if !NAME_KEY_DROP
using HQSCare.Application.Common.Helpers;
#endif
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

public sealed partial class CareTasksControllerTests
{
    [Test]
    public async Task GetEndpoints_WhenUnauthenticated_ShouldReturn401Unauthorized()
    {
        var listResponse = await _client.GetAsync($"/api/care-tasks?memberOrchardId={Guid.NewGuid()}");
        var detailResponse = await _client.GetAsync($"/api/care-tasks/{Guid.NewGuid()}");

        Assert.Multiple(() =>
        {
            Assert.That(listResponse.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
            Assert.That(detailResponse.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        });
    }

    [Test]
    public async Task GetEndpoints_WhenCallerHasNonOwnerRole_ShouldReturn403Forbidden()
    {
        var adminToken = await _client.GetAdminTokenAsync(_factory);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var listResponse = await _client.GetAsync($"/api/care-tasks?memberOrchardId={Guid.NewGuid()}");
        var detailResponse = await _client.GetAsync($"/api/care-tasks/{Guid.NewGuid()}");

        Assert.Multiple(() =>
        {
            Assert.That(listResponse.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
            Assert.That(detailResponse.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        });
    }

    [Test]
    public async Task GetPaged_WhenMemberOrchardIdIsEmpty_ShouldReturn400BadRequest()
    {
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await _client.GetAsync("/api/care-tasks?memberOrchardId=00000000-0000-0000-0000-000000000000");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [TestCase(0)]
    [TestCase(-1)]
    public async Task GetPaged_WhenPageNumberIsInvalid_ShouldReturn400BadRequest(int pageNumber)
    {
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await _client.GetAsync($"/api/care-tasks?memberOrchardId={Guid.NewGuid()}&pageNumber={pageNumber}");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [TestCase(0)]
    [TestCase(101)]
    public async Task GetPaged_WhenPageSizeIsOutOfRange_ShouldReturn400BadRequest(int pageSize)
    {
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await _client.GetAsync($"/api/care-tasks?memberOrchardId={Guid.NewGuid()}&pageSize={pageSize}");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task GetPaged_WhenFromDateGreaterThanToDate_ShouldReturn400BadRequest()
    {
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await _client.GetAsync(
            $"/api/care-tasks?memberOrchardId={Guid.NewGuid()}&fromDate=2026-11-20&toDate=2026-11-10");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task GetPaged_WhenPageOffsetOverflows_ShouldReturn400BadRequest()
    {
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        const int pageNumber = (int.MaxValue / 20) + 2;
        const int pageSize = 20;

        var response = await _client.GetAsync(
            $"/api/care-tasks?memberOrchardId={Guid.NewGuid()}&pageNumber={pageNumber}&pageSize={pageSize}");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task GetPaged_WhenOrchardIsMissing_ShouldReturn404NotFoundMasking()
    {
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var missingOrchardId = Guid.NewGuid();
        var response = await _client.GetAsync($"/api/care-tasks?memberOrchardId={missingOrchardId}");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task GetPaged_WhenOrchardIsForeign_ShouldReturn404NotFoundMasking()
    {
        var (token1, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (_, _, _, _, foreignOwnerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);

        var foreignEnv = await SeedEnvironmentAsync(foreignOwnerId);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token1);

        var response = await _client.GetAsync($"/api/care-tasks?memberOrchardId={foreignEnv.OrchardId}");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound),
            "Querying foreign orchard must return 404 MemberOrchard.NotFound masking existence.");
    }

    [Test]
    public async Task GetPaged_WhenDifferentOwnersExist_ShouldIsolateTasksToRequestedOrchard()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (_, _, _, _, otherOwnerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env1 = await SeedEnvironmentAsync(ownerId);
        var env2 = await SeedEnvironmentAsync(otherOwnerId);

        var today = _timeProvider.GetVietnamToday();
        var task1 = await SeedRoutineTaskAsync(env1, CareTaskTargetScope.Zone, today.AddDays(1));
        var task2 = await SeedRoutineTaskAsync(env2, CareTaskTargetScope.Zone, today.AddDays(2));

        var response = await _client.GetAsync($"/api/care-tasks?memberOrchardId={env1.OrchardId}");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var paged = await response.Content.ReadFromJsonAsync<PaginatedList<CareTaskSummaryResponse>>(JsonOptions);
        Assert.That(paged, Is.Not.Null);

        Assert.Multiple(() =>
        {
            Assert.That(paged!.Items.Any(t => t.Id == task1.Id), Is.True, "Orchard 1 query must include task from Orchard 1.");
            Assert.That(paged.Items.Any(t => t.Id == task2.Id), Is.False, "Orchard 1 query must never include task from Orchard 2.");
        });
    }

    [Test]
    public async Task GetById_WhenIdIsEmpty_ShouldReturn400BadRequest()
    {
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await _client.GetAsync("/api/care-tasks/00000000-0000-0000-0000-000000000000");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task GetById_WhenTaskIsMissing_ShouldReturn404NotFoundMasking()
    {
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var missingTaskId = Guid.NewGuid();
        var response = await _client.GetAsync($"/api/care-tasks/{missingTaskId}");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task GetById_WhenTaskIsForeign_ShouldReturn404NotFoundMasking()
    {
        var (token1, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (_, _, _, _, foreignOwnerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);

        var foreignEnv = await SeedEnvironmentAsync(foreignOwnerId);
        var today = _timeProvider.GetVietnamToday();
        var foreignTask = await SeedRoutineTaskAsync(foreignEnv, CareTaskTargetScope.Zone, today.AddDays(1));

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token1);

        var response = await _client.GetAsync($"/api/care-tasks/{foreignTask.Id}");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound),
            "Querying foreign task must return 404 CareTask.NotFound masking ownership.");
    }


    // R2: List Query (GET 200) - Conjunction Filtering, Date Ranges, Stable Ties, Pagination Metadata, Empty Page

    [Test]
    public async Task GetPaged_WithConjunctionFilters_ShouldReturnFilteredTasks()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var matchDate = new DateOnly(2026, 11, 15);
        var suffix = Guid.NewGuid().ToString("N")[..8];

        Guid secondSeasonId;
        Guid secondStageId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zone = await db.Zones.SingleAsync(z => z.Id == env.ZoneId);
            var fruitTypeId = await db.Varieties.Where(v => v.Id == env.VarietyId).Select(v => v.FruitTypeId).FirstAsync();
            var secondVariety = Variety.Create(fruitTypeId, $"Variety 2 {suffix}", "Second variety");
            db.Varieties.Add(secondVariety);
#if !NAME_KEY_DROP
            db.Entry(secondVariety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VR_{suffix}");
#endif

            var secondLifecycleResult = VarietyLifecycle.Create(env.OrchardId, secondVariety.Id, matchDate, 1);
            Assert.That(secondLifecycleResult.IsSuccess, Is.True, () => $"Creating secondLifecycle failed: {secondLifecycleResult.Error.Code}");
            var secondLifecycle = secondLifecycleResult.Value;

            var secondLifecycleStageResult = secondLifecycle.AddLifecycleStage(10, "Productive");
            Assert.That(secondLifecycleStageResult.IsSuccess, Is.True, () => $"Adding lifecycle stage failed: {secondLifecycleStageResult.Error.Code}");
            var secondLifecycleStage = secondLifecycleStageResult.Value;

            var secondSeasonalStageResult = secondLifecycleStage.AddSeasonalStage(10, "Flowering");
            Assert.That(secondSeasonalStageResult.IsSuccess, Is.True, () => $"Adding seasonal stage failed: {secondSeasonalStageResult.Error.Code}");
            var secondSeasonalStage = secondSeasonalStageResult.Value;

            db.VarietyLifecycles.Add(secondLifecycle);

            var secondSeasonResult = CropSeason.Create(env.ZoneId, secondVariety.Id, secondLifecycleStage.Id, secondLifecycle.Id, secondSeasonalStage.Id,
                $"Season 2 {suffix}", matchDate, baselineLifecycle: secondLifecycle, zone: zone);
            Assert.That(secondSeasonResult.IsSuccess, Is.True, () => $"Creating secondSeason failed: {secondSeasonResult.Error.Code}");
            var secondSeason = secondSeasonResult.Value;

            var secondStageResult = secondSeason.AddStage(secondSeasonalStage.Id, 10, $"Stage 2 {suffix}", matchDate.AddDays(30));
            Assert.That(secondStageResult.IsSuccess, Is.True, () => $"Adding secondStage failed: {secondStageResult.Error.Code}");
            var secondStage = secondStageResult.Value;

            db.CropSeasons.Add(secondSeason);
            await db.SaveChangesAsync();

            secondSeasonId = secondSeason.Id;
            secondStageId = secondStage.Id;
        }

        // 1. Matching Task: RoutineCare, Scheduled, env.ZoneId, env.CropSeasonId, matchDate
        var matchedTask = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, matchDate, CareTaskStatus.Scheduled);

        // 2. Counter-example: Different Status (InProgress)
        await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, matchDate, CareTaskStatus.InProgress);

        // 3. Counter-example: Different Target Scope (Row)
        await SeedRoutineTaskAsync(env, CareTaskTargetScope.Row, matchDate, CareTaskStatus.Scheduled);

        // 4. Counter-example: Different Date (outside fromDate..toDate range)
        await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, matchDate.AddDays(10), CareTaskStatus.Scheduled);

        // 5. Counter-example: Different TaskType (Corrective via genuine domain factory)
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zone = await db.Zones.SingleAsync(z => z.Id == env.ZoneId);
            var findingResult = Finding.Create(env.OrchardId, matchDate, InspectionScope.Zone, "Leaf spot observation",
                affectedZoneId: env.ZoneId, affectedZone: zone);
            Assert.That(findingResult.IsSuccess, Is.True, () => $"Creating finding failed: {findingResult.Error.Code}");
            var finding = findingResult.Value;

            var correctiveTaskResult = CareTask.CreateCorrective(env.OrchardId, finding.Id, "Apply bio-fungicide treatment",
                CareTaskTargetScope.Zone, matchDate, finding: finding, targetZoneId: env.ZoneId, targetZone: zone);
            Assert.That(correctiveTaskResult.IsSuccess, Is.True, () => $"Creating corrective task failed: {correctiveTaskResult.Error.Code}");
            var correctiveTask = correctiveTaskResult.Value;

            db.Findings.Add(finding);
            db.CareTasks.Add(correctiveTask);
            await db.SaveChangesAsync();
        }

        // 6. Counter-example: Different CropSeason (RoutineCare in same zone with secondSeason)
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zone = await db.Zones.SingleAsync(z => z.Id == env.ZoneId);
            var secondSeason = await db.CropSeasons
                .Include(s => s.Zone)
                .Include(s => s.Stages)
                .SingleAsync(s => s.Id == secondSeasonId);
            var secondStage = secondSeason.Stages.Single(s => s.Id == secondStageId);

            var secondSeasonTaskResult = CareTask.CreateRoutine(env.OrchardId, secondSeason.Id, secondStage.Id,
                CareTaskTargetScope.Zone, matchDate, cropSeason: secondSeason, cropSeasonStage: secondStage,
                targetZoneId: env.ZoneId, targetZone: zone);
            Assert.That(secondSeasonTaskResult.IsSuccess, Is.True, () => $"Creating secondSeason counter-example task failed: {secondSeasonTaskResult.Error.Code}");
            var secondSeasonTask = secondSeasonTaskResult.Value;

            db.CareTasks.Add(secondSeasonTask);
            await db.SaveChangesAsync();
        }

        var url = $"/api/care-tasks?memberOrchardId={env.OrchardId}" +
                  $"&status=Scheduled" +
                  $"&taskType=RoutineCare" +
                  $"&zoneId={env.ZoneId}" +
                  $"&cropSeasonId={env.CropSeasonId}" +
                  $"&fromDate=2026-11-14&toDate=2026-11-16";

        var response = await _client.GetAsync(url);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var paged = await response.Content.ReadFromJsonAsync<PaginatedList<CareTaskSummaryResponse>>(JsonOptions);
        Assert.That(paged, Is.Not.Null);

        Assert.Multiple(() =>
        {
            Assert.That(paged!.Items, Has.Count.EqualTo(1),
                "Conjunction filter must match exactly 1 task and exclude all 5 counter-examples (status, scope/zone, date, taskType, season).");
            Assert.That(paged.Items[0].Id, Is.EqualTo(matchedTask.Id));
            Assert.That(paged.Items[0].Status, Is.EqualTo(CareTaskStatus.Scheduled));
            Assert.That(paged.Items[0].TaskType, Is.EqualTo(CareTaskType.RoutineCare));
            Assert.That(paged.Items[0].ExecutionDate, Is.EqualTo(matchDate));
        });
    }

    [Test]
    public async Task GetPaged_WithDateRange_ShouldBeInclusiveOfFromDateAndToDate()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);

        var fromDate = new DateOnly(2026, 11, 10);
        var midDate = new DateOnly(2026, 11, 15);
        var toDate = new DateOnly(2026, 11, 20);
        var afterDate = new DateOnly(2026, 11, 25);

        var taskFrom = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, fromDate);
        var taskMid = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, midDate);
        var taskTo = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, toDate);
        var taskAfter = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, afterDate);

        var response = await _client.GetAsync(
            $"/api/care-tasks?memberOrchardId={env.OrchardId}&fromDate=2026-11-10&toDate=2026-11-20");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var paged = await response.Content.ReadFromJsonAsync<PaginatedList<CareTaskSummaryResponse>>(JsonOptions);
        Assert.That(paged, Is.Not.Null);

        var ids = paged!.Items.Select(t => t.Id).ToHashSet();
        Assert.Multiple(() =>
        {
            Assert.That(ids.Contains(taskFrom.Id), Is.True, "fromDate must be inclusive.");
            Assert.That(ids.Contains(taskMid.Id), Is.True, "Intermediate date must be included.");
            Assert.That(ids.Contains(taskTo.Id), Is.True, "toDate must be inclusive.");
            Assert.That(ids.Contains(taskAfter.Id), Is.False, "Date after toDate must be excluded.");
        });
    }

    [Test]
    public async Task GetPaged_WhenExecutionDatesAreIdentical_ShouldOrderStablyByIdAscending()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var identicalDate = new DateOnly(2026, 11, 15);

        await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, identicalDate);
        await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, identicalDate);
        await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, identicalDate);

        var page1Resp = await _client.GetAsync(
            $"/api/care-tasks?memberOrchardId={env.OrchardId}&pageNumber=1&pageSize=2");
        Assert.That(page1Resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var page1 = await page1Resp.Content.ReadFromJsonAsync<PaginatedList<CareTaskSummaryResponse>>(JsonOptions);
        Assert.That(page1, Is.Not.Null);
        Assert.That(page1!.Items, Has.Count.EqualTo(2));

        var firstGuid = new SqlGuid(page1.Items[0].Id);
        var secondGuid = new SqlGuid(page1.Items[1].Id);
        Assert.That(firstGuid.CompareTo(secondGuid), Is.LessThan(0),
            "Identical execution dates must be stably sorted by Id ASC.");

        var page2Resp = await _client.GetAsync(
            $"/api/care-tasks?memberOrchardId={env.OrchardId}&pageNumber=2&pageSize=2");
        Assert.That(page2Resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var page2 = await page2Resp.Content.ReadFromJsonAsync<PaginatedList<CareTaskSummaryResponse>>(JsonOptions);
        Assert.That(page2, Is.Not.Null);
        Assert.That(page2!.Items, Has.Count.EqualTo(1));

        var page1Ids = page1.Items.Select(t => t.Id).ToHashSet();
        Assert.That(page1Ids.Contains(page2.Items[0].Id), Is.False,
            "Page 1 and Page 2 must be strictly disjoint, confirming deterministic pagination.");
    }

    [Test]
    public async Task GetPaged_PaginationMetadataAndEmptyPageBeyondCount_ShouldReturnAccurateMetadataWithoutClamping()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var today = _timeProvider.GetVietnamToday();

        await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today.AddDays(1));
        await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today.AddDays(2));
        await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today.AddDays(3));

        var page1Resp = await _client.GetAsync(
            $"/api/care-tasks?memberOrchardId={env.OrchardId}&pageNumber=1&pageSize=2");
        var page1 = await page1Resp.Content.ReadFromJsonAsync<PaginatedList<CareTaskSummaryResponse>>(JsonOptions);
        Assert.That(page1, Is.Not.Null);

        Assert.Multiple(() =>
        {
            Assert.That(page1!.Metadata.PageNumber, Is.EqualTo(1));
            Assert.That(page1.Metadata.PageSize, Is.EqualTo(2));
            Assert.That(page1.Metadata.TotalCount, Is.EqualTo(3));
            Assert.That(page1.Metadata.TotalPages, Is.EqualTo(2));
            Assert.That(page1.Metadata.HasPreviousPage, Is.False);
            Assert.That(page1.Metadata.HasNextPage, Is.True);
            Assert.That(page1.Items, Has.Count.EqualTo(2));
        });

        var overflowResp = await _client.GetAsync(
            $"/api/care-tasks?memberOrchardId={env.OrchardId}&pageNumber=999&pageSize=2");
        Assert.That(overflowResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var overflow = await overflowResp.Content.ReadFromJsonAsync<PaginatedList<CareTaskSummaryResponse>>(JsonOptions);
        Assert.That(overflow, Is.Not.Null);

        Assert.Multiple(() =>
        {
            Assert.That(overflow!.Metadata.PageNumber, Is.EqualTo(999), "Page number must not be clamped.");
            Assert.That(overflow.Metadata.TotalCount, Is.EqualTo(3));
            Assert.That(overflow.Metadata.TotalPages, Is.EqualTo(2));
            Assert.That(overflow.Metadata.HasPreviousPage, Is.True);
            Assert.That(overflow.Metadata.HasNextPage, Is.False);
            Assert.That(overflow.Items, Is.Empty, "High page number must return empty items list.");
        });
    }


    // R3: Overdue Status Evaluation & IsOverdueOnly Filter

    [Test]
    public async Task GetPaged_OverdueCondition_EvaluatesScheduledAndInProgressPastExecutionDateAgainstVietnamDate()
    {
        var (token, username, _, password, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var today = _timeProvider.GetVietnamToday();

        // 1. Past + Scheduled -> IsOverdue = true
        var pastScheduled = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today.AddDays(-2), CareTaskStatus.Scheduled);

        // 2. Past + InProgress -> IsOverdue = true
        var pastInProgress = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today.AddDays(-1), CareTaskStatus.InProgress);

        // 3. Today + Scheduled -> IsOverdue = false
        var todayScheduled = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today, CareTaskStatus.Scheduled);

        // 4. Future + Scheduled -> IsOverdue = false
        var futureScheduled = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today.AddDays(2), CareTaskStatus.Scheduled);

        // 5. Past + Completed -> IsOverdue = false (terminal status never overdue)
        var pastCompleted = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today.AddDays(-3), CareTaskStatus.Completed);

        // 6. Past + Cancelled -> IsOverdue = false (terminal status never overdue)
        var pastCancelled = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today.AddDays(-3), CareTaskStatus.Cancelled);

        // 7. Past + Verified -> IsOverdue = false (terminal status never overdue)
        var pastVerified = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today.AddDays(-3), CareTaskStatus.Verified);

        var listResponse = await _client.GetAsync($"/api/care-tasks?memberOrchardId={env.OrchardId}&pageSize=50");
        Assert.That(listResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var paged = await listResponse.Content.ReadFromJsonAsync<PaginatedList<CareTaskSummaryResponse>>(JsonOptions);
        Assert.That(paged, Is.Not.Null);

        var itemsById = paged!.Items.ToDictionary(t => t.Id);

        Assert.Multiple(() =>
        {
            Assert.That(itemsById[pastScheduled.Id].IsOverdue, Is.True, "Past Scheduled task must be overdue.");
            Assert.That(itemsById[pastInProgress.Id].IsOverdue, Is.True, "Past InProgress task must be overdue.");
            Assert.That(itemsById[todayScheduled.Id].IsOverdue, Is.False, "Today task must not be overdue.");
            Assert.That(itemsById[futureScheduled.Id].IsOverdue, Is.False, "Future task must not be overdue.");
            Assert.That(itemsById[pastCompleted.Id].IsOverdue, Is.False, "Completed task must never be overdue.");
            Assert.That(itemsById[pastCancelled.Id].IsOverdue, Is.False, "Cancelled task must never be overdue.");
            Assert.That(itemsById[pastVerified.Id].IsOverdue, Is.False, "Verified task must never be overdue.");
        });

        // Verify Detail query overdue evaluation
        var detailPastResp = await _client.GetAsync($"/api/care-tasks/{pastScheduled.Id}");
        Assert.That(detailPastResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var detailPast = await detailPastResp.Content.ReadFromJsonAsync<CareTaskDetailResponse>(JsonOptions);
        Assert.That(detailPast!.IsOverdue, Is.True, "Detail query for past Scheduled task must be overdue.");

        var detailTodayResp = await _client.GetAsync($"/api/care-tasks/{todayScheduled.Id}");
        Assert.That(detailTodayResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var detailToday = await detailTodayResp.Content.ReadFromJsonAsync<CareTaskDetailResponse>(JsonOptions);
        Assert.That(detailToday!.IsOverdue, Is.False, "Detail query for today Scheduled task must not be overdue.");

        // Exact boundary transition around UTC 17:00:00 (+07:00 Vietnam midnight)
        // Advance clock to transition window (16:59:50 UTC) and acquire fresh bearer token
        _timeProvider.SetUtcNow(new DateTimeOffset(today.Year, today.Month, today.Day, 16, 59, 50, TimeSpan.Zero));
        var boundaryLoginResp = await _client.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = password });
        Assert.That(boundaryLoginResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var boundaryAuth = await boundaryLoginResp.Content.ReadFromJsonAsync<AuthResponse>(TestJsonOptions.CaseInsensitive);
        Assert.That(boundaryAuth, Is.Not.Null);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", boundaryAuth!.AccessToken);

        // 1. Before midnight VN: 16:59:59 UTC (VN: 23:59:59 of today)
        _timeProvider.SetUtcNow(new DateTimeOffset(today.Year, today.Month, today.Day, 16, 59, 59, TimeSpan.Zero));
        var detailRespBefore = await _client.GetAsync($"/api/care-tasks/{todayScheduled.Id}");
        Assert.That(detailRespBefore.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var detailBefore = await detailRespBefore.Content.ReadFromJsonAsync<CareTaskDetailResponse>(JsonOptions);
        Assert.That(detailBefore!.IsOverdue, Is.False, "At 16:59:59 UTC, task scheduled for today in Vietnam must not be overdue.");

        var listRespBefore = await _client.GetAsync($"/api/care-tasks?memberOrchardId={env.OrchardId}&pageSize=50");
        Assert.That(listRespBefore.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var listBefore = await listRespBefore.Content.ReadFromJsonAsync<PaginatedList<CareTaskSummaryResponse>>(JsonOptions);
        Assert.That(listBefore!.Items.Single(x => x.Id == todayScheduled.Id).IsOverdue, Is.False);

        var overdueFilterBefore = await _client.GetAsync($"/api/care-tasks?memberOrchardId={env.OrchardId}&isOverdueOnly=true");
        Assert.That(overdueFilterBefore.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var overdueListBefore = await overdueFilterBefore.Content.ReadFromJsonAsync<PaginatedList<CareTaskSummaryResponse>>(JsonOptions);
        Assert.That(overdueListBefore!.Items.Any(x => x.Id == todayScheduled.Id), Is.False,
            "At 16:59:59 UTC, today's scheduled task must not appear in isOverdueOnly.");

        // 2. After midnight VN: 17:00:01 UTC (VN: 00:00:01 of tomorrow)
        _timeProvider.SetUtcNow(new DateTimeOffset(today.Year, today.Month, today.Day, 17, 0, 1, TimeSpan.Zero));
        var detailRespAfter = await _client.GetAsync($"/api/care-tasks/{todayScheduled.Id}");
        Assert.That(detailRespAfter.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var detailAfter = await detailRespAfter.Content.ReadFromJsonAsync<CareTaskDetailResponse>(JsonOptions);
        Assert.That(detailAfter!.IsOverdue, Is.True, "At 17:00:01 UTC, task scheduled for previous Vietnam day must be overdue.");

        var listRespAfter = await _client.GetAsync($"/api/care-tasks?memberOrchardId={env.OrchardId}&pageSize=50");
        Assert.That(listRespAfter.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var listAfter = await listRespAfter.Content.ReadFromJsonAsync<PaginatedList<CareTaskSummaryResponse>>(JsonOptions);
        Assert.That(listAfter!.Items.Single(x => x.Id == todayScheduled.Id).IsOverdue, Is.True);

        var overdueFilterAfter = await _client.GetAsync($"/api/care-tasks?memberOrchardId={env.OrchardId}&isOverdueOnly=true");
        Assert.That(overdueFilterAfter.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var overdueListAfter = await overdueFilterAfter.Content.ReadFromJsonAsync<PaginatedList<CareTaskSummaryResponse>>(JsonOptions);
        Assert.That(overdueListAfter!.Items.Any(x => x.Id == todayScheduled.Id), Is.True,
            "At 17:00:01 UTC, task scheduled for previous day must appear in isOverdueOnly.");
    }

    [Test]
    public async Task GetPaged_WithIsOverdueOnly_ShouldReturnOnlyOverdueTasks()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var today = _timeProvider.GetVietnamToday();

        var overdueTask = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today.AddDays(-2), CareTaskStatus.Scheduled);
        await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today, CareTaskStatus.Scheduled);
        await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today.AddDays(2), CareTaskStatus.Scheduled);
        await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today.AddDays(-2), CareTaskStatus.Completed);

        var response = await _client.GetAsync(
            $"/api/care-tasks?memberOrchardId={env.OrchardId}&isOverdueOnly=true");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var paged = await response.Content.ReadFromJsonAsync<PaginatedList<CareTaskSummaryResponse>>(JsonOptions);
        Assert.That(paged, Is.Not.Null);

        Assert.Multiple(() =>
        {
            Assert.That(paged!.Items, Has.Count.EqualTo(1));
            Assert.That(paged.Items[0].Id, Is.EqualTo(overdueTask.Id));
            Assert.That(paged.Items[0].IsOverdue, Is.True);
        });
    }


    // R4: Detail Query (GET 200) - Projections, Resource Shortages, Specific Plants, Secrecy, Read-No-Write, SQL Structure

    [Test]
    public async Task GetById_WithNestedResources_ShouldProjectToolAndMaterialShortagesAccurately()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var today = _timeProvider.GetVietnamToday();
        var now = _timeProvider.GetUtcNow();

        // Seed 2 tasks reserving shared items to ensure own reservation != pool reservation:
        // 1. Tool: Purchase quantity = 6
        //    otherTask plans 2 -> reserves 2 (available drops to 4, pool reserved = 2)
        //    targetTask plans 5 -> reserves 4 (own = 4, pool reserved = 6). own (4) != pool (6)!
        //    Shortage = Planned (5) - own Reserved (4) = 1.
        // 2. Material Deficit: OnHand = 12
        //    otherTask plans 6 -> reserves 6 (pool reserved = 6)
        //    targetTask plans 10 -> reserves 10 (own = 10, pool reserved = 16). own (10) != pool (16)!
        //    MaterialAvailable = 12 - 16 = -4. Shortage = max(0, -(-4)) = 4.
        // 3. Material Sufficient: OnHand = 20
        //    targetTask plans 5 -> reserves 5 (own = 5). Available = 20 - 5 = 15 >= 0.
        //    Shortage = max(0, -15) = 0 (clamped to 0, IsShortage = false).

        var otherTask = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today.AddDays(2));
        var targetTask = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today.AddDays(1));

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var tool = await db.InventoryItems.SingleAsync(i => i.Id == env.ToolItemId);
            var materialDeficit = await db.InventoryItems.SingleAsync(i => i.Id == env.MaterialItemId);

            tool.RecordToolPurchase(3, 150000m, now);
            materialDeficit.RecordStockReceipt(5m, 50000m, now);

            var kgUnit = await db.Units.SingleAsync(u => u.Id == materialDeficit.StockUnitId);
            var materialSufficient = InventoryItem.CreateConsumableMaterial(env.OrchardId, $"Phân bón đủ {Guid.NewGuid():N}[..8]", kgUnit.Id).Value;
            materialSufficient.RecordStockReceipt(20m, 60000m, now);
            db.InventoryItems.Add(materialSufficient);

            var dbOther = await db.CareTasks.SingleAsync(t => t.Id == otherTask.Id);
            var dbTarget = await db.CareTasks.SingleAsync(t => t.Id == targetTask.Id);

            dbOther.AddPlannedResource(tool, 2m, now);
            dbOther.AddPlannedResource(materialDeficit, 6m, now);

            dbTarget.AddPlannedResource(tool, 5m, now);
            dbTarget.AddPlannedResource(materialDeficit, 10m, now);
            dbTarget.AddPlannedResource(materialSufficient, 5m, now);

            foreach (var r in dbOther.Resources.Concat(dbTarget.Resources))
            {
                db.Entry(r).State = EntityState.Added;
            }

            await db.SaveChangesAsync();
        }

        var response = await _client.GetAsync($"/api/care-tasks/{targetTask.Id}");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var detail = await response.Content.ReadFromJsonAsync<CareTaskDetailResponse>(JsonOptions);
        Assert.That(detail, Is.Not.Null);

        Assert.Multiple(() =>
        {
            Assert.That(detail!.Id, Is.EqualTo(targetTask.Id));
            Assert.That(Convert.FromBase64String(detail.RowVersion), Has.Length.EqualTo(8));
            Assert.That(detail.Status, Is.EqualTo(CareTaskStatus.Scheduled));
            Assert.That(detail.TaskType, Is.EqualTo(CareTaskType.RoutineCare));
            Assert.That(detail.TargetScope, Is.EqualTo(CareTaskTargetScope.Zone));
            Assert.That(detail.ExecutionMethod, Is.EqualTo(CareTaskExecutionMethod.Personal));
            Assert.That(detail.CropSeasonId, Is.EqualTo(env.CropSeasonId));
            Assert.That(detail.CropSeasonStageId, Is.EqualTo(env.CropSeasonStageId));
            Assert.That(detail.Notes, Is.Null);
            Assert.That(detail.WorkInstructions, Is.Null);
            Assert.That(detail.FindingId, Is.Null);
            Assert.That(detail.ChosenTreatment, Is.Null);
            Assert.That(detail.CycleIntervalDays, Is.Null);
            Assert.That(detail.SpecificPlantIds, Is.Empty);
            Assert.That(detail.Resources, Has.Count.EqualTo(3));
        });

        var toolResource = detail.Resources.Single(r => r.ItemType == InventoryItemType.ReusableTool);
        var materialDeficitResource = detail.Resources.Single(r => r.ItemType == InventoryItemType.ConsumableMaterial && r.ShortageQuantity == 4m);
        var materialSufficientResource = detail.Resources.Single(r => r.ItemType == InventoryItemType.ConsumableMaterial && r.ShortageQuantity == 0m);

        Assert.Multiple(() =>
        {
            // Tool: own reservation = 4 (pool = 6), shortage = 5 - 4 = 1
            Assert.That(toolResource.PlannedQuantity, Is.EqualTo(5m));
            Assert.That(toolResource.ReservedQuantity, Is.EqualTo(4m), "Must project own reserved quantity (4), not pool reserved (6).");
            Assert.That(toolResource.IsShortage, Is.True);
            Assert.That(toolResource.ShortageQuantity, Is.EqualTo(1m));

            // Material Deficit: own reservation = 10 (pool = 16), shortage = 16 - 12 = 4
            Assert.That(materialDeficitResource.PlannedQuantity, Is.EqualTo(10m));
            Assert.That(materialDeficitResource.ReservedQuantity, Is.EqualTo(10m));
            Assert.That(materialDeficitResource.IsShortage, Is.True);
            Assert.That(materialDeficitResource.ShortageQuantity, Is.EqualTo(4m),
                "Material shortage must be calculated against total pool reservation (16 - 12 = 4).");

            // Material Sufficient: shortage = 0 clamped
            Assert.That(materialSufficientResource.PlannedQuantity, Is.EqualTo(5m));
            Assert.That(materialSufficientResource.ReservedQuantity, Is.EqualTo(5m));
            Assert.That(materialSufficientResource.IsShortage, Is.False);
            Assert.That(materialSufficientResource.ShortageQuantity, Is.EqualTo(0m));
        });
    }

    [Test]
    public async Task GetById_WithSpecificPlantsTargetScope_ShouldProjectSpecificPlantIds()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var secondPlant = await SeedSecondPlantInSameZoneAsync(env);
        var today = _timeProvider.GetVietnamToday();

        var specificTask = await SeedRoutineTaskAsync(
            env,
            CareTaskTargetScope.SpecificPlants,
            today.AddDays(1),
            specificPlants: [env.Plant, secondPlant]);

        var response = await _client.GetAsync($"/api/care-tasks/{specificTask.Id}");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var detail = await response.Content.ReadFromJsonAsync<CareTaskDetailResponse>(JsonOptions);
        Assert.That(detail, Is.Not.Null);

        Assert.Multiple(() =>
        {
            Assert.That(detail!.TargetScope, Is.EqualTo(CareTaskTargetScope.SpecificPlants));
            Assert.That(detail.SpecificPlantIds, Has.Count.EqualTo(2));
            Assert.That(detail.SpecificPlantIds, Does.Contain(env.PlantId));
            Assert.That(detail.SpecificPlantIds, Does.Contain(secondPlant.Id));
        });
    }

    [Test]
    public async Task GetEndpoints_SerializedResponse_ShouldNotExposeWorkerInvitationTokensClientIpOrAuditFields()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var today = _timeProvider.GetVietnamToday();
        var task = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today.AddDays(1));

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbTask = await db.CareTasks.SingleAsync(t => t.Id == task.Id);
            dbTask.UpdateDetails(null, null, CareTaskExecutionMethod.Worker);
            dbTask.ActivateInvitation("mock_token_hash", "mock_protected_token");
            await db.SaveChangesAsync();
        }

        var listResp = await _client.GetAsync($"/api/care-tasks?memberOrchardId={env.OrchardId}");
        Assert.That(listResp.StatusCode, Is.EqualTo(HttpStatusCode.OK), "List endpoint must return 200 OK before secrecy assertion.");
        var rawListJson = await listResp.Content.ReadAsStringAsync();

        var detailResp = await _client.GetAsync($"/api/care-tasks/{task.Id}");
        Assert.That(detailResp.StatusCode, Is.EqualTo(HttpStatusCode.OK), "Detail endpoint must return 200 OK before secrecy assertion.");
        var rawDetailJson = await detailResp.Content.ReadAsStringAsync();

        string[] forbiddenKeys =
        [
            "invitationToken", "InvitationToken",
            "protectedToken", "ProtectedToken",
            "tokenHash", "TokenHash",
            "invitationTokenHash", "InvitationTokenHash",
            "invitationProtectedToken", "InvitationProtectedToken",
            "clientIp", "ClientIp",
            "auditIp", "AuditIp",
            "createdBy", "CreatedBy"
        ];

        Assert.Multiple(() =>
        {
            foreach (var key in forbiddenKeys)
            {
                Assert.That(rawListJson, Does.Not.Contain($"\"{key}\""),
                    $"List JSON must not leak confidential field: {key}");
                Assert.That(rawDetailJson, Does.Not.Contain($"\"{key}\""),
                    $"Detail JSON must not leak confidential field: {key}");
            }
        });
    }

    [Test]
    public async Task GetEndpoints_ReadOnlyOperations_ShouldPerformZeroDatabaseWrites()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        var today = _timeProvider.GetVietnamToday();
        var task = await SeedRoutineTaskAsync(env, CareTaskTargetScope.Zone, today.AddDays(1));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var taskBefore = await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id);
        var initialRowVersion = Convert.ToBase64String(taskBefore.RowVersion);

        _interceptor.Reset();

        var listResp = await _client.GetAsync($"/api/care-tasks?memberOrchardId={env.OrchardId}");
        Assert.That(listResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var detailResp = await _client.GetAsync($"/api/care-tasks/{task.Id}");
        Assert.That(detailResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var taskAfter = await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id);
        var postRowVersion = Convert.ToBase64String(taskAfter.RowVersion);

        Assert.Multiple(() =>
        {
            Assert.That(_interceptor.WriteCommands, Is.Empty,
                "Production read endpoints must never execute INSERT, UPDATE, or DELETE SQL commands in request context.");
            Assert.That(_interceptor.SaveChangesCalls, Is.EqualTo(0),
                "Production read endpoints must never invoke SaveChanges in request context.");
            Assert.That(postRowVersion, Is.EqualTo(initialRowVersion),
                "Read operations must never mutate entity row versions.");
        });
    }

    [Test]
    public async Task GetPagedQuery_SqlTranslation_ShouldUseOffsetFetchAndAvoidSelectStar()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var env = await SeedEnvironmentAsync(ownerId);
        _interceptor.Reset();

        var response = await _client.GetAsync(
            $"/api/care-tasks?memberOrchardId={env.OrchardId}&pageNumber=2&pageSize=10");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var paginatedQuery = _interceptor.ReadCommands.FirstOrDefault(cmd =>
            cmd.Contains("CareTasks", StringComparison.OrdinalIgnoreCase) &&
            cmd.Contains("OFFSET", StringComparison.OrdinalIgnoreCase));

        Assert.That(paginatedQuery, Is.Not.Null,
            "Production ICareTaskQueries.GetPagedAsync must execute SQL containing OFFSET and FETCH NEXT.");

        Assert.Multiple(() =>
        {
            Assert.That(paginatedQuery, Does.Contain("OFFSET").And.Contain("FETCH NEXT"),
                "Production SQL query must translate to SQL Server OFFSET ... ROWS FETCH NEXT ... ROWS ONLY.");
            Assert.That(paginatedQuery, Does.Not.Contain("SELECT *"),
                "Production SQL query projection must avoid SELECT * and project only required DTO fields.");
        });
    }


    // Slice 2 Offline Integration Test Oracles (W1-W6)

    // W1 - Routine Creation, Ownership, Relations & Full Resource Matrix
}
