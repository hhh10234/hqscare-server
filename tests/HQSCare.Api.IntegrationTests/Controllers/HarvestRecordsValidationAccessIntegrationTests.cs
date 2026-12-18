using System.Net;
using System.Text;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class HarvestRecordsValidationAccessIntegrationTests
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

    private static async Task AssertValidationCodeAsync(
        HttpResponseMessage response, string field, string code)
    {
        using var doc = await AssertProblemAsync(response, HttpStatusCode.BadRequest, "Common.ValidationFailed");
        AssertValidationCode(doc, field, code);
    }

    private static void AssertValidationCode(JsonDocument doc, string field, string code)
    {
        var root = doc.RootElement;
        Assert.That(root.TryGetProperty("validationErrors", out var validationErrorsProp), Is.True, "ProblemDetails must contain validationErrors.");
        var validationErrors = validationErrorsProp.EnumerateArray().ToList();
        var matchingError = validationErrors.FirstOrDefault(e =>
            string.Equals(e.GetProperty("field").GetString(), field, StringComparison.OrdinalIgnoreCase));

        Assert.That(matchingError.ValueKind, Is.Not.EqualTo(JsonValueKind.Undefined),
            $"Must have validation error for field '{field}'.");
        Assert.That(matchingError.GetProperty("code").GetString(), Is.EqualTo(code));
    }

    private static async Task<Guid> SeedSecondSeasonInSameOrchardAsync(
        CustomWebApplicationFactory factory,
        Guid orchardId,
        Guid varietyId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var lifecycle = await db.VarietyLifecycles
            .Include(l => l.Stages)
            .ThenInclude(ls => ls.SeasonalStages)
            .FirstAsync(l => l.VarietyId == varietyId && l.IsCurrent);
        var lStage = lifecycle.Stages.First();
        var sStage = lStage.SeasonalStages.First();

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var zone2 = Zone.Create(
            orchardId,
            $"Khu 2 {suffix}",
            MonitoringReportingTestHelpers.CreatePolygon(106.3, 10.3, 106.4, 10.4));
        db.Zones.Add(zone2);
        db.Entry(zone2).SetLegacyCatalogCode("ZoneCode", $"ZN_{suffix}"[..10]);

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var season2Res = CropSeason.Create(
            zone2.Id,
            varietyId,
            lStage.Id,
            lifecycle.Id,
            sStage.Id,
            $"Season 2 {suffix}",
            today.AddDays(-30),
            baselineLifecycle: lifecycle,
            zone: zone2);
        Assert.That(season2Res.IsSuccess, Is.True, $"Create season 2 must succeed: {season2Res.Error?.Description}");

        db.CropSeasons.Add(season2Res.Value);
        await db.SaveChangesAsync();
        return season2Res.Value.Id;
    }

    [Test]
    public async Task AllOperations_WithoutToken_Return401()
    {
        var randomSeasonId = Guid.NewGuid();
        var randomRecordId = Guid.NewGuid();

        // 1. GET list
        using var getListRes = await _client.GetAsync(HarvestRecordTestData.HarvestsUrl(randomSeasonId));
        using var docGetList = await AssertProblemAsync(getListRes, HttpStatusCode.Unauthorized, "Auth.Unauthorized");
        Assert.That(docGetList, Is.Not.Null);

        // 2. GET by id
        using var getByIdRes = await _client.GetAsync(HarvestRecordTestData.HarvestUrl(randomSeasonId, randomRecordId));
        using var docGetById = await AssertProblemAsync(getByIdRes, HttpStatusCode.Unauthorized, "Auth.Unauthorized");
        Assert.That(docGetById, Is.Not.Null);

        // 3. POST
        using var postContent = new StringContent("{}", Encoding.UTF8, "application/json");
        using var postRes = await _client.PostAsync(HarvestRecordTestData.HarvestsUrl(randomSeasonId), postContent);
        using var docPost = await AssertProblemAsync(postRes, HttpStatusCode.Unauthorized, "Auth.Unauthorized");
        Assert.That(docPost, Is.Not.Null);

        // 4. PUT
        using var putContent = new StringContent("{}", Encoding.UTF8, "application/json");
        using var putRes = await _client.PutAsync(HarvestRecordTestData.HarvestUrl(randomSeasonId, randomRecordId), putContent);
        using var docPut = await AssertProblemAsync(putRes, HttpStatusCode.Unauthorized, "Auth.Unauthorized");
        Assert.That(docPut, Is.Not.Null);
    }

    [Test]
    public async Task AllOperations_CooperativeRepresentative_Return403()
    {
        var (_, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var s = await HarvestRecordTestData.SeedAsync(_factory, ownerId);

        var (coopClient, _) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.CooperativeRepresentative);

        var randomRecordId = Guid.NewGuid();
        var beforeWrites = await HarvestRecordTestData.CountWritesAsync(_factory, s.SeasonId, ownerId);

        // 1. GET list
        using var getListRes = await coopClient.GetAsync(HarvestRecordTestData.HarvestsUrl(s.SeasonId));
        using var docGetList = await AssertProblemAsync(getListRes, HttpStatusCode.Forbidden, "Auth.Forbidden");
        Assert.That(docGetList, Is.Not.Null);

        // 2. GET by id
        using var getByIdRes = await coopClient.GetAsync(HarvestRecordTestData.HarvestUrl(s.SeasonId, randomRecordId));
        using var docGetById = await AssertProblemAsync(getByIdRes, HttpStatusCode.Forbidden, "Auth.Forbidden");
        Assert.That(docGetById, Is.Not.Null);

        // 3. POST
        using var postContent = new StringContent("{}", Encoding.UTF8, "application/json");
        using var postRes = await coopClient.PostAsync(HarvestRecordTestData.HarvestsUrl(s.SeasonId), postContent);
        using var docPost = await AssertProblemAsync(postRes, HttpStatusCode.Forbidden, "Auth.Forbidden");
        Assert.That(docPost, Is.Not.Null);

        // 4. PUT
        using var putContent = new StringContent("{}", Encoding.UTF8, "application/json");
        using var putRes = await coopClient.PutAsync(HarvestRecordTestData.HarvestUrl(s.SeasonId, randomRecordId), putContent);
        using var docPut = await AssertProblemAsync(putRes, HttpStatusCode.Forbidden, "Auth.Forbidden");
        Assert.That(docPut, Is.Not.Null);

        var afterWrites = await HarvestRecordTestData.CountWritesAsync(_factory, s.SeasonId, ownerId);
        Assert.That(afterWrites, Is.EqualTo(beforeWrites));
    }

    [Test]
    public async Task AllOperations_SeasonOfAnotherOwner_Return404LikeMissingSeason()
    {
        var (clientB, ownerBId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var sB = await HarvestRecordTestData.SeedAsync(_factory, ownerBId);

        using var createResB = await HarvestRecordTestData.PostAsync(clientB, sB.SeasonId, HarvestRecordTestData.RecordBody(sB));
        Assert.That(createResB.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var recordBId = await HarvestRecordTestData.ReadCreatedIdAsync(createResB);

        var (clientA, ownerAId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);

        var missingSeasonId = Guid.NewGuid();
        var beforeWritesB = await HarvestRecordTestData.CountWritesAsync(_factory, sB.SeasonId, ownerBId);
        var beforeWritesA = await HarvestRecordTestData.CountWritesAsync(_factory, sB.SeasonId, ownerAId);

        // 1. GET list
        using var getListB = await clientA.GetAsync(HarvestRecordTestData.HarvestsUrl(sB.SeasonId));
        using var docGetListB = await AssertProblemAsync(getListB, HttpStatusCode.NotFound, "CropSeason.NotFound");

        using var getListMissing = await clientA.GetAsync(HarvestRecordTestData.HarvestsUrl(missingSeasonId));
        using var docGetListMissing = await AssertProblemAsync(getListMissing, HttpStatusCode.NotFound, "CropSeason.NotFound");

        // 2. GET by id
        using var getByIdB = await clientA.GetAsync(HarvestRecordTestData.HarvestUrl(sB.SeasonId, recordBId));
        using var docGetByIdB = await AssertProblemAsync(getByIdB, HttpStatusCode.NotFound, "CropSeason.NotFound");

        using var getByIdMissing = await clientA.GetAsync(HarvestRecordTestData.HarvestUrl(missingSeasonId, recordBId));
        using var docGetByIdMissing = await AssertProblemAsync(getByIdMissing, HttpStatusCode.NotFound, "CropSeason.NotFound");

        // 3. POST
        using var postB = await HarvestRecordTestData.PostAsync(clientA, sB.SeasonId, HarvestRecordTestData.RecordBody(sB));
        using var docPostB = await AssertProblemAsync(postB, HttpStatusCode.NotFound, "CropSeason.NotFound");

        using var postMissing = await HarvestRecordTestData.PostAsync(clientA, missingSeasonId, HarvestRecordTestData.RecordBody(sB));
        using var docPostMissing = await AssertProblemAsync(postMissing, HttpStatusCode.NotFound, "CropSeason.NotFound");

        // 4. PUT
        var (recordB, _) = await HarvestRecordTestData.ReloadAsync(_factory, recordBId);
        var putBody = new
        {
            measurementUnitId = sB.KgUnitId,
            enteredQuantity = 500m,
            correctionReason = "Reason",
            rowVersion = Convert.ToBase64String(recordB!.RowVersion)
        };

        using var putB = await HarvestRecordTestData.PutAsync(clientA, sB.SeasonId, recordBId, putBody);
        using var docPutB = await AssertProblemAsync(putB, HttpStatusCode.NotFound, "CropSeason.NotFound");

        using var putMissing = await HarvestRecordTestData.PutAsync(clientA, missingSeasonId, recordBId, putBody);
        using var docPutMissing = await AssertProblemAsync(putMissing, HttpStatusCode.NotFound, "CropSeason.NotFound");

        static List<string> PropNames(JsonDocument doc) =>
            doc.RootElement.EnumerateObject().Select(p => p.Name).OrderBy(n => n).ToList();

        Assert.Multiple(() =>
        {
            Assert.That(PropNames(docGetListB), Is.EqualTo(PropNames(docGetListMissing)));
            Assert.That(PropNames(docGetByIdB), Is.EqualTo(PropNames(docGetByIdMissing)));
            Assert.That(PropNames(docPostB), Is.EqualTo(PropNames(docPostMissing)));
            Assert.That(PropNames(docPutB), Is.EqualTo(PropNames(docPutMissing)));
        });

        var afterWritesB = await HarvestRecordTestData.CountWritesAsync(_factory, sB.SeasonId, ownerBId);
        Assert.That(afterWritesB, Is.EqualTo(beforeWritesB));

        var afterWritesA = await HarvestRecordTestData.CountWritesAsync(_factory, sB.SeasonId, ownerAId);
        Assert.That(afterWritesA, Is.EqualTo(beforeWritesA));

        var (reloadedB, _) = await HarvestRecordTestData.ReloadAsync(_factory, recordBId);
        Assert.That(reloadedB!.RowVersion, Is.EqualTo(recordB.RowVersion));
    }

    [Test]
    public async Task GetAndCorrect_RecordOfAnotherSeason_Return404()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var s = await HarvestRecordTestData.SeedAsync(_factory, ownerId);

        using var createRes = await HarvestRecordTestData.PostAsync(client, s.SeasonId, HarvestRecordTestData.RecordBody(s));
        Assert.That(createRes.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var recordId = await HarvestRecordTestData.ReadCreatedIdAsync(createRes);

        var season2Id = await SeedSecondSeasonInSameOrchardAsync(_factory, s.OrchardId, s.VarietyId);

        var (initialRecord, _) = await HarvestRecordTestData.ReloadAsync(_factory, recordId);
        Assert.That(initialRecord, Is.Not.Null);

        var beforeWrites = await HarvestRecordTestData.CountWritesAsync(_factory, s.SeasonId, ownerId);

        // GET record of season 1 via route of season 2
        using var getRes = await client.GetAsync(HarvestRecordTestData.HarvestUrl(season2Id, recordId));
        using var docGet = await AssertProblemAsync(getRes, HttpStatusCode.NotFound, "HarvestRecord.NotFound");
        Assert.That(docGet, Is.Not.Null);

        // PUT record of season 1 via route of season 2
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
            correctionReason = "Attempt cross-season update",
            rowVersion = Convert.ToBase64String(initialRecord!.RowVersion)
        };

        using var putRes = await HarvestRecordTestData.PutAsync(client, season2Id, recordId, putBody);
        using var docPut = await AssertProblemAsync(putRes, HttpStatusCode.NotFound, "HarvestRecord.NotFound");
        Assert.That(docPut, Is.Not.Null);

        var afterWrites = await HarvestRecordTestData.CountWritesAsync(_factory, s.SeasonId, ownerId);
        Assert.That(afterWrites, Is.EqualTo(beforeWrites));

        var (reloaded, _) = await HarvestRecordTestData.ReloadAsync(_factory, recordId);
        Assert.That(reloaded!.RowVersion, Is.EqualTo(initialRecord.RowVersion));
        Assert.That(reloaded.CorrectionReason, Is.EqualTo(initialRecord.CorrectionReason));
    }

    [Test]
    public async Task Create_GradeOfAnotherOrchard_Returns404()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var s = await HarvestRecordTestData.SeedAsync(_factory, ownerId);

        var (_, ownerBId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var sB = await HarvestRecordTestData.SeedAsync(_factory, ownerBId);

        var beforeWrites = await HarvestRecordTestData.CountWritesAsync(_factory, s.SeasonId, ownerId);

        var body = HarvestRecordTestData.RecordBody(
            s,
            entered: 500m,
            lines:
            [
                new { harvestGradeId = sB.GradeAId, quantityKg = 480m }
            ]);

        using var response = await HarvestRecordTestData.PostAsync(client, s.SeasonId, body);
        using var doc = await AssertProblemAsync(response, HttpStatusCode.NotFound, "HarvestGrade.NotFound");
        Assert.That(doc, Is.Not.Null);

        var afterWrites = await HarvestRecordTestData.CountWritesAsync(_factory, s.SeasonId, ownerId);
        Assert.That(afterWrites, Is.EqualTo(beforeWrites));
    }

    [Test]
    public async Task Create_GradeOfAnotherVariety_Returns400()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var s = await HarvestRecordTestData.SeedAsync(_factory, ownerId);

        var otherVarietyId = await HarvestGradeTestData.SeedVarietyAsync(_factory);
        var gradeOtherVarietyId = await HarvestGradeTestData.SeedGradeAsync(
            _factory, s.OrchardId, otherVarietyId, "Other Variety Grade", 1);

        var beforeWrites = await HarvestRecordTestData.CountWritesAsync(_factory, s.SeasonId, ownerId);

        var body = HarvestRecordTestData.RecordBody(
            s,
            entered: 500m,
            lines:
            [
                new { harvestGradeId = gradeOtherVarietyId, quantityKg = 480m }
            ]);

        using var response = await HarvestRecordTestData.PostAsync(client, s.SeasonId, body);
        using var doc = await AssertProblemAsync(response, HttpStatusCode.BadRequest, "HarvestRecord.GradeVarietyMismatch");
        Assert.That(doc, Is.Not.Null);

        var afterWrites = await HarvestRecordTestData.CountWritesAsync(_factory, s.SeasonId, ownerId);
        Assert.That(afterWrites, Is.EqualTo(beforeWrites));
    }

    [Test]
    public async Task Create_UnknownUnit_Returns404()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var s = await HarvestRecordTestData.SeedAsync(_factory, ownerId);

        var beforeWrites = await HarvestRecordTestData.CountWritesAsync(_factory, s.SeasonId, ownerId);

        var body = HarvestRecordTestData.RecordBody(s, unitId: Guid.NewGuid());
        using var response = await HarvestRecordTestData.PostAsync(client, s.SeasonId, body);
        using var doc = await AssertProblemAsync(response, HttpStatusCode.NotFound, "Unit.NotFound");
        Assert.That(doc, Is.Not.Null);

        var afterWrites = await HarvestRecordTestData.CountWritesAsync(_factory, s.SeasonId, ownerId);
        Assert.That(afterWrites, Is.EqualTo(beforeWrites));
    }

    [Test]
    public async Task Create_NonMassUnit_Returns400()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var s = await HarvestRecordTestData.SeedAsync(_factory, ownerId);

        var nonMassUnitId = await HarvestRecordTestData.SeedUnitAsync(_factory, inactive: false);

        var beforeWrites = await HarvestRecordTestData.CountWritesAsync(_factory, s.SeasonId, ownerId);

        var body = HarvestRecordTestData.RecordBody(s, unitId: nonMassUnitId);
        using var response = await HarvestRecordTestData.PostAsync(client, s.SeasonId, body);
        using var doc = await AssertProblemAsync(response, HttpStatusCode.BadRequest, "HarvestRecord.InvalidMassUnit");
        Assert.That(doc, Is.Not.Null);

        var afterWrites = await HarvestRecordTestData.CountWritesAsync(_factory, s.SeasonId, ownerId);
        Assert.That(afterWrites, Is.EqualTo(beforeWrites));
    }

    [Test]
    public async Task Create_InactiveUnit_Returns409()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var s = await HarvestRecordTestData.SeedAsync(_factory, ownerId);

        var inactiveUnitId = await HarvestRecordTestData.SeedUnitAsync(_factory, inactive: true);

        var beforeWrites = await HarvestRecordTestData.CountWritesAsync(_factory, s.SeasonId, ownerId);

        var body = HarvestRecordTestData.RecordBody(s, unitId: inactiveUnitId);
        using var response = await HarvestRecordTestData.PostAsync(client, s.SeasonId, body);
        using var doc = await AssertProblemAsync(response, HttpStatusCode.Conflict, "HarvestRecord.MeasurementUnitInactive");
        Assert.That(doc, Is.Not.Null);

        var afterWrites = await HarvestRecordTestData.CountWritesAsync(_factory, s.SeasonId, ownerId);
        Assert.That(afterWrites, Is.EqualTo(beforeWrites));
    }

    [Test]
    public async Task Create_HarvestDateTomorrow_Returns400()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var s = await HarvestRecordTestData.SeedAsync(_factory, ownerId);

        var beforeWrites = await HarvestRecordTestData.CountWritesAsync(_factory, s.SeasonId, ownerId);

        var tomorrow = HarvestRecordTestData.VietnamToday().AddDays(1);
        var body = HarvestRecordTestData.RecordBody(s, date: tomorrow);
        using var response = await HarvestRecordTestData.PostAsync(client, s.SeasonId, body);
        await AssertValidationCodeAsync(response, "harvestDate", "HarvestRecord.HarvestDate.InFuture");

        var afterWrites = await HarvestRecordTestData.CountWritesAsync(_factory, s.SeasonId, ownerId);
        Assert.That(afterWrites, Is.EqualTo(beforeWrites));
    }

    [Test]
    public async Task Create_HarvestDateBeforeSeasonStart_Returns400()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var s = await HarvestRecordTestData.SeedAsync(_factory, ownerId);

        var beforeWrites = await HarvestRecordTestData.CountWritesAsync(_factory, s.SeasonId, ownerId);

        var beforeSeason = s.SeasonStartDate.AddDays(-1);
        var body = HarvestRecordTestData.RecordBody(s, date: beforeSeason);
        using var response = await HarvestRecordTestData.PostAsync(client, s.SeasonId, body);
        using var doc = await AssertProblemAsync(response, HttpStatusCode.BadRequest, "HarvestRecord.HarvestDateBeforeSeasonStart");
        Assert.That(doc, Is.Not.Null);

        var afterWrites = await HarvestRecordTestData.CountWritesAsync(_factory, s.SeasonId, ownerId);
        Assert.That(afterWrites, Is.EqualTo(beforeWrites));
    }

    [Test]
    public async Task Create_HarvestDateEqualsSeasonStart_Returns201()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var s = await HarvestRecordTestData.SeedAsync(_factory, ownerId);

        var beforeWrites = await HarvestRecordTestData.CountWritesAsync(_factory, s.SeasonId, ownerId);

        var body = HarvestRecordTestData.RecordBody(s, date: s.SeasonStartDate);
        using var response = await HarvestRecordTestData.PostAsync(client, s.SeasonId, body);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        var id = await HarvestRecordTestData.ReadCreatedIdAsync(response);
        var (record, _) = await HarvestRecordTestData.ReloadAsync(_factory, id);
        Assert.That(record, Is.Not.Null);
        Assert.That(record!.HarvestDate, Is.EqualTo(s.SeasonStartDate));

        var afterWrites = await HarvestRecordTestData.CountWritesAsync(_factory, s.SeasonId, ownerId);
        Assert.That(afterWrites, Is.EqualTo((beforeWrites.Records + 1, beforeWrites.GradeLines + 2, beforeWrites.Histories + 1)));
    }

    [Test]
    public async Task Create_GradedPlusDiscardedAboveTotal_Returns400()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var s = await HarvestRecordTestData.SeedAsync(_factory, ownerId);

        var beforeWrites = await HarvestRecordTestData.CountWritesAsync(_factory, s.SeasonId, ownerId);

        var body = HarvestRecordTestData.RecordBody(
            s,
            entered: 100m,
            discardedKg: 10m,
            lines:
            [
                new { harvestGradeId = s.GradeAId, quantityKg = 95m }
            ]);

        using var response = await HarvestRecordTestData.PostAsync(client, s.SeasonId, body);
        using var doc = await AssertProblemAsync(response, HttpStatusCode.BadRequest, "HarvestRecord.ExceedsTotalHarvested");
        Assert.That(doc, Is.Not.Null);

        var afterWrites = await HarvestRecordTestData.CountWritesAsync(_factory, s.SeasonId, ownerId);
        Assert.That(afterWrites, Is.EqualTo(beforeWrites));
    }

    [Test]
    public async Task Create_ZeroEnteredQuantity_Returns400()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var s = await HarvestRecordTestData.SeedAsync(_factory, ownerId);

        var beforeWrites = await HarvestRecordTestData.CountWritesAsync(_factory, s.SeasonId, ownerId);

        var body = HarvestRecordTestData.RecordBody(s, entered: 0m, discardedKg: null, lines: []);
        using var response = await HarvestRecordTestData.PostAsync(client, s.SeasonId, body);
        using var doc = await AssertProblemAsync(response, HttpStatusCode.BadRequest, "HarvestRecord.EnteredQuantityMustBePositive");
        Assert.That(doc, Is.Not.Null);

        var afterWrites = await HarvestRecordTestData.CountWritesAsync(_factory, s.SeasonId, ownerId);
        Assert.That(afterWrites, Is.EqualTo(beforeWrites));
    }

    [Test]
    public async Task Create_EnteredQuantityWithFiveDecimals_Returns400()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var s = await HarvestRecordTestData.SeedAsync(_factory, ownerId);

        var beforeWrites = await HarvestRecordTestData.CountWritesAsync(_factory, s.SeasonId, ownerId);

        var body = HarvestRecordTestData.RecordBody(s, entered: 1.12345m, discardedKg: null, lines: []);
        using var response = await HarvestRecordTestData.PostAsync(client, s.SeasonId, body);
        using var doc = await AssertProblemAsync(response, HttpStatusCode.BadRequest, "HarvestRecord.EnteredQuantityScaleExceeded");
        Assert.That(doc, Is.Not.Null);

        var afterWrites = await HarvestRecordTestData.CountWritesAsync(_factory, s.SeasonId, ownerId);
        Assert.That(afterWrites, Is.EqualTo(beforeWrites));
    }

    [Test]
    public async Task Create_NegativeDiscarded_Returns400()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var s = await HarvestRecordTestData.SeedAsync(_factory, ownerId);

        var beforeWrites = await HarvestRecordTestData.CountWritesAsync(_factory, s.SeasonId, ownerId);

        var body = HarvestRecordTestData.RecordBody(s, discardedKg: -1m, lines: []);
        using var response = await HarvestRecordTestData.PostAsync(client, s.SeasonId, body);
        using var doc = await AssertProblemAsync(response, HttpStatusCode.BadRequest, "HarvestRecord.DiscardedQuantityMustBeNonNegative");
        Assert.That(doc, Is.Not.Null);

        var afterWrites = await HarvestRecordTestData.CountWritesAsync(_factory, s.SeasonId, ownerId);
        Assert.That(afterWrites, Is.EqualTo(beforeWrites));
    }

    [Test]
    public async Task Create_DuplicateGradeLines_Returns400()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var s = await HarvestRecordTestData.SeedAsync(_factory, ownerId);

        var beforeWrites = await HarvestRecordTestData.CountWritesAsync(_factory, s.SeasonId, ownerId);

        var body = new
        {
            harvestDate = HarvestRecordTestData.VietnamToday().AddDays(-1),
            measurementUnitId = s.KgUnitId,
            enteredQuantity = 150m,
            estimatedDiscardedQuantityKg = (decimal?)null,
            gradeQuantities = new[]
            {
                new { harvestGradeId = s.GradeAId, quantityKg = 100m },
                new { harvestGradeId = s.GradeAId, quantityKg = 50m }
            }
        };

        using var response = await HarvestRecordTestData.PostAsync(client, s.SeasonId, body);
        await AssertValidationCodeAsync(response, "gradeQuantities[1]", "HarvestRecord.GradeQuantitiesHarvestGradeId.Duplicate");

        var afterWrites = await HarvestRecordTestData.CountWritesAsync(_factory, s.SeasonId, ownerId);
        Assert.That(afterWrites, Is.EqualTo(beforeWrites));
    }

    [Test]
    public async Task Create_EmptyBody_ReturnsRequiredCodes()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var s = await HarvestRecordTestData.SeedAsync(_factory, ownerId);

        var beforeWrites = await HarvestRecordTestData.CountWritesAsync(_factory, s.SeasonId, ownerId);

        using var response = await HarvestRecordTestData.PostAsync(client, s.SeasonId, new { });
        using var doc = await AssertProblemAsync(response, HttpStatusCode.BadRequest, "Common.ValidationFailed");
        AssertValidationCode(doc, "harvestDate", "HarvestRecord.HarvestDate.Required");
        AssertValidationCode(doc, "measurementUnitId", "HarvestRecord.MeasurementUnitId.Required");
        AssertValidationCode(doc, "enteredQuantity", "HarvestRecord.EnteredQuantity.Required");

        var afterWrites = await HarvestRecordTestData.CountWritesAsync(_factory, s.SeasonId, ownerId);
        Assert.That(afterWrites, Is.EqualTo(beforeWrites));
    }

    [Test]
    public async Task InvalidCreateAndCorrection_PreserveOrderedErrorsForBothDuplicateGradeLines()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var seeded = await HarvestRecordTestData.SeedAsync(_factory, ownerId);
        using var saved = await HarvestRecordTestData.PostAsync(client, seeded.SeasonId, HarvestRecordTestData.RecordBody(seeded));
        Assert.That(saved.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var recordId = await HarvestRecordTestData.ReadCreatedIdAsync(saved);
        var before = await HarvestRecordTestData.CountWritesAsync(_factory, seeded.SeasonId, ownerId);

        var invalidBody = new
        {
            gradeQuantities = new[] { new { harvestGradeId = seeded.GradeAId }, new { harvestGradeId = seeded.GradeAId } }
        };

        using var create = await HarvestRecordTestData.PostAsync(client, seeded.SeasonId, invalidBody);
        using var update = await HarvestRecordTestData.PutAsync(client, seeded.SeasonId, recordId, invalidBody);
        using var createProblem = await AssertProblemAsync(create, HttpStatusCode.BadRequest, "Common.ValidationFailed");
        using var updateProblem = await AssertProblemAsync(update, HttpStatusCode.BadRequest, "Common.ValidationFailed");

        (string Field, string Code)[] common =
        [
            ("measurementUnitId", "HarvestRecord.MeasurementUnitId.Required"),
            ("enteredQuantity", "HarvestRecord.EnteredQuantity.Required"),
            ("gradeQuantities[0]", "HarvestRecord.GradeQuantitiesHarvestGradeId.Duplicate"),
            ("gradeQuantities[1]", "HarvestRecord.GradeQuantitiesHarvestGradeId.Duplicate"),
            ("gradeQuantities[0].quantityKg", "HarvestRecord.GradeQuantitiesQuantityKg.Required"),
            ("gradeQuantities[1].quantityKg", "HarvestRecord.GradeQuantitiesQuantityKg.Required")
        ];
        (string Field, string Code)[] createExpected = [("harvestDate", "HarvestRecord.HarvestDate.Required"), .. common];
        (string Field, string Code)[] updateExpected =
        [
            .. common,
            ("correctionReason", "HarvestRecord.CorrectionReason.Required"),
            ("rowVersion", "HarvestRecord.RowVersion.Required")
        ];
        var after = await HarvestRecordTestData.CountWritesAsync(_factory, seeded.SeasonId, ownerId);

        Assert.Multiple(() =>
        {
            Assert.That(ReadErrors(createProblem), Is.EqualTo(createExpected));
            Assert.That(ReadErrors(updateProblem), Is.EqualTo(updateExpected));
            Assert.That(after, Is.EqualTo(before));
        });

        static (string? Field, string? Code)[] ReadErrors(JsonDocument document) =>
            document.RootElement.GetProperty("validationErrors").EnumerateArray()
                .Select(error => (error.GetProperty("field").GetString(), error.GetProperty("code").GetString()))
                .ToArray();
    }

    [Test]
    public async Task Create_GradeLineWithoutQuantity_Returns400()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var s = await HarvestRecordTestData.SeedAsync(_factory, ownerId);

        var beforeWrites = await HarvestRecordTestData.CountWritesAsync(_factory, s.SeasonId, ownerId);

        var body = new
        {
            harvestDate = HarvestRecordTestData.VietnamToday().AddDays(-1),
            measurementUnitId = s.KgUnitId,
            enteredQuantity = 100m,
            estimatedDiscardedQuantityKg = (decimal?)null,
            gradeQuantities = new object[]
            {
                new { harvestGradeId = s.GradeAId }
            }
        };

        using var response = await HarvestRecordTestData.PostAsync(client, s.SeasonId, body);
        await AssertValidationCodeAsync(response, "gradeQuantities[0].quantityKg", "HarvestRecord.GradeQuantitiesQuantityKg.Required");

        var afterWrites = await HarvestRecordTestData.CountWritesAsync(_factory, s.SeasonId, ownerId);
        Assert.That(afterWrites, Is.EqualTo(beforeWrites));
    }

    [Test]
    public async Task Correct_MissingReason_Returns400()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var s = await HarvestRecordTestData.SeedAsync(_factory, ownerId);

        using var createRes = await HarvestRecordTestData.PostAsync(client, s.SeasonId, HarvestRecordTestData.RecordBody(s));
        Assert.That(createRes.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var recordId = await HarvestRecordTestData.ReadCreatedIdAsync(createRes);

        var (initialRecord, _) = await HarvestRecordTestData.ReloadAsync(_factory, recordId);
        Assert.That(initialRecord, Is.Not.Null);

        var beforeWrites = await HarvestRecordTestData.CountWritesAsync(_factory, s.SeasonId, ownerId);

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
            rowVersion = Convert.ToBase64String(initialRecord!.RowVersion)
        };

        using var response = await HarvestRecordTestData.PutAsync(client, s.SeasonId, recordId, putBody);
        await AssertValidationCodeAsync(response, "correctionReason", "HarvestRecord.CorrectionReason.Required");

        var afterWrites = await HarvestRecordTestData.CountWritesAsync(_factory, s.SeasonId, ownerId);
        Assert.That(afterWrites, Is.EqualTo(beforeWrites));

        var (reloaded, _) = await HarvestRecordTestData.ReloadAsync(_factory, recordId);
        Assert.That(reloaded!.RowVersion, Is.EqualTo(initialRecord.RowVersion));
        Assert.That(reloaded.CorrectionReason, Is.EqualTo(initialRecord.CorrectionReason));
    }

    [Test]
    public async Task Correct_ReasonTooLong_Returns400()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var s = await HarvestRecordTestData.SeedAsync(_factory, ownerId);

        using var createRes = await HarvestRecordTestData.PostAsync(client, s.SeasonId, HarvestRecordTestData.RecordBody(s));
        Assert.That(createRes.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var recordId = await HarvestRecordTestData.ReadCreatedIdAsync(createRes);

        var (initialRecord, _) = await HarvestRecordTestData.ReloadAsync(_factory, recordId);
        Assert.That(initialRecord, Is.Not.Null);

        var beforeWrites = await HarvestRecordTestData.CountWritesAsync(_factory, s.SeasonId, ownerId);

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
            correctionReason = new string('a', 501),
            rowVersion = Convert.ToBase64String(initialRecord!.RowVersion)
        };

        using var response = await HarvestRecordTestData.PutAsync(client, s.SeasonId, recordId, putBody);
        await AssertValidationCodeAsync(response, "correctionReason", "HarvestRecord.CorrectionReason.TooLong");

        var afterWrites = await HarvestRecordTestData.CountWritesAsync(_factory, s.SeasonId, ownerId);
        Assert.That(afterWrites, Is.EqualTo(beforeWrites));

        var (reloaded, _) = await HarvestRecordTestData.ReloadAsync(_factory, recordId);
        Assert.That(reloaded!.RowVersion, Is.EqualTo(initialRecord.RowVersion));
        Assert.That(reloaded.CorrectionReason, Is.EqualTo(initialRecord.CorrectionReason));
    }

    [Test]
    public async Task Correct_MissingRowVersion_Returns400()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var s = await HarvestRecordTestData.SeedAsync(_factory, ownerId);

        using var createRes = await HarvestRecordTestData.PostAsync(client, s.SeasonId, HarvestRecordTestData.RecordBody(s));
        Assert.That(createRes.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var recordId = await HarvestRecordTestData.ReadCreatedIdAsync(createRes);

        var (initialRecord, _) = await HarvestRecordTestData.ReloadAsync(_factory, recordId);
        Assert.That(initialRecord, Is.Not.Null);

        var beforeWrites = await HarvestRecordTestData.CountWritesAsync(_factory, s.SeasonId, ownerId);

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
            correctionReason = "Reason for correction"
        };

        using var response = await HarvestRecordTestData.PutAsync(client, s.SeasonId, recordId, putBody);
        await AssertValidationCodeAsync(response, "rowVersion", "HarvestRecord.RowVersion.Required");

        var afterWrites = await HarvestRecordTestData.CountWritesAsync(_factory, s.SeasonId, ownerId);
        Assert.That(afterWrites, Is.EqualTo(beforeWrites));

        var (reloaded, _) = await HarvestRecordTestData.ReloadAsync(_factory, recordId);
        Assert.That(reloaded!.RowVersion, Is.EqualTo(initialRecord.RowVersion));
        Assert.That(reloaded.CorrectionReason, Is.EqualTo(initialRecord.CorrectionReason));
    }

    [Test]
    public async Task Correct_ChangeToInactiveUnit_Returns409()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var s = await HarvestRecordTestData.SeedAsync(_factory, ownerId);

        using var createRes = await HarvestRecordTestData.PostAsync(client, s.SeasonId, HarvestRecordTestData.RecordBody(s));
        Assert.That(createRes.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var recordId = await HarvestRecordTestData.ReadCreatedIdAsync(createRes);

        var (initialRecord, _) = await HarvestRecordTestData.ReloadAsync(_factory, recordId);
        Assert.That(initialRecord, Is.Not.Null);

        var inactiveUnitId = await HarvestRecordTestData.SeedUnitAsync(_factory, inactive: true);

        var beforeWrites = await HarvestRecordTestData.CountWritesAsync(_factory, s.SeasonId, ownerId);

        var putBody = new
        {
            measurementUnitId = inactiveUnitId,
            enteredQuantity = 500m,
            estimatedDiscardedQuantityKg = 20m,
            gradeQuantities = new[]
            {
                new { harvestGradeId = s.GradeAId, quantityKg = 300m },
                new { harvestGradeId = s.GradeBId, quantityKg = 180m }
            },
            correctionReason = "Attempt to switch to inactive unit",
            rowVersion = Convert.ToBase64String(initialRecord!.RowVersion)
        };

        using var response = await HarvestRecordTestData.PutAsync(client, s.SeasonId, recordId, putBody);
        using var doc = await AssertProblemAsync(response, HttpStatusCode.Conflict, "HarvestRecord.MeasurementUnitInactive");
        Assert.That(doc, Is.Not.Null);

        var afterWrites = await HarvestRecordTestData.CountWritesAsync(_factory, s.SeasonId, ownerId);
        Assert.That(afterWrites, Is.EqualTo(beforeWrites));

        var (reloaded, _) = await HarvestRecordTestData.ReloadAsync(_factory, recordId);
        Assert.That(reloaded!.RowVersion, Is.EqualTo(initialRecord.RowVersion));
        Assert.That(reloaded.CorrectionReason, Is.EqualTo(initialRecord.CorrectionReason));
    }

    [Test]
    public async Task GetList_PageSizeOverLimit_Returns400()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var s = await HarvestRecordTestData.SeedAsync(_factory, ownerId);

        var beforeWrites = await HarvestRecordTestData.CountWritesAsync(_factory, s.SeasonId, ownerId);

        using var response = await client.GetAsync(HarvestRecordTestData.HarvestsUrl(s.SeasonId) + "?pageSize=101");
        await AssertValidationCodeAsync(response, "pageSize", "Common.PageSize.OutOfRange");

        var afterWrites = await HarvestRecordTestData.CountWritesAsync(_factory, s.SeasonId, ownerId);
        Assert.That(afterWrites, Is.EqualTo(beforeWrites));
    }

    [Test]
    public async Task Create_IgnoresIdentityFieldsInBody()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var s = await HarvestRecordTestData.SeedAsync(_factory, ownerId);

        var fakeZoneId = Guid.NewGuid();
        var fakeOwnerId = Guid.NewGuid();
        var fakeUserId = Guid.NewGuid();
        var fakeChangedBy = Guid.NewGuid();

        var body = new
        {
            harvestDate = HarvestRecordTestData.VietnamToday().AddDays(-1),
            measurementUnitId = s.KgUnitId,
            enteredQuantity = 500m,
            estimatedDiscardedQuantityKg = 20m,
            gradeQuantities = new[]
            {
                new { harvestGradeId = s.GradeAId, quantityKg = 300m },
                new { harvestGradeId = s.GradeBId, quantityKg = 180m }
            },
            zoneId = fakeZoneId,
            ownerId = fakeOwnerId,
            userId = fakeUserId,
            changedBy = fakeChangedBy
        };

        using var response = await HarvestRecordTestData.PostAsync(client, s.SeasonId, body);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        var id = await HarvestRecordTestData.ReadCreatedIdAsync(response);
        var (record, history) = await HarvestRecordTestData.ReloadAsync(_factory, id);

        Assert.Multiple(() =>
        {
            Assert.That(record, Is.Not.Null);
            Assert.That(record!.ZoneId, Is.EqualTo(s.ZoneId));
            Assert.That(record.ZoneId, Is.Not.EqualTo(fakeZoneId));
            Assert.That(history, Has.Count.EqualTo(1));
            Assert.That(history[0].Action, Is.EqualTo("Create"));
            Assert.That(history[0].ChangedBy, Is.EqualTo(ownerId));
            Assert.That(history[0].ChangedBy, Is.Not.EqualTo(fakeChangedBy));
            Assert.That(history[0].ChangedBy, Is.Not.EqualTo(fakeUserId));
            Assert.That(history[0].ChangedBy, Is.Not.EqualTo(fakeOwnerId));
            Assert.That(history[0].NewValues, Does.Not.Contain(fakeZoneId.ToString()));
            Assert.That(history[0].NewValues, Does.Not.Contain(fakeOwnerId.ToString()));
            Assert.That(history[0].NewValues, Does.Not.Contain(fakeUserId.ToString()));
            Assert.That(history[0].NewValues, Does.Not.Contain(fakeChangedBy.ToString()));
        });
    }
}
