using System.Net;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class ExecutedCareTasksIntegrationTests
{
    private readonly List<HttpClient> _disposables = [];
    private ObservedFactory _factory = null!;
    private HttpClient _client = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp() => _factory = new ObservedFactory();

    private sealed class ObservedFactory : CustomWebApplicationFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureServices(services => RequestFailureDiagnostics.Register(services, static context =>
                context.Request.Path.Value?.EndsWith("/care-tasks/executed", StringComparison.Ordinal) == true));
        }
    }

    [SetUp]
    public void SetUp()
    {
        _disposables.Clear();
        _client = _factory.CreateClient();
    }

    [TearDown]
    public void TearDown()
    {
        _client.Dispose();
        foreach (var client in _disposables)
        {
            client.Dispose();
        }
        _disposables.Clear();
    }

    [OneTimeTearDown]
    public async Task OneTimeTearDown()
    {
        await ExecutedCareTaskTestData.DeleteVerifiedTasksAsync(_factory);
        await _factory.DisposeAsync();
    }

    [Test]
    public async Task GetExecuted_DefaultFilter_ReturnsCompletedAndVerifiedOnly()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var seeded = await ExecutedCareTaskTestData.SeedPlantOrchardAsync(_factory, ownerId);

        ExecutedCareTaskTestData.TaskSpec[] taskSpecs =
        [
            new(CareTaskTargetScope.Zone, CareTaskStatus.Scheduled, ExecutedCareTaskTestData.BaseDay, ExecutedCareTaskTestData.BaseTime),
            new(CareTaskTargetScope.Zone, CareTaskStatus.InProgress, ExecutedCareTaskTestData.BaseDay, ExecutedCareTaskTestData.BaseTime),
            new(CareTaskTargetScope.Zone, CareTaskStatus.Cancelled, ExecutedCareTaskTestData.BaseDay, ExecutedCareTaskTestData.BaseTime),
            new(CareTaskTargetScope.Zone, CareTaskStatus.Completed, ExecutedCareTaskTestData.BaseDay, ExecutedCareTaskTestData.BaseTime.AddHours(1)),
            new(CareTaskTargetScope.Zone, CareTaskStatus.Verified, ExecutedCareTaskTestData.BaseDay, ExecutedCareTaskTestData.BaseTime.AddHours(2))
        ];

        var taskIds = await ExecutedCareTaskTestData.SeedTasksAsync(_factory, seeded, ownerId, taskSpecs);
        var completedId = taskIds[3];
        var verifiedId = taskIds[4];

        var response = await ExecutedCareTaskTestData.GetExecutedAsync(client, seeded.OrchardId);

        Assert.Multiple(() =>
        {
            Assert.That(response.Metadata.TotalCount, Is.EqualTo(2));
            Assert.That(response.Items, Has.Count.EqualTo(2));
            Assert.That(response.Items.Select(x => x.TaskId), Is.EquivalentTo([completedId, verifiedId]));
        });
    }

    [Test]
    public async Task GetExecuted_StatusFilter_ReturnsOnlyRequestedStatus()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var seeded = await ExecutedCareTaskTestData.SeedPlantOrchardAsync(_factory, ownerId);

        ExecutedCareTaskTestData.TaskSpec[] taskSpecs =
        [
            new(CareTaskTargetScope.Zone, CareTaskStatus.Completed, ExecutedCareTaskTestData.BaseDay, ExecutedCareTaskTestData.BaseTime.AddHours(1)),
            new(CareTaskTargetScope.Zone, CareTaskStatus.Completed, ExecutedCareTaskTestData.BaseDay, ExecutedCareTaskTestData.BaseTime.AddHours(2)),
            new(CareTaskTargetScope.Zone, CareTaskStatus.Verified, ExecutedCareTaskTestData.BaseDay, ExecutedCareTaskTestData.BaseTime.AddHours(3))
        ];

        var taskIds = await ExecutedCareTaskTestData.SeedTasksAsync(_factory, seeded, ownerId, taskSpecs);
        Guid[] completedIds = [taskIds[0], taskIds[1]];
        var verifiedId = taskIds[2];

        var completedResponse = await ExecutedCareTaskTestData.GetExecutedAsync(client, seeded.OrchardId, "status=Completed");
        var verifiedResponse = await ExecutedCareTaskTestData.GetExecutedAsync(client, seeded.OrchardId, "status=Verified");

        Assert.Multiple(() =>
        {
            Assert.That(completedResponse.Metadata.TotalCount, Is.EqualTo(2));
            Assert.That(completedResponse.Items, Has.Count.EqualTo(2));
            Assert.That(completedResponse.Items.Select(x => x.TaskId), Is.EquivalentTo(completedIds));
            Assert.That(completedResponse.Items.All(x => x.Status == CareTaskStatus.Completed), Is.True);

            Assert.That(verifiedResponse.Metadata.TotalCount, Is.EqualTo(1));
            Assert.That(verifiedResponse.Items, Has.Count.EqualTo(1));
            Assert.That(verifiedResponse.Items[0].TaskId, Is.EqualTo(verifiedId));
            Assert.That(verifiedResponse.Items[0].Status, Is.EqualTo(CareTaskStatus.Verified));
        });
    }

    [Test]
    public async Task GetExecuted_LaborCostRecordedFilter_DistinguishesNullFromZero()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var seeded = await ExecutedCareTaskTestData.SeedPlantOrchardAsync(_factory, ownerId);

        ExecutedCareTaskTestData.TaskSpec[] taskSpecs =
        [
            new(CareTaskTargetScope.Zone, CareTaskStatus.Completed, ExecutedCareTaskTestData.BaseDay, ExecutedCareTaskTestData.BaseTime.AddHours(1), LaborCost: null),
            new(CareTaskTargetScope.Zone, CareTaskStatus.Completed, ExecutedCareTaskTestData.BaseDay, ExecutedCareTaskTestData.BaseTime.AddHours(2), LaborCost: 0m),
            new(CareTaskTargetScope.Zone, CareTaskStatus.Verified, ExecutedCareTaskTestData.BaseDay, ExecutedCareTaskTestData.BaseTime.AddHours(3), LaborCost: 150000.50m)
        ];

        var taskIds = await ExecutedCareTaskTestData.SeedTasksAsync(_factory, seeded, ownerId, taskSpecs);
        var nullCostId = taskIds[0];
        var zeroCostId = taskIds[1];
        var positiveCostId = taskIds[2];

        // 1. Without filter: check raw JSON and deserialized DTO
        using var rawResponse = await client.GetAsync(ExecutedCareTaskTestData.ExecutedUrl(seeded.OrchardId));
        Assert.That(rawResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var rawJson = await rawResponse.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(rawJson);
        var itemsElement = doc.RootElement.GetProperty("items");

        Assert.That(itemsElement.GetArrayLength(), Is.EqualTo(3));
        foreach (var item in itemsElement.EnumerateArray())
        {
            var id = item.GetProperty("taskId").GetGuid();
            var totalLaborCostElement = item.GetProperty("totalLaborCost");
            if (id == nullCostId)
            {
                Assert.That(totalLaborCostElement.ValueKind, Is.EqualTo(JsonValueKind.Null));
            }
            else if (id == zeroCostId)
            {
                Assert.That(totalLaborCostElement.ValueKind, Is.EqualTo(JsonValueKind.Number));
                Assert.That(totalLaborCostElement.GetDecimal(), Is.EqualTo(0m));
            }
            else if (id == positiveCostId)
            {
                Assert.That(totalLaborCostElement.ValueKind, Is.EqualTo(JsonValueKind.Number));
                Assert.That(totalLaborCostElement.GetDecimal(), Is.EqualTo(150000.50m));
            }
        }

        var allResponse = JsonSerializer.Deserialize<ExecutedCareTaskTestData.PaginatedResponse>(rawJson, TaskLaborCostTestData.JsonOptions)!;
        Assert.Multiple(() =>
        {
            Assert.That(allResponse.Items.Single(x => x.TaskId == nullCostId).TotalLaborCost, Is.Null);
            Assert.That(allResponse.Items.Single(x => x.TaskId == zeroCostId).TotalLaborCost, Is.EqualTo(0m));
            Assert.That(allResponse.Items.Single(x => x.TaskId == positiveCostId).TotalLaborCost, Is.EqualTo(150000.50m));
        });

        // 2. laborCostRecorded=true
        var recordedResponse = await ExecutedCareTaskTestData.GetExecutedAsync(client, seeded.OrchardId, "laborCostRecorded=true");
        Assert.Multiple(() =>
        {
            Assert.That(recordedResponse.Metadata.TotalCount, Is.EqualTo(2));
            Assert.That(recordedResponse.Items, Has.Count.EqualTo(2));
            Assert.That(recordedResponse.Items.Select(x => x.TaskId), Is.EquivalentTo([zeroCostId, positiveCostId]));
        });

        // 3. laborCostRecorded=false
        var unrecordedResponse = await ExecutedCareTaskTestData.GetExecutedAsync(client, seeded.OrchardId, "laborCostRecorded=false");
        Assert.Multiple(() =>
        {
            Assert.That(unrecordedResponse.Metadata.TotalCount, Is.EqualTo(1));
            Assert.That(unrecordedResponse.Items, Has.Count.EqualTo(1));
            Assert.That(unrecordedResponse.Items[0].TaskId, Is.EqualTo(nullCostId));
        });
    }

    [Test]
    public async Task GetExecuted_DateRange_IsInclusiveOnExecutionDate()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var seeded = await ExecutedCareTaskTestData.SeedPlantOrchardAsync(_factory, ownerId);

        var day1 = new DateOnly(2026, 11, 1);
        var day2 = new DateOnly(2026, 11, 2);
        var day3 = new DateOnly(2026, 11, 3);
        var day4 = new DateOnly(2026, 11, 4);

        ExecutedCareTaskTestData.TaskSpec[] taskSpecs =
        [
            new(CareTaskTargetScope.Zone, CareTaskStatus.Completed, day1, ExecutedCareTaskTestData.BaseTime.AddHours(1)),
            new(CareTaskTargetScope.Zone, CareTaskStatus.Completed, day2, ExecutedCareTaskTestData.BaseTime.AddHours(2)),
            new(CareTaskTargetScope.Zone, CareTaskStatus.Completed, day3, ExecutedCareTaskTestData.BaseTime.AddHours(3)),
            new(CareTaskTargetScope.Zone, CareTaskStatus.Completed, day4, ExecutedCareTaskTestData.BaseTime.AddHours(4))
        ];

        var taskIds = await ExecutedCareTaskTestData.SeedTasksAsync(_factory, seeded, ownerId, taskSpecs);

        // fromDate=2026-11-02&toDate=2026-11-03 -> day2, day3
        var rangeResponse = await ExecutedCareTaskTestData.GetExecutedAsync(client, seeded.OrchardId, "fromDate=2026-11-02&toDate=2026-11-03");
        Assert.Multiple(() =>
        {
            Assert.That(rangeResponse.Metadata.TotalCount, Is.EqualTo(2));
            Assert.That(rangeResponse.Items.Select(x => x.TaskId), Is.EquivalentTo([taskIds[1], taskIds[2]]));
        });

        // fromDate=2026-11-03&toDate=2026-11-03 -> day3
        var singleDayResponse = await ExecutedCareTaskTestData.GetExecutedAsync(client, seeded.OrchardId, "fromDate=2026-11-03&toDate=2026-11-03");
        Assert.Multiple(() =>
        {
            Assert.That(singleDayResponse.Metadata.TotalCount, Is.EqualTo(1));
            Assert.That(singleDayResponse.Items[0].TaskId, Is.EqualTo(taskIds[2]));
        });

        // only fromDate=2026-11-03 -> day3, day4
        var openToResponse = await ExecutedCareTaskTestData.GetExecutedAsync(client, seeded.OrchardId, "fromDate=2026-11-03");
        Assert.Multiple(() =>
        {
            Assert.That(openToResponse.Metadata.TotalCount, Is.EqualTo(2));
            Assert.That(openToResponse.Items.Select(x => x.TaskId), Is.EquivalentTo([taskIds[2], taskIds[3]]));
        });

        // only toDate=2026-11-01 -> day1
        var openFromResponse = await ExecutedCareTaskTestData.GetExecutedAsync(client, seeded.OrchardId, "toDate=2026-11-01");
        Assert.Multiple(() =>
        {
            Assert.That(openFromResponse.Metadata.TotalCount, Is.EqualTo(1));
            Assert.That(openFromResponse.Items[0].TaskId, Is.EqualTo(taskIds[0]));
        });
    }

    [Test]
    public async Task GetExecuted_OrderedByCompletedAtDescThenTaskId()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var seeded = await ExecutedCareTaskTestData.SeedPlantOrchardAsync(_factory, ownerId);

        ExecutedCareTaskTestData.TaskSpec[] taskSpecs =
        [
            new(CareTaskTargetScope.Zone, CareTaskStatus.Completed, ExecutedCareTaskTestData.BaseDay, ExecutedCareTaskTestData.BaseTime.AddHours(1)),
            new(CareTaskTargetScope.Zone, CareTaskStatus.Completed, ExecutedCareTaskTestData.BaseDay, ExecutedCareTaskTestData.BaseTime.AddHours(3)),
            new(CareTaskTargetScope.Zone, CareTaskStatus.Completed, ExecutedCareTaskTestData.BaseDay, ExecutedCareTaskTestData.BaseTime.AddHours(3)),
            new(CareTaskTargetScope.Zone, CareTaskStatus.Completed, ExecutedCareTaskTestData.BaseDay, ExecutedCareTaskTestData.BaseTime.AddHours(2))
        ];

        var taskIds = await ExecutedCareTaskTestData.SeedTasksAsync(_factory, seeded, ownerId, taskSpecs);
        var taskPlus1h = taskIds[0];
        var taskPlus3hA = taskIds[1];
        var taskPlus3hB = taskIds[2];
        var taskPlus2h = taskIds[3];

        var response1 = await ExecutedCareTaskTestData.GetExecutedAsync(client, seeded.OrchardId);
        var response2 = await ExecutedCareTaskTestData.GetExecutedAsync(client, seeded.OrchardId);

        Assert.Multiple(() =>
        {
            Assert.That(response1.Items, Has.Count.EqualTo(4));
            Assert.That(new[] { response1.Items[0].TaskId, response1.Items[1].TaskId },
                Is.EquivalentTo([taskPlus3hA, taskPlus3hB]));
            Assert.That(response1.Items[0].CompletedAt, Is.EqualTo(ExecutedCareTaskTestData.BaseTime.AddHours(3)));
            Assert.That(response1.Items[1].CompletedAt, Is.EqualTo(ExecutedCareTaskTestData.BaseTime.AddHours(3)));
            Assert.That(response1.Items[2].TaskId, Is.EqualTo(taskPlus2h));
            Assert.That(response1.Items[2].CompletedAt, Is.EqualTo(ExecutedCareTaskTestData.BaseTime.AddHours(2)));
            Assert.That(response1.Items[3].TaskId, Is.EqualTo(taskPlus1h));
            Assert.That(response1.Items[3].CompletedAt, Is.EqualTo(ExecutedCareTaskTestData.BaseTime.AddHours(1)));

            // Stability: second call returns the exact same sequence of TaskIds
            Assert.That(response2.Items.Select(x => x.TaskId), Is.EqualTo(response1.Items.Select(x => x.TaskId)));
        });
    }

    [Test]
    public async Task GetExecuted_Pagination_IsStableAndMetadataCorrect()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var seeded = await ExecutedCareTaskTestData.SeedPlantOrchardAsync(_factory, ownerId);

        var taskSpecs = new ExecutedCareTaskTestData.TaskSpec[21];
        // 5 tasks with same completedAt
        for (var i = 0; i < 5; i++)
        {
            taskSpecs[i] = new ExecutedCareTaskTestData.TaskSpec(
                CareTaskTargetScope.Zone,
                CareTaskStatus.Completed,
                ExecutedCareTaskTestData.BaseDay,
                ExecutedCareTaskTestData.BaseTime.AddHours(10));
        }
        for (var i = 5; i < 21; i++)
        {
            taskSpecs[i] = new ExecutedCareTaskTestData.TaskSpec(
                CareTaskTargetScope.Zone,
                CareTaskStatus.Completed,
                ExecutedCareTaskTestData.BaseDay,
                ExecutedCareTaskTestData.BaseTime.AddHours(10 - i));
        }

        var taskIds = await ExecutedCareTaskTestData.SeedTasksAsync(_factory, seeded, ownerId, taskSpecs);

        var page1 = await ExecutedCareTaskTestData.GetExecutedAsync(client, seeded.OrchardId, "pageNumber=1&pageSize=20");
        var page2 = await ExecutedCareTaskTestData.GetExecutedAsync(client, seeded.OrchardId, "pageNumber=2&pageSize=20");
        var page1Again = await ExecutedCareTaskTestData.GetExecutedAsync(client, seeded.OrchardId, "pageNumber=1&pageSize=20");

        Assert.Multiple(() =>
        {
            Assert.That(page1.Items, Has.Count.EqualTo(20));
            Assert.That(page1.Metadata.PageNumber, Is.EqualTo(1));
            Assert.That(page1.Metadata.PageSize, Is.EqualTo(20));
            Assert.That(page1.Metadata.TotalCount, Is.EqualTo(21));
            Assert.That(page1.Metadata.TotalPages, Is.EqualTo(2));
            Assert.That(page1.Metadata.HasPreviousPage, Is.False);
            Assert.That(page1.Metadata.HasNextPage, Is.True);

            Assert.That(page2.Items, Has.Count.EqualTo(1));
            Assert.That(page2.Metadata.PageNumber, Is.EqualTo(2));
            Assert.That(page2.Metadata.PageSize, Is.EqualTo(20));
            Assert.That(page2.Metadata.TotalCount, Is.EqualTo(21));
            Assert.That(page2.Metadata.TotalPages, Is.EqualTo(2));
            Assert.That(page2.Metadata.HasPreviousPage, Is.True);
            Assert.That(page2.Metadata.HasNextPage, Is.False);

            var unionIds = page1.Items.Select(x => x.TaskId).Concat(page2.Items.Select(x => x.TaskId)).ToList();
            Assert.That(unionIds, Has.Count.EqualTo(21));
            Assert.That(unionIds.Distinct().Count(), Is.EqualTo(21));
            Assert.That(unionIds, Is.EquivalentTo(taskIds));

            Assert.That(page1Again.Items.Select(x => x.TaskId), Is.EqualTo(page1.Items.Select(x => x.TaskId)));
        });
    }

    [Test]
    public async Task GetExecuted_TargetFields_ResolveZoneRowPlantAndSpecificPlants()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var seeded = await ExecutedCareTaskTestData.SeedPlantOrchardAsync(_factory, ownerId);

        ExecutedCareTaskTestData.TaskSpec[] taskSpecs =
        [
            new(CareTaskTargetScope.Zone, CareTaskStatus.Completed, ExecutedCareTaskTestData.BaseDay, ExecutedCareTaskTestData.BaseTime.AddHours(4)),
            new(CareTaskTargetScope.Row, CareTaskStatus.Completed, ExecutedCareTaskTestData.BaseDay, ExecutedCareTaskTestData.BaseTime.AddHours(3)),
            new(CareTaskTargetScope.Plant, CareTaskStatus.Completed, ExecutedCareTaskTestData.BaseDay, ExecutedCareTaskTestData.BaseTime.AddHours(2)),
            new(CareTaskTargetScope.SpecificPlants, CareTaskStatus.Completed, ExecutedCareTaskTestData.BaseDay, ExecutedCareTaskTestData.BaseTime.AddHours(1))
        ];

        var taskIds = await ExecutedCareTaskTestData.SeedTasksAsync(_factory, seeded, ownerId, taskSpecs);
        var zoneTaskId = taskIds[0];
        var rowTaskId = taskIds[1];
        var plantTaskId = taskIds[2];
        var specificTaskId = taskIds[3];

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var plant = await db.Plants
            .Include(p => p.PlantPosition!).ThenInclude(pp => pp.PlantingRow!).ThenInclude(r => r.Zone!)
            .SingleAsync(p => p.Id == seeded.PlantId);
        var row = plant.PlantPosition!.PlantingRow!;
        var zone = row.Zone!;

        var response = await ExecutedCareTaskTestData.GetExecutedAsync(client, seeded.OrchardId);
        Assert.That(response.Items, Has.Count.EqualTo(4));

        var zoneItem = response.Items.Single(x => x.TaskId == zoneTaskId);
        var rowItem = response.Items.Single(x => x.TaskId == rowTaskId);
        var plantItem = response.Items.Single(x => x.TaskId == plantTaskId);
        var specificItem = response.Items.Single(x => x.TaskId == specificTaskId);

        using var wire = await client.GetAsync($"/api/orchards/{seeded.OrchardId}/care-tasks/executed");
        Assert.That(wire.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var json = JsonDocument.Parse(await wire.Content.ReadAsStringAsync());
        var wireItems = json.RootElement.GetProperty("items");
        Assert.That(wireItems.GetArrayLength(), Is.EqualTo(4));
        foreach (var item in wireItems.EnumerateArray())
        {
            Assert.Multiple(() =>
            {
                Assert.That(item.GetProperty("zoneId").GetGuid(), Is.EqualTo(zone.Id));
                Assert.That(item.GetProperty("zoneName").GetString(), Is.EqualTo("Zone 1"));
                Assert.That(item.TryGetProperty("zoneCode", out _), Is.False);
                Assert.That(item.TryGetProperty("rowCode", out _), Is.False);
            });
        }

        Assert.Multiple(() =>
        {
            // Zone: row/plant/positionCode/targetPlantCount all null
            Assert.That(zoneItem.TargetScope, Is.EqualTo(CareTaskTargetScope.Zone));
            Assert.That(zoneItem.RowId, Is.Null);
            Assert.That(zoneItem.RowName, Is.Null);
            Assert.That(zoneItem.PlantId, Is.Null);
            Assert.That(zoneItem.PlantPositionCode, Is.Null);
            Assert.That(zoneItem.TargetPlantCount, Is.Null);

            // Row: rowId and rowName identify the target, with no plantId.
            Assert.That(rowItem.TargetScope, Is.EqualTo(CareTaskTargetScope.Row));
            Assert.That(rowItem.RowId, Is.EqualTo(row.Id));
            Assert.That(rowItem.RowName, Is.EqualTo("Row 1"));
            Assert.That(rowItem.PlantId, Is.Null);
            Assert.That(rowItem.PlantPositionCode, Is.Null);
            Assert.That(rowItem.TargetPlantCount, Is.Null);

            // Plant: row as above, plantId = plant, plantPositionCode = 1
            Assert.That(plantItem.TargetScope, Is.EqualTo(CareTaskTargetScope.Plant));
            Assert.That(plantItem.RowId, Is.EqualTo(row.Id));
            Assert.That(plantItem.RowName, Is.EqualTo("Row 1"));
            Assert.That(plantItem.PlantId, Is.EqualTo(plant.Id));
            Assert.That(plantItem.PlantPositionCode, Is.EqualTo(1));
            Assert.That(plantItem.TargetPlantCount, Is.Null);

            // SpecificPlants: targetPlantCount = 1, row null
            Assert.That(specificItem.TargetScope, Is.EqualTo(CareTaskTargetScope.SpecificPlants));
            Assert.That(specificItem.TargetPlantCount, Is.EqualTo(1));
            Assert.That(specificItem.RowId, Is.Null);
            Assert.That(specificItem.RowName, Is.Null);
            Assert.That(specificItem.PlantId, Is.Null);
            Assert.That(specificItem.PlantPositionCode, Is.Null);
        });
    }

    [Test]
    public async Task GetExecuted_WorkerCountAndSeason_AreProjectedWithoutPersonalData()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var seeded = await ExecutedCareTaskTestData.SeedPlantOrchardAsync(_factory, ownerId);

        ExecutedCareTaskTestData.TaskSpec[] taskSpecs =
        [
            new(
                CareTaskTargetScope.Zone,
                CareTaskStatus.Completed,
                ExecutedCareTaskTestData.BaseDay,
                ExecutedCareTaskTestData.BaseTime.AddHours(2),
                WorkerCount: 2,
                Corrective: false),
            new(
                CareTaskTargetScope.Zone,
                CareTaskStatus.Completed,
                ExecutedCareTaskTestData.BaseDay,
                ExecutedCareTaskTestData.BaseTime.AddHours(1),
                WorkerCount: 0,
                Corrective: true)
        ];

        var taskIds = await ExecutedCareTaskTestData.SeedTasksAsync(_factory, seeded, ownerId, taskSpecs);
        var routineTaskId = taskIds[0];
        var correctiveTaskId = taskIds[1];

        using var httpResponse = await client.GetAsync(ExecutedCareTaskTestData.ExecutedUrl(seeded.OrchardId));
        Assert.That(httpResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK),
            httpResponse.StatusCode == HttpStatusCode.OK ? null :
                await _factory.Services.GetRequiredService<RequestFailureDiagnostics>().DescribeResponseAsync(httpResponse));
        var rawJson = await httpResponse.Content.ReadAsStringAsync();

        var response = JsonSerializer.Deserialize<ExecutedCareTaskTestData.PaginatedResponse>(rawJson, TaskLaborCostTestData.JsonOptions)!;
        Assert.That(response.Items, Has.Count.EqualTo(2));

        var routineItem = response.Items.Single(x => x.TaskId == routineTaskId);
        var correctiveItem = response.Items.Single(x => x.TaskId == correctiveTaskId);

        Assert.Multiple(() =>
        {
            // Routine
            Assert.That(routineItem.WorkerCount, Is.EqualTo(2));
            Assert.That(routineItem.ExecutionMethod, Is.EqualTo(CareTaskExecutionMethod.Worker));
            Assert.That(routineItem.CropSeasonName, Is.EqualTo("Season 2026"));
            Assert.That(routineItem.CropSeasonId, Is.Not.Null);

            // Corrective
            Assert.That(correctiveItem.WorkerCount, Is.EqualTo(0));
            Assert.That(correctiveItem.ExecutionMethod, Is.EqualTo(CareTaskExecutionMethod.Personal));
            Assert.That(correctiveItem.CropSeasonName, Is.Null);
            Assert.That(correctiveItem.CropSeasonId, Is.Null);
            Assert.That(correctiveItem.TaskType, Is.EqualTo(CareTaskType.Corrective));

            // No personal data in raw JSON
            Assert.That(rawJson, Does.Not.Contain("Worker 1"));
            Assert.That(rawJson, Does.Not.Contain("Worker 2"));
            Assert.That(rawJson, Does.Not.Contain("phone"));
        });

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var phoneNumbers = await db.Workers
            .Where(w => w.MemberOrchardId == seeded.OrchardId)
            .Select(w => w.PhoneNumber)
            .ToListAsync();

        Assert.That(phoneNumbers, Has.Count.EqualTo(2));
        foreach (var phone in phoneNumbers)
        {
            Assert.That(rawJson, Does.Not.Contain(phone));
        }
    }

    [Test]
    public async Task GetExecuted_OrchardWithoutExecutedTasks_ReturnsEmptyPage()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var seeded = await ExecutedCareTaskTestData.SeedPlantOrchardAsync(_factory, ownerId);

        ExecutedCareTaskTestData.TaskSpec[] taskSpecs =
        [
            new(
                CareTaskTargetScope.Zone,
                CareTaskStatus.Scheduled,
                ExecutedCareTaskTestData.BaseDay,
                ExecutedCareTaskTestData.BaseTime)
        ];

        await ExecutedCareTaskTestData.SeedTasksAsync(_factory, seeded, ownerId, taskSpecs);

        var response = await ExecutedCareTaskTestData.GetExecutedAsync(client, seeded.OrchardId);

        Assert.Multiple(() =>
        {
            Assert.That(response.Items, Is.Empty);
            Assert.That(response.Metadata.TotalCount, Is.EqualTo(0));
            Assert.That(response.Metadata.TotalPages, Is.EqualTo(0));
            Assert.That(response.Metadata.HasPreviousPage, Is.False);
            Assert.That(response.Metadata.HasNextPage, Is.False);
        });
    }

    [Test]
    public async Task GetExecuted_ExcludesTasksOfOtherOrchards()
    {
        var (clientA, ownerA) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var (_, ownerB) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var (_, ownerC) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);

        var seededA1 = await ExecutedCareTaskTestData.SeedPlantOrchardAsync(_factory, ownerA);
        // MemberOrchards.OwnerId is unique (one orchard per owner), so the other orchards belong to other owners.
        var seededC1 = await ExecutedCareTaskTestData.SeedPlantOrchardAsync(_factory, ownerC);
        var seededB1 = await ExecutedCareTaskTestData.SeedPlantOrchardAsync(_factory, ownerB);

        var taskSpec = new ExecutedCareTaskTestData.TaskSpec(
            CareTaskTargetScope.Zone,
            CareTaskStatus.Completed,
            ExecutedCareTaskTestData.BaseDay,
            ExecutedCareTaskTestData.BaseTime.AddHours(1));

        var tasksA1 = await ExecutedCareTaskTestData.SeedTasksAsync(_factory, seededA1, ownerA, taskSpec);
        var tasksC1 = await ExecutedCareTaskTestData.SeedTasksAsync(_factory, seededC1, ownerC, taskSpec);
        var tasksB1 = await ExecutedCareTaskTestData.SeedTasksAsync(_factory, seededB1, ownerB, taskSpec);

        var response = await ExecutedCareTaskTestData.GetExecutedAsync(clientA, seededA1.OrchardId);

        Assert.Multiple(() =>
        {
            Assert.That(response.Metadata.TotalCount, Is.EqualTo(1));
            Assert.That(response.Items, Has.Count.EqualTo(1));
            Assert.That(response.Items[0].TaskId, Is.EqualTo(tasksA1[0]));
            Assert.That(response.Items.Any(x => x.TaskId == tasksC1[0]), Is.False);
            Assert.That(response.Items.Any(x => x.TaskId == tasksB1[0]), Is.False);
        });
    }

    [Test]
    public async Task GetExecuted_DoesNotModifyData()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var seeded = await ExecutedCareTaskTestData.SeedPlantOrchardAsync(_factory, ownerId);

        ExecutedCareTaskTestData.TaskSpec[] taskSpecs =
        [
            new(CareTaskTargetScope.Zone, CareTaskStatus.Completed, ExecutedCareTaskTestData.BaseDay, ExecutedCareTaskTestData.BaseTime.AddHours(1)),
            new(CareTaskTargetScope.Zone, CareTaskStatus.Verified, ExecutedCareTaskTestData.BaseDay, ExecutedCareTaskTestData.BaseTime.AddHours(2), LaborCost: 100000m)
        ];

        var taskIds = await ExecutedCareTaskTestData.SeedTasksAsync(_factory, seeded, ownerId, taskSpecs);
        var taskId1 = taskIds[0];
        var taskId2 = taskIds[1];

        byte[] rowVersion1Before;
        byte[] rowVersion2Before;
        int historyCountBefore;

        using (var scopeBefore = _factory.Services.CreateScope())
        {
            var dbBefore = scopeBefore.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var tasks = await dbBefore.CareTasks.AsNoTracking().Where(t => t.Id == taskId1 || t.Id == taskId2).ToListAsync();
            rowVersion1Before = tasks.Single(t => t.Id == taskId1).RowVersion;
            rowVersion2Before = tasks.Single(t => t.Id == taskId2).RowVersion;
            historyCountBefore = await dbBefore.ChangeHistories.AsNoTracking()
                .CountAsync(h => h.EntityType == "CareTask" && (h.EntityId == taskId1 || h.EntityId == taskId2));
        }

        // Call GET twice
        await ExecutedCareTaskTestData.GetExecutedAsync(client, seeded.OrchardId);
        await ExecutedCareTaskTestData.GetExecutedAsync(client, seeded.OrchardId);

        using (var scopeAfter = _factory.Services.CreateScope())
        {
            var dbAfter = scopeAfter.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var tasks = await dbAfter.CareTasks.AsNoTracking().Where(t => t.Id == taskId1 || t.Id == taskId2).ToListAsync();
            var rowVersion1After = tasks.Single(t => t.Id == taskId1).RowVersion;
            var rowVersion2After = tasks.Single(t => t.Id == taskId2).RowVersion;
            var historyCountAfter = await dbAfter.ChangeHistories.AsNoTracking()
                .CountAsync(h => h.EntityType == "CareTask" && (h.EntityId == taskId1 || h.EntityId == taskId2));

            Assert.Multiple(() =>
            {
                Assert.That(rowVersion1After, Is.EqualTo(rowVersion1Before));
                Assert.That(rowVersion2After, Is.EqualTo(rowVersion2Before));
                Assert.That(historyCountAfter, Is.EqualTo(historyCountBefore));
            });
        }
    }
}
