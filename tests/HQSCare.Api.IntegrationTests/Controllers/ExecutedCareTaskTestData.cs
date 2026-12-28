using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Features.CareTasks.Contracts;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

internal static class ExecutedCareTaskTestData
{
    private static int _phoneSequence;

    // Verified tasks reference a real user through VerifiedByUserId, and MigrationIntegrationTests later deletes every user,
    // so fixtures that seed them must delete those tasks when they finish.
    private static readonly ConcurrentBag<Guid> _verifiedTaskIds = [];

    public static readonly DateTimeOffset BaseTime = new(2026, 11, 1, 1, 0, 0, TimeSpan.Zero);
    public static readonly DateOnly BaseDay = new(2026, 11, 1);

    public sealed record TaskSpec(
        CareTaskTargetScope Scope,
        CareTaskStatus Status,
        DateOnly ExecutionDate,
        DateTimeOffset CompletedAt,
        decimal? LaborCost = null,
        int WorkerCount = 0,
        bool Corrective = false);

    public sealed record PaginatedResponse(IReadOnlyList<ExecutedCareTaskResponse> Items, PageMetadata Metadata);

    public sealed record PageMetadata(
        int PageNumber,
        int PageSize,
        int TotalCount,
        int TotalPages,
        bool HasPreviousPage,
        bool HasNextPage);

    public static string ExecutedUrl(Guid orchardId, string? query = null) =>
        string.IsNullOrWhiteSpace(query)
            ? $"/api/orchards/{orchardId}/care-tasks/executed"
            : $"/api/orchards/{orchardId}/care-tasks/executed?{query.TrimStart('?')}";

    public static async Task<SeededPlant> SeedPlantOrchardAsync(CustomWebApplicationFactory factory, Guid ownerId) =>
        await PlantSpatialSeeder.SeedPlantAsync(factory.Services, ownerId);

    public static async Task<IReadOnlyList<Guid>> SeedTasksAsync(
        CustomWebApplicationFactory factory,
        SeededPlant seeded,
        Guid ownerId,
        params TaskSpec[] specs)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var plant = await db.Plants
            .Include(p => p.PlantPosition!).ThenInclude(pp => pp.PlantingRow!).ThenInclude(r => r.Zone!)
            .SingleAsync(p => p.Id == seeded.PlantId);
        var row = plant.PlantPosition!.PlantingRow!;
        var zone = row.Zone!;

        CropSeason? season = null;
        CropSeasonStage? stage = null;
        if (specs.Any(s => !s.Corrective))
        {
            var today = PlantSpatialSeeder.VietnamToday();
            var lifecycle = VarietyLifecycle.Create(seeded.OrchardId, seeded.VarietyId, today, 1).Value;
            var lifecycleStage = lifecycle.AddLifecycleStage(10, "Productive").Value;
            var seasonalStage = lifecycleStage.AddSeasonalStage(10, "Flowering").Value;
            season = CropSeason.Create(zone.Id, seeded.VarietyId, lifecycleStage.Id, lifecycle.Id, seasonalStage.Id,
                "Season 2026", today, baselineLifecycle: lifecycle, zone: zone).Value;
            stage = season.AddStage(seasonalStage.Id, 10, "Stage 1", today.AddDays(30)).Value;
            db.VarietyLifecycles.Add(lifecycle);
            db.CropSeasons.Add(season);
        }

        var historicalAssignments = new List<LegacyWorkerAssignment>();
        var taskIds = new List<Guid>(specs.Length);

