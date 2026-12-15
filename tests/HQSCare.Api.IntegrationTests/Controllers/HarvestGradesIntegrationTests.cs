using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Features.HarvestGrades.Contracts;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class HarvestGradesIntegrationTests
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
    public async Task Create_ValidGrade_Returns201WithLocationAndPersists()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var seeded = await HarvestGradeTestData.SeedOrchardAsync(_factory, ownerId);

        var body = new
        {
            gradeName = "Grade A",
            gradeOrder = 1,
            description = "Export"
        };

        var url = HarvestGradeTestData.GradesUrl(seeded.OrchardId, seeded.VarietyId);
        using var response = await client.PostAsJsonAsync(url, body, HarvestGradeTestData.JsonOptions);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        var id = await HarvestGradeTestData.ReadCreatedIdAsync(response);
        var location = response.Headers.Location?.ToString();
        Assert.That(location, Does.EndWith($"/api/orchards/{seeded.OrchardId}/varieties/{seeded.VarietyId}/harvest-grades/{id}"));

        var (grade, history) = await HarvestGradeTestData.ReloadAsync(_factory, id);
        Assert.Multiple(() =>
        {
            Assert.That(grade, Is.Not.Null);
            Assert.That(grade!.MemberOrchardId, Is.EqualTo(seeded.OrchardId));
            Assert.That(grade.VarietyId, Is.EqualTo(seeded.VarietyId));
            Assert.That(grade.GradeName, Is.EqualTo("Grade A"));
            Assert.That(grade.GradeOrder, Is.EqualTo(1));
            Assert.That(grade.Description, Is.EqualTo("Export"));
            Assert.That(grade.Status, Is.EqualTo(HarvestGradeStatus.Active));
            Assert.That(history, Has.Count.EqualTo(1));
            Assert.That(history[0].Action, Is.EqualTo("Create"));
            Assert.That(history[0].ChangedBy, Is.EqualTo(ownerId));
            Assert.That(history[0].OldValues, Is.Null);
            Assert.That(history[0].NewValues, Does.Contain("Grade A"));
        });
    }

    [Test]
    public async Task Create_TrimsNameAndBlankDescription()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var seeded = await HarvestGradeTestData.SeedOrchardAsync(_factory, ownerId);

        var body = new
        {
            gradeName = "  Grade B  ",
            gradeOrder = 2,
            description = "   "
        };

        var url = HarvestGradeTestData.GradesUrl(seeded.OrchardId, seeded.VarietyId);
        using var response = await client.PostAsJsonAsync(url, body, HarvestGradeTestData.JsonOptions);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        var id = await HarvestGradeTestData.ReadCreatedIdAsync(response);
        var (grade, _) = await HarvestGradeTestData.ReloadAsync(_factory, id);
        Assert.Multiple(() =>
        {
            Assert.That(grade, Is.Not.Null);
            Assert.That(grade!.GradeName, Is.EqualTo("Grade B"));
            Assert.That(grade.Description, Is.Null);
        });
    }

    [Test]
    public async Task GetById_ReturnsAllFields()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var seeded = await HarvestGradeTestData.SeedOrchardAsync(_factory, ownerId);

        var body = new
        {
            gradeName = "Grade Detail",
            gradeOrder = 3,
            description = "Detail Description"
        };

        var url = HarvestGradeTestData.GradesUrl(seeded.OrchardId, seeded.VarietyId);
        using var response = await client.PostAsJsonAsync(url, body, HarvestGradeTestData.JsonOptions);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        var id = await HarvestGradeTestData.ReadCreatedIdAsync(response);
        var dto = await HarvestGradeTestData.GetAsync<HarvestGradeResponse>(
            client, HarvestGradeTestData.GradeUrl(seeded.OrchardId, seeded.VarietyId, id));

        Assert.Multiple(() =>
        {
            Assert.That(dto.Id, Is.EqualTo(id));
            Assert.That(dto.VarietyId, Is.EqualTo(seeded.VarietyId));
            Assert.That(dto.GradeName, Is.EqualTo("Grade Detail"));
            Assert.That(dto.GradeOrder, Is.EqualTo(3));
            Assert.That(dto.Description, Is.EqualTo("Detail Description"));
            Assert.That(dto.Status, Is.EqualTo(HarvestGradeStatus.Active));
            Assert.That(dto.IsUsed, Is.False);
            Assert.That(dto.RowVersion, Is.Not.Null);
            Assert.That(dto.RowVersion, Has.Length.EqualTo(8));
        });
    }

    [Test]
    public async Task GetList_OrdersByGradeOrderThenName_AndReportsIsUsed()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var seeded = await HarvestGradeTestData.SeedOrchardAsync(_factory, ownerId);

        var idC = await HarvestGradeTestData.SeedGradeAsync(_factory, seeded.OrchardId, seeded.VarietyId, "Grade C", 2);
        var idB = await HarvestGradeTestData.SeedGradeAsync(_factory, seeded.OrchardId, seeded.VarietyId, "Grade B", 1);
        var idA = await HarvestGradeTestData.SeedGradeAsync(_factory, seeded.OrchardId, seeded.VarietyId, "Grade A", 2);

        await HarvestGradeTestData.MarkGradeUsedAsync(_factory, seeded, idB);

        var list = await HarvestGradeTestData.GetAsync<List<HarvestGradeResponse>>(
            client, HarvestGradeTestData.GradesUrl(seeded.OrchardId, seeded.VarietyId));

        Assert.Multiple(() =>
        {
            Assert.That(list.Select(g => g.Id), Is.EqualTo(new[] { idB, idA, idC }));
            Assert.That(list[0].IsUsed, Is.True);
            Assert.That(list[1].IsUsed, Is.False);
            Assert.That(list[2].IsUsed, Is.False);
        });
    }

    [Test]
    public async Task GetList_StatusFilter_ReturnsOnlyMatching()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var seeded = await HarvestGradeTestData.SeedOrchardAsync(_factory, ownerId);

        var idActive = await HarvestGradeTestData.SeedGradeAsync(
            _factory, seeded.OrchardId, seeded.VarietyId, "Active Grade", 1, retired: false);
        var idRetired = await HarvestGradeTestData.SeedGradeAsync(
            _factory, seeded.OrchardId, seeded.VarietyId, "Retired Grade", 2, retired: true);

        var activeList = await HarvestGradeTestData.GetAsync<List<HarvestGradeResponse>>(
            client, HarvestGradeTestData.GradesUrl(seeded.OrchardId, seeded.VarietyId) + "?status=Active");
        Assert.Multiple(() =>
        {
            Assert.That(activeList, Has.Count.EqualTo(1));
            Assert.That(activeList[0].Id, Is.EqualTo(idActive));
        });

        var retiredList = await HarvestGradeTestData.GetAsync<List<HarvestGradeResponse>>(
            client, HarvestGradeTestData.GradesUrl(seeded.OrchardId, seeded.VarietyId) + "?status=Retired");
        Assert.Multiple(() =>
        {
            Assert.That(retiredList, Has.Count.EqualTo(1));
            Assert.That(retiredList[0].Id, Is.EqualTo(idRetired));
        });

        var allList = await HarvestGradeTestData.GetAsync<List<HarvestGradeResponse>>(
            client, HarvestGradeTestData.GradesUrl(seeded.OrchardId, seeded.VarietyId));
        Assert.That(allList, Has.Count.EqualTo(2));
    }

    [Test]
    public async Task GetList_ExcludesOtherVarietyAndInactiveVarietyStillReadable()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var seeded = await HarvestGradeTestData.SeedOrchardAsync(_factory, ownerId);

        var otherVarietyId = await HarvestGradeTestData.SeedVarietyAsync(_factory, active: true);
        var grade1Id = await HarvestGradeTestData.SeedGradeAsync(_factory, seeded.OrchardId, seeded.VarietyId, "Grade V1", 1);
        var gradeOtherId = await HarvestGradeTestData.SeedGradeAsync(_factory, seeded.OrchardId, otherVarietyId, "Grade V2", 1);

        var list1 = await HarvestGradeTestData.GetAsync<List<HarvestGradeResponse>>(
            client, HarvestGradeTestData.GradesUrl(seeded.OrchardId, seeded.VarietyId));
        Assert.Multiple(() =>
        {
            Assert.That(list1.Select(g => g.Id), Does.Contain(grade1Id));
            Assert.That(list1.Select(g => g.Id), Does.Not.Contain(gradeOtherId));
        });

        await HarvestGradeTestData.RetireVarietyAsync(_factory, seeded.VarietyId);

        var listAfterRetire = await HarvestGradeTestData.GetAsync<List<HarvestGradeResponse>>(
            client, HarvestGradeTestData.GradesUrl(seeded.OrchardId, seeded.VarietyId));
        Assert.That(listAfterRetire.Select(g => g.Id), Does.Contain(grade1Id));
    }

    [Test]
    public async Task Update_ValidRequest_UpdatesAndAudits()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var seeded = await HarvestGradeTestData.SeedOrchardAsync(_factory, ownerId);

        var gradeId = await HarvestGradeTestData.SeedGradeAsync(
            _factory, seeded.OrchardId, seeded.VarietyId, "Old Name", 1, description: "Old Desc");
        var initialDto = await HarvestGradeTestData.GetAsync<HarvestGradeResponse>(
            client, HarvestGradeTestData.GradeUrl(seeded.OrchardId, seeded.VarietyId, gradeId));
        var rowVersionBase64 = Convert.ToBase64String(initialDto.RowVersion);

        var putBody = new
        {
            gradeName = "New Name",
            gradeOrder = 5,
            description = "New Desc",
            rowVersion = rowVersionBase64
        };

        using var putResp = await client.PutAsJsonAsync(
            HarvestGradeTestData.GradeUrl(seeded.OrchardId, seeded.VarietyId, gradeId), putBody, HarvestGradeTestData.JsonOptions);
        Assert.That(putResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var bodyStr = await putResp.Content.ReadAsStringAsync();
        Assert.That(bodyStr, Is.Empty);

        var (updatedGrade, history) = await HarvestGradeTestData.ReloadAsync(_factory, gradeId);
        Assert.Multiple(() =>
        {
            Assert.That(updatedGrade, Is.Not.Null);
            Assert.That(updatedGrade!.GradeName, Is.EqualTo("New Name"));
            Assert.That(updatedGrade.GradeOrder, Is.EqualTo(5));
            Assert.That(updatedGrade.Description, Is.EqualTo("New Desc"));
            var updateHistory = history.Single(h => h.Action == "Update");
            Assert.That(updateHistory.OldValues, Does.Contain("Old Name"));
            Assert.That(updateHistory.NewValues, Does.Contain("New Name"));
        });

        var newDto = await HarvestGradeTestData.GetAsync<HarvestGradeResponse>(
            client, HarvestGradeTestData.GradeUrl(seeded.OrchardId, seeded.VarietyId, gradeId));
        Assert.That(newDto.RowVersion, Is.Not.EqualTo(initialDto.RowVersion));
    }

    [Test]
    public async Task Update_RetiredGrade_UpdatesAndKeepsRetired()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var seeded = await HarvestGradeTestData.SeedOrchardAsync(_factory, ownerId);

        var gradeId = await HarvestGradeTestData.SeedGradeAsync(
            _factory, seeded.OrchardId, seeded.VarietyId, "Retired Original", 1, retired: true);
        var dto = await HarvestGradeTestData.GetAsync<HarvestGradeResponse>(
            client, HarvestGradeTestData.GradeUrl(seeded.OrchardId, seeded.VarietyId, gradeId));

        var putBody = new
        {
            gradeName = "Retired Renamed",
            gradeOrder = 2,
            description = (string?)null,
            rowVersion = Convert.ToBase64String(dto.RowVersion)
        };

        using var putResp = await client.PutAsJsonAsync(
            HarvestGradeTestData.GradeUrl(seeded.OrchardId, seeded.VarietyId, gradeId), putBody, HarvestGradeTestData.JsonOptions);
        Assert.That(putResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var (grade, _) = await HarvestGradeTestData.ReloadAsync(_factory, gradeId);
        Assert.Multiple(() =>
        {
            Assert.That(grade, Is.Not.Null);
            Assert.That(grade!.Status, Is.EqualTo(HarvestGradeStatus.Retired));
            Assert.That(grade.GradeName, Is.EqualTo("Retired Renamed"));
        });
    }

    [Test]
    public async Task Update_DuplicateNameOfAnotherGrade_Returns409()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var seeded = await HarvestGradeTestData.SeedOrchardAsync(_factory, ownerId);

        var gradeAId = await HarvestGradeTestData.SeedGradeAsync(
            _factory, seeded.OrchardId, seeded.VarietyId, "Grade A", 1);
        await HarvestGradeTestData.SeedGradeAsync(
            _factory, seeded.OrchardId, seeded.VarietyId, "Grade B", 2);

        var (gradesBefore, historyBefore) = await HarvestGradeTestData.CountWritesAsync(
            _factory, seeded.OrchardId, ownerId);

        var dtoA = await HarvestGradeTestData.GetAsync<HarvestGradeResponse>(
            client, HarvestGradeTestData.GradeUrl(seeded.OrchardId, seeded.VarietyId, gradeAId));

        var putBody = new
        {
            gradeName = "GRADE B",
            gradeOrder = 1,
            description = (string?)null,
            rowVersion = Convert.ToBase64String(dtoA.RowVersion)
        };

        using var putResp = await client.PutAsJsonAsync(
            HarvestGradeTestData.GradeUrl(seeded.OrchardId, seeded.VarietyId, gradeAId), putBody, HarvestGradeTestData.JsonOptions);
        await AssertProblemDetailsAsync(putResp, HttpStatusCode.Conflict, "HarvestGrade.DuplicateName");

        var (gradeA, _) = await HarvestGradeTestData.ReloadAsync(_factory, gradeAId);
        Assert.That(gradeA!.GradeName, Is.EqualTo("Grade A"));

        var (gradesAfter, historyAfter) = await HarvestGradeTestData.CountWritesAsync(
            _factory, seeded.OrchardId, ownerId);
        Assert.Multiple(() =>
        {
            Assert.That(gradesAfter, Is.EqualTo(gradesBefore));
            Assert.That(historyAfter, Is.EqualTo(historyBefore));
        });
    }

    [Test]
    public async Task Retire_ActiveGrade_RetiresAndAudits()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var seeded = await HarvestGradeTestData.SeedOrchardAsync(_factory, ownerId);

        var gradeId = await HarvestGradeTestData.SeedGradeAsync(
            _factory, seeded.OrchardId, seeded.VarietyId, "Grade To Retire", 1);
        var dto = await HarvestGradeTestData.GetAsync<HarvestGradeResponse>(
            client, HarvestGradeTestData.GradeUrl(seeded.OrchardId, seeded.VarietyId, gradeId));

        var postBody = new
        {
            rowVersion = Convert.ToBase64String(dto.RowVersion)
        };

        using var resp = await client.PostAsJsonAsync(
            HarvestGradeTestData.RetireUrl(seeded.OrchardId, seeded.VarietyId, gradeId), postBody, HarvestGradeTestData.JsonOptions);
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await resp.Content.ReadAsStringAsync(), Is.Empty);

        var (grade, history) = await HarvestGradeTestData.ReloadAsync(_factory, gradeId);
        Assert.Multiple(() =>
        {
            Assert.That(grade, Is.Not.Null);
            Assert.That(grade!.Status, Is.EqualTo(HarvestGradeStatus.Retired));
            var statusHistory = history.Single(h => h.Action == "StatusChange");
            Assert.That(statusHistory.ChangedFields, Is.EqualTo("Status"));
            Assert.That(statusHistory.OldValues, Does.Contain("Active"));
            Assert.That(statusHistory.NewValues, Does.Contain("Retired"));
        });
    }

    [Test]
    public async Task Retire_Twice_SecondReturns409AlreadyRetired()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var seeded = await HarvestGradeTestData.SeedOrchardAsync(_factory, ownerId);

        var gradeId = await HarvestGradeTestData.SeedGradeAsync(
            _factory, seeded.OrchardId, seeded.VarietyId, "Grade Double Retire", 1);
        var dto1 = await HarvestGradeTestData.GetAsync<HarvestGradeResponse>(
            client, HarvestGradeTestData.GradeUrl(seeded.OrchardId, seeded.VarietyId, gradeId));

        var postBody1 = new
        {
            rowVersion = Convert.ToBase64String(dto1.RowVersion)
        };
        using var resp1 = await client.PostAsJsonAsync(
            HarvestGradeTestData.RetireUrl(seeded.OrchardId, seeded.VarietyId, gradeId), postBody1, HarvestGradeTestData.JsonOptions);
        Assert.That(resp1.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var dto2 = await HarvestGradeTestData.GetAsync<HarvestGradeResponse>(
            client, HarvestGradeTestData.GradeUrl(seeded.OrchardId, seeded.VarietyId, gradeId));
        var postBody2 = new
        {
            rowVersion = Convert.ToBase64String(dto2.RowVersion)
        };

        using var resp2 = await client.PostAsJsonAsync(
            HarvestGradeTestData.RetireUrl(seeded.OrchardId, seeded.VarietyId, gradeId), postBody2, HarvestGradeTestData.JsonOptions);
        await AssertProblemDetailsAsync(resp2, HttpStatusCode.Conflict, "HarvestGrade.AlreadyRetired");

        var (_, history) = await HarvestGradeTestData.ReloadAsync(_factory, gradeId);
        Assert.That(history.Count(h => h.Action == "StatusChange"), Is.EqualTo(1));
    }

    [Test]
    public async Task Delete_UnusedGrade_RemovesAndAudits()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var seeded = await HarvestGradeTestData.SeedOrchardAsync(_factory, ownerId);

        var gradeId = await HarvestGradeTestData.SeedGradeAsync(
            _factory, seeded.OrchardId, seeded.VarietyId, "Grade To Delete", 1);
        var dto = await HarvestGradeTestData.GetAsync<HarvestGradeResponse>(
            client, HarvestGradeTestData.GradeUrl(seeded.OrchardId, seeded.VarietyId, gradeId));
        var rowVersionBase64 = Convert.ToBase64String(dto.RowVersion);

        using var resp = await client.DeleteAsync(
            HarvestGradeTestData.DeleteUrl(seeded.OrchardId, seeded.VarietyId, gradeId, rowVersionBase64));
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await resp.Content.ReadAsStringAsync(), Is.Empty);

        var (grade, history) = await HarvestGradeTestData.ReloadAsync(_factory, gradeId);
        Assert.Multiple(() =>
        {
            Assert.That(grade, Is.Null);
            var deleteHistory = history.Single(h => h.Action == "Delete");
            Assert.That(deleteHistory.NewValues, Is.Null);
            Assert.That(deleteHistory.OldValues, Does.Contain("Grade To Delete"));
        });
    }

    [Test]
    public async Task Delete_RetiredUnusedGrade_Removes()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var seeded = await HarvestGradeTestData.SeedOrchardAsync(_factory, ownerId);

        var gradeId = await HarvestGradeTestData.SeedGradeAsync(
            _factory, seeded.OrchardId, seeded.VarietyId, "Retired To Delete", 1, retired: true);
        var dto = await HarvestGradeTestData.GetAsync<HarvestGradeResponse>(
            client, HarvestGradeTestData.GradeUrl(seeded.OrchardId, seeded.VarietyId, gradeId));
        var rowVersionBase64 = Convert.ToBase64String(dto.RowVersion);

        using var resp = await client.DeleteAsync(
            HarvestGradeTestData.DeleteUrl(seeded.OrchardId, seeded.VarietyId, gradeId, rowVersionBase64));
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var (grade, _) = await HarvestGradeTestData.ReloadAsync(_factory, gradeId);
        Assert.That(grade, Is.Null);
    }

    [Test]
    public async Task Delete_UsedGrade_Returns409AndKeepsGrade()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var seeded = await HarvestGradeTestData.SeedOrchardAsync(_factory, ownerId);

        var gradeId = await HarvestGradeTestData.SeedGradeAsync(
            _factory, seeded.OrchardId, seeded.VarietyId, "Used Grade", 1);
        await HarvestGradeTestData.MarkGradeUsedAsync(_factory, seeded, gradeId);

        var dto = await HarvestGradeTestData.GetAsync<HarvestGradeResponse>(
            client, HarvestGradeTestData.GradeUrl(seeded.OrchardId, seeded.VarietyId, gradeId));
        var rowVersionBase64 = Convert.ToBase64String(dto.RowVersion);

        using var resp = await client.DeleteAsync(
            HarvestGradeTestData.DeleteUrl(seeded.OrchardId, seeded.VarietyId, gradeId, rowVersionBase64));
        await AssertProblemDetailsAsync(resp, HttpStatusCode.Conflict, "HarvestGrade.CannotDeleteReferenced");

        var (grade, history) = await HarvestGradeTestData.ReloadAsync(_factory, gradeId);
        Assert.Multiple(() =>
        {
            Assert.That(grade, Is.Not.Null);
            Assert.That(history.Any(h => h.Action == "Delete"), Is.False);
        });
    }

    [Test]
    public async Task Create_DuplicateOfRetiredGradeIgnoringCase_Returns409()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var seeded = await HarvestGradeTestData.SeedOrchardAsync(_factory, ownerId);

        await HarvestGradeTestData.SeedGradeAsync(
            _factory, seeded.OrchardId, seeded.VarietyId, "Grade A", 1, retired: true);

        var (gradesBefore, _) = await HarvestGradeTestData.CountWritesAsync(
            _factory, seeded.OrchardId, ownerId);

        var postBody = new
        {
            gradeName = "grade a",
            gradeOrder = 2
        };

        var url = HarvestGradeTestData.GradesUrl(seeded.OrchardId, seeded.VarietyId);
        using var resp = await client.PostAsJsonAsync(url, postBody, HarvestGradeTestData.JsonOptions);
        await AssertProblemDetailsAsync(resp, HttpStatusCode.Conflict, "HarvestGrade.DuplicateName");

        var (gradesAfter, _) = await HarvestGradeTestData.CountWritesAsync(
            _factory, seeded.OrchardId, ownerId);
        Assert.That(gradesAfter, Is.EqualTo(gradesBefore));
    }

    [Test]
    public async Task Create_FiftyFirstGrade_Returns409LimitExceeded()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var seeded = await HarvestGradeTestData.SeedOrchardAsync(_factory, ownerId);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            for (var i = 1; i <= 40; i++)
            {
                var g = HarvestGrade.Create(seeded.OrchardId, seeded.VarietyId, $"Grade Active {i:D2}", i).Value;
                db.HarvestGrades.Add(g);
            }

            for (var i = 1; i <= 10; i++)
            {
                var g = HarvestGrade.Create(seeded.OrchardId, seeded.VarietyId, $"Grade Retired {i:D2}", 40 + i).Value;
                var retireRes = g.Retire();
                Assert.That(retireRes.IsSuccess, Is.True);
                db.HarvestGrades.Add(g);
            }

            await db.SaveChangesAsync();
        }

        var postBody = new
        {
            gradeName = "Grade 51",
            gradeOrder = 51
        };

        var url = HarvestGradeTestData.GradesUrl(seeded.OrchardId, seeded.VarietyId);
        using var resp = await client.PostAsJsonAsync(url, postBody, HarvestGradeTestData.JsonOptions);
        await AssertProblemDetailsAsync(resp, HttpStatusCode.Conflict, "HarvestGrade.LimitExceeded");

        var (gradesCount, _) = await HarvestGradeTestData.CountWritesAsync(_factory, seeded.OrchardId, ownerId);
        Assert.That(gradesCount, Is.EqualTo(50));

        // Boundary: 49 seeded on orchard 2 (other owner), 50th POST succeeds (201)
        var (client2, owner2Id) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var seeded2 = await HarvestGradeTestData.SeedOrchardAsync(_factory, owner2Id);

        using (var scope2 = _factory.Services.CreateScope())
        {
            var db2 = scope2.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            for (var i = 1; i <= 49; i++)
            {
                var g = HarvestGrade.Create(seeded2.OrchardId, seeded2.VarietyId, $"Grade O2 {i:D2}", i).Value;
                db2.HarvestGrades.Add(g);
            }

            await db2.SaveChangesAsync();
        }

        var postBody2 = new
        {
            gradeName = "Grade 50 on O2",
            gradeOrder = 50
        };
        var url2 = HarvestGradeTestData.GradesUrl(seeded2.OrchardId, seeded2.VarietyId);
        using var resp2 = await client2.PostAsJsonAsync(url2, postBody2, HarvestGradeTestData.JsonOptions);
        Assert.That(resp2.StatusCode, Is.EqualTo(HttpStatusCode.Created));
    }

    [Test]
    public async Task Create_InactiveVariety_Returns409_ButExistingGradeEditable()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var seeded = await HarvestGradeTestData.SeedOrchardAsync(_factory, ownerId);

        var gradeId = await HarvestGradeTestData.SeedGradeAsync(
            _factory, seeded.OrchardId, seeded.VarietyId, "Existing Grade", 1);

        await HarvestGradeTestData.RetireVarietyAsync(_factory, seeded.VarietyId);

        var postBody = new
        {
            gradeName = "New Grade",
            gradeOrder = 2
        };

        var url = HarvestGradeTestData.GradesUrl(seeded.OrchardId, seeded.VarietyId);
        using var resp = await client.PostAsJsonAsync(url, postBody, HarvestGradeTestData.JsonOptions);
        await AssertProblemDetailsAsync(resp, HttpStatusCode.Conflict, "Variety.Inactive");

        var dto = await HarvestGradeTestData.GetAsync<HarvestGradeResponse>(
            client, HarvestGradeTestData.GradeUrl(seeded.OrchardId, seeded.VarietyId, gradeId));

        var putBody = new
        {
            gradeName = "Existing Grade Renamed",
            gradeOrder = 1,
            description = "Updated",
            rowVersion = Convert.ToBase64String(dto.RowVersion)
        };

        using var putResp = await client.PutAsJsonAsync(
            HarvestGradeTestData.GradeUrl(seeded.OrchardId, seeded.VarietyId, gradeId), putBody, HarvestGradeTestData.JsonOptions);
        Assert.That(putResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    private static async Task AssertProblemDetailsAsync(
        HttpResponseMessage response,
        HttpStatusCode expectedStatus,
        string expectedErrorCode)
    {
        Assert.That(response.StatusCode, Is.EqualTo(expectedStatus));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(doc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(expectedErrorCode));
    }
}
