using System.Collections.Concurrent;
using System.Data.Common;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using System.Text.RegularExpressions;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.CareTasks.Contracts;
using HQSCare.Application.Features.CropSeasons.Commands.CloseCropSeason;
using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public sealed class MandatoryCareSchedulingIntegrationTests
{
    private const string TaskPath = "/api/care-tasks";
    private const string SeasonPath = "/api/crop-seasons";
    private static readonly int[] ExpectedStageOrders = [1, 2];
    private static readonly string[] ExpectedCareScheduleTables = ["ExpectedCares", "CropSeasonStages", "CropSeasons", "Zones", "CareTasks"];
    private static readonly string[] ExpectedCareTaskReadTables = ["CareTasks", "ExpectedCares", "CropSeasons", "CropSeasonStages"];

    private MandatoryCareFactory _factory = null!;

    [OneTimeSetUp]
    public void SetUpFactory() => _factory = new MandatoryCareFactory();

    [OneTimeTearDown]
    public void TearDownFactory() => _factory.Dispose();

    [Test]
    public async Task ApplyCarePlan_CreatesOnlyActiveMandatoryTasks_AndKeepsTheirIdsOnRetry()
    {
        using var owner = _factory.CreateClient();
        var fixture = await SeedSeasonAsync(owner);
        var response = await ApplyPlanAsync(owner, fixture);
        var stage = response.GetProperty("activeStage");
        var expectedCares = stage.GetProperty("expectedCares").EnumerateArray()
            .ToDictionary(care => care.GetProperty("careActionId").GetGuid());
        var mandatoryTaskIds = new[] { fixture.MandatoryOneTimeId, fixture.MandatoryRecurringId }
            .Select(id => expectedCares[id].GetProperty("pendingCareTaskId").GetGuid()).ToArray();

        Guid[] actionIds = [fixture.MandatoryOneTimeId, fixture.MandatoryRecurringId, fixture.RecommendedId, fixture.AdvisoryId];
        Assert.Multiple(() =>
        {
            Assert.That(expectedCares.Keys, Is.EquivalentTo(actionIds));
            Assert.That(expectedCares[fixture.RecommendedId].GetProperty("pendingCareTaskId").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(expectedCares[fixture.AdvisoryId].GetProperty("pendingCareTaskId").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(mandatoryTaskIds.Distinct().Count(), Is.EqualTo(2));
        });

        var persisted = await ReadTasksAsync(fixture.SeasonId);
        using var readScope = _factory.Services.CreateScope();
        var readDb = readScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var auditedIds = await readDb.ChangeHistories.AsNoTracking()
            .Where(history => mandatoryTaskIds.Contains(history.EntityId)
                && history.EntityType == nameof(CareTask) && history.Action == "Create")
            .Select(history => history.EntityId).ToArrayAsync();

        Assert.Multiple(() =>
        {
            Assert.That(persisted.Select(task => task.Id), Is.EquivalentTo(mandatoryTaskIds));
            Assert.That(auditedIds, Is.EquivalentTo(mandatoryTaskIds));
            Assert.That(persisted.Select(task => task.CropSeasonStageId), Is.All.EqualTo(stage.GetProperty("stageId").GetGuid()));
            Assert.That(persisted.Select(task => task.Status.ToString()), Is.All.EqualTo("PendingScheduling"));
            Assert.That(persisted.Select(task => task.ExpectedCareId), Is.All.Not.Null);
            Assert.That(persisted.Select(task => task.ExpectedCareOccurrenceNumber), Is.All.Not.Null);
        });

        using var retry = await owner.PostAsJsonAsync($"{SeasonPath}/{fixture.SeasonId}/care-plan",
            ApplyRequest(fixture, response.GetProperty("rowVersion").GetString()!));
        var problem = await ReadResponseAsync(retry, HttpStatusCode.Conflict);
        Assert.That(problem.GetProperty("errorCode").GetString(), Is.EqualTo("CropSeason.CarePlanAlreadyApplied"));
        Assert.That((await ReadTasksAsync(fixture.SeasonId)).Select(task => task.Id), Is.EquivalentTo(mandatoryTaskIds));
    }


    [Test]
    public async Task SeasonDetail_ReturnsCurrentPendingLinksWithoutRejoiningTheSeasonGraph()
    {
        using var owner = _factory.CreateClient();
        using var foreign = _factory.CreateClient();
        var fixture = await SeedSeasonAsync(owner);
        await AuthorizeAsync(foreign, Roles.OrchardOwner);
        var applied = await ApplyPlanAsync(owner, fixture);
        var sql = new SeasonDetailSqlObserver();
        using var detailFactory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddSingleton<IInterceptor>(sql)));
        using var reader = detailFactory.CreateClient();
        reader.DefaultRequestHeaders.Authorization = owner.DefaultRequestHeaders.Authorization;

        var path = $"{SeasonPath}/{fixture.SeasonId}";
        var detail = await GetAsync(reader, path);
        var stages = detail.GetProperty("stages").EnumerateArray().ToArray();
        var appliedStage = applied.GetProperty("activeStage");
        var cares = stages[0].GetProperty("expectedCares").EnumerateArray()
            .ToDictionary(item => item.GetProperty("expectedCareId").GetGuid());

        Assert.Multiple(() =>
        {
            Assert.That(detail.GetProperty("memberOrchardId").GetGuid(), Is.EqualTo(fixture.OrchardId));
            Assert.That(detail.GetProperty("rowVersion").GetString(), Is.EqualTo(applied.GetProperty("rowVersion").GetString()));
            Assert.That(stages.Select(stage => stage.GetProperty("stageOrder").GetInt32()), Is.EqualTo(ExpectedStageOrders));
            Assert.That(stages[0].GetProperty("stageId").GetGuid(), Is.EqualTo(appliedStage.GetProperty("stageId").GetGuid()));
            Assert.That(stages[1].GetProperty("expectedCares").GetArrayLength(), Is.Zero);
            Assert.That(cares, Has.Count.EqualTo(appliedStage.GetProperty("expectedCares").GetArrayLength()));
            foreach (var item in appliedStage.GetProperty("expectedCares").EnumerateArray())
            {
                var id = item.GetProperty("expectedCareId").GetGuid();
                Assert.That(JsonElement.DeepEquals(cares[id], item), Is.True, $"Expected care {id} differs from the applied plan.");
            }
        });

        Assert.That(sql.Commands, Has.Count.EqualTo(1), "The detail must read the token and links in one SQL statement.");
        var command = sql.Commands.Single();

        // The edit, cancel and close permissions also check the season for linked records and unfinished tasks.
        var tables = new Dictionary<string, int>
        {
            ["CropSeasons"] = 3,
            ["CropSeasonStages"] = 3,
            ["ExpectedCares"] = 1,
            ["Zones"] = 1,
            ["CareTasks"] = 4
        };
        Assert.Multiple(() =>
        {
            foreach (var (table, count) in tables)
            {
                var references = Regex.Count(command, $@"\b(?:FROM|JOIN)\s+(?:\[[^\]]+\]\.)?\[{table}\]", RegexOptions.IgnoreCase);
                Assert.That(references, Is.EqualTo(count), $"The detail statement must reference {table} {count} time(s).");
            }
        });

        await AssertProblemAsync(await foreign.GetAsync(path), HttpStatusCode.NotFound, "CropSeason.NotFound");
    }

    [Test]
    public async Task CarePlanScheduleAndTaskReads_ReturnPendingLinksWithoutRejoiningTheSeasonGraph()
    {
        using var owner = _factory.CreateClient();
        var fixture = await SeedSeasonAsync(owner);
        var applied = await ApplyPlanAsync(owner, fixture);
        var appliedExpected = applied.GetProperty("activeStage").GetProperty("expectedCares").EnumerateArray()
            .ToDictionary(item => item.GetProperty("expectedCareId").GetGuid());
        var mandatoryOneTimeTaskId = ExpectedFor(applied, fixture.MandatoryOneTimeId).GetProperty("pendingCareTaskId").GetGuid();
        var mandatoryRecurringTaskId = ExpectedFor(applied, fixture.MandatoryRecurringId).GetProperty("pendingCareTaskId").GetGuid();
        var expectedDate = fixture.Today.AddDays(5);

        var sql = new ReadQuerySqlObserver();
        using var readFactory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddSingleton<IInterceptor>(sql)));
        using var reader = readFactory.CreateClient();
        reader.DefaultRequestHeaders.Authorization = owner.DefaultRequestHeaders.Authorization;

        var plan = await GetAsync(reader, $"{SeasonPath}/{fixture.SeasonId}/care-plan");
        var planExpected = plan.GetProperty("expectedCares").EnumerateArray()
            .ToDictionary(item => item.GetProperty("expectedCareId").GetGuid());
        var planCommands = sql.Commands.ToArray();
        sql.Commands.Clear();
        var planExpectedSql = planCommands.Single(command =>
            command.Contains("FROM [ExpectedCares]", StringComparison.Ordinal));

        Assert.Multiple(() =>
        {
            Assert.That(planExpected, Has.Count.EqualTo(appliedExpected.Count));
            foreach (var (expectedId, appliedItem) in appliedExpected)
            {
                var actualPending = planExpected[expectedId].GetProperty("pendingCareTaskId");
                var expectedPending = appliedItem.GetProperty("pendingCareTaskId");
                Assert.That(JsonElement.DeepEquals(actualPending, expectedPending), Is.True,
                    $"Care-plan expected care {expectedId} pending link drifted.");
            }

            Assert.That(CountTableReferences(planExpectedSql, "ExpectedCares"), Is.EqualTo(1));
            Assert.That(CountTableReferences(planExpectedSql, "CareTasks"), Is.EqualTo(1));
            Assert.That(CountTableReferences(planExpectedSql, "CropSeasons"), Is.Zero);
            Assert.That(CountTableReferences(planExpectedSql, "Zones"), Is.Zero);
        });

        var schedule = await GetAsync(reader, $"{SeasonPath}/{fixture.SeasonId}/care-schedule");
        var timeline = schedule.GetProperty("pagedTimeline").GetProperty("items").EnumerateArray()
            .Where(item => item.GetProperty("itemKind").GetString() == "ExpectedCare")
            .ToDictionary(item => item.GetProperty("id").GetGuid());
        var scheduleCommands = sql.Commands.ToArray();
        sql.Commands.Clear();
        var scheduleExpectedSql = scheduleCommands.Single(command =>
            command.Contains("FROM [ExpectedCares]", StringComparison.Ordinal)
            && command.Contains("[SeasonName]", StringComparison.Ordinal));

        Assert.Multiple(() =>
        {
            Assert.That(timeline, Has.Count.EqualTo(appliedExpected.Count));
            foreach (var (expectedId, appliedItem) in appliedExpected)
            {
                var actualPending = timeline[expectedId].GetProperty("pendingCareTaskId");
                var expectedPending = appliedItem.GetProperty("pendingCareTaskId");
                Assert.That(JsonElement.DeepEquals(actualPending, expectedPending), Is.True,
                    $"Care-schedule expected care {expectedId} pending link drifted.");
            }

            foreach (var table in ExpectedCareScheduleTables)
            {
                Assert.That(CountTableReferences(scheduleExpectedSql, table), Is.EqualTo(1),
                    $"The schedule expected-care statement must reference {table} once.");
            }
        });

        var paged = await GetAsync(reader, $"{TaskPath}?memberOrchardId={fixture.OrchardId}&cropSeasonId={fixture.SeasonId}");
        var pagedItems = paged.GetProperty("items").EnumerateArray()
            .ToDictionary(item => item.GetProperty("id").GetGuid());
        var pagedCommands = sql.Commands.ToArray();
        sql.Commands.Clear();
        var pagedSql = pagedCommands.Single(command =>
            command.Contains("FROM [CareTasks]", StringComparison.Ordinal)
            && command.Contains("OFFSET", StringComparison.Ordinal));

        var detail = await GetAsync(reader, $"{TaskPath}/{mandatoryOneTimeTaskId}");
        var detailCommands = sql.Commands.ToArray();
        sql.Commands.Clear();
        var detailSql = detailCommands.Single(command =>
            command.Contains("FROM [CareTasks]", StringComparison.Ordinal)
            && command.Contains("[WorkInstructions]", StringComparison.Ordinal));

        Assert.Multiple(() =>
        {
            Assert.That(pagedItems, Has.Count.EqualTo(2));
            Assert.That(pagedItems[mandatoryOneTimeTaskId].GetProperty("canSchedule").GetBoolean(), Is.True);
            Assert.That(pagedItems[mandatoryRecurringTaskId].GetProperty("canSchedule").GetBoolean(), Is.True);
            Assert.That(pagedItems[mandatoryOneTimeTaskId].GetProperty("expectedDate").GetString(), Is.EqualTo(IsoDate(expectedDate)));
            Assert.That(detail.GetProperty("canSchedule").GetBoolean(), Is.True);
            Assert.That(detail.GetProperty("expectedDate").GetString(), Is.EqualTo(IsoDate(expectedDate)));

            foreach (var table in ExpectedCareTaskReadTables)
            {
                Assert.That(CountTableReferences(pagedSql, table), Is.EqualTo(1),
                    $"The paged care-task statement must reference {table} once.");
                Assert.That(CountTableReferences(detailSql, table), Is.EqualTo(1),
                    $"The detail care-task statement must reference {table} once.");
            }
        });
    }

    private static int CountTableReferences(string command, string table) =>
        Regex.Count(command, $@"\b(?:FROM|JOIN)\s+(?:\[[^\]]+\]\.)?\[{table}\]", RegexOptions.IgnoreCase);

    [TestCase(false, "Sanitation")]
    [TestCase(true, "Irrigation")]
    public async Task Schedule_AfterApprovedReschedule_UsesTheAppliedPlanAndKeepsReceipt(bool recurring, string actionName)
    {
        using var owner = _factory.CreateClient();
        using var cooperative = _factory.CreateClient();
        var fixture = await SeedSeasonAsync(owner);
        await AuthorizeAsync(cooperative, Roles.CooperativeRepresentative);
        var plan = await ApplyPlanAsync(owner, fixture);
        var actionId = recurring ? fixture.MandatoryRecurringId : fixture.MandatoryOneTimeId;
        var expected = ExpectedFor(plan, actionId);
        var expectedId = expected.GetProperty("expectedCareId").GetGuid();
        var id = expected.GetProperty("pendingCareTaskId").GetGuid();
        var taskUrl = $"{TaskPath}/{id}";
        var historyUrl = $"{SeasonPath}/{fixture.SeasonId}/care-plan/adjustments";
        var expectedDate = recurring ? fixture.Today : fixture.Today.AddDays(11);
        using var request = await owner.PostAsJsonAsync(historyUrl, new AdjustCarePlanRequest
        {
            CareActionId = actionId,
            AdjustedRule = "Move the planned visit after heavy rain",
            Reason = "The access road is flooded",
            NewOneTimeDate = recurring ? null : expectedDate,
            NewCycleIntervalDays = recurring ? 15 : null,
            RowVersion = plan.GetProperty("rowVersion").GetString()
        });
        var proposal = await ReadResponseAsync(request, HttpStatusCode.OK);
        Assert.That(proposal.GetProperty("approvalStatus").GetString(), Is.EqualTo("PendingExceptionReview"));
        var before = await GetAsync(owner, taskUrl);
        Assert.That(before.GetProperty("expectedDate").GetString(), Is.EqualTo(expected.GetProperty("expectedDate").GetString()));

        var adjustmentId = proposal.GetProperty("adjustmentId").GetGuid();
        using var decision = await cooperative.PostAsJsonAsync($"/api/variety-lifecycles/exceptions/{adjustmentId}/review",
            new { decision = "Approve", reviewDecisionNote = "Revised schedule accepted", reviewerCredentialRef = "AGRO-19",
                rowVersion = proposal.GetProperty("newRowVersion").GetString() });
        var approval = await ReadResponseAsync(decision, HttpStatusCode.OK);
        Assert.That(approval.GetProperty("approvalStatus").GetString(), Is.EqualTo("ApprovedException"));
        var history = await GetAsync(owner, historyUrl);

        var detail = await GetAsync(owner, taskUrl);
        var token = detail.GetProperty("rowVersion").GetString()!;
        var listUrl = $"{TaskPath}?memberOrchardId={fixture.OrchardId}&cropSeasonId={fixture.SeasonId}";
        var list = await GetAsync(owner, listUrl);
        var summary = list.GetProperty("items").EnumerateArray().Single(row => row.GetProperty("id").GetGuid() == id);
        foreach (var item in new[] { detail, summary })
        {
            Assert.Multiple(() =>
            {
                Assert.That(item.GetProperty("careActionName").GetString(), Is.EqualTo(actionName));
                Assert.That(item.GetProperty("expectedDate").GetString(), Is.EqualTo(IsoDate(expectedDate)));
                Assert.That(item.GetProperty("dueWindowStart").GetString(), Is.EqualTo(IsoDate(expectedDate)));
                Assert.That(item.GetProperty("canSchedule").GetBoolean(), Is.True);
            });
        }

        await AssertPendingReadLinksAsync(owner, fixture, expectedId, id, expectedDate, token);
        var input = ScheduleRequest(fixture, expectedDate, token);
        using var schedule = await owner.PutAsJsonAsync($"{taskUrl}/schedule", input);
        var result = await ReadResponseAsync(schedule, HttpStatusCode.OK);
        Assert.That(result.GetProperty("id").GetGuid(), Is.EqualTo(id));
        await AssertProblemAsync(await owner.PutAsJsonAsync($"{taskUrl}/schedule", input),
            HttpStatusCode.Conflict, "Common.ConcurrencyConflict");

        var scheduled = await GetAsync(owner, taskUrl);
        var updated = await GetAsync(owner, listUrl);
        var scheduledSummary = updated.GetProperty("items").EnumerateArray().Single(row => row.GetProperty("id").GetGuid() == id);
        var after = await GetAsync(owner, historyUrl);
        var overview = await GetAsync(owner, $"{SeasonPath}/{fixture.SeasonId}/care-plan");
        var care = overview.GetProperty("expectedCares").EnumerateArray().Single(row => row.GetProperty("expectedCareId").GetGuid() == expectedId);
        Assert.Multiple(() =>
        {
            Assert.That(scheduled.GetProperty("status").GetString(), Is.EqualTo("Scheduled"));
            Assert.That(scheduled.GetProperty("executionDate").GetString(), Is.EqualTo(IsoDate(expectedDate)));
            Assert.That(scheduled.GetProperty("careActionName").GetString(), Is.EqualTo(actionName));
            Assert.That(scheduledSummary.GetProperty("careActionName").GetString(), Is.EqualTo(actionName));
            Assert.That(scheduled.GetProperty("canSchedule").GetBoolean(), Is.False);
            Assert.That(care.GetProperty("complianceStatus").GetString(), Is.EqualTo("TaskScheduled"));
            Assert.That(care.GetProperty("pendingCareTaskId").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(JsonElement.DeepEquals(history, after), Is.True);
        });
    }

    [Test]
    public async Task Schedule_ApprovedExceptionWithoutAppliedReschedule_RemainsReadOnly()
    {
        using var owner = _factory.CreateClient();
        var fixture = await SeedSeasonAsync(owner);
        var plan = await ApplyPlanAsync(owner, fixture);
        var id = ExpectedFor(plan, fixture.MandatoryOneTimeId).GetProperty("pendingCareTaskId").GetGuid();
        await ApproveMandatoryExceptionAsync(plan.GetProperty("activeStage").GetProperty("stageId").GetGuid(), fixture.MandatoryOneTimeId);
        var detail = await GetAsync(owner, $"{TaskPath}/{id}");
        Assert.That(detail.GetProperty("canSchedule").GetBoolean(), Is.False);
        var input = ScheduleRequest(fixture, fixture.Today.AddDays(5), detail.GetProperty("rowVersion").GetString()!);
        await AssertProblemAsync(await owner.PutAsJsonAsync($"{TaskPath}/{id}/schedule", input),
            HttpStatusCode.Conflict, "CareTask.InvalidStatusTransition");
    }

    [Test]
    public async Task Scheduling_EnforcesOwnershipAndInput_AndKeepsTheSameIdAndNewSqlToken()
    {
        using var owner = _factory.CreateClient();
        using var foreign = _factory.CreateClient();
        using var cooperative = _factory.CreateClient();
        var fixture = await SeedSeasonAsync(owner);
        var otherOrchard = await SeedSeasonAsync(foreign);
        await AuthorizeAsync(cooperative, Roles.CooperativeRepresentative);

        var applied = await ApplyPlanAsync(owner, fixture);
        var expected = ExpectedFor(applied, fixture.MandatoryOneTimeId);
        var taskId = expected.GetProperty("pendingCareTaskId").GetGuid();
        var expectedId = expected.GetProperty("expectedCareId").GetGuid();
        var task = await GetAsync(owner, $"{TaskPath}/{taskId}");
        var token = task.GetProperty("rowVersion").GetString()!;
        var expectedDate = fixture.Today.AddDays(5);
        var executionDate = expectedDate;
        var input = ScheduleRequest(fixture, executionDate, token);

        Assert.Multiple(() =>
        {
            Assert.That(task.GetProperty("status").GetString(), Is.EqualTo("PendingScheduling"));
            Assert.That(task.GetProperty("canSchedule").GetBoolean(), Is.True);
            Assert.That(task.GetProperty("expectedCareId").GetGuid(), Is.EqualTo(expectedId));
            Assert.That(task.GetProperty("expectedCareOccurrenceNumber").GetInt32(), Is.Positive);
            Assert.That(task.GetProperty("expectedDate").GetString(), Is.EqualTo(IsoDate(expectedDate)));
            Assert.That(task.GetProperty("executionDate").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(task.GetProperty("targetScope").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(task.GetProperty("executionMethod").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(task.GetProperty("targetZoneId").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(task.GetProperty("targetRowId").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(task.GetProperty("targetPlantId").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(task.GetProperty("specificPlantIds").GetArrayLength(), Is.Zero);
            Assert.That(task.GetProperty("resources").GetArrayLength(), Is.Zero);
            Assert.That(task.GetProperty("isOverdue").GetBoolean(), Is.False);
            Assert.That(Convert.FromBase64String(token), Has.Length.EqualTo(8));
        });

        await AssertPendingReadLinksAsync(owner, fixture, expectedId, taskId, expectedDate, token);
        await AssertProblemAsync(await cooperative.PutAsJsonAsync($"{TaskPath}/{taskId}/schedule", input), HttpStatusCode.Forbidden);
        await AssertProblemAsync(await foreign.PutAsJsonAsync($"{TaskPath}/{taskId}/schedule", input),
            HttpStatusCode.NotFound, "CareTask.NotFound");
        await AssertProblemAsync(await owner.PutAsJsonAsync($"{TaskPath}/{taskId}/schedule",
            input with { TargetZoneId = otherOrchard.ZoneId }), HttpStatusCode.NotFound, "Zone.NotFound");
        await AssertProblemAsync(await owner.PutAsJsonAsync($"{TaskPath}/{taskId}/schedule", new { rowVersion = token }),
            HttpStatusCode.BadRequest, "Common.ValidationFailed");
        await AssertProblemAsync(await owner.PutAsJsonAsync($"{TaskPath}/{taskId}/schedule",
            input with { ExecutionDate = fixture.Today.AddDays(-1) }), HttpStatusCode.BadRequest, "CareTask.PastExecutionDateNotAllowed");
        await AssertProblemAsync(await owner.PutAsJsonAsync($"{TaskPath}/{taskId}/schedule",
            input with { RowVersion = Convert.ToBase64String(new byte[8]) }), HttpStatusCode.Conflict, "Common.ConcurrencyConflict");

        var unchanged = (await ReadTasksAsync(fixture.SeasonId)).Single(item => item.Id == taskId);
        Assert.That(Convert.ToBase64String(unchanged.RowVersion), Is.EqualTo(token));

        using var scheduledResponse = await owner.PutAsJsonAsync($"{TaskPath}/{taskId}/schedule", input);
        var scheduled = await ReadResponseAsync(scheduledResponse, HttpStatusCode.OK);
        var newToken = scheduled.GetProperty("rowVersion").GetString()!;
        var persisted = (await ReadTasksAsync(fixture.SeasonId)).Single(item => item.Id == taskId);
        Assert.Multiple(() =>
        {
            Assert.That(scheduled.GetProperty("id").GetGuid(), Is.EqualTo(taskId));
            Assert.That(scheduled.GetProperty("status").GetString(), Is.EqualTo("Scheduled"));
            Assert.That(newToken, Is.Not.EqualTo(token));
            Assert.That(newToken, Is.EqualTo(Convert.ToBase64String(persisted.RowVersion)));
            Assert.That(persisted.ExecutionDate, Is.EqualTo(executionDate));
            Assert.That(persisted.TargetZoneId, Is.EqualTo(fixture.ZoneId));
            Assert.That(persisted.ExpectedCareId, Is.EqualTo(expectedId));
        });

        await AssertProblemAsync(await owner.PutAsJsonAsync($"{TaskPath}/{taskId}/schedule", input),
            HttpStatusCode.Conflict, "Common.ConcurrencyConflict");
        await AssertProblemAsync(await owner.PutAsJsonAsync($"{TaskPath}/{taskId}/schedule", input with { RowVersion = newToken }),
            HttpStatusCode.Conflict, "CareTask.InvalidStatusTransition");

        var after = await GetAsync(owner, $"{TaskPath}/{taskId}");
        var overview = await GetAsync(owner, $"{SeasonPath}/{fixture.SeasonId}/care-plan");
        var afterCare = overview.GetProperty("expectedCares").EnumerateArray()
            .Single(item => item.GetProperty("expectedCareId").GetGuid() == expectedId);
        Assert.Multiple(() =>
        {
            Assert.That(after.GetProperty("canSchedule").GetBoolean(), Is.False);
            Assert.That(after.GetProperty("executionDate").GetString(), Is.EqualTo(IsoDate(executionDate)));
            Assert.That(afterCare.GetProperty("expectedDate").GetString(), Is.EqualTo(IsoDate(expectedDate)));
            Assert.That(afterCare.GetProperty("pendingCareTaskId").ValueKind, Is.EqualTo(JsonValueKind.Null));
        });

        var savedSchedule = await GetAsync(owner, $"{SeasonPath}/{fixture.SeasonId}/care-schedule");
        var items = savedSchedule.GetProperty("pagedTimeline").GetProperty("items").EnumerateArray().ToArray();
        var actualItem = items.Single(item => item.GetProperty("id").GetGuid() == taskId);
        Assert.Multiple(() =>
        {
            Assert.That(actualItem.GetProperty("itemKind").GetString(), Is.EqualTo("ActualTask"));
            Assert.That(actualItem.GetProperty("scheduledDate").GetString(), Is.EqualTo(IsoDate(executionDate)));
            Assert.That(items.Select(item => item.GetProperty("id").GetGuid()), Does.Not.Contain(expectedId));
        });

    }

    [Test]
    public async Task SameOccurrence_RejectsManualDuplicate_AndConcurrentArrangementsHaveOneWinner()
    {
        using var owner = _factory.CreateClient();
        using var secondOwnerSession = _factory.CreateClient();
        var fixture = await SeedSeasonAsync(owner, mandatoryOneTimeToleranceDays: 1);
        secondOwnerSession.DefaultRequestHeaders.Authorization = owner.DefaultRequestHeaders.Authorization;
        var applied = await ApplyPlanAsync(owner, fixture);
        var expected = ExpectedFor(applied, fixture.MandatoryOneTimeId);
        var taskId = expected.GetProperty("pendingCareTaskId").GetGuid();
        var expectedId = expected.GetProperty("expectedCareId").GetGuid();
        var stageId = applied.GetProperty("activeStage").GetProperty("stageId").GetGuid();
        var token = (await GetAsync(owner, $"{TaskPath}/{taskId}")).GetProperty("rowVersion").GetString()!;
        var executionDate = fixture.Today.AddDays(5);

        await AssertProblemAsync(await owner.PostAsJsonAsync(TaskPath, RoutineRequest(fixture, stageId, expectedId, executionDate)),
            HttpStatusCode.Conflict, "CareTask.ExpectedCareTaskAlreadyExists");

        var stock = await SeedStockAsync(fixture.OrchardId);
        var scheduleInput = ScheduleRequest(fixture, executionDate, token) with
        {
            PlannedResources = [new PlannedResourceInput { InventoryItemId = stock.Id, PlannedQuantity = 5m }]
        };
        Assert.That(await ReadReservedQuantityAsync(stock.Id), Is.Zero);
        var baselineHistory = await CountTaskUpdatesAsync(taskId);
        var first = owner.PutAsJsonAsync($"{TaskPath}/{taskId}/schedule", scheduleInput);
        var second = secondOwnerSession.PutAsJsonAsync($"{TaskPath}/{taskId}/schedule",
            scheduleInput with { ExecutionDate = executionDate.AddDays(1) });
        var outcomes = await Task.WhenAll(first, second);
        using var firstResponse = outcomes[0];
        using var secondResponse = outcomes[1];
        HttpStatusCode[] expectedStatuses = [HttpStatusCode.OK, HttpStatusCode.Conflict];
        Assert.That(outcomes.Select(response => response.StatusCode), Is.EquivalentTo(expectedStatuses));
        var winner = await ReadResponseAsync(outcomes.Single(response => response.IsSuccessStatusCode), HttpStatusCode.OK);
        var loser = await ReadResponseAsync(outcomes.Single(response => !response.IsSuccessStatusCode), HttpStatusCode.Conflict);
        var saved = (await ReadTasksAsync(fixture.SeasonId)).Single(task => task.ExpectedCareId == expectedId);
        Assert.Multiple(() =>
        {
            Assert.That(loser.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ConcurrencyConflict"));
            Assert.That(saved.Id, Is.EqualTo(taskId));
            Assert.That(saved.ExecutionDate, Is.EqualTo(firstResponse.IsSuccessStatusCode ? executionDate : executionDate.AddDays(1)));
            Assert.That(Convert.ToBase64String(saved.RowVersion), Is.EqualTo(winner.GetProperty("rowVersion").GetString()));
        });
        Assert.That(await CountTaskUpdatesAsync(taskId), Is.EqualTo(baselineHistory + 1));
        Assert.That(await ReadReservedQuantityAsync(stock.Id), Is.EqualTo(5m));

        using var cancelled = await owner.PostAsJsonAsync($"{TaskPath}/{taskId}/cancel",
            new CancelCareTaskRequest { CancellationReason = "Field unavailable", RowVersion = winner.GetProperty("rowVersion").GetString()! });
        Assert.That(cancelled.StatusCode, Is.EqualTo(HttpStatusCode.OK), await cancelled.Content.ReadAsStringAsync());
        Assert.That(await ReadReservedQuantityAsync(stock.Id), Is.Zero);
        using var created = await owner.PostAsJsonAsync(TaskPath, RoutineRequest(fixture, stageId, expectedId, executionDate));
        var manual = await ReadResponseAsync(created, HttpStatusCode.Created);
        Assert.That(manual.GetProperty("id").GetGuid(), Is.Not.EqualTo(taskId));
        Assert.That((await ReadTasksAsync(fixture.SeasonId)).Count(task => task.ExpectedCareId == expectedId), Is.EqualTo(2));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task VerifyingRecurringWork_CreatesNextPendingOnlyForNewFlow_AndUpdatesKpiOnce(bool legacy)
    {
        using var owner = _factory.CreateClient();
        using var cooperative = _factory.CreateClient();
        var fixture = await SeedSeasonAsync(owner, applyLegacy: legacy);
        await AuthorizeAsync(cooperative, Roles.CooperativeRepresentative);

        Guid expectedId;
        Guid taskId;
        if (legacy)
        {
            using var legacyScope = _factory.Services.CreateScope();
            var db = legacyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var stage = await db.CropSeasonStages.Include(item => item.ExpectedCares)
                .SingleAsync(item => item.CropSeasonId == fixture.SeasonId && item.Status == CropSeasonStageStatus.Active);
            expectedId = stage.ExpectedCares.Single(item => item.CareActionId == fixture.MandatoryRecurringId).Id;
            Assert.That(await ReadTasksAsync(fixture.SeasonId), Is.Empty);
            using var created = await owner.PostAsJsonAsync(TaskPath, RoutineRequest(fixture, stage.Id, expectedId, fixture.Today));
            taskId = (await ReadResponseAsync(created, HttpStatusCode.Created)).GetProperty("id").GetGuid();
        }
        else
        {
            var applied = await ApplyPlanAsync(owner, fixture);
            var expected = ExpectedFor(applied, fixture.MandatoryRecurringId);
            expectedId = expected.GetProperty("expectedCareId").GetGuid();
            taskId = expected.GetProperty("pendingCareTaskId").GetGuid();
            var before = await GetAsync(owner, $"{TaskPath}/{taskId}");
            Assert.That(await CountVerifiedKpiAsync(cooperative, fixture), Is.Zero);
            using var schedule = await owner.PutAsJsonAsync($"{TaskPath}/{taskId}/schedule",
                ScheduleRequest(fixture, fixture.Today, before.GetProperty("rowVersion").GetString()!));
            await ReadResponseAsync(schedule, HttpStatusCode.OK);
        }

        var scheduled = await GetAsync(owner, $"{TaskPath}/{taskId}");
        using var start = await owner.PostAsJsonAsync($"{TaskPath}/{taskId}/start", new { rowVersion = scheduled.GetProperty("rowVersion").GetString() });
        await ReadResponseAsync(start, HttpStatusCode.OK);
        var completion = await SeedCompletionAsync(taskId);
        var verifyInput = new VerifyCareTaskRequest(null, fixture.Today, null, completion.Token);
        using var verified = await owner.PostAsJsonAsync($"{TaskPath}/{taskId}/verify", verifyInput);
        await ReadResponseAsync(verified, HttpStatusCode.OK);
        await AssertProblemAsync(await owner.PostAsJsonAsync($"{TaskPath}/{taskId}/verify", verifyInput), HttpStatusCode.Conflict);

        var tasks = (await ReadTasksAsync(fixture.SeasonId)).Where(task => task.ExpectedCareId == expectedId).ToArray();
        using var scope = _factory.Services.CreateScope();
        var readDb = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var expectedCare = await readDb.ExpectedCares.AsNoTracking().SingleAsync(item => item.Id == expectedId);
        var taskHistory = await readDb.Set<VerifiedCareOccurrence>().AsNoTracking().SingleAsync(item => item.ExpectedCareId == expectedId);
        Assert.Multiple(() =>
        {
            Assert.That(tasks.Single(task => task.Id == taskId).Status.ToString(), Is.EqualTo("Verified"));
            Assert.That(expectedCare.OccurrenceNumber, Is.EqualTo(completion.Number + 1));
            Assert.That(expectedCare.ExpectedDate, Is.EqualTo(fixture.Today.AddDays(7)));
            Assert.That(taskHistory.OccurrenceNumber, Is.EqualTo(completion.Number));
            Assert.That(tasks.Length, Is.EqualTo(legacy ? 1 : 2));
        });

        if (!legacy)
        {
            var next = tasks.Single(task => task.Id != taskId);
            Assert.Multiple(() =>
            {
                Assert.That(next.Status.ToString(), Is.EqualTo("PendingScheduling"));
                Assert.That(next.ExpectedCareOccurrenceNumber, Is.EqualTo(completion.Number + 1));
                Assert.That(next.ExecutionDate, Is.Null);
                Assert.That(next.TargetScope, Is.Null);
                Assert.That(next.ExecutionMethod, Is.Null);
            });
            var timeline = await GetAsync(owner, $"{SeasonPath}/{fixture.SeasonId}/care-schedule");
            var items = timeline.GetProperty("pagedTimeline").GetProperty("items").EnumerateArray().ToArray();
            var future = items.Single(item => item.GetProperty("id").GetGuid() == expectedId);
            var verifiedWork = items.Single(item => item.GetProperty("id").GetGuid() == taskId);
            Assert.Multiple(() =>
            {
                Assert.That(future.GetProperty("pendingCareTaskId").GetGuid(), Is.EqualTo(next.Id));
                Assert.That(future.GetProperty("scheduledDate").GetString(), Is.EqualTo(IsoDate(fixture.Today.AddDays(7))));
                Assert.That(verifiedWork.GetProperty("status").GetString(), Is.EqualTo("Verified"));
                Assert.That(verifiedWork.GetProperty("scheduledDate").GetString(), Is.EqualTo(IsoDate(fixture.Today)));
            });
        }

        Assert.That(await CountVerifiedKpiAsync(cooperative, fixture), Is.EqualTo(1));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task VerifyingManualReplacement_ShowsNextPendingAndVerifiedHistoryInBothCalendars(bool orchardCalendar)
    {
        using var owner = _factory.CreateClient();
        var fixture = await SeedSeasonAsync(owner, mandatoryRecurringToleranceDays: 10);
        var applied = await ApplyPlanAsync(owner, fixture);
        var expected = ExpectedFor(applied, fixture.MandatoryRecurringId);
        var expectedId = expected.GetProperty("expectedCareId").GetGuid();
        var generatedId = expected.GetProperty("pendingCareTaskId").GetGuid();
        var stageId = applied.GetProperty("activeStage").GetProperty("stageId").GetGuid();
        var originalDate = fixture.Today.AddDays(5);
        var replacementDate = fixture.Today.AddDays(10);
        var nextDate = fixture.Today.AddDays(7);
        await _factory.Services.OpenDueWindowAsync(expectedId, fixture.Today, replacementDate);

        var generated = await GetAsync(owner, $"{TaskPath}/{generatedId}");
        using var arranged = await owner.PutAsJsonAsync($"{TaskPath}/{generatedId}/schedule",
            ScheduleRequest(fixture, originalDate, generated.GetProperty("rowVersion").GetString()!));
        var arrangement = await ReadResponseAsync(arranged, HttpStatusCode.OK);
        using var cancelled = await owner.PostAsJsonAsync($"{TaskPath}/{generatedId}/cancel", new CancelCareTaskRequest
        {
            CancellationReason = "Field unavailable",
            RowVersion = arrangement.GetProperty("rowVersion").GetString()!
        });
        await ReadResponseAsync(cancelled, HttpStatusCode.OK);

        using var created = await owner.PostAsJsonAsync(TaskPath, RoutineRequest(fixture, stageId, expectedId, replacementDate));
        var replacementId = (await ReadResponseAsync(created, HttpStatusCode.Created)).GetProperty("id").GetGuid();
        var replacement = await GetAsync(owner, $"{TaskPath}/{replacementId}");
        using var start = await owner.PostAsJsonAsync($"{TaskPath}/{replacementId}/start",
            new { rowVersion = replacement.GetProperty("rowVersion").GetString() });
        await ReadResponseAsync(start, HttpStatusCode.OK);
        var completion = await SeedCompletionAsync(replacementId);
        using var verified = await owner.PostAsJsonAsync($"{TaskPath}/{replacementId}/verify",
            new VerifyCareTaskRequest(null, fixture.Today, null, completion.Token));
        await ReadResponseAsync(verified, HttpStatusCode.OK);

        var tasks = (await ReadTasksAsync(fixture.SeasonId)).Where(task => task.ExpectedCareId == expectedId).ToArray();
        var next = tasks.Single(task => task.Status == CareTaskStatus.PendingScheduling);
        Assert.Multiple(() =>
        {
            Assert.That(replacementId, Is.Not.EqualTo(generatedId));
            Assert.That(next.Id, Is.Not.EqualTo(generatedId).And.Not.EqualTo(replacementId));
            Assert.That(tasks.Select(task => (task.Id, task.Status, task.ExpectedCareOccurrenceNumber, task.IsPlanGenerated)),
                Is.EquivalentTo(new (Guid, CareTaskStatus, int?, bool)[]
                {
                    (generatedId, CareTaskStatus.Cancelled, 1, true),
                    (replacementId, CareTaskStatus.Verified, 1, false),
                    (next.Id, CareTaskStatus.PendingScheduling, 2, true)
                }));
            Assert.That(next.ExecutionDate, Is.Null);
        });

        var calendarPath = orchardCalendar
            ? $"/api/orchards/{fixture.OrchardId}/care-schedule"
            : $"{SeasonPath}/{fixture.SeasonId}/care-schedule";
        var filters = $"zoneId={fixture.ZoneId}&stageId={stageId}&careType=Recurring";
        var pageQuery = $"{calendarPath}?{filters}&fromDate={IsoDate(nextDate)}&toDate={IsoDate(replacementDate)}" +
            "&status=Planned,Verified&operationalState=Normal&pageSize=1";
        var firstResponse = await GetAsync(owner, $"{pageQuery}&pageNumber=1");
        var secondResponse = await GetAsync(owner, $"{pageQuery}&pageNumber=2");
        var originalDay = IsoDate(originalDate);
        var cancelledResponse = await GetAsync(owner,
            $"{calendarPath}?{filters}&fromDate={originalDay}&toDate={originalDay}&status=Cancelled");

        var firstPage = firstResponse.GetProperty("pagedTimeline");
        var secondPage = secondResponse.GetProperty("pagedTimeline");
        var firstItems = firstPage.GetProperty("items");
        var secondItems = secondPage.GetProperty("items");
        var cancelledItems = cancelledResponse.GetProperty("pagedTimeline").GetProperty("items");
        var summary = firstResponse.GetProperty("summaryMetrics");
        Assert.Multiple(() =>
        {
            Assert.That(firstPage.GetProperty("metadata").GetProperty("totalCount").GetInt32(), Is.EqualTo(2));
            Assert.That(secondPage.GetProperty("metadata").GetProperty("totalPages").GetInt32(), Is.EqualTo(2));
            Assert.That(summary.GetProperty("plannedCount").GetInt32(), Is.EqualTo(1));
            Assert.That(summary.GetProperty("completedVerifiedCount").GetInt32(), Is.EqualTo(1));
            Assert.That(firstItems.EnumerateArray().Select(item => item.GetProperty("id").GetGuid()),
                Is.EqualTo(new[] { expectedId }), "The next planned occurrence must occupy the first page.");
            Assert.That(secondItems.EnumerateArray().Select(item => item.GetProperty("id").GetGuid()),
                Is.EqualTo(new[] { replacementId }), "The verified replacement must retain its own calendar date.");
            Assert.That(cancelledItems.EnumerateArray().Select(item => item.GetProperty("id").GetGuid()),
                Is.EqualTo(new[] { generatedId }), "The cancelled task must remain on its own date.");
        });

        var planned = firstItems[0];
        var verifiedWork = secondItems[0];
        Assert.Multiple(() =>
        {
            Assert.That(planned.GetProperty("itemKind").GetString(), Is.EqualTo("ExpectedCare"));
            Assert.That(planned.GetProperty("status").GetString(), Is.EqualTo("Planned"));
            Assert.That(planned.GetProperty("pendingCareTaskId").GetGuid(), Is.EqualTo(next.Id));
            Assert.That(planned.GetProperty("scheduledDate").GetString(), Is.EqualTo(IsoDate(nextDate)));
            Assert.That(verifiedWork.GetProperty("itemKind").GetString(), Is.EqualTo("ActualTask"));
            Assert.That(verifiedWork.GetProperty("status").GetString(), Is.EqualTo("Verified"));
            Assert.That(verifiedWork.GetProperty("expectedCareId").GetGuid(), Is.EqualTo(expectedId));
            Assert.That(verifiedWork.GetProperty("scheduledDate").GetString(), Is.EqualTo(IsoDate(replacementDate)));
        });
    }

    [Test]
    public async Task ReviewStage_KeepCreatesNothing_AndTransitionUsesObligationGateAndCreatesNextStageTasks()
    {
        using var owner = _factory.CreateClient();
        var fixture = await SeedSeasonAsync(owner);
        var applied = await ApplyPlanAsync(owner, fixture);
        var stageId = applied.GetProperty("activeStage").GetProperty("stageId").GetGuid();
        var url = $"{SeasonPath}/{fixture.SeasonId}/stages/{stageId}/reviews";
        var transition = new ReviewStageRequest
        {
            ReviewDate = fixture.Today,
            FieldObservations = "Trees are healthy.",
            Decision = "Transition",
            Reason = "Seasonal phase complete",
            RowVersion = applied.GetProperty("rowVersion").GetString()
        };

        using var keep = await owner.PostAsJsonAsync(url, transition with
        {
            Decision = "Keep",
            NextReviewDate = fixture.Today.AddDays(3)
        });
        var kept = await ReadResponseAsync(keep, HttpStatusCode.OK);
        var original = await ReadTasksAsync(fixture.SeasonId);
        transition = transition with { RowVersion = kept.GetProperty("rowVersion").GetString() };
        await AssertProblemAsync(await owner.PostAsJsonAsync(url, transition), HttpStatusCode.Conflict,
            "CropSeason.UnresolvedMandatoryObligations");
        var blocked = await ReadTasksAsync(fixture.SeasonId);
        Assert.That(blocked.Select(task => task.Id), Is.EquivalentTo(original.Select(task => task.Id)));

        await ApproveMandatoryExceptionAsync(stageId, fixture.MandatoryRecurringId);
        using var changed = await owner.PostAsJsonAsync(url, transition);
        var result = await ReadResponseAsync(changed, HttpStatusCode.OK);
        var next = result.GetProperty("nextActivatedStage");
        var nextIds = next.GetProperty("pendingCareTaskIds").EnumerateArray().Select(id => id.GetGuid()).ToArray();
        var saved = await ReadTasksAsync(fixture.SeasonId);
        var firstOneTimeId = ExpectedFor(applied, fixture.MandatoryOneTimeId).GetProperty("pendingCareTaskId").GetGuid();
        var archived = await GetAsync(owner, $"{TaskPath}/{firstOneTimeId}");

        Assert.Multiple(() =>
        {
            Assert.That(original, Has.Length.EqualTo(2));
            Assert.That(nextIds, Has.Length.EqualTo(1));
            Assert.That(saved.Where(task => task.CropSeasonStageId == next.GetProperty("stageId").GetGuid()).Select(task => task.Id),
                Is.EqualTo(nextIds));
            Assert.That(archived.GetProperty("status").GetString(), Is.EqualTo("PendingScheduling"));
            Assert.That(archived.GetProperty("canSchedule").GetBoolean(), Is.False);
        });
        await AssertProblemAsync(await owner.PutAsJsonAsync($"{TaskPath}/{firstOneTimeId}/schedule",
            ScheduleRequest(fixture, fixture.Today.AddDays(5), archived.GetProperty("rowVersion").GetString()!)),
            HttpStatusCode.Conflict, "CareTask.InvalidStatusTransition");
    }


    [Test]
    public async Task Scheduling_WhenChangedDateNeedsPhiEvidence_LeavesPendingTaskAndPlanUnchanged()
    {
        using var owner = _factory.CreateClient();
        var fixture = await SeedSeasonAsync(owner, usesPhi: true);
        var applied = await ApplyPlanAsync(owner, fixture);
        var expected = ExpectedFor(applied, fixture.MandatoryOneTimeId);
        var taskId = expected.GetProperty("pendingCareTaskId").GetGuid();
        var initial = await GetAsync(owner, $"{TaskPath}/{taskId}");
        var token = initial.GetProperty("rowVersion").GetString()!;
        var auditCount = await CountTaskUpdatesAsync(taskId);
        var planned = fixture.Today.AddDays(5);

        await AssertProblemAsync(await owner.PutAsJsonAsync($"{TaskPath}/{taskId}/schedule",
            ScheduleRequest(fixture, planned.AddDays(1), token)), HttpStatusCode.Conflict,
            "CarePlanAdjustment.PhiEvidenceInsufficient");

        var after = await GetAsync(owner, $"{TaskPath}/{taskId}");
        Assert.Multiple(() =>
        {
            Assert.That(after.GetProperty("status").GetString(), Is.EqualTo("PendingScheduling"));
            Assert.That(after.GetProperty("executionDate").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(after.GetProperty("expectedDate").GetString(), Is.EqualTo(IsoDate(planned)));
            Assert.That(after.GetProperty("rowVersion").GetString(), Is.EqualTo(token));
        });
        Assert.That(await CountTaskUpdatesAsync(taskId), Is.EqualTo(auditCount));

        using var allowed = await owner.PutAsJsonAsync($"{TaskPath}/{taskId}/schedule", ScheduleRequest(fixture, planned, token));
        await ReadResponseAsync(allowed, HttpStatusCode.OK);
    }


    [TestCase(false, false)]
    [TestCase(false, true)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public async Task ScheduleAndCloseOrTransition_SerializeThroughRealStageLock(bool close, bool scheduleFirst)
    {
        using var owner = _factory.CreateClient();
        var fixture = await SeedSeasonAsync(owner);
        var applied = await ApplyPlanAsync(owner, fixture);
        var stageId = applied.GetProperty("activeStage").GetProperty("stageId").GetGuid();
        var pendingId = ExpectedFor(applied, fixture.MandatoryOneTimeId).GetProperty("pendingCareTaskId").GetGuid();
        var task = await GetAsync(owner, $"{TaskPath}/{pendingId}");
        var taskToken = task.GetProperty("rowVersion").GetString()!;
        var seasonToken = applied.GetProperty("rowVersion").GetString()!;
        await ApproveMandatoryExceptionAsync(stageId, fixture.MandatoryRecurringId);

        var gate = new StageSqlGate(stageId);
        using var raceFactory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddSingleton<IInterceptor>(gate)));
        using var writer = raceFactory.CreateClient();
        using var reviewer = raceFactory.CreateClient();
        writer.DefaultRequestHeaders.Authorization = owner.DefaultRequestHeaders.Authorization;
        reviewer.DefaultRequestHeaders.Authorization = owner.DefaultRequestHeaders.Authorization;

        async Task<string> ScheduleAsync()
        {
            using var response = await writer.PutAsJsonAsync($"{TaskPath}/{pendingId}/schedule",
                ScheduleRequest(fixture, fixture.Today.AddDays(5), taskToken));
            return await ReadDecisionAsync(response);
        }

        async Task<string> ChangeStageOrSeasonAsync()
        {
            if (close)
            {
                var result = await CloseSeasonAsync(raceFactory.Services, fixture, seasonToken);
                return result.IsSuccess ? "OK" : result.Error.Code;
            }

            using var response = await reviewer.PostAsJsonAsync($"{SeasonPath}/{fixture.SeasonId}/stages/{stageId}/reviews",
                TransitionRequest(fixture.Today, seasonToken));
            return await ReadDecisionAsync(response);
        }

        var leader = scheduleFirst ? ScheduleAsync() : ChangeStageOrSeasonAsync();
        Task<string>? follower = null;
        try
        {
            await gate.FirstLock.WaitAsync(TimeSpan.FromSeconds(15));
            follower = scheduleFirst ? ChangeStageOrSeasonAsync() : ScheduleAsync();
            await gate.SecondAttempt.WaitAsync(TimeSpan.FromSeconds(15));
        }
        finally
        {
            gate.AllowCommit();
            await leader;
            if (follower is not null)
            {
                await follower;
            }
        }

        var outcomes = await Task.WhenAll(leader, follower!);
        var after = await GetAsync(owner, $"{SeasonPath}/{fixture.SeasonId}");
        var retained = (await ReadTasksAsync(fixture.SeasonId)).Single(item => item.Id == pendingId);
        var originalStage = after.GetProperty("stages").EnumerateArray()
            .Single(stage => stage.GetProperty("stageId").GetGuid() == stageId);
        var oneTimeCare = originalStage.GetProperty("expectedCares").EnumerateArray()
            .Single(care => care.GetProperty("careActionId").GetGuid() == fixture.MandatoryOneTimeId);
        Assert.Multiple(() =>
        {
            Assert.That(outcomes[0], Is.EqualTo("OK"));
            Assert.That(outcomes[1], Is.EqualTo(scheduleFirst
                ? "CropSeason.UnfinishedTasksRemain"
                : "CareTask.InvalidStatusTransition"));
            Assert.That(retained.Status.ToString(), Is.EqualTo(scheduleFirst ? "Scheduled" : "PendingScheduling"));
            Assert.That(originalStage.GetProperty("status").GetString(), Is.EqualTo(scheduleFirst ? "Active" : "Closed"));
            Assert.That(oneTimeCare.GetProperty("pendingCareTaskId").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(after.GetProperty("status").GetString(), Is.EqualTo(close && !scheduleFirst ? "Closed" : "Active"));
        });
    }

    [Test]
    public async Task Close_WithoutAppliedPlan_ClosesSeasonAndPersistsSnapshotAndAudit()
    {
        using var owner = _factory.CreateClient();
        var fixture = await SeedSeasonAsync(owner);

        var result = await CloseSeasonAsync(_factory.Services, fixture, fixture.RowVersion);

        Assert.That(result.IsSuccess, Is.True);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var season = await db.CropSeasons.SingleAsync(item => item.Id == fixture.SeasonId);
        var hasStage = await db.CropSeasonStages.AnyAsync(item => item.CropSeasonId == season.Id);
        var snapshot = await db.OrchardLayoutVersions.SingleAsync(item => item.Id == result.Value);
        var audit = await db.ChangeHistories.SingleAsync(item => item.EntityType == "CropSeason"
            && item.EntityId == season.Id && item.ChangedFields == "Status,EndDate");
        Assert.Multiple(() =>
        {
            Assert.That(season.Status, Is.EqualTo(CropSeasonStatus.Closed));
            Assert.That(season.EndDate, Is.EqualTo(fixture.Today));
            Assert.That(season.RowVersion, Is.Not.EqualTo(Convert.FromBase64String(fixture.RowVersion)));
            Assert.That(hasStage, Is.False);
            Assert.That(snapshot.SourceType, Is.EqualTo(OrchardLayoutVersion.SourceTypeCropSeasonClosed));
            Assert.That(snapshot.CropSeasonId, Is.EqualTo(season.Id));
            Assert.That(snapshot.CapturedByUserId, Is.EqualTo(fixture.OwnerId));
            Assert.That(audit.NewValues, Does.Contain(snapshot.Id.ToString()));
        });
    }

    [Test]
    public async Task Close_WithUnresolvedMandatoryCareInClosedStage_LeavesSeasonAndLayoutUnchanged()
    {
        using var owner = _factory.CreateClient();
        var fixture = await SeedSeasonAsync(owner);
        var applied = await ApplyPlanAsync(owner, fixture);
        var previousStageId = applied.GetProperty("activeStage").GetProperty("stageId").GetGuid();
        await ApproveMandatoryExceptionAsync(previousStageId, fixture.MandatoryRecurringId);
        using var response = await owner.PostAsJsonAsync($"{SeasonPath}/{fixture.SeasonId}/stages/{previousStageId}/reviews",
            TransitionRequest(fixture.Today, applied.GetProperty("rowVersion").GetString()!));
        var transition = await ReadResponseAsync(response, HttpStatusCode.OK);
        var activeStageId = transition.GetProperty("nextActivatedStage").GetProperty("stageId").GetGuid();
        await ApproveMandatoryExceptionAsync(activeStageId, fixture.NextMandatoryId);

        using (var setupScope = _factory.Services.CreateScope())
        {
            var setupDb = setupScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var historicalCare = await setupDb.ExpectedCares.SingleAsync(item => item.CropSeasonStageId == previousStageId
                && item.CareActionId == fixture.MandatoryRecurringId);
            historicalCare.MarkExceptionPending();
            await setupDb.SaveChangesAsync();
        }

        var details = await GetAsync(owner, $"{SeasonPath}/{fixture.SeasonId}");
        var rowVersion = details.GetProperty("rowVersion").GetString()!;
        var result = await CloseSeasonAsync(_factory.Services, fixture, rowVersion);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var season = await db.CropSeasons.SingleAsync(item => item.Id == fixture.SeasonId);
        var activeStage = await db.CropSeasonStages.SingleAsync(item => item.Id == activeStageId);
        var hasSnapshot = await db.OrchardLayoutVersions.AnyAsync(item => item.CropSeasonId == season.Id);
        var hasCloseAudit = await db.ChangeHistories.AnyAsync(item => item.EntityType == "CropSeason"
            && item.EntityId == season.Id && item.ChangedFields == "Status,EndDate");
        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Code, Is.EqualTo("CropSeason.UnresolvedMandatoryObligations"));
            Assert.That(season.Status, Is.EqualTo(CropSeasonStatus.Active));
            Assert.That(season.RowVersion, Is.EqualTo(Convert.FromBase64String(rowVersion)));
            Assert.That(activeStage.Status, Is.EqualTo(CropSeasonStageStatus.Active));
            Assert.That(hasSnapshot, Is.False);
            Assert.That(hasCloseAudit, Is.False);
        });
    }

    [Test]
    public async Task Verify_WhenNextOccurrenceInsertFails_RollsBackVerificationHistoryAndLaterRetries()
    {
        using var owner = _factory.CreateClient();
        var fixture = await SeedSeasonAsync(owner);
        var applied = await ApplyPlanAsync(owner, fixture);
        var expected = ExpectedFor(applied, fixture.MandatoryRecurringId);
        var taskId = expected.GetProperty("pendingCareTaskId").GetGuid();
        var expectedId = expected.GetProperty("expectedCareId").GetGuid();
        var pending = await GetAsync(owner, $"{TaskPath}/{taskId}");
        using var schedule = await owner.PutAsJsonAsync($"{TaskPath}/{taskId}/schedule",
            ScheduleRequest(fixture, fixture.Today, pending.GetProperty("rowVersion").GetString()!));
        var scheduled = await ReadResponseAsync(schedule, HttpStatusCode.OK);
        using var start = await owner.PostAsJsonAsync($"{TaskPath}/{taskId}/start", new { rowVersion = scheduled.GetProperty("rowVersion").GetString() });
        await ReadResponseAsync(start, HttpStatusCode.OK);
        var complete = await SeedCompletionAsync(taskId);
        var verify = new VerifyCareTaskRequest(null, fixture.Today, null, complete.Token);
        var beforeAudit = await CountTaskUpdatesAsync(taskId);

        var fault = new PendingInsertFault(expectedId, taskId);
        using var faultFactory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddSingleton<IInterceptor>(fault)));
        using var faultClient = faultFactory.CreateClient();
        faultClient.DefaultRequestHeaders.Authorization = owner.DefaultRequestHeaders.Authorization;
        using var denied = await faultClient.PostAsJsonAsync($"{TaskPath}/{taskId}/verify", verify);
        Assert.That(denied.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError), await denied.Content.ReadAsStringAsync());
        Assert.That(fault.Injected, Is.True);

        var unchanged = (await ReadTasksAsync(fixture.SeasonId)).Single(item => item.ExpectedCareId == expectedId);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var oldOccurrence = await db.ExpectedCares.AsNoTracking().SingleAsync(item => item.Id == expectedId);
        var historyExists = await db.Set<VerifiedCareOccurrence>().AnyAsync(item => item.ExpectedCareId == expectedId);
        Assert.Multiple(() =>
        {
            Assert.That(unchanged.Id, Is.EqualTo(taskId));
            Assert.That(unchanged.Status.ToString(), Is.EqualTo("Completed"));
            Assert.That(Convert.ToBase64String(unchanged.RowVersion), Is.EqualTo(complete.Token));
            Assert.That(oldOccurrence.OccurrenceNumber, Is.EqualTo(complete.Number));
            Assert.That(historyExists, Is.False);
        });
        Assert.That(await CountTaskUpdatesAsync(taskId), Is.EqualTo(beforeAudit));

        using var retry = await owner.PostAsJsonAsync($"{TaskPath}/{taskId}/verify", verify);
        await ReadResponseAsync(retry, HttpStatusCode.OK);
        Assert.That((await ReadTasksAsync(fixture.SeasonId)).Count(item => item.ExpectedCareId == expectedId), Is.EqualTo(2));
    }


    private sealed class MandatoryCareFactory : CustomWebApplicationFactory
    {
        protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureServices(services => RequestFailureDiagnostics.Register(services, context =>
                context.Request.Path.StartsWithSegments(SeasonPath)
                || context.Request.Path.StartsWithSegments(TaskPath)));
        }
    }

    private async Task<SeasonFixture> SeedSeasonAsync(
        HttpClient owner,
        bool applyLegacy = false,
        bool usesPhi = false,
        int mandatoryOneTimeToleranceDays = 0,
        int mandatoryRecurringToleranceDays = 0)
    {
        var (token, _, _, _, ownerId) = await owner.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var planted = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerId);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var approvedAt = TimeProvider.System.GetUtcNow();
        var today = approvedAt.ToVietnamDate();
        Result<VarietyLifecycle> publication;
        if (applyLegacy)
        {
            publication = VarietyLifecycle.Create(planted.OrchardId, planted.VarietyId, today.AddDays(-30), 1);
        }
        else
        {
            using var cooperative = _factory.CreateClient();
            var (_, _, _, _, approverId) = await cooperative.CreateAndLoginUserAsync(
                _factory, Roles.CooperativeRepresentative);
            publication = VarietyLifecycle.CreatePublished(planted.VarietyId, "VG-SCHEDULING", "Mandatory care protocol",
                today.AddDays(-30), today, approverId, "Cooperative Representative", "Agronomist", "VG-CERT-001", approvedAt);
        }

        Assert.That(publication.IsSuccess, Is.True, () => publication.Error.Code);
        var lifecycle = publication.Value;
        if (!applyLegacy)
        {
            db.ProtocolAdoptions.Add(ProtocolAdoption.Create(lifecycle.Id, planted.OrchardId, approvedAt));
        }
        var lifecycleStage = lifecycle.AddLifecycleStage(1, "Productive").Value;
        var active = lifecycleStage.AddSeasonalStage(1, "Rainy season").Value;
        var next = lifecycleStage.AddSeasonalStage(2, "Dry season").Value;
        var oneTime = active.AddCareAction("Sanitation", CareActionRecurrence.OneTime, null, "Start",
            enforcementLevel: CareEnforcementLevel.Mandatory, allowedToleranceDays: usesPhi ? 1 : mandatoryOneTimeToleranceDays,
            preHarvestCutoffDays: usesPhi ? 7 : null).Value;
        var recurring = active.AddCareAction("Irrigation", CareActionRecurrence.Recurring, 7, null,
            enforcementLevel: CareEnforcementLevel.Mandatory, allowedToleranceDays: mandatoryRecurringToleranceDays).Value;
        var recommended = active.AddCareAction("Mulching", CareActionRecurrence.OneTime, null, "Start",
            enforcementLevel: CareEnforcementLevel.Recommended).Value;
        var advisory = active.AddCareAction("Scouting", CareActionRecurrence.Recurring, 7, null,
            enforcementLevel: CareEnforcementLevel.Advisory).Value;
        var nextMandatory = next.AddCareAction("Pruning", CareActionRecurrence.Recurring, 7, null,
            enforcementLevel: CareEnforcementLevel.Mandatory).Value;
        db.VarietyLifecycles.Add(lifecycle);
        var zone = await db.Zones.SingleAsync(item => item.Id == planted.ZoneId);
        var season = CropSeason.Create(zone.Id, planted.VarietyId, lifecycleStage.Id, lifecycle.Id, active.Id,
            "Mandatory care fixture", today, today.AddDays(45), lifecycle, zone).Value;
        if (applyLegacy)
        {
            Assert.That(season.ApplyCarePlan(lifecycle, today,
                new Dictionary<Guid, DateOnly> { [oneTime.Id] = today.AddDays(5), [recommended.Id] = today.AddDays(5) }).IsSuccess, Is.True);
        }

        db.CropSeasons.Add(season);
        await db.SaveChangesAsync();

        return new SeasonFixture(season.Id, ownerId, planted.OrchardId, planted.ZoneId, oneTime.Id, recurring.Id, recommended.Id,
            advisory.Id, nextMandatory.Id, today, Convert.ToBase64String(season.RowVersion));
    }

    private static ApplySeasonalCarePlanRequest ApplyRequest(SeasonFixture fixture, string rowVersion) => new()
    {
        RowVersion = rowVersion,
        OneTimeDates = new Dictionary<Guid, DateOnly>
        {
            [fixture.MandatoryOneTimeId] = fixture.Today.AddDays(5),
            [fixture.RecommendedId] = fixture.Today.AddDays(5)
        }
    };

    private async Task<JsonElement> ApplyPlanAsync(HttpClient owner, SeasonFixture fixture)
    {
        using var response = await owner.PostAsJsonAsync($"{SeasonPath}/{fixture.SeasonId}/care-plan",
            ApplyRequest(fixture, fixture.RowVersion));
        return await ReadResponseAsync(response, HttpStatusCode.OK);
    }

    private async Task<CareTask[]> ReadTasksAsync(Guid seasonId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await db.CareTasks.AsNoTracking().Where(task => task.CropSeasonId == seasonId).ToArrayAsync();
    }

    private async Task<JsonElement> ReadResponseAsync(HttpResponseMessage response, HttpStatusCode status)
    {
        var body = await response.Content.ReadAsStringAsync();
        var diagnostics = response.StatusCode == HttpStatusCode.InternalServerError && status != HttpStatusCode.InternalServerError
            ? await _factory.Services.GetRequiredService<RequestFailureDiagnostics>().DescribeResponseAsync(response)
            : null;
        Assert.That(response.StatusCode, Is.EqualTo(status), body + Environment.NewLine + diagnostics);
        using var document = JsonDocument.Parse(body);
        return document.RootElement.Clone();
    }


    private async Task AuthorizeAsync(HttpClient client, string role)
    {
        var (token, _, _, _, _) = await client.CreateAndLoginUserAsync(_factory, role);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    private static JsonElement ExpectedFor(JsonElement application, Guid actionId) =>
        application.GetProperty("activeStage").GetProperty("expectedCares").EnumerateArray()
            .Single(item => item.GetProperty("careActionId").GetGuid() == actionId);

    private static ScheduleInput ScheduleRequest(SeasonFixture fixture, DateOnly executionDate, string token) =>
        new(token, executionDate, "Zone", fixture.ZoneId, "Personal", []);

    private static object RoutineRequest(SeasonFixture fixture, Guid stageId, Guid expectedId, DateOnly executionDate) => new
    {
        cropSeasonId = fixture.SeasonId,
        cropSeasonStageId = stageId,
        expectedCareId = expectedId,
        executionDate,
        targetScope = "Zone",
        targetZoneId = fixture.ZoneId,
        executionMethod = "Personal"
    };

    private async Task<JsonElement> GetAsync(HttpClient caller, string path)
    {
        using var response = await caller.GetAsync(path);
        return await ReadResponseAsync(response, HttpStatusCode.OK);
    }

    private async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string? errorCode = null)
    {
        using (response)
        {
            var problem = await ReadResponseAsync(response, status);
            if (errorCode is not null)
            {
                Assert.That(problem.GetProperty("errorCode").GetString(), Is.EqualTo(errorCode));
            }
        }
    }

    private async Task AssertPendingReadLinksAsync(
        HttpClient owner, SeasonFixture fixture, Guid expectedId, Guid taskId, DateOnly expectedDate, string token)
    {
        var pendingUrl = $"{TaskPath}?memberOrchardId={fixture.OrchardId}&cropSeasonId={fixture.SeasonId}&status=PendingScheduling";
        var pending = await GetAsync(owner, pendingUrl);
        var row = pending.GetProperty("items").EnumerateArray().Single(item => item.GetProperty("id").GetGuid() == taskId);
        var dateFiltered = await GetAsync(owner, $"{pendingUrl}&fromDate={IsoDate(fixture.Today)}");
        var executed = await GetAsync(owner, $"/api/orchards/{fixture.OrchardId}/care-tasks/executed");
        var season = await GetAsync(owner, $"{SeasonPath}/{fixture.SeasonId}");
        var plan = await GetAsync(owner, $"{SeasonPath}/{fixture.SeasonId}/care-plan");
        var seasonCare = season.GetProperty("stages").EnumerateArray()
            .SelectMany(stage => stage.GetProperty("expectedCares").EnumerateArray())
            .Single(item => item.GetProperty("expectedCareId").GetGuid() == expectedId);
        var planCare = plan.GetProperty("expectedCares").EnumerateArray()
            .Single(item => item.GetProperty("expectedCareId").GetGuid() == expectedId);
        Assert.Multiple(() =>
        {
            Assert.That(row.GetProperty("targetDescription").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(row.GetProperty("executionDate").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(row.GetProperty("rowVersion").GetString(), Is.EqualTo(token));
            Assert.That(row.GetProperty("canSchedule").GetBoolean(), Is.True);
            Assert.That(dateFiltered.GetProperty("items").GetArrayLength(), Is.Zero);
            Assert.That(executed.GetProperty("items").GetArrayLength(), Is.Zero);
            Assert.That(seasonCare.GetProperty("pendingCareTaskId").GetGuid(), Is.EqualTo(taskId));
            Assert.That(planCare.GetProperty("pendingCareTaskId").GetGuid(), Is.EqualTo(taskId));
        });

        string[] schedulePaths =
        [
            $"/api/orchards/{fixture.OrchardId}/care-schedule",
            $"{SeasonPath}/{fixture.SeasonId}/care-schedule"
        ];
        foreach (var schedulePath in schedulePaths)
        {
            var schedule = await GetAsync(owner, schedulePath);
            var timeline = schedule.GetProperty("pagedTimeline").GetProperty("items").EnumerateArray().ToArray();
            var expected = timeline.Single(item => item.GetProperty("id").GetGuid() == expectedId);
            Assert.Multiple(() =>
            {
                Assert.That(expected.GetProperty("itemKind").GetString(), Is.EqualTo("ExpectedCare"));
                Assert.That(expected.GetProperty("scheduledDate").GetString(), Is.EqualTo(IsoDate(expectedDate)));
                Assert.That(expected.GetProperty("pendingCareTaskId").GetGuid(), Is.EqualTo(taskId));
                Assert.That(timeline.Select(item => item.GetProperty("id").GetGuid()), Does.Not.Contain(taskId));
            });
        }
    }


    private async Task<InventoryItem> SeedStockAsync(Guid orchardId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var unit = Unit.Create($"QA{Guid.NewGuid():N}"[..10], "QA stock unit");
        var item = InventoryItem.CreateConsumableMaterial(orchardId, "Race stock", unit.Id).Value;
        Assert.That(item.RecordStockReceipt(20m, 100m, TimeProvider.System.GetUtcNow()).IsSuccess, Is.True);
        await db.AddRangeAsync(unit, item);
        await db.SaveChangesAsync();
        return item;
    }

    private async Task<decimal> ReadReservedQuantityAsync(Guid itemId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await db.InventoryItems.Where(item => item.Id == itemId).Select(item => item.ReservedQuantity).SingleAsync();
    }

    private async Task<int> CountTaskUpdatesAsync(Guid taskId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await db.ChangeHistories.CountAsync(history => history.EntityId == taskId && history.Action == "Update");
    }

    private async Task<int> CountVerifiedKpiAsync(HttpClient cooperative, SeasonFixture fixture)
    {
        var period = $"periodStart={IsoDate(fixture.Today)}&periodEnd={IsoDate(fixture.Today)}";
        var report = await GetAsync(cooperative, $"/api/reports/protocol-compliance?memberOrchardId={fixture.OrchardId}&{period}");
        var overview = report.GetProperty("overview");
        Assert.That(overview.GetProperty("dueMandatoryOccurrencesCount").GetInt32(), Is.EqualTo(1));
        return overview.GetProperty("verifiedMandatoryOccurrencesCount").GetInt32();
    }

    private async Task<(string Token, int Number)> SeedCompletionAsync(Guid taskId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var task = await db.CareTasks.SingleAsync(item => item.Id == taskId);
        Assert.That(task.ReportCompletion(TimeProvider.System.GetUtcNow(), [Guid.NewGuid()], "Field work completed").IsSuccess, Is.True);
        await db.SaveChangesAsync();
        return (Convert.ToBase64String(task.RowVersion), task.ExpectedCareOccurrenceNumber!.Value);
    }

    private async Task ApproveMandatoryExceptionAsync(Guid stageId, Guid actionId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var expected = await db.ExpectedCares.SingleAsync(item => item.CropSeasonStageId == stageId && item.CareActionId == actionId);
        expected.MarkExceptionApproved();
        await db.SaveChangesAsync();
    }

    private static string IsoDate(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);


    private static ReviewStageRequest TransitionRequest(DateOnly date, string token) => new()
    {
        ReviewDate = date,
        FieldObservations = "Trees are healthy.",
        Decision = "Transition",
        Reason = "Seasonal phase complete",
        RowVersion = token
    };

    private static async Task<Result<Guid>> CloseSeasonAsync(IServiceProvider services, SeasonFixture fixture, string token)
    {
        await using var scope = services.CreateAsyncScope();
        var accessor = scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>();
        var prior = accessor.HttpContext;
        accessor.HttpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, fixture.OwnerId.ToString()), new Claim("sid", Guid.NewGuid().ToString())],
                "IntegrationTest"))
        };
        try
        {
            var sender = scope.ServiceProvider.GetRequiredService<MediatR.ISender>();
            return await sender.Send(new CloseCropSeasonCommand(fixture.SeasonId, fixture.Today, token),
                TestContext.CurrentContext.CancellationToken);
        }
        finally
        {
            accessor.HttpContext = prior;
        }
    }

    private static async Task<string> ReadDecisionAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.AnyOf(HttpStatusCode.OK, HttpStatusCode.BadRequest, HttpStatusCode.Conflict), body);
        if (response.IsSuccessStatusCode)
        {
            return "OK";
        }

        using var document = JsonDocument.Parse(body);
        return document.RootElement.GetProperty("errorCode").GetString()!;
    }

    private sealed class SeasonDetailSqlObserver : DbCommandInterceptor
    {
        public ConcurrentQueue<string> Commands { get; } = new();

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("[CropSeasons]", StringComparison.Ordinal))
            {
                Commands.Enqueue(command.CommandText);
            }

            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    private sealed class ReadQuerySqlObserver : DbCommandInterceptor
    {
        public ConcurrentQueue<string> Commands { get; } = new();

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            Commands.Enqueue(command.CommandText);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    private sealed class StageSqlGate(Guid stageId) : DbCommandInterceptor
    {
        private readonly TaskCompletionSource _first = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _second = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _attempts;

        public Task FirstLock => _first.Task;
        public Task SecondAttempt => _second.Task;

        public void AllowCommit() => _release.TrySetResult();

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (MatchesStageLock(command) && Interlocked.Increment(ref _attempts) == 2)
            {
                _second.TrySetResult();
            }

            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override async ValueTask<int> NonQueryExecutedAsync(DbCommand command, CommandExecutedEventData eventData,
            int result, CancellationToken cancellationToken = default)
        {
            if (MatchesStageLock(command) && _first.TrySetResult())
            {
                await _release.Task.WaitAsync(cancellationToken);
            }

            return await base.NonQueryExecutedAsync(command, eventData, result, cancellationToken);
        }

        private bool MatchesStageLock(DbCommand command) =>
            command.CommandText.Contains("CropSeasonStages WITH (UPDLOCK, HOLDLOCK)", StringComparison.Ordinal)
            && command.Parameters.Cast<DbParameter>().Any(parameter => parameter.Value is Guid id && id == stageId);
    }

    private sealed class PendingInsertFault(Guid expectedId, Guid currentTaskId) : DbCommandInterceptor
    {
        public bool Injected { get; private set; }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData,
            InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (!Injected && command.CommandText.Contains("INSERT INTO [CareTasks]", StringComparison.Ordinal)
                && eventData.Context?.ChangeTracker.Entries<CareTask>().Any(entry =>
                    entry.State == EntityState.Added && entry.Entity.ExpectedCareId == expectedId && entry.Entity.Id != currentTaskId) == true)
            {
                Injected = true;
                throw new InvalidOperationException("Controlled fault on recurring task insert.");
            }

            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    private sealed record ScheduleInput(string RowVersion, DateOnly ExecutionDate, string TargetScope, Guid TargetZoneId,
        string ExecutionMethod, PlannedResourceInput[] PlannedResources);

    private sealed record SeasonFixture(
        Guid SeasonId, Guid OwnerId, Guid OrchardId, Guid ZoneId, Guid MandatoryOneTimeId, Guid MandatoryRecurringId,
        Guid RecommendedId, Guid AdvisoryId, Guid NextMandatoryId, DateOnly Today, string RowVersion);
}