        foreach (var spec in specs)
        {
            var executionMethod = spec.WorkerCount > 0
                ? CareTaskExecutionMethod.Worker
                : CareTaskExecutionMethod.Personal;

            CareTask careTask;
            if (spec.Corrective)
            {
                var findingRes = Finding.Create(
                    seeded.OrchardId,
                    spec.ExecutionDate.AddDays(-5),
                    InspectionScope.Zone,
                    "Foliage spotting",
                    affectedZoneId: zone.Id,
                    affectedZone: zone);
                Assert.That(findingRes.IsSuccess, Is.True, $"Create finding must succeed: {findingRes.Error?.Description}");
                var finding = findingRes.Value;
                await db.Findings.AddAsync(finding);

                var taskRes = CareTask.CreateCorrective(
                    seeded.OrchardId,
                    finding.Id,
                    "Foliage nutrition spray",
                    CareTaskTargetScope.Zone,
                    spec.ExecutionDate,
                    executionMethod,
                    finding: finding,
                    targetZoneId: zone.Id,
                    targetZone: zone);
                Assert.That(taskRes.IsSuccess, Is.True, $"Create corrective task must succeed: {taskRes.Error?.Description}");
                careTask = taskRes.Value;
            }
            else
            {
                var taskRes = spec.Scope switch
                {
                    CareTaskTargetScope.Plant => CareTask.CreateRoutine(
                        seeded.OrchardId, season!.Id, stage!.Id, spec.Scope,
                        spec.ExecutionDate, executionMethod, cropSeason: season, cropSeasonStage: stage,
                        targetPlantId: plant.Id, targetPlant: plant),
                    CareTaskTargetScope.SpecificPlants => CareTask.CreateRoutine(
                        seeded.OrchardId, season!.Id, stage!.Id, spec.Scope,
                        spec.ExecutionDate, executionMethod, cropSeason: season, cropSeasonStage: stage,
                        targetZoneId: zone.Id, targetZone: zone, specificPlants: [plant]),
                    CareTaskTargetScope.Row => CareTask.CreateRoutine(
                        seeded.OrchardId, season!.Id, stage!.Id, spec.Scope,
                        spec.ExecutionDate, executionMethod, cropSeason: season, cropSeasonStage: stage,
                        targetRowId: row.Id, targetRow: row, targetRowZone: zone),
                    CareTaskTargetScope.Zone => CareTask.CreateRoutine(
                        seeded.OrchardId, season!.Id, stage!.Id, spec.Scope,
                        spec.ExecutionDate, executionMethod, cropSeason: season, cropSeasonStage: stage,
                        targetZoneId: zone.Id, targetZone: zone),
                    _ => throw new ArgumentOutOfRangeException(nameof(specs), spec.Scope, "Unsupported routine task target.")
                };
                Assert.That(taskRes.IsSuccess, Is.True, $"Create routine task must succeed: {taskRes.Error?.Description}");
                careTask = taskRes.Value;
            }

            if (spec.WorkerCount > 0)
            {
                var actRes = careTask.ActivateInvitation($"hash_{Guid.NewGuid():N}", "protected");
                Assert.That(actRes.IsSuccess, Is.True, $"ActivateInvitation must succeed: {actRes.Error?.Description}");

                for (var i = 0; i < spec.WorkerCount; i++)
                {
                    var seq = Interlocked.Increment(ref _phoneSequence);
                    var phone = $"09{seq:D8}";
                    var workerRes = Worker.Create(seeded.OrchardId, $"Worker {i + 1}", phone, spec.CompletedAt.AddHours(-3));
                    Assert.That(workerRes.IsSuccess, Is.True, $"Worker.Create must succeed: {workerRes.Error?.Description}");
                    var worker = workerRes.Value;
                    await db.Workers.AddAsync(worker);

                    var joinedAt = spec.CompletedAt.AddHours(-2).AddMinutes(i);
                    if (i > 0)
                    {
                        historicalAssignments.Add(new LegacyWorkerAssignment(careTask.Id, worker.Id, joinedAt));
                        continue;
                    }

                    var joinRes = careTask.JoinWorker(worker, joinedAt);
                    Assert.That(joinRes.IsSuccess, Is.True, $"JoinWorker must succeed: {joinRes.Error?.Description}");
                }
            }

            if (spec.Status == CareTaskStatus.Cancelled)
            {
                var cancelRes = careTask.Cancel("No longer needed", spec.CompletedAt);
                Assert.That(cancelRes.IsSuccess, Is.True, $"Cancel must succeed: {cancelRes.Error?.Description}");
            }
            else if (spec.Status != CareTaskStatus.Scheduled)
            {
                var startRes = careTask.Start(spec.CompletedAt.AddHours(-1));
                Assert.That(startRes.IsSuccess, Is.True, $"Start must succeed: {startRes.Error?.Description}");

                if (spec.Status != CareTaskStatus.InProgress)
                {
                    var compRes = careTask.ReportCompletion(spec.CompletedAt, [Guid.NewGuid()], "Done",
                        careTask.AssignedWorkers.SingleOrDefault()?.WorkerId);
                    Assert.That(compRes.IsSuccess, Is.True, $"ReportCompletion must succeed: {compRes.Error?.Description}");

                    if (spec.Status == CareTaskStatus.Completed)
                    {
                        if (spec.LaborCost.HasValue)
                        {
                            var costRes = careTask.RecordLaborCost(spec.LaborCost.Value, null, null);
                            Assert.That(costRes.IsSuccess, Is.True, $"RecordLaborCost must succeed: {costRes.Error?.Description}");
                        }
                    }
                    else if (spec.Status == CareTaskStatus.Verified)
                    {
                        var verifyRes = careTask.Verify(ownerId, ownerId, spec.CompletedAt.AddHours(1), totalLaborCost: spec.LaborCost);
                        Assert.That(verifyRes.IsSuccess, Is.True, $"Verify must succeed: {verifyRes.Error?.Description}");
                        _verifiedTaskIds.Add(careTask.Id);
                    }
                    else
                    {
                        throw new ArgumentOutOfRangeException(nameof(specs), spec.Status, $"Unsupported status transition: {spec.Status}");
                    }
                }
            }

            await db.CareTasks.AddAsync(careTask);
            taskIds.Add(careTask.Id);
        }

        await db.SaveChangesAsync();
        foreach (var assignment in historicalAssignments)
        {
            await assignment.InsertAsync(db, TestContext.CurrentContext.CancellationToken);
        }
        return taskIds;
    }

    public static async Task<PaginatedResponse> GetExecutedAsync(HttpClient client, Guid orchardId, string? query = null)
    {
        var url = ExecutedUrl(orchardId, query);
        using var response = await client.GetAsync(url);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var result = await response.Content.ReadFromJsonAsync<PaginatedResponse>(TaskLaborCostTestData.JsonOptions);
        Assert.That(result, Is.Not.Null);
        return result!;
    }

    public static async Task DeleteVerifiedTasksAsync(CustomWebApplicationFactory factory)
    {
        var ids = _verifiedTaskIds.ToArray();
        if (ids.Length == 0)
        {
            return;
        }

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await db.CareTasks.Where(t => ids.Contains(t.Id)).ExecuteDeleteAsync();
        _verifiedTaskIds.Clear();
    }
}
