using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Features.CareTasks.Contracts;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

internal static class TaskLaborCostTestData
{
    private static int _phoneSequence;

    // Verified tasks reference a real user through VerifiedByUserId, and MigrationIntegrationTests later deletes every user,
    // so fixtures that seed them must delete those tasks when they finish.
    private static readonly ConcurrentBag<Guid> _verifiedTaskIds = [];

    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public static readonly DateTimeOffset BaseTime = new(2026, 11, 1, 1, 0, 0, TimeSpan.Zero);
    public static readonly DateOnly BaseDay = new(2026, 11, 1);

    public static string LaborCostUrl(Guid orchardId, Guid taskId) =>
        $"/api/orchards/{orchardId}/care-tasks/{taskId}/labor-cost";

    public static async Task<(HttpClient Client, Guid UserId)> CreateSignedInClientAsync(
        CustomWebApplicationFactory factory, HttpClient anonymousClient, List<HttpClient> disposables, string role)
    {
        var (token, _, _, _, userId) = await anonymousClient.CreateAndLoginUserAsync(factory, role);
        var client = factory.CreateClient();
        disposables.Add(client);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return (client, userId);
    }

    public static async Task<Guid> SeedOrchardAsync(CustomWebApplicationFactory factory, Guid ownerId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var orchardLegacyCode = $"INV_{suffix}".Trim().ToUpperInvariant();
        var orchard = MemberOrchard.Create(
            $"Inventory orchard {suffix}",
            "Test Address",
            ownerId: ownerId);
        db.MemberOrchards.Add(orchard);
        db.Entry(orchard).SetLegacyCatalogCode("OrchardCode", orchardLegacyCode);
        await db.SaveChangesAsync();
        return orchard.Id;
    }

    public static async Task<Guid> SeedCorrectiveTaskAsync(
        CustomWebApplicationFactory factory,
        Guid orchardId,
        Guid ownerId,
        CareTaskStatus status,
        IReadOnlyList<string>? workerNames = null,
        decimal? verifiedLaborCost = null)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var polygon = MonitoringReportingTestHelpers.CreatePolygon(106.1, 10.1, 106.2, 10.2);
        var zoneLegacyCode = ($"Z_{Guid.NewGuid():N}"[..10]).Trim().ToUpperInvariant();
        var zone = Zone.Create(orchardId, $"Task Zone {Guid.NewGuid():N}", polygon);
        await db.Zones.AddAsync(zone);
        db.Entry(zone).SetLegacyCatalogCode("ZoneCode", zoneLegacyCode);

        var findingRes = Finding.Create(
            orchardId,
            BaseDay.AddDays(-5),
            InspectionScope.Zone,
            "Foliage spotting",
            affectedZoneId: zone.Id,
            affectedZone: zone);
        Assert.That(findingRes.IsSuccess, Is.True, $"Create finding must succeed: {findingRes.Error?.Description}");
        var finding = findingRes.Value;
        await db.Findings.AddAsync(finding);

        var executionMethod = workerNames is { Count: > 0 }
            ? CareTaskExecutionMethod.Worker
            : CareTaskExecutionMethod.Personal;

        var taskRes = CareTask.CreateCorrective(
            orchardId,
            finding.Id,
            "Foliage nutrition spray",
            CareTaskTargetScope.Zone,
            BaseDay,
            executionMethod,
            finding: finding,
            targetZoneId: zone.Id,
            targetZone: zone);
        Assert.That(taskRes.IsSuccess, Is.True, $"Create corrective task must succeed: {taskRes.Error?.Description}");
        var careTask = taskRes.Value;

        var historicalAssignments = new List<LegacyWorkerAssignment>();
        if (workerNames is { Count: > 0 })
        {
            var actRes = careTask.ActivateInvitation($"hash_{Guid.NewGuid():N}", "protected");
            Assert.That(actRes.IsSuccess, Is.True, $"ActivateInvitation must succeed: {actRes.Error?.Description}");

            for (var i = 0; i < workerNames.Count; i++)
            {
                var name = workerNames[i];
                var seq = Interlocked.Increment(ref _phoneSequence);
                var phone = $"09{seq:D8}";
                var workerRes = Worker.Create(orchardId, name, phone, BaseTime);
                Assert.That(workerRes.IsSuccess, Is.True, $"Worker.Create must succeed: {workerRes.Error?.Description}");
                var worker = workerRes.Value;
                await db.Workers.AddAsync(worker);

                var joinedAt = BaseTime.AddMinutes(10 * (i + 1));
                if (i > 0)
                {
                    historicalAssignments.Add(new LegacyWorkerAssignment(careTask.Id, worker.Id, joinedAt));
                    continue;
                }

                var joinRes = careTask.JoinWorker(worker, joinedAt);
                Assert.That(joinRes.IsSuccess, Is.True, $"JoinWorker must succeed: {joinRes.Error?.Description}");
            }
        }

