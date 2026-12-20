using System.Data.SqlTypes;
using System.Net;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.HarvestRecords.Contracts;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Enums;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class HarvestRecordsIntegrationTests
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

    private static async Task<JsonDocument> AssertProblemAsync(
        HttpResponseMessage response, HttpStatusCode status, string errorCode)
    {
        Assert.That(response.StatusCode, Is.EqualTo(status));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        var rawJson = await response.Content.ReadAsStringAsync();
        var doc = JsonDocument.Parse(rawJson);
        var root = doc.RootElement;
        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("status").GetInt32(), Is.EqualTo((int)status));
            Assert.That(root.GetProperty("type").GetString(), Is.EqualTo("https://datatracker.ietf.org/doc/html/rfc9457"));
            Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo(errorCode));
            Assert.That(root.GetProperty("traceId").GetString(), Does.Match("^[0-9a-f]{32}$"));
        });
        return doc;
    }

    [Test]
    public async Task Create_KgWithGrades_Returns201WithLocationAndPersists()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var s = await HarvestRecordTestData.SeedAsync(_factory, ownerId);

        var body = HarvestRecordTestData.RecordBody(s);
        using var response = await HarvestRecordTestData.PostAsync(client, s.SeasonId, body);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        var id = await HarvestRecordTestData.ReadCreatedIdAsync(response);
        var location = response.Headers.Location?.ToString();
        Assert.That(location, Does.EndWith($"/api/crop-seasons/{s.SeasonId}/harvests/{id}"));

        var (record, history) = await HarvestRecordTestData.ReloadAsync(_factory, id);
        Assert.Multiple(() =>
        {
            Assert.That(record, Is.Not.Null);
            Assert.That(record!.CropSeasonId, Is.EqualTo(s.SeasonId));
            Assert.That(record.ZoneId, Is.EqualTo(s.ZoneId));
            Assert.That(record.MeasurementUnitId, Is.EqualTo(s.KgUnitId));
            Assert.That(record.EnteredQuantity, Is.EqualTo(500m));
            Assert.That(record.TotalHarvestedQuantity, Is.EqualTo(500m));
            Assert.That(record.EstimatedDiscardedQuantity, Is.EqualTo(20m));
            Assert.That(record.GradeQuantities, Has.Count.EqualTo(2));

            var lineA = record.GradeQuantities.FirstOrDefault(g => g.HarvestGradeId == s.GradeAId);
            Assert.That(lineA, Is.Not.Null);
            Assert.That(lineA!.Quantity, Is.EqualTo(300m));

            var lineB = record.GradeQuantities.FirstOrDefault(g => g.HarvestGradeId == s.GradeBId);
            Assert.That(lineB, Is.Not.Null);
            Assert.That(lineB!.Quantity, Is.EqualTo(180m));

            Assert.That(history, Has.Count.EqualTo(1));
            Assert.That(history[0].Action, Is.EqualTo("Create"));
            Assert.That(history[0].Reason, Is.Null);
            Assert.That(history[0].ChangedBy, Is.EqualTo(ownerId));
            Assert.That(history[0].OldValues, Is.Null);
            Assert.That(history[0].NewValues, Is.Not.Null);
        });
    }

    [Test]
    public async Task Create_TaAndTanUnits_ConvertToKilograms()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var s = await HarvestRecordTestData.SeedAsync(_factory, ownerId);

        var bodyTa = HarvestRecordTestData.RecordBody(
            s,
            entered: 2.5m,
            unitId: s.TaUnitId,
            discardedKg: null,
            lines: [new { harvestGradeId = s.GradeAId, quantityKg = 200m }]);

        using var responseTa = await HarvestRecordTestData.PostAsync(client, s.SeasonId, bodyTa);
        Assert.That(responseTa.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var idTa = await HarvestRecordTestData.ReadCreatedIdAsync(responseTa);

        var bodyTan = HarvestRecordTestData.RecordBody(
            s,
            entered: 0.3m,
            unitId: s.TanUnitId,
            discardedKg: null,
            lines: []);

        using var responseTan = await HarvestRecordTestData.PostAsync(client, s.SeasonId, bodyTan);
        Assert.That(responseTan.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var idTan = await HarvestRecordTestData.ReadCreatedIdAsync(responseTan);

        var (recordTa, _) = await HarvestRecordTestData.ReloadAsync(_factory, idTa);
        var (recordTan, _) = await HarvestRecordTestData.ReloadAsync(_factory, idTan);

        Assert.Multiple(() =>
        {
            Assert.That(recordTa, Is.Not.Null);
            Assert.That(recordTa!.MeasurementUnitId, Is.EqualTo(s.TaUnitId));
            Assert.That(recordTa.EnteredQuantity, Is.EqualTo(2.5m));
            Assert.That(recordTa.TotalHarvestedQuantity, Is.EqualTo(250m));

            Assert.That(recordTan, Is.Not.Null);
            Assert.That(recordTan!.MeasurementUnitId, Is.EqualTo(s.TanUnitId));
            Assert.That(recordTan.EnteredQuantity, Is.EqualTo(0.3m));
            Assert.That(recordTan.TotalHarvestedQuantity, Is.EqualTo(300m));
        });
    }

    [Test]
    public async Task Create_WithoutGradeLines_Succeeds()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var s = await HarvestRecordTestData.SeedAsync(_factory, ownerId);

        var body = new
        {
            harvestDate = HarvestRecordTestData.VietnamToday().AddDays(-1),
            measurementUnitId = s.KgUnitId,
            enteredQuantity = 500m,
            estimatedDiscardedQuantityKg = 20m
        };

        using var response = await HarvestRecordTestData.PostAsync(client, s.SeasonId, body);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        var id = await HarvestRecordTestData.ReadCreatedIdAsync(response);
        var (record, history) = await HarvestRecordTestData.ReloadAsync(_factory, id);

        Assert.Multiple(() =>
        {
            Assert.That(record, Is.Not.Null);
            Assert.That(record!.GradeQuantities, Has.Count.EqualTo(0));
            Assert.That(history, Has.Count.EqualTo(1));
            Assert.That(history[0].Action, Is.EqualTo("Create"));
            Assert.That(history[0].ChangedBy, Is.EqualTo(ownerId));
        });
    }

    [Test]
    public async Task Create_TwoHarvestsSameDay_BothListedNewestDateFirst()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var s = await HarvestRecordTestData.SeedAsync(_factory, ownerId);

        var date1 = HarvestRecordTestData.VietnamToday().AddDays(-1);
        var date2 = HarvestRecordTestData.VietnamToday().AddDays(-3);

        var body1 = HarvestRecordTestData.RecordBody(s, date: date1, entered: 100m, discardedKg: null, lines: []);
        using var res1 = await HarvestRecordTestData.PostAsync(client, s.SeasonId, body1);
        Assert.That(res1.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var id1 = await HarvestRecordTestData.ReadCreatedIdAsync(res1);

        var body2 = HarvestRecordTestData.RecordBody(s, date: date1, entered: 200m, discardedKg: null, lines: []);
        using var res2 = await HarvestRecordTestData.PostAsync(client, s.SeasonId, body2);
        Assert.That(res2.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var id2 = await HarvestRecordTestData.ReadCreatedIdAsync(res2);

        var body3 = HarvestRecordTestData.RecordBody(s, date: date2, entered: 300m, discardedKg: null, lines: []);
        using var res3 = await HarvestRecordTestData.PostAsync(client, s.SeasonId, body3);
        Assert.That(res3.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var id3 = await HarvestRecordTestData.ReadCreatedIdAsync(res3);

        var list = await HarvestRecordTestData.GetAsync<PaginatedList<HarvestRecordResponse>>(
            client, HarvestRecordTestData.HarvestsUrl(s.SeasonId));

        Assert.Multiple(() =>
        {
            Assert.That(list.Metadata.TotalCount, Is.EqualTo(3));
            Assert.That(list.Items, Has.Count.EqualTo(3));
            Assert.That(list.Items[0].HarvestDate, Is.EqualTo(date1));
            Assert.That(list.Items[1].HarvestDate, Is.EqualTo(date1));
            Assert.That(list.Items[2].HarvestDate, Is.EqualTo(date2));
            Assert.That(list.Items[2].Id, Is.EqualTo(id3));

            Assert.That((Guid[])[list.Items[0].Id, list.Items[1].Id], Is.EquivalentTo((Guid[])[id1, id2]));

            var sqlGuid0 = new SqlGuid(list.Items[0].Id);
            var sqlGuid1 = new SqlGuid(list.Items[1].Id);
            Assert.That(sqlGuid0.CompareTo(sqlGuid1), Is.LessThan(0));
        });
    }

    [Test]
    public async Task GetList_Paging_ReturnsRequestedPage()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var s = await HarvestRecordTestData.SeedAsync(_factory, ownerId);

        var date = HarvestRecordTestData.VietnamToday().AddDays(-1);
        for (var i = 1; i <= 3; i++)
        {
            var body = HarvestRecordTestData.RecordBody(s, date: date.AddDays(-i), entered: 100m * i, discardedKg: null, lines: []);
            using var res = await HarvestRecordTestData.PostAsync(client, s.SeasonId, body);
            Assert.That(res.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        }

        var url = $"{HarvestRecordTestData.HarvestsUrl(s.SeasonId)}?pageNumber=2&pageSize=2";
        var page = await HarvestRecordTestData.GetAsync<PaginatedList<HarvestRecordResponse>>(client, url);

        Assert.Multiple(() =>
        {
            Assert.That(page.Items, Has.Count.EqualTo(1));
            Assert.That(page.Metadata.PageNumber, Is.EqualTo(2));
            Assert.That(page.Metadata.PageSize, Is.EqualTo(2));
            Assert.That(page.Metadata.TotalCount, Is.EqualTo(3));
            Assert.That(page.Metadata.TotalPages, Is.EqualTo(2));
            Assert.That(page.Metadata.HasPreviousPage, Is.True);
            Assert.That(page.Metadata.HasNextPage, Is.False);
        });
    }

    [Test]
    public async Task GetById_ReturnsUnitGradesAndTotals()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var s = await HarvestRecordTestData.SeedAsync(_factory, ownerId);

        var body = HarvestRecordTestData.RecordBody(
            s,
            entered: 5m,
            unitId: s.TaUnitId,
            discardedKg: 20m,
            lines:
            [
                new { harvestGradeId = s.GradeBId, quantityKg = 180m },
                new { harvestGradeId = s.GradeAId, quantityKg = 300m }
            ]);

        using var response = await HarvestRecordTestData.PostAsync(client, s.SeasonId, body);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var id = await HarvestRecordTestData.ReadCreatedIdAsync(response);

        var dto = await HarvestRecordTestData.GetAsync<HarvestRecordResponse>(
            client, HarvestRecordTestData.HarvestUrl(s.SeasonId, id));

        Assert.Multiple(() =>
        {
            Assert.That(dto.Id, Is.EqualTo(id));
            Assert.That(dto.MeasurementUnitCode, Is.EqualTo("TA"));
            Assert.That(dto.MeasurementUnitName, Is.Not.Null.And.Not.Empty);
            Assert.That(dto.TotalHarvestedQuantityKg, Is.EqualTo(500m));
            Assert.That(dto.EstimatedDiscardedQuantityKg, Is.EqualTo(20m));
            Assert.That(dto.GradedQuantityKg, Is.EqualTo(480m));
            Assert.That(dto.IsCorrected, Is.False);
            Assert.That(dto.CorrectionReason, Is.Null);
            Assert.That(dto.RowVersion, Is.Not.Null.And.Not.Empty);

            Assert.That(dto.GradeQuantities, Has.Count.EqualTo(2));
            Assert.That(dto.GradeQuantities[0].HarvestGradeId, Is.EqualTo(s.GradeAId));
            Assert.That(dto.GradeQuantities[0].GradeName, Is.EqualTo("Grade A"));
            Assert.That(dto.GradeQuantities[0].GradeOrder, Is.EqualTo(1));
            Assert.That(dto.GradeQuantities[0].GradeStatus, Is.EqualTo(HarvestGradeStatus.Active));
            Assert.That(dto.GradeQuantities[0].QuantityKg, Is.EqualTo(300m));

            Assert.That(dto.GradeQuantities[1].HarvestGradeId, Is.EqualTo(s.GradeBId));
            Assert.That(dto.GradeQuantities[1].GradeName, Is.EqualTo("Grade B"));
            Assert.That(dto.GradeQuantities[1].GradeOrder, Is.EqualTo(2));
            Assert.That(dto.GradeQuantities[1].GradeStatus, Is.EqualTo(HarvestGradeStatus.Active));
            Assert.That(dto.GradeQuantities[1].QuantityKg, Is.EqualTo(180m));
        });
    }

    [Test]
    public async Task Correct_UpdatesQuantitiesAndRecordsAudit()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var s = await HarvestRecordTestData.SeedAsync(_factory, ownerId);

        var body = HarvestRecordTestData.RecordBody(s, entered: 500m, discardedKg: 20m);
        using var createRes = await HarvestRecordTestData.PostAsync(client, s.SeasonId, body);
        Assert.That(createRes.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var id = await HarvestRecordTestData.ReadCreatedIdAsync(createRes);

        var initialDto = await HarvestRecordTestData.GetAsync<HarvestRecordResponse>(
            client, HarvestRecordTestData.HarvestUrl(s.SeasonId, id));

        var putBody = new
        {
            measurementUnitId = s.KgUnitId,
            enteredQuantity = 520m,
            estimatedDiscardedQuantityKg = 10m,
            gradeQuantities = new[]
            {
                new { harvestGradeId = s.GradeAId, quantityKg = 320m },
                new { harvestGradeId = s.GradeBId, quantityKg = 180m }
            },
            correctionReason = "Re-weighed",
            rowVersion = initialDto.RowVersion
        };

        using var putRes = await HarvestRecordTestData.PutAsync(client, s.SeasonId, id, putBody);
        Assert.That(putRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var putContent = await putRes.Content.ReadAsStringAsync();
        Assert.That(putContent, Is.Empty);

        var (record, history) = await HarvestRecordTestData.ReloadAsync(_factory, id);
        Assert.Multiple(() =>
        {
            Assert.That(record, Is.Not.Null);
            Assert.That(record!.EnteredQuantity, Is.EqualTo(520m));
            Assert.That(record.TotalHarvestedQuantity, Is.EqualTo(520m));
            Assert.That(record.EstimatedDiscardedQuantity, Is.EqualTo(10m));

            var lineA = record.GradeQuantities.FirstOrDefault(g => g.HarvestGradeId == s.GradeAId);
            Assert.That(lineA, Is.Not.Null);
            Assert.That(lineA!.Quantity, Is.EqualTo(320m));

            Assert.That(history, Has.Count.EqualTo(2));
            var second = history[1];
            Assert.That(second.Action, Is.EqualTo("Update"));
            Assert.That(second.Reason, Is.EqualTo("Re-weighed"));
            Assert.That(second.ChangedBy, Is.EqualTo(ownerId));
            Assert.That(second.OldValues, Does.Contain("500"));
            Assert.That(second.NewValues, Does.Contain("520"));
        });

        var updatedDto = await HarvestRecordTestData.GetAsync<HarvestRecordResponse>(
            client, HarvestRecordTestData.HarvestUrl(s.SeasonId, id));

        Assert.Multiple(() =>
        {
            Assert.That(updatedDto.IsCorrected, Is.True);
            Assert.That(updatedDto.CorrectionReason, Is.EqualTo("Re-weighed"));
            Assert.That(updatedDto.RowVersion, Is.Not.EqualTo(initialDto.RowVersion));
        });
    }

    [Test]
    public async Task Correct_ChangeUnitAddAndRemoveGradeLines_Persists()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var s = await HarvestRecordTestData.SeedAsync(_factory, ownerId);

        var body = HarvestRecordTestData.RecordBody(s, entered: 500m, discardedKg: 20m);
        using var createRes = await HarvestRecordTestData.PostAsync(client, s.SeasonId, body);
        Assert.That(createRes.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var id = await HarvestRecordTestData.ReadCreatedIdAsync(createRes);

        var initialDto = await HarvestRecordTestData.GetAsync<HarvestRecordResponse>(
            client, HarvestRecordTestData.HarvestUrl(s.SeasonId, id));

        var gradeCId = await HarvestRecordTestData.SeedGradeAsync(_factory, s.OrchardId, s.VarietyId, "Grade C", 3);

        var putBody = new
        {
            measurementUnitId = s.TaUnitId,
            enteredQuantity = 5.2m,
            estimatedDiscardedQuantityKg = 120m,
            gradeQuantities = new[]
            {
                new { harvestGradeId = s.GradeAId, quantityKg = 300m },
                new { harvestGradeId = gradeCId, quantityKg = 100m }
            },
            correctionReason = "Change unit and grades",
            rowVersion = initialDto.RowVersion
        };

        using var putRes = await HarvestRecordTestData.PutAsync(client, s.SeasonId, id, putBody);
        Assert.That(putRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var (record, _) = await HarvestRecordTestData.ReloadAsync(_factory, id);
        Assert.Multiple(() =>
        {
            Assert.That(record, Is.Not.Null);
            Assert.That(record!.MeasurementUnitId, Is.EqualTo(s.TaUnitId));
            Assert.That(record.TotalHarvestedQuantity, Is.EqualTo(520m));
            Assert.That(record.GradeQuantities, Has.Count.EqualTo(2));

            var lineA = record.GradeQuantities.FirstOrDefault(g => g.HarvestGradeId == s.GradeAId);
            Assert.That(lineA, Is.Not.Null);
            Assert.That(lineA!.Quantity, Is.EqualTo(300m));

            var lineC = record.GradeQuantities.FirstOrDefault(g => g.HarvestGradeId == gradeCId);
            Assert.That(lineC, Is.Not.Null);
            Assert.That(lineC!.Quantity, Is.EqualTo(100m));

            var lineB = record.GradeQuantities.FirstOrDefault(g => g.HarvestGradeId == s.GradeBId);
            Assert.That(lineB, Is.Null);
        });
    }

    [Test]
    public async Task ClosedSeason_CreateReturns409ButCorrectSucceeds()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var s = await HarvestRecordTestData.SeedAsync(_factory, ownerId);

        var body = HarvestRecordTestData.RecordBody(s);
        using var createRes = await HarvestRecordTestData.PostAsync(client, s.SeasonId, body);
        Assert.That(createRes.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var id = await HarvestRecordTestData.ReadCreatedIdAsync(createRes);

        var initialDto = await HarvestRecordTestData.GetAsync<HarvestRecordResponse>(
            client, HarvestRecordTestData.HarvestUrl(s.SeasonId, id));

        var (beforeRecords, _, _) = await HarvestRecordTestData.CountWritesAsync(_factory, s.SeasonId, ownerId);

        await HarvestRecordTestData.CloseSeasonAsync(_factory, s.SeasonId);

        var newRecordBody = HarvestRecordTestData.RecordBody(s);
        using var postAfterClose = await HarvestRecordTestData.PostAsync(client, s.SeasonId, newRecordBody);
        using var doc = await AssertProblemAsync(postAfterClose, HttpStatusCode.Conflict, "HarvestRecord.SeasonClosed");

        var (afterRecords, _, _) = await HarvestRecordTestData.CountWritesAsync(_factory, s.SeasonId, ownerId);
        Assert.That(afterRecords, Is.EqualTo(beforeRecords));

        var putBody = new
        {
            measurementUnitId = s.KgUnitId,
            enteredQuantity = 500m,
            estimatedDiscardedQuantityKg = 20m,
            gradeQuantities = new[]
            {
                new { harvestGradeId = s.GradeAId, quantityKg = 300m },
                new { harvestGradeId = s.GradeBId, quantityKg = 180m }
            },
            correctionReason = "Correct after season closed",
            rowVersion = initialDto.RowVersion
        };

        using var putRes = await HarvestRecordTestData.PutAsync(client, s.SeasonId, id, putBody);
        Assert.That(putRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task Correct_KeepRetiredGradeAlreadyOnRecord_Succeeds()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var s = await HarvestRecordTestData.SeedAsync(_factory, ownerId);

        var body = HarvestRecordTestData.RecordBody(s, entered: 500m, discardedKg: 20m);
        using var createRes = await HarvestRecordTestData.PostAsync(client, s.SeasonId, body);
        Assert.That(createRes.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var id = await HarvestRecordTestData.ReadCreatedIdAsync(createRes);

        var initialDto = await HarvestRecordTestData.GetAsync<HarvestRecordResponse>(
            client, HarvestRecordTestData.HarvestUrl(s.SeasonId, id));

        await HarvestRecordTestData.RetireGradeAsync(_factory, s.GradeBId);

        var putBody = new
        {
            measurementUnitId = s.KgUnitId,
            enteredQuantity = 500m,
            estimatedDiscardedQuantityKg = 10m,
            gradeQuantities = new[]
            {
                new { harvestGradeId = s.GradeAId, quantityKg = 310m },
                new { harvestGradeId = s.GradeBId, quantityKg = 180m }
            },
            correctionReason = "Keep retired grade B",
            rowVersion = initialDto.RowVersion
        };

        using var putRes = await HarvestRecordTestData.PutAsync(client, s.SeasonId, id, putBody);
        Assert.That(putRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var (record, _) = await HarvestRecordTestData.ReloadAsync(_factory, id);
        Assert.Multiple(() =>
        {
            Assert.That(record, Is.Not.Null);
            var lineA = record!.GradeQuantities.FirstOrDefault(g => g.HarvestGradeId == s.GradeAId);
            Assert.That(lineA, Is.Not.Null);
            Assert.That(lineA!.Quantity, Is.EqualTo(310m));

            var lineB = record.GradeQuantities.FirstOrDefault(g => g.HarvestGradeId == s.GradeBId);
            Assert.That(lineB, Is.Not.Null);
            Assert.That(lineB!.Quantity, Is.EqualTo(180m));
        });
    }

    [Test]
    public async Task Correct_AddRetiredGradeNotOnRecord_Returns400()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var s = await HarvestRecordTestData.SeedAsync(_factory, ownerId);

        var body = HarvestRecordTestData.RecordBody(
            s,
            entered: 500m,
            discardedKg: 200m,
            lines: [new { harvestGradeId = s.GradeAId, quantityKg = 300m }]);

        using var createRes = await HarvestRecordTestData.PostAsync(client, s.SeasonId, body);
        Assert.That(createRes.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var id = await HarvestRecordTestData.ReadCreatedIdAsync(createRes);

        var initialDto = await HarvestRecordTestData.GetAsync<HarvestRecordResponse>(
            client, HarvestRecordTestData.HarvestUrl(s.SeasonId, id));

        var gradeCId = await HarvestRecordTestData.SeedGradeAsync(
            _factory, s.OrchardId, s.VarietyId, "Grade C", 3, retired: true);

        var putBody = new
        {
            measurementUnitId = s.KgUnitId,
            enteredQuantity = 500m,
            estimatedDiscardedQuantityKg = 150m,
            gradeQuantities = new[]
            {
                new { harvestGradeId = s.GradeAId, quantityKg = 300m },
                new { harvestGradeId = gradeCId, quantityKg = 50m }
            },
            correctionReason = "Add retired grade C",
            rowVersion = initialDto.RowVersion
        };

        using var putRes = await HarvestRecordTestData.PutAsync(client, s.SeasonId, id, putBody);
        using var doc = await AssertProblemAsync(
            putRes, HttpStatusCode.BadRequest, "HarvestRecord.RetiredGradeNotAllowedForNewSelection");

        var (record, history) = await HarvestRecordTestData.ReloadAsync(_factory, id);
        Assert.Multiple(() =>
        {
            Assert.That(record, Is.Not.Null);
            Assert.That(record!.GradeQuantities, Has.Count.EqualTo(1));
            var lineA = record.GradeQuantities.Single();
            Assert.That(lineA.HarvestGradeId, Is.EqualTo(s.GradeAId));
            Assert.That(lineA.Quantity, Is.EqualTo(300m));
            Assert.That(history, Has.Count.EqualTo(1));
        });
    }
}
