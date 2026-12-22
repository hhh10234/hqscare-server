using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Features.CareTasks.Contracts;
using HQSCare.Application.Features.Dashboards.Contracts;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class TaskLaborCostsIntegrationTests
{
    private readonly List<HttpClient> _disposables = [];
    private CustomWebApplicationFactory _factory = null!;
    private HttpClient _client = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp() => _factory = new CustomWebApplicationFactory();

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
        await TaskLaborCostTestData.DeleteVerifiedTasksAsync(_factory);
        await _factory.DisposeAsync();
    }

    [Test]
    public async Task GetLaborCost_CompletedWorkerTask_ReturnsWorkersAndWorkPeriod()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerId);
        string[] workerNames = ["Nguyễn Văn A", "Trần Thị B"];
        var taskId = await TaskLaborCostTestData.SeedCorrectiveTaskAsync(
            _factory, orchardId, ownerId, CareTaskStatus.Completed, workerNames);

        using var response = await client.GetAsync(TaskLaborCostTestData.LaborCostUrl(orchardId, taskId));
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var rawJson = await response.Content.ReadAsStringAsync();
        var dto = JsonSerializer.Deserialize<TaskLaborCostResponse>(rawJson, TaskLaborCostTestData.JsonOptions);
        Assert.That(dto, Is.Not.Null);

        Assert.Multiple(() =>
        {
            Assert.That(dto!.TaskId, Is.EqualTo(taskId));
            Assert.That(dto.TaskType, Is.EqualTo(CareTaskType.Corrective));
            Assert.That(dto.Status, Is.EqualTo(CareTaskStatus.Completed));
            Assert.That(dto.ExecutionMethod, Is.EqualTo(CareTaskExecutionMethod.Worker));
            Assert.That(dto.StartedAt, Is.EqualTo(TaskLaborCostTestData.BaseTime.AddHours(1)));
            Assert.That(dto.CompletedAt, Is.EqualTo(TaskLaborCostTestData.BaseTime.AddHours(5)));
            Assert.That(dto.TotalLaborCost, Is.Null);
            Assert.That(dto.LaborCostNote, Is.Null);
            Assert.That(dto.RowVersion, Has.Length.EqualTo(8));
            Assert.That(dto.Workers, Has.Count.EqualTo(2));
        });

        Assert.Multiple(() =>
        {
            Assert.That(dto!.Workers[0].Name, Is.EqualTo("Nguyễn Văn A"));
            Assert.That(dto.Workers[0].JoinedAt, Is.EqualTo(TaskLaborCostTestData.BaseTime.AddMinutes(10)));
            Assert.That(dto.Workers[1].Name, Is.EqualTo("Trần Thị B"));
            Assert.That(dto.Workers[1].JoinedAt, Is.EqualTo(TaskLaborCostTestData.BaseTime.AddMinutes(20)));
        });

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var phoneNumbers = await db.Workers
            .Where(w => w.MemberOrchardId == orchardId)
            .Select(w => w.PhoneNumber)
            .ToListAsync();

        Assert.That(phoneNumbers, Has.Count.EqualTo(2));
        foreach (var phone in phoneNumbers)
        {
            Assert.That(rawJson, Does.Not.Contain(phone));
        }
    }

    [Test]
    public async Task GetLaborCost_PersonalTask_ReturnsEmptyWorkerList()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerId);
        var taskId = await TaskLaborCostTestData.SeedCorrectiveTaskAsync(
            _factory, orchardId, ownerId, CareTaskStatus.Completed);

        var dto = await TaskLaborCostTestData.GetLaborCostAsync(client, orchardId, taskId);

        Assert.Multiple(() =>
        {
            Assert.That(dto.ExecutionMethod, Is.EqualTo(CareTaskExecutionMethod.Personal));
            Assert.That(dto.Workers, Is.Empty);
            Assert.That(dto.StartedAt, Is.Not.Null);
            Assert.That(dto.CompletedAt, Is.Not.Null);
        });
    }

    [Test]
    public async Task GetLaborCost_AfterRecording_ReturnsCostNoteAndNewRowVersion()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerId);
        var taskId = await TaskLaborCostTestData.SeedCorrectiveTaskAsync(
            _factory, orchardId, ownerId, CareTaskStatus.Completed);

        var initialDto = await TaskLaborCostTestData.GetLaborCostAsync(client, orchardId, taskId);
        var initialRowVersion = initialDto.RowVersion;

        var putBody = new
        {
            totalLaborCost = 350000m,
            laborCostNote = "Two workers, one day",
            rowVersion = Convert.ToBase64String(initialRowVersion)
        };

        using var putResponse = await TaskLaborCostTestData.PutLaborCostAsync(client, orchardId, taskId, putBody);
        Assert.That(putResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var putResponseBody = await putResponse.Content.ReadAsStringAsync();
        Assert.That(putResponseBody, Is.Empty);

        var updatedDto = await TaskLaborCostTestData.GetLaborCostAsync(client, orchardId, taskId);
        Assert.Multiple(() =>
        {
            Assert.That(updatedDto.TotalLaborCost, Is.EqualTo(350000m));
            Assert.That(updatedDto.LaborCostNote, Is.EqualTo("Two workers, one day"));
            Assert.That(updatedDto.RowVersion, Is.Not.EqualTo(initialRowVersion));
        });
    }

    [Test]
    public async Task RecordLaborCost_CompletedRoutineTask_RecordsCostAndNote()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var (orchardId, taskId) = await TaskLaborCostTestData.SeedRoutineTaskInActiveSeasonAsync(
            _factory, ownerId, CareTaskStatus.Completed);

        var initialDto = await TaskLaborCostTestData.GetLaborCostAsync(client, orchardId, taskId);

        var putBody = new
        {
            totalLaborCost = 1250000.50m,
            laborCostNote = "Pruning crew, paid in cash",
            rowVersion = Convert.ToBase64String(initialDto.RowVersion)
        };

        using var response = await TaskLaborCostTestData.PutLaborCostAsync(client, orchardId, taskId, putBody);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var (reloadedTask, histories) = await TaskLaborCostTestData.ReloadAsync(_factory, taskId);
        Assert.Multiple(() =>
        {
            Assert.That(reloadedTask.TotalLaborCost, Is.EqualTo(1250000.50m));
            Assert.That(reloadedTask.LaborCostNote, Is.EqualTo("Pruning crew, paid in cash"));
            Assert.That(reloadedTask.Status, Is.EqualTo(CareTaskStatus.Completed));
            Assert.That(reloadedTask.RowVersion, Is.Not.EqualTo(initialDto.RowVersion));
            Assert.That(histories, Has.Count.EqualTo(1));
        });

        var history = histories[0];
        Assert.Multiple(() =>
        {
            Assert.That(history.Action, Is.EqualTo("Update"));
            Assert.That(history.ChangedFields, Is.EqualTo("TotalLaborCost,LaborCostNote"));
            Assert.That(history.Reason, Is.Null);
        });

        using var oldDoc = JsonDocument.Parse(history.OldValues!);
        Assert.That(oldDoc.RootElement.GetProperty("TotalLaborCost").ValueKind, Is.EqualTo(JsonValueKind.Null));

        using var newDoc = JsonDocument.Parse(history.NewValues!);
        Assert.That(newDoc.RootElement.GetProperty("TotalLaborCost").GetDecimal(), Is.EqualTo(1250000.50m));
    }

    [Test]
    public async Task RecordLaborCost_VerifiedCorrectiveTask_RecordsCost()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerId);
        var taskId = await TaskLaborCostTestData.SeedCorrectiveTaskAsync(
            _factory, orchardId, ownerId, CareTaskStatus.Verified, verifiedLaborCost: null);

        var (initialTask, _) = await TaskLaborCostTestData.ReloadAsync(_factory, taskId);

        var putBody = new
        {
            totalLaborCost = 800000m,
            rowVersion = Convert.ToBase64String(initialTask.RowVersion)
        };

        using var response = await TaskLaborCostTestData.PutLaborCostAsync(client, orchardId, taskId, putBody);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var (reloadedTask, _) = await TaskLaborCostTestData.ReloadAsync(_factory, taskId);
        Assert.Multiple(() =>
        {
            Assert.That(reloadedTask.TotalLaborCost, Is.EqualTo(800000m));
            Assert.That(reloadedTask.Status, Is.EqualTo(initialTask.Status));
            Assert.That(reloadedTask.VerifiedAt, Is.EqualTo(initialTask.VerifiedAt));
            Assert.That(reloadedTask.VerifiedByUserId, Is.EqualTo(initialTask.VerifiedByUserId));
        });
    }

    [Test]
    public async Task RecordLaborCost_ZeroAmount_IsRecordedAsZero()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerId);
        var taskId = await TaskLaborCostTestData.SeedCorrectiveTaskAsync(
            _factory, orchardId, ownerId, CareTaskStatus.Completed);

        var initialDto = await TaskLaborCostTestData.GetLaborCostAsync(client, orchardId, taskId);

        var putBody = new
        {
            totalLaborCost = 0m,
            rowVersion = Convert.ToBase64String(initialDto.RowVersion)
        };

        using var response = await TaskLaborCostTestData.PutLaborCostAsync(client, orchardId, taskId, putBody);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var getDto = await TaskLaborCostTestData.GetLaborCostAsync(client, orchardId, taskId);
        Assert.That(getDto.TotalLaborCost, Is.EqualTo(0m));

        var (reloadedTask, _) = await TaskLaborCostTestData.ReloadAsync(_factory, taskId);
        Assert.That(reloadedTask.TotalLaborCost, Is.EqualTo(0m));
    }

    [Test]
    public async Task RecordLaborCost_NoteOmittedOrBlank_StoresNullNote()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerId);
        var taskA = await TaskLaborCostTestData.SeedCorrectiveTaskAsync(
            _factory, orchardId, ownerId, CareTaskStatus.Completed);
        var taskB = await TaskLaborCostTestData.SeedCorrectiveTaskAsync(
            _factory, orchardId, ownerId, CareTaskStatus.Completed);
        var taskC = await TaskLaborCostTestData.SeedCorrectiveTaskAsync(
            _factory, orchardId, ownerId, CareTaskStatus.Completed);

        var dtoA = await TaskLaborCostTestData.GetLaborCostAsync(client, orchardId, taskA);
        var dtoB = await TaskLaborCostTestData.GetLaborCostAsync(client, orchardId, taskB);
        var dtoC = await TaskLaborCostTestData.GetLaborCostAsync(client, orchardId, taskC);

        using var respA = await TaskLaborCostTestData.PutLaborCostAsync(client, orchardId, taskA, new
        {
            totalLaborCost = 100000m,
            rowVersion = Convert.ToBase64String(dtoA.RowVersion)
        });
        Assert.That(respA.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var respB = await TaskLaborCostTestData.PutLaborCostAsync(client, orchardId, taskB, new
        {
            totalLaborCost = 200000m,
            laborCostNote = "   ",
            rowVersion = Convert.ToBase64String(dtoB.RowVersion)
        });
        Assert.That(respB.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var respC = await TaskLaborCostTestData.PutLaborCostAsync(client, orchardId, taskC, new
        {
            totalLaborCost = 300000m,
            laborCostNote = "  Paid by bank transfer  ",
            rowVersion = Convert.ToBase64String(dtoC.RowVersion)
        });
        Assert.That(respC.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var (reloadedA, _) = await TaskLaborCostTestData.ReloadAsync(_factory, taskA);
        var (reloadedB, _) = await TaskLaborCostTestData.ReloadAsync(_factory, taskB);
        var (reloadedC, _) = await TaskLaborCostTestData.ReloadAsync(_factory, taskC);

        Assert.Multiple(() =>
        {
            Assert.That(reloadedA.LaborCostNote, Is.Null);
            Assert.That(reloadedB.LaborCostNote, Is.Null);
            Assert.That(reloadedC.LaborCostNote, Is.EqualTo("Paid by bank transfer"));
        });
    }

    [Test]
    public async Task RecordLaborCost_IsCountedByOrchardOperationalDashboard()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var (orchardId, taskId) = await TaskLaborCostTestData.SeedRoutineTaskInActiveSeasonAsync(
            _factory, ownerId, CareTaskStatus.Completed);

        using var dashBefore = await client.GetAsync("/api/dashboards/orchard-operational");
        Assert.That(dashBefore.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var beforeDto = await dashBefore.Content.ReadFromJsonAsync<OrchardOperationalDashboardResponse>(TaskLaborCostTestData.JsonOptions);
        Assert.That(beforeDto, Is.Not.Null);

        var before = beforeDto!.FinancialKpis.TotalRecordedLaborCost;
        var beforeCount = beforeDto.FinancialKpis.UnrecordedLaborTasksCount;
        Assert.That(beforeCount, Is.GreaterThanOrEqualTo(1));

        var taskDto = await TaskLaborCostTestData.GetLaborCostAsync(client, orchardId, taskId);
        using var putResponse = await TaskLaborCostTestData.PutLaborCostAsync(client, orchardId, taskId, new
        {
            totalLaborCost = 450000m,
            rowVersion = Convert.ToBase64String(taskDto.RowVersion)
        });
        Assert.That(putResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var dashAfter = await client.GetAsync("/api/dashboards/orchard-operational");
        Assert.That(dashAfter.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var afterDto = await dashAfter.Content.ReadFromJsonAsync<OrchardOperationalDashboardResponse>(TaskLaborCostTestData.JsonOptions);
        Assert.That(afterDto, Is.Not.Null);

        Assert.Multiple(() =>
        {
            Assert.That(afterDto!.FinancialKpis.TotalRecordedLaborCost, Is.EqualTo(before + 450000m));
            Assert.That(afterDto.FinancialKpis.UnrecordedLaborTasksCount, Is.EqualTo(beforeCount - 1));
        });
    }

    [Test]
    public async Task CorrectLaborCost_WithReason_UpdatesAmountAndKeepsPreviousAmount()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerId);
        var taskId = await TaskLaborCostTestData.SeedCorrectiveTaskAsync(
            _factory, orchardId, ownerId, CareTaskStatus.Completed);

        var dto1 = await TaskLaborCostTestData.GetLaborCostAsync(client, orchardId, taskId);
        using var put1 = await TaskLaborCostTestData.PutLaborCostAsync(client, orchardId, taskId, new
        {
            totalLaborCost = 500000m,
            rowVersion = Convert.ToBase64String(dto1.RowVersion)
        });
        Assert.That(put1.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var dto2 = await TaskLaborCostTestData.GetLaborCostAsync(client, orchardId, taskId);
        using var put2 = await TaskLaborCostTestData.PutLaborCostAsync(client, orchardId, taskId, new
        {
            totalLaborCost = 650000m,
            correctionReason = "One more worker was hired",
            rowVersion = Convert.ToBase64String(dto2.RowVersion)
        });
        Assert.That(put2.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var (task, histories) = await TaskLaborCostTestData.ReloadAsync(_factory, taskId);
        Assert.Multiple(() =>
        {
            Assert.That(task.TotalLaborCost, Is.EqualTo(650000m));
            Assert.That(histories, Has.Count.EqualTo(2));
        });

        using var old1 = JsonDocument.Parse(histories[0].OldValues!);
        using var new1 = JsonDocument.Parse(histories[0].NewValues!);
        Assert.Multiple(() =>
        {
            Assert.That(old1.RootElement.GetProperty("TotalLaborCost").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(new1.RootElement.GetProperty("TotalLaborCost").GetDecimal(), Is.EqualTo(500000m));
            Assert.That(histories[0].Reason, Is.Null);
        });

        using var old2 = JsonDocument.Parse(histories[1].OldValues!);
        using var new2 = JsonDocument.Parse(histories[1].NewValues!);
        Assert.Multiple(() =>
        {
            Assert.That(old2.RootElement.GetProperty("TotalLaborCost").GetDecimal(), Is.EqualTo(500000m));
            Assert.That(new2.RootElement.GetProperty("TotalLaborCost").GetDecimal(), Is.EqualTo(650000m));
            Assert.That(histories[1].Reason, Is.EqualTo("One more worker was hired"));
            Assert.That(histories[1].ChangedBy, Is.EqualTo(ownerId));
        });
    }

    [Test]
    public async Task CorrectLaborCost_WithoutReason_Returns400()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerId);
        var taskId = await TaskLaborCostTestData.SeedCorrectiveTaskAsync(
            _factory, orchardId, ownerId, CareTaskStatus.Completed);

        var dto1 = await TaskLaborCostTestData.GetLaborCostAsync(client, orchardId, taskId);
        using var put1 = await TaskLaborCostTestData.PutLaborCostAsync(client, orchardId, taskId, new
        {
            totalLaborCost = 500000m,
            rowVersion = Convert.ToBase64String(dto1.RowVersion)
        });
        Assert.That(put1.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var dto2 = await TaskLaborCostTestData.GetLaborCostAsync(client, orchardId, taskId);
        var expectedRowVersion = dto2.RowVersion;

        using var putWithoutReason = await TaskLaborCostTestData.PutLaborCostAsync(client, orchardId, taskId, new
        {
            totalLaborCost = 650000m,
            rowVersion = Convert.ToBase64String(expectedRowVersion)
        });
        Assert.That(putWithoutReason.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(putWithoutReason.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        using var doc1 = JsonDocument.Parse(await putWithoutReason.Content.ReadAsStringAsync());
        Assert.That(doc1.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("CareTask.LaborCostCorrectionReasonRequired"));

        using var putBlankReason = await TaskLaborCostTestData.PutLaborCostAsync(client, orchardId, taskId, new
        {
            totalLaborCost = 650000m,
            correctionReason = "   ",
            rowVersion = Convert.ToBase64String(expectedRowVersion)
        });
        Assert.That(putBlankReason.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(putBlankReason.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        using var doc2 = JsonDocument.Parse(await putBlankReason.Content.ReadAsStringAsync());
        Assert.That(doc2.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("CareTask.LaborCostCorrectionReasonRequired"));

        var (task, histories) = await TaskLaborCostTestData.ReloadAsync(_factory, taskId);
        Assert.Multiple(() =>
        {
            Assert.That(task.TotalLaborCost, Is.EqualTo(500000m));
            Assert.That(task.RowVersion, Is.EqualTo(expectedRowVersion));
            Assert.That(histories, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task CorrectLaborCost_Twice_KeepsEveryPreviousAmount()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerId);
        var taskId = await TaskLaborCostTestData.SeedCorrectiveTaskAsync(
            _factory, orchardId, ownerId, CareTaskStatus.Completed);

        var dto1 = await TaskLaborCostTestData.GetLaborCostAsync(client, orchardId, taskId);
        using var put1 = await TaskLaborCostTestData.PutLaborCostAsync(client, orchardId, taskId, new
        {
            totalLaborCost = 300000m,
            rowVersion = Convert.ToBase64String(dto1.RowVersion)
        });
        Assert.That(put1.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var dto2 = await TaskLaborCostTestData.GetLaborCostAsync(client, orchardId, taskId);
        using var put2 = await TaskLaborCostTestData.PutLaborCostAsync(client, orchardId, taskId, new
        {
            totalLaborCost = 320000m,
            correctionReason = "Overtime added",
            rowVersion = Convert.ToBase64String(dto2.RowVersion)
        });
        Assert.That(put2.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var dto3 = await TaskLaborCostTestData.GetLaborCostAsync(client, orchardId, taskId);
        using var put3 = await TaskLaborCostTestData.PutLaborCostAsync(client, orchardId, taskId, new
        {
            totalLaborCost = 310000m,
            correctionReason = "Overtime recalculated",
            rowVersion = Convert.ToBase64String(dto3.RowVersion)
        });
        Assert.That(put3.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var (task, histories) = await TaskLaborCostTestData.ReloadAsync(_factory, taskId);
        Assert.Multiple(() =>
        {
            Assert.That(task.TotalLaborCost, Is.EqualTo(310000m));
            Assert.That(histories, Has.Count.EqualTo(3));
        });

        using var old1 = JsonDocument.Parse(histories[0].OldValues!);
        using var new1 = JsonDocument.Parse(histories[0].NewValues!);
        Assert.Multiple(() =>
        {
            Assert.That(old1.RootElement.GetProperty("TotalLaborCost").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(new1.RootElement.GetProperty("TotalLaborCost").GetDecimal(), Is.EqualTo(300000m));
            Assert.That(histories[0].Reason, Is.Null);
        });

        using var old2 = JsonDocument.Parse(histories[1].OldValues!);
        using var new2 = JsonDocument.Parse(histories[1].NewValues!);
        Assert.Multiple(() =>
        {
            Assert.That(old2.RootElement.GetProperty("TotalLaborCost").GetDecimal(), Is.EqualTo(300000m));
            Assert.That(new2.RootElement.GetProperty("TotalLaborCost").GetDecimal(), Is.EqualTo(320000m));
            Assert.That(histories[1].Reason, Is.EqualTo("Overtime added"));
        });

        using var old3 = JsonDocument.Parse(histories[2].OldValues!);
        using var new3 = JsonDocument.Parse(histories[2].NewValues!);
        Assert.Multiple(() =>
        {
            Assert.That(old3.RootElement.GetProperty("TotalLaborCost").GetDecimal(), Is.EqualTo(320000m));
            Assert.That(new3.RootElement.GetProperty("TotalLaborCost").GetDecimal(), Is.EqualTo(310000m));
            Assert.That(histories[2].Reason, Is.EqualTo("Overtime recalculated"));
        });
    }

    [Test]
    public async Task CorrectLaborCost_SameAmountAndNote_Returns400()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerId);
        var taskId = await TaskLaborCostTestData.SeedCorrectiveTaskAsync(
            _factory, orchardId, ownerId, CareTaskStatus.Completed);

        var dto1 = await TaskLaborCostTestData.GetLaborCostAsync(client, orchardId, taskId);
        using var put1 = await TaskLaborCostTestData.PutLaborCostAsync(client, orchardId, taskId, new
        {
            totalLaborCost = 500000m,
            laborCostNote = "Crew A",
            rowVersion = Convert.ToBase64String(dto1.RowVersion)
        });
        Assert.That(put1.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var dto2 = await TaskLaborCostTestData.GetLaborCostAsync(client, orchardId, taskId);
        var expectedRowVersion = dto2.RowVersion;

        using var putSame = await TaskLaborCostTestData.PutLaborCostAsync(client, orchardId, taskId, new
        {
            totalLaborCost = 500000m,
            laborCostNote = "Crew A",
            correctionReason = "Check",
            rowVersion = Convert.ToBase64String(expectedRowVersion)
        });
        Assert.That(putSame.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(putSame.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        using var doc = JsonDocument.Parse(await putSame.Content.ReadAsStringAsync());
        Assert.That(doc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("CareTask.LaborCostUnchanged"));

        var (task, histories) = await TaskLaborCostTestData.ReloadAsync(_factory, taskId);
        Assert.Multiple(() =>
        {
            Assert.That(task.TotalLaborCost, Is.EqualTo(500000m));
            Assert.That(task.LaborCostNote, Is.EqualTo("Crew A"));
            Assert.That(task.RowVersion, Is.EqualTo(expectedRowVersion));
            Assert.That(histories, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task CorrectLaborCost_NoteOnly_WithReason_Succeeds()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerId);
        var taskId = await TaskLaborCostTestData.SeedCorrectiveTaskAsync(
            _factory, orchardId, ownerId, CareTaskStatus.Completed);

        var dto1 = await TaskLaborCostTestData.GetLaborCostAsync(client, orchardId, taskId);
        using var put1 = await TaskLaborCostTestData.PutLaborCostAsync(client, orchardId, taskId, new
        {
            totalLaborCost = 500000m,
            laborCostNote = "Crew A",
            rowVersion = Convert.ToBase64String(dto1.RowVersion)
        });
        Assert.That(put1.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var dto2 = await TaskLaborCostTestData.GetLaborCostAsync(client, orchardId, taskId);
        var prevRowVersion = dto2.RowVersion;

        using var put2 = await TaskLaborCostTestData.PutLaborCostAsync(client, orchardId, taskId, new
        {
            totalLaborCost = 500000m,
            laborCostNote = "Crew B",
            correctionReason = "Wrong crew noted",
            rowVersion = Convert.ToBase64String(prevRowVersion)
        });
        Assert.That(put2.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var (task, histories) = await TaskLaborCostTestData.ReloadAsync(_factory, taskId);
        Assert.Multiple(() =>
        {
            Assert.That(task.TotalLaborCost, Is.EqualTo(500000m));
            Assert.That(task.LaborCostNote, Is.EqualTo("Crew B"));
            Assert.That(task.RowVersion, Is.Not.EqualTo(prevRowVersion));
            Assert.That(histories, Has.Count.EqualTo(2));
        });

        var history = histories[1];
        using var oldDoc = JsonDocument.Parse(history.OldValues!);
        using var newDoc = JsonDocument.Parse(history.NewValues!);
        Assert.Multiple(() =>
        {
            Assert.That(oldDoc.RootElement.GetProperty("LaborCostNote").GetString(), Is.EqualTo("Crew A"));
            Assert.That(newDoc.RootElement.GetProperty("LaborCostNote").GetString(), Is.EqualTo("Crew B"));
            Assert.That(history.Reason, Is.EqualTo("Wrong crew noted"));
        });
    }

    [Test]
    public async Task CorrectLaborCost_CostSetAtVerification_RequiresReason()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerId);
        var taskId = await TaskLaborCostTestData.SeedCorrectiveTaskAsync(
            _factory, orchardId, ownerId, CareTaskStatus.Verified, verifiedLaborCost: 50000m);

        var dto = await TaskLaborCostTestData.GetLaborCostAsync(client, orchardId, taskId);
        Assert.That(dto.TotalLaborCost, Is.EqualTo(50000m));
        var rowVersion = dto.RowVersion;

        using var putNoReason = await TaskLaborCostTestData.PutLaborCostAsync(client, orchardId, taskId, new
        {
            totalLaborCost = 70000m,
            rowVersion = Convert.ToBase64String(rowVersion)
        });
        Assert.That(putNoReason.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(putNoReason.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        using var doc = JsonDocument.Parse(await putNoReason.Content.ReadAsStringAsync());
        Assert.That(doc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("CareTask.LaborCostCorrectionReasonRequired"));

        using var putWithReason = await TaskLaborCostTestData.PutLaborCostAsync(client, orchardId, taskId, new
        {
            totalLaborCost = 70000m,
            correctionReason = "Tip included",
            rowVersion = Convert.ToBase64String(rowVersion)
        });
        Assert.That(putWithReason.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var (task, histories) = await TaskLaborCostTestData.ReloadAsync(_factory, taskId);
        Assert.Multiple(() =>
        {
            Assert.That(task.TotalLaborCost, Is.EqualTo(70000m));
            Assert.That(histories, Has.Count.EqualTo(1));
        });

        var history = histories[0];
        using var oldDoc = JsonDocument.Parse(history.OldValues!);
        using var newDoc = JsonDocument.Parse(history.NewValues!);
        Assert.Multiple(() =>
        {
            Assert.That(oldDoc.RootElement.GetProperty("TotalLaborCost").GetDecimal(), Is.EqualTo(50000m));
            Assert.That(newDoc.RootElement.GetProperty("TotalLaborCost").GetDecimal(), Is.EqualTo(70000m));
            Assert.That(history.Reason, Is.EqualTo("Tip included"));
        });
    }
}
