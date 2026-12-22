using System.Net;
using System.Net.Http.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Dashboards.Contracts;
using HQSCare.Application.Features.OperationalExpenses.Contracts;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class OperationalExpensesIntegrationTests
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
        await _factory.DisposeAsync();
    }

    [Test]
    public async Task Create_UnlinkedExpense_Returns201WithLocationAndPersists()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerId);

        var body = new
        {
            expenseDate = "2026-11-10",
            amount = 1500000.50m,
            category = "Transport",
            note = "Truck rental"
        };

        using var response = await OperationalExpenseTestData.PostAsync(client, orchardId, body);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        var id = await OperationalExpenseTestData.ReadCreatedIdAsync(response);
        var location = response.Headers.Location?.ToString();
        Assert.That(location, Does.EndWith($"/api/orchards/{orchardId}/operational-expenses/{id}"));

        var (expense, history) = await OperationalExpenseTestData.ReloadAsync(_factory, id);
        Assert.Multiple(() =>
        {
            Assert.That(expense.MemberOrchardId, Is.EqualTo(orchardId));
            Assert.That(expense.ExpenseDate, Is.EqualTo(new DateOnly(2026, 11, 10)));
            Assert.That(expense.Amount, Is.EqualTo(1500000.50m));
            Assert.That(expense.Category, Is.EqualTo(ExpenseCategory.Transport));
            Assert.That(expense.Note, Is.EqualTo("Truck rental"));
            Assert.That(expense.RelatedCareTaskId, Is.Null);
            Assert.That(expense.RelatedZoneId, Is.Null);
            Assert.That(expense.RelatedCropSeasonId, Is.Null);
            Assert.That(history, Has.Count.EqualTo(1));
            Assert.That(history[0].Action, Is.EqualTo("Create"));
            Assert.That(history[0].ChangedBy, Is.EqualTo(ownerId));
        });
    }

    [Test]
    public async Task Create_LinkedToZone_PersistsZoneLink()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerId);
        var zoneId = await OperationalExpenseTestData.SeedZoneAsync(_factory, orchardId);

        var body = new
        {
            expenseDate = "2026-11-10",
            amount = 500000m,
            category = "EquipmentRental",
            relatedZoneId = zoneId
        };

        using var response = await OperationalExpenseTestData.PostAsync(client, orchardId, body);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        var id = await OperationalExpenseTestData.ReadCreatedIdAsync(response);
        var (expense, _) = await OperationalExpenseTestData.ReloadAsync(_factory, id);
        Assert.Multiple(() =>
        {
            Assert.That(expense.RelatedZoneId, Is.EqualTo(zoneId));
            Assert.That(expense.RelatedCropSeasonId, Is.Null);
            Assert.That(expense.RelatedCareTaskId, Is.Null);
        });
    }

    [Test]
    public async Task Create_LinkedToActiveCropSeason_PersistsSeasonLink()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var (orchardId, _, seasonId, _, _) = await OperationalExpenseTestData.SeedOrchardWithSeasonAsync(
            _factory, ownerId, closed: false);

        var body = new
        {
            expenseDate = "2026-11-10",
            amount = 800000m,
            category = "EquipmentRental",
            relatedCropSeasonId = seasonId
        };

        using var response = await OperationalExpenseTestData.PostAsync(client, orchardId, body);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        var id = await OperationalExpenseTestData.ReadCreatedIdAsync(response);
        var (expense, _) = await OperationalExpenseTestData.ReloadAsync(_factory, id);
        Assert.Multiple(() =>
        {
            Assert.That(expense.RelatedCropSeasonId, Is.EqualTo(seasonId));
            Assert.That(expense.RelatedZoneId, Is.Null);
            Assert.That(expense.RelatedCareTaskId, Is.Null);
        });
    }

    [Test]
    public async Task Create_LinkedToClosedCropSeason_Succeeds()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var (orchardId, _, seasonId, _, _) = await OperationalExpenseTestData.SeedOrchardWithSeasonAsync(
            _factory, ownerId, closed: true);

        var body = new
        {
            expenseDate = "2026-11-10",
            amount = 300000m,
            category = "Other",
            relatedCropSeasonId = seasonId
        };

        using var response = await OperationalExpenseTestData.PostAsync(client, orchardId, body);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        var id = await OperationalExpenseTestData.ReadCreatedIdAsync(response);
        var (expense, _) = await OperationalExpenseTestData.ReloadAsync(_factory, id);
        Assert.That(expense.RelatedCropSeasonId, Is.EqualTo(seasonId));
    }

    [Test]
    public async Task Create_LinkedToCompletedCareTask_PersistsTaskLink()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerId);
        var taskId = await TaskLaborCostTestData.SeedCorrectiveTaskAsync(
            _factory, orchardId, ownerId, CareTaskStatus.Completed);

        var body = new
        {
            expenseDate = "2026-11-10",
            amount = 400000m,
            category = "ExternalService",
            relatedCareTaskId = taskId
        };

        using var response = await OperationalExpenseTestData.PostAsync(client, orchardId, body);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        var id = await OperationalExpenseTestData.ReadCreatedIdAsync(response);
        var (expense, _) = await OperationalExpenseTestData.ReloadAsync(_factory, id);
        Assert.Multiple(() =>
        {
            Assert.That(expense.RelatedCareTaskId, Is.EqualTo(taskId));
            Assert.That(expense.RelatedZoneId, Is.Null);
            Assert.That(expense.RelatedCropSeasonId, Is.Null);
        });
    }

    [Test]
    public async Task Create_LinkedToScheduledCareTask_Succeeds()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerId);
        var taskId = await TaskLaborCostTestData.SeedCorrectiveTaskAsync(
            _factory, orchardId, ownerId, CareTaskStatus.Scheduled);

        var body = new
        {
            expenseDate = "2026-11-10",
            amount = 600000m,
            category = "ExternalService",
            relatedCareTaskId = taskId
        };

        using var response = await OperationalExpenseTestData.PostAsync(client, orchardId, body);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        var id = await OperationalExpenseTestData.ReadCreatedIdAsync(response);
        var (expense, _) = await OperationalExpenseTestData.ReloadAsync(_factory, id);
        Assert.That(expense.RelatedCareTaskId, Is.EqualTo(taskId));
    }

    [Test]
    public async Task Create_NoteBlankOrPadded_StoresNullOrTrimmed()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerId);

        using var respBlank = await OperationalExpenseTestData.PostAsync(client, orchardId, new
        {
            expenseDate = "2026-11-10",
            amount = 100000m,
            category = "Transport",
            note = "   "
        });
        Assert.That(respBlank.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var idBlank = await OperationalExpenseTestData.ReadCreatedIdAsync(respBlank);

        using var respPadded = await OperationalExpenseTestData.PostAsync(client, orchardId, new
        {
            expenseDate = "2026-11-10",
            amount = 200000m,
            category = "Transport",
            note = "  Paid in cash  "
        });
        Assert.That(respPadded.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var idPadded = await OperationalExpenseTestData.ReadCreatedIdAsync(respPadded);

        using var respOmitted = await OperationalExpenseTestData.PostAsync(client, orchardId, new
        {
            expenseDate = "2026-11-10",
            amount = 300000m,
            category = "Transport"
        });
        Assert.That(respOmitted.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var idOmitted = await OperationalExpenseTestData.ReadCreatedIdAsync(respOmitted);

        var (expBlank, _) = await OperationalExpenseTestData.ReloadAsync(_factory, idBlank);
        var (expPadded, _) = await OperationalExpenseTestData.ReloadAsync(_factory, idPadded);
        var (expOmitted, _) = await OperationalExpenseTestData.ReloadAsync(_factory, idOmitted);

        Assert.Multiple(() =>
        {
            Assert.That(expBlank.Note, Is.Null);
            Assert.That(expPadded.Note, Is.EqualTo("Paid in cash"));
            Assert.That(expOmitted.Note, Is.Null);
        });
    }

    [Test]
    public async Task Create_FutureDateAndTwoDecimalAmount_StoredExactly()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerId);

        using var resp1 = await OperationalExpenseTestData.PostAsync(client, orchardId, new
        {
            expenseDate = "2099-12-31",
            amount = 0.01m,
            category = "Transport"
        });
        Assert.That(resp1.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var id1 = await OperationalExpenseTestData.ReadCreatedIdAsync(resp1);

        using var resp2 = await OperationalExpenseTestData.PostAsync(client, orchardId, new
        {
            expenseDate = "2099-12-31",
            amount = 9999999999999999.99m,
            category = "Transport"
        });
        Assert.That(resp2.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var id2 = await OperationalExpenseTestData.ReadCreatedIdAsync(resp2);

        var (exp1, _) = await OperationalExpenseTestData.ReloadAsync(_factory, id1);
        var (exp2, _) = await OperationalExpenseTestData.ReloadAsync(_factory, id2);

        Assert.Multiple(() =>
        {
            Assert.That(exp1.ExpenseDate, Is.EqualTo(new DateOnly(2099, 12, 31)));
            Assert.That(exp1.Amount, Is.EqualTo(0.01m));
            Assert.That(exp2.ExpenseDate, Is.EqualTo(new DateOnly(2099, 12, 31)));
            Assert.That(exp2.Amount, Is.EqualTo(9999999999999999.99m));
        });
    }

    [Test]
    public async Task Create_SeasonLinkedExpense_IsCountedByOrchardDashboard()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var (orchardId, _, seasonId, _, _) = await OperationalExpenseTestData.SeedOrchardWithSeasonAsync(
            _factory, ownerId, closed: false);

        using var dashBefore = await client.GetAsync("/api/dashboards/orchard-operational");
        Assert.That(dashBefore.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var beforeDto = await dashBefore.Content.ReadFromJsonAsync<OrchardOperationalDashboardResponse>(
            OperationalExpenseTestData.JsonOptions);
        Assert.That(beforeDto, Is.Not.Null);
        var beforeExpenses = beforeDto!.FinancialKpis.TotalDirectExpenses;

        using var postResp = await OperationalExpenseTestData.PostAsync(client, orchardId, new
        {
            expenseDate = "2026-11-10",
            amount = 250000.50m,
            category = "ExternalService",
            relatedCropSeasonId = seasonId
        });
        Assert.That(postResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        using var dashAfter = await client.GetAsync("/api/dashboards/orchard-operational");
        Assert.That(dashAfter.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var afterDto = await dashAfter.Content.ReadFromJsonAsync<OrchardOperationalDashboardResponse>(
            OperationalExpenseTestData.JsonOptions);
        Assert.That(afterDto, Is.Not.Null);

        Assert.That(afterDto!.FinancialKpis.TotalDirectExpenses, Is.EqualTo(beforeExpenses + 250000.50m));
    }

    [Test]
    public async Task Create_TaskLinkedExpense_IsCountedByCropSeasonRecordDetail()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var (orchardId, taskId) = await TaskLaborCostTestData.SeedRoutineTaskInActiveSeasonAsync(
            _factory, ownerId, CareTaskStatus.Completed);

        Guid seasonId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var task = await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == taskId);
            seasonId = task.CropSeasonId!.Value;
        }

        using var detailBefore = await client.GetAsync($"/api/dashboards/records/CropSeason/{seasonId}");
        Assert.That(detailBefore.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var beforeDto = await detailBefore.Content.ReadFromJsonAsync<SafeRecordDetailResponse>(
            OperationalExpenseTestData.JsonOptions);
        Assert.That(beforeDto, Is.Not.Null);
        Assert.That(beforeDto!.CropSeason, Is.Not.Null);
        var beforeExpenses = beforeDto.CropSeason!.TotalDirectExpenses;

        using var postResp = await OperationalExpenseTestData.PostAsync(client, orchardId, new
        {
            expenseDate = "2026-11-10",
            amount = 120000m,
            category = "EquipmentRental",
            relatedCareTaskId = taskId
        });
        Assert.That(postResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        using var detailAfter = await client.GetAsync($"/api/dashboards/records/CropSeason/{seasonId}");
        Assert.That(detailAfter.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var afterDto = await detailAfter.Content.ReadFromJsonAsync<SafeRecordDetailResponse>(
            OperationalExpenseTestData.JsonOptions);
        Assert.That(afterDto, Is.Not.Null);
        Assert.That(afterDto!.CropSeason, Is.Not.Null);
        Assert.That(afterDto.CropSeason!.TotalDirectExpenses, Is.EqualTo(beforeExpenses + 120000m));
    }

    [Test]
    public async Task GetById_ReturnsAllFieldsAndRelatedNames()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var (orchardId, zoneId, seasonId, zoneName, seasonName) = await OperationalExpenseTestData.SeedOrchardWithSeasonAsync(
            _factory, ownerId, closed: false);
        var taskId = await TaskLaborCostTestData.SeedCorrectiveTaskAsync(
            _factory, orchardId, ownerId, CareTaskStatus.Completed);

        using var r1 = await OperationalExpenseTestData.PostAsync(client, orchardId, new
        {
            expenseDate = "2026-11-01",
            amount = 100000m,
            category = "Transport",
            note = "Zone note",
            relatedZoneId = zoneId
        });
        Assert.That(r1.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var zoneExpId = await OperationalExpenseTestData.ReadCreatedIdAsync(r1);

        using var r2 = await OperationalExpenseTestData.PostAsync(client, orchardId, new
        {
            expenseDate = "2026-11-02",
            amount = 200000m,
            category = "EquipmentRental",
            note = "Season note",
            relatedCropSeasonId = seasonId
        });
        Assert.That(r2.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var seasonExpId = await OperationalExpenseTestData.ReadCreatedIdAsync(r2);

        using var r3 = await OperationalExpenseTestData.PostAsync(client, orchardId, new
        {
            expenseDate = "2026-11-03",
            amount = 300000m,
            category = "ExternalService",
            note = "Task note",
            relatedCareTaskId = taskId
        });
        Assert.That(r3.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var taskExpId = await OperationalExpenseTestData.ReadCreatedIdAsync(r3);

        using var resp1 = await client.GetAsync(OperationalExpenseTestData.ExpenseUrl(orchardId, zoneExpId));
        Assert.That(resp1.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var dto1 = await resp1.Content.ReadFromJsonAsync<OperationalExpenseResponse>(OperationalExpenseTestData.JsonOptions);
        Assert.That(dto1, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(dto1!.Id, Is.EqualTo(zoneExpId));
            Assert.That(dto1.ExpenseDate, Is.EqualTo(new DateOnly(2026, 11, 1)));
            Assert.That(dto1.Amount, Is.EqualTo(100000m));
            Assert.That(dto1.Category, Is.EqualTo(ExpenseCategory.Transport));
            Assert.That(dto1.Note, Is.EqualTo("Zone note"));
            Assert.That(dto1.RelatedCareTaskId, Is.Null);
            Assert.That(dto1.RelatedCareTaskType, Is.Null);
            Assert.That(dto1.RelatedCareTaskExecutionDate, Is.Null);
            Assert.That(dto1.RelatedZoneId, Is.EqualTo(zoneId));
            Assert.That(dto1.RelatedZoneName, Is.EqualTo(zoneName));
            Assert.That(dto1.RelatedCropSeasonId, Is.Null);
            Assert.That(dto1.RelatedCropSeasonName, Is.Null);
            Assert.That(dto1.RowVersion, Has.Length.EqualTo(8));
        });

        using var resp2 = await client.GetAsync(OperationalExpenseTestData.ExpenseUrl(orchardId, seasonExpId));
        Assert.That(resp2.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var dto2 = await resp2.Content.ReadFromJsonAsync<OperationalExpenseResponse>(OperationalExpenseTestData.JsonOptions);
        Assert.That(dto2, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(dto2!.Id, Is.EqualTo(seasonExpId));
            Assert.That(dto2.ExpenseDate, Is.EqualTo(new DateOnly(2026, 11, 2)));
            Assert.That(dto2.Amount, Is.EqualTo(200000m));
            Assert.That(dto2.Category, Is.EqualTo(ExpenseCategory.EquipmentRental));
            Assert.That(dto2.Note, Is.EqualTo("Season note"));
            Assert.That(dto2.RelatedCareTaskId, Is.Null);
            Assert.That(dto2.RelatedCareTaskType, Is.Null);
            Assert.That(dto2.RelatedCareTaskExecutionDate, Is.Null);
            Assert.That(dto2.RelatedZoneId, Is.Null);
            Assert.That(dto2.RelatedZoneName, Is.Null);
            Assert.That(dto2.RelatedCropSeasonId, Is.EqualTo(seasonId));
            Assert.That(dto2.RelatedCropSeasonName, Is.EqualTo(seasonName));
            Assert.That(dto2.RowVersion, Has.Length.EqualTo(8));
        });

        using var resp3 = await client.GetAsync(OperationalExpenseTestData.ExpenseUrl(orchardId, taskExpId));
        Assert.That(resp3.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var dto3 = await resp3.Content.ReadFromJsonAsync<OperationalExpenseResponse>(OperationalExpenseTestData.JsonOptions);
        Assert.That(dto3, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(dto3!.Id, Is.EqualTo(taskExpId));
            Assert.That(dto3.ExpenseDate, Is.EqualTo(new DateOnly(2026, 11, 3)));
            Assert.That(dto3.Amount, Is.EqualTo(300000m));
            Assert.That(dto3.Category, Is.EqualTo(ExpenseCategory.ExternalService));
            Assert.That(dto3.Note, Is.EqualTo("Task note"));
            Assert.That(dto3.RelatedCareTaskId, Is.EqualTo(taskId));
            Assert.That(dto3.RelatedCareTaskType, Is.EqualTo(CareTaskType.Corrective));
            Assert.That(dto3.RelatedCareTaskExecutionDate, Is.EqualTo(TaskLaborCostTestData.BaseDay));
            Assert.That(dto3.RelatedZoneId, Is.Null);
            Assert.That(dto3.RelatedZoneName, Is.Null);
            Assert.That(dto3.RelatedCropSeasonId, Is.Null);
            Assert.That(dto3.RelatedCropSeasonName, Is.Null);
            Assert.That(dto3.RowVersion, Has.Length.EqualTo(8));
        });
    }

    [Test]
    public async Task GetList_FiltersByDateRangeAndCategory_NewestFirst()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerId);

        using var r1 = await OperationalExpenseTestData.PostAsync(client, orchardId, new
        {
            expenseDate = "2026-11-01",
            amount = 100000m,
            category = "Transport"
        });
        var id1 = await OperationalExpenseTestData.ReadCreatedIdAsync(r1);

        using var r2 = await OperationalExpenseTestData.PostAsync(client, orchardId, new
        {
            expenseDate = "2026-11-05",
            amount = 200000m,
            category = "ExternalService"
        });
        var id2 = await OperationalExpenseTestData.ReadCreatedIdAsync(r2);

        using var r3 = await OperationalExpenseTestData.PostAsync(client, orchardId, new
        {
            expenseDate = "2026-11-05",
            amount = 300000m,
            category = "Transport"
        });
        var id3 = await OperationalExpenseTestData.ReadCreatedIdAsync(r3);

        using var r4 = await OperationalExpenseTestData.PostAsync(client, orchardId, new
        {
            expenseDate = "2026-11-10",
            amount = 400000m,
            category = "Transport"
        });
        var id4 = await OperationalExpenseTestData.ReadCreatedIdAsync(r4);

        using var get1 = await client.GetAsync(OperationalExpenseTestData.ExpensesUrl(orchardId));
        Assert.That(get1.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var list1 = await get1.Content.ReadFromJsonAsync<PaginatedList<OperationalExpenseResponse>>(
            OperationalExpenseTestData.JsonOptions);
        Assert.That(list1, Is.Not.Null);
        Assert.That(list1!.Items, Has.Count.EqualTo(4));

        Assert.Multiple(() =>
        {
            Assert.That(list1.Items[0].ExpenseDate, Is.EqualTo(new DateOnly(2026, 11, 10)));
            Assert.That(list1.Items[1].ExpenseDate, Is.EqualTo(new DateOnly(2026, 11, 5)));
            Assert.That(list1.Items[2].ExpenseDate, Is.EqualTo(new DateOnly(2026, 11, 5)));
            Assert.That(list1.Items[3].ExpenseDate, Is.EqualTo(new DateOnly(2026, 11, 1)));
            Assert.That(list1.Items[0].Id, Is.EqualTo(id4));
            Assert.That(list1.Items[3].Id, Is.EqualTo(id1));
        });

        using var get1Repeat = await client.GetAsync(OperationalExpenseTestData.ExpensesUrl(orchardId));
        Assert.That(get1Repeat.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var list1Repeat = await get1Repeat.Content.ReadFromJsonAsync<PaginatedList<OperationalExpenseResponse>>(
            OperationalExpenseTestData.JsonOptions);
        Assert.That(list1Repeat, Is.Not.Null);

        var idsFirst = list1.Items.Select(x => x.Id).ToList();
        var idsSecond = list1Repeat!.Items.Select(x => x.Id).ToList();
        Assert.That(idsSecond, Is.EqualTo(idsFirst));
        var middleIds = new HashSet<Guid> { list1.Items[1].Id, list1.Items[2].Id };
        Assert.That(middleIds, Is.EquivalentTo((Guid[])[id2, id3]));

        using var get2 = await client.GetAsync(
            $"{OperationalExpenseTestData.ExpensesUrl(orchardId)}?fromDate=2026-11-05&toDate=2026-11-05");
        Assert.That(get2.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var list2 = await get2.Content.ReadFromJsonAsync<PaginatedList<OperationalExpenseResponse>>(
            OperationalExpenseTestData.JsonOptions);
        Assert.That(list2, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(list2!.Items, Has.Count.EqualTo(2));
            Assert.That(list2.Items.All(x => x.ExpenseDate == new DateOnly(2026, 11, 5)), Is.True);
            Assert.That(list2.Items.Select(x => x.Id), Is.EquivalentTo((Guid[])[id2, id3]));
        });

        using var get3 = await client.GetAsync(
            $"{OperationalExpenseTestData.ExpensesUrl(orchardId)}?category=Transport");
        Assert.That(get3.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var list3 = await get3.Content.ReadFromJsonAsync<PaginatedList<OperationalExpenseResponse>>(
            OperationalExpenseTestData.JsonOptions);
        Assert.That(list3, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(list3!.Items, Has.Count.EqualTo(3));
            Assert.That(list3.Items.All(x => x.Category == ExpenseCategory.Transport), Is.True);
            Assert.That(list3.Items.Select(x => x.Id), Is.EquivalentTo((Guid[])[id1, id3, id4]));
        });

        using var get4 = await client.GetAsync(
            $"{OperationalExpenseTestData.ExpensesUrl(orchardId)}?fromDate=2026-11-02&category=Transport");
        Assert.That(get4.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var list4 = await get4.Content.ReadFromJsonAsync<PaginatedList<OperationalExpenseResponse>>(
            OperationalExpenseTestData.JsonOptions);
        Assert.That(list4, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(list4!.Items, Has.Count.EqualTo(2));
            Assert.That(list4.Items.All(x => x.Category == ExpenseCategory.Transport), Is.True);
            Assert.That(list4.Items.Select(x => x.Id), Is.EquivalentTo((Guid[])[id3, id4]));
        });
    }

    [Test]
    public async Task GetList_Paging_ReturnsPageAndTotalCount()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerId);

        using var r1 = await OperationalExpenseTestData.PostAsync(client, orchardId, new
        {
            expenseDate = "2026-11-01",
            amount = 100000m,
            category = "Transport"
        });
        var id1 = await OperationalExpenseTestData.ReadCreatedIdAsync(r1);

        using var r2 = await OperationalExpenseTestData.PostAsync(client, orchardId, new
        {
            expenseDate = "2026-11-02",
            amount = 200000m,
            category = "Transport"
        });
        var id2 = await OperationalExpenseTestData.ReadCreatedIdAsync(r2);

        using var r3 = await OperationalExpenseTestData.PostAsync(client, orchardId, new
        {
            expenseDate = "2026-11-03",
            amount = 300000m,
            category = "Transport"
        });
        var id3 = await OperationalExpenseTestData.ReadCreatedIdAsync(r3);

        using var getPage1 = await client.GetAsync(
            $"{OperationalExpenseTestData.ExpensesUrl(orchardId)}?pageSize=2");
        Assert.That(getPage1.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var page1 = await getPage1.Content.ReadFromJsonAsync<PaginatedList<OperationalExpenseResponse>>(
            OperationalExpenseTestData.JsonOptions);
        Assert.That(page1, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(page1!.Items, Has.Count.EqualTo(2));
            Assert.That(page1.Metadata.TotalCount, Is.EqualTo(3));
            Assert.That(page1.Metadata.TotalPages, Is.EqualTo(2));
            Assert.That(page1.Metadata.HasNextPage, Is.True);
            Assert.That(page1.Metadata.HasPreviousPage, Is.False);
        });

        using var getPage2 = await client.GetAsync(
            $"{OperationalExpenseTestData.ExpensesUrl(orchardId)}?pageNumber=2&pageSize=2");
        Assert.That(getPage2.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var page2 = await getPage2.Content.ReadFromJsonAsync<PaginatedList<OperationalExpenseResponse>>(
            OperationalExpenseTestData.JsonOptions);
        Assert.That(page2, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(page2!.Items, Has.Count.EqualTo(1));
            Assert.That(page2.Metadata.TotalCount, Is.EqualTo(3));
            Assert.That(page2.Metadata.TotalPages, Is.EqualTo(2));
            Assert.That(page2.Metadata.HasNextPage, Is.False);
            Assert.That(page2.Metadata.HasPreviousPage, Is.True);
        });

        var page1Ids = page1.Items.Select(x => x.Id).ToHashSet();
        var page2Ids = page2.Items.Select(x => x.Id).ToHashSet();
        Assert.That(page1Ids.Overlaps(page2Ids), Is.False);

        var allIds = new HashSet<Guid>(page1Ids);
        allIds.UnionWith(page2Ids);
        Assert.That(allIds, Is.EquivalentTo((Guid[])[id1, id2, id3]));
    }
}