        ApplyStatusTransition(careTask, status, ownerId, verifiedLaborCost);

        await db.CareTasks.AddAsync(careTask);
        await db.SaveChangesAsync();
        foreach (var assignment in historicalAssignments)
        {
            await assignment.InsertAsync(db, TestContext.CurrentContext.CancellationToken);
        }

        return careTask.Id;
    }

    public static async Task<(Guid OrchardId, Guid TaskId)> SeedRoutineTaskInActiveSeasonAsync(
        CustomWebApplicationFactory factory,
        Guid ownerId,
        CareTaskStatus status)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var (orchard, zone, _, season, _, _) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId);
        var stage = season.Stages.OrderBy(s => s.StageOrder).First();

        var taskRes = CareTask.CreateRoutine(
            orchard.Id,
            season.Id,
            stage.Id,
            CareTaskTargetScope.Zone,
            executionDate: BaseDay,
            executionMethod: CareTaskExecutionMethod.Personal,
            cropSeason: season,
            cropSeasonStage: stage,
            targetZoneId: zone.Id,
            targetZone: zone);
        Assert.That(taskRes.IsSuccess, Is.True, $"CreateRoutine must succeed: {taskRes.Error?.Description}");
        var careTask = taskRes.Value;

        ApplyStatusTransition(careTask, status, ownerId, null);

        await db.CareTasks.AddAsync(careTask);
        await db.SaveChangesAsync();

        return (orchard.Id, careTask.Id);
    }

    public static async Task<TaskLaborCostResponse> GetLaborCostAsync(HttpClient client, Guid orchardId, Guid taskId)
    {
        using var response = await client.GetAsync(LaborCostUrl(orchardId, taskId));
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var dto = await response.Content.ReadFromJsonAsync<TaskLaborCostResponse>(JsonOptions);
        Assert.That(dto, Is.Not.Null);
        return dto!;
    }

    public static async Task<HttpResponseMessage> PutLaborCostAsync(
        HttpClient client, Guid orchardId, Guid taskId, object body)
    {
        return await client.PutAsJsonAsync(LaborCostUrl(orchardId, taskId), body, JsonOptions);
    }

    public static async Task<(CareTask Task, IReadOnlyList<ChangeHistory> History)> ReloadAsync(
        CustomWebApplicationFactory factory, Guid taskId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var task = await db.CareTasks
            .AsNoTracking()
            .SingleAsync(t => t.Id == taskId);

        var history = await db.ChangeHistories
            .AsNoTracking()
            .Where(h => h.EntityType == "CareTask" && h.EntityId == taskId)
            .OrderBy(h => h.ChangedAt)
            .ThenBy(h => h.Id)
            .ToListAsync();

        return (task, history);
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

    private static void ApplyStatusTransition(
        CareTask careTask, CareTaskStatus status, Guid ownerId, decimal? verifiedLaborCost)
    {
        if (status == CareTaskStatus.Scheduled)
        {
            return;
        }

        if (status == CareTaskStatus.Cancelled)
        {
            var cancelRes = careTask.Cancel("No longer needed", BaseTime);
            Assert.That(cancelRes.IsSuccess, Is.True, $"Cancel must succeed: {cancelRes.Error?.Description}");
            return;
        }

        var startRes = careTask.Start(BaseTime.AddHours(1));
        Assert.That(startRes.IsSuccess, Is.True, $"Start must succeed: {startRes.Error?.Description}");

        if (status == CareTaskStatus.InProgress)
        {
            return;
        }

        var compRes = careTask.ReportCompletion(BaseTime.AddHours(5), [Guid.NewGuid()], "Done",
            careTask.AssignedWorkers.SingleOrDefault()?.WorkerId);
        Assert.That(compRes.IsSuccess, Is.True, $"ReportCompletion must succeed: {compRes.Error?.Description}");

        if (status == CareTaskStatus.Completed)
        {
            return;
        }

        if (status == CareTaskStatus.Verified)
        {
            var verifyRes = careTask.Verify(ownerId, ownerId, BaseTime.AddHours(6), totalLaborCost: verifiedLaborCost);
            Assert.That(verifyRes.IsSuccess, Is.True, $"Verify must succeed: {verifyRes.Error?.Description}");
            _verifiedTaskIds.Add(careTask.Id);
            return;
        }

        throw new ArgumentOutOfRangeException(nameof(status), status, $"Unsupported status transition: {status}");
    }
}
