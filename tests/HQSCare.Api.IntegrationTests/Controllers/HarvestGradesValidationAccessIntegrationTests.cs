using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Features.HarvestGrades.Contracts;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Enums;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class HarvestGradesValidationAccessIntegrationTests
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

    private static async Task AssertValidationErrorAsync(
        HttpResponseMessage response, string? field, string code)
    {
        using var doc = await AssertProblemAsync(response, HttpStatusCode.BadRequest, "Common.ValidationFailed");
        var root = doc.RootElement;
        Assert.That(root.TryGetProperty("validationErrors", out var validationErrorsProp), Is.True, "ProblemDetails must contain validationErrors.");
        var validationErrors = validationErrorsProp.EnumerateArray().ToList();
        if (field is null)
        {
            Assert.That(validationErrors.Any(e => e.GetProperty("code").GetString() == code), Is.True,
                $"Must have validation error with code '{code}'.");
        }
        else
        {
            var matchingError = validationErrors.FirstOrDefault(e =>
                string.Equals(e.GetProperty("field").GetString(), field, StringComparison.OrdinalIgnoreCase));

            Assert.That(matchingError.ValueKind, Is.Not.EqualTo(JsonValueKind.Undefined),
                $"Must have validation error for field '{field}'.");
            Assert.That(matchingError.GetProperty("code").GetString(), Is.EqualTo(code));
        }
    }

    [Test]
    public async Task HarvestGrades_Anonymous_Returns401()
    {
        var randomOrchardId = Guid.NewGuid();
        var randomVarietyId = Guid.NewGuid();
        var randomGradeId = Guid.NewGuid();

        using var getListRes = await _client.GetAsync(HarvestGradeTestData.GradesUrl(randomOrchardId, randomVarietyId));
        using var docGetList = await AssertProblemAsync(getListRes, HttpStatusCode.Unauthorized, "Auth.Unauthorized");

        using var getByIdRes = await _client.GetAsync(HarvestGradeTestData.GradeUrl(randomOrchardId, randomVarietyId, randomGradeId));
        using var docGetById = await AssertProblemAsync(getByIdRes, HttpStatusCode.Unauthorized, "Auth.Unauthorized");

        using var postContent = new StringContent(
            """{"gradeName":"Grade A","gradeOrder":1}""",
            Encoding.UTF8, "application/json");
        using var postRes = await _client.PostAsync(HarvestGradeTestData.GradesUrl(randomOrchardId, randomVarietyId), postContent);
        using var docPost = await AssertProblemAsync(postRes, HttpStatusCode.Unauthorized, "Auth.Unauthorized");

        using var putContent = new StringContent(
            """{"gradeName":"Grade A","gradeOrder":1,"rowVersion":"AAAAAAAAAAA="}""",
            Encoding.UTF8, "application/json");
        using var putRes = await _client.PutAsync(HarvestGradeTestData.GradeUrl(randomOrchardId, randomVarietyId, randomGradeId), putContent);
        using var docPut = await AssertProblemAsync(putRes, HttpStatusCode.Unauthorized, "Auth.Unauthorized");

        using var retireContent = new StringContent(
            """{"rowVersion":"AAAAAAAAAAA="}""",
            Encoding.UTF8, "application/json");
        using var retireRes = await _client.PostAsync(HarvestGradeTestData.RetireUrl(randomOrchardId, randomVarietyId, randomGradeId), retireContent);
        using var docRetire = await AssertProblemAsync(retireRes, HttpStatusCode.Unauthorized, "Auth.Unauthorized");

        using var deleteRes = await _client.DeleteAsync(HarvestGradeTestData.DeleteUrl(randomOrchardId, randomVarietyId, randomGradeId, "AAAAAAAAAAA="));
        using var docDelete = await AssertProblemAsync(deleteRes, HttpStatusCode.Unauthorized, "Auth.Unauthorized");
    }

    [Test]
    public async Task HarvestGrades_CooperativeRepresentative_Returns403()
    {
        var (_, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var seeded = await HarvestGradeTestData.SeedOrchardAsync(_factory, ownerId);
        var gradeId = await HarvestGradeTestData.SeedGradeAsync(
            _factory, seeded.OrchardId, seeded.VarietyId, "Existing Grade", 1);

        var (coopClient, _) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.CooperativeRepresentative);

        using var getListRes = await coopClient.GetAsync(HarvestGradeTestData.GradesUrl(seeded.OrchardId, seeded.VarietyId));
        using var docGetList = await AssertProblemAsync(getListRes, HttpStatusCode.Forbidden, "Auth.Forbidden");

        using var getByIdRes = await coopClient.GetAsync(HarvestGradeTestData.GradeUrl(seeded.OrchardId, seeded.VarietyId, gradeId));
        using var docGetById = await AssertProblemAsync(getByIdRes, HttpStatusCode.Forbidden, "Auth.Forbidden");

        using var postContent = new StringContent(
            """{"gradeName":"New Grade","gradeOrder":2}""",
            Encoding.UTF8, "application/json");
        using var postRes = await coopClient.PostAsync(HarvestGradeTestData.GradesUrl(seeded.OrchardId, seeded.VarietyId), postContent);
        using var docPost = await AssertProblemAsync(postRes, HttpStatusCode.Forbidden, "Auth.Forbidden");

        using var putContent = new StringContent(
            """{"gradeName":"Updated Grade","gradeOrder":2,"rowVersion":"AAAAAAAAAAA="}""",
            Encoding.UTF8, "application/json");
        using var putRes = await coopClient.PutAsync(HarvestGradeTestData.GradeUrl(seeded.OrchardId, seeded.VarietyId, gradeId), putContent);
        using var docPut = await AssertProblemAsync(putRes, HttpStatusCode.Forbidden, "Auth.Forbidden");

        using var retireContent = new StringContent(
            """{"rowVersion":"AAAAAAAAAAA="}""",
            Encoding.UTF8, "application/json");
        using var retireRes = await coopClient.PostAsync(HarvestGradeTestData.RetireUrl(seeded.OrchardId, seeded.VarietyId, gradeId), retireContent);
        using var docRetire = await AssertProblemAsync(retireRes, HttpStatusCode.Forbidden, "Auth.Forbidden");

        using var deleteRes = await coopClient.DeleteAsync(HarvestGradeTestData.DeleteUrl(seeded.OrchardId, seeded.VarietyId, gradeId, "AAAAAAAAAAA="));
        using var docDelete = await AssertProblemAsync(deleteRes, HttpStatusCode.Forbidden, "Auth.Forbidden");

        var (grade, _) = await HarvestGradeTestData.ReloadAsync(_factory, gradeId);
        Assert.Multiple(() =>
        {
            Assert.That(grade, Is.Not.Null);
            Assert.That(grade!.GradeName, Is.EqualTo("Existing Grade"));
            Assert.That(grade.Status, Is.EqualTo(HarvestGradeStatus.Active));
        });

        var writes = await HarvestGradeTestData.CountWritesAsync(_factory, seeded.OrchardId, ownerId);
        Assert.That(writes, Is.EqualTo((1, 0)));
    }

    [Test]
    public async Task HarvestGrades_OrchardOfAnotherOwnerOrMissing_Returns404()
    {
        var (_, ownerBId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var seededB = await HarvestGradeTestData.SeedOrchardAsync(_factory, ownerBId);
        var gradeBId = await HarvestGradeTestData.SeedGradeAsync(
            _factory, seededB.OrchardId, seededB.VarietyId, "Grade B", 1);

        var (clientA, ownerAId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var seededA = await HarvestGradeTestData.SeedOrchardAsync(_factory, ownerAId);

        var missingOrchardId = Guid.NewGuid();

        // 1. GET list
        using var getListB = await clientA.GetAsync(HarvestGradeTestData.GradesUrl(seededB.OrchardId, seededB.VarietyId));
        using var docGetListB = await AssertProblemAsync(getListB, HttpStatusCode.NotFound, "MemberOrchard.NotFound");

        using var getListMissing = await clientA.GetAsync(HarvestGradeTestData.GradesUrl(missingOrchardId, seededB.VarietyId));
        using var docGetListMissing = await AssertProblemAsync(getListMissing, HttpStatusCode.NotFound, "MemberOrchard.NotFound");

        // 2. GET by id
        using var getByIdB = await clientA.GetAsync(HarvestGradeTestData.GradeUrl(seededB.OrchardId, seededB.VarietyId, gradeBId));
        using var docGetByIdB = await AssertProblemAsync(getByIdB, HttpStatusCode.NotFound, "MemberOrchard.NotFound");

        using var getByIdMissing = await clientA.GetAsync(HarvestGradeTestData.GradeUrl(missingOrchardId, seededB.VarietyId, gradeBId));
        using var docGetByIdMissing = await AssertProblemAsync(getByIdMissing, HttpStatusCode.NotFound, "MemberOrchard.NotFound");

        // 3. POST
        using var postContentB = new StringContent(
            """{"gradeName":"Grade Post","gradeOrder":1}""",
            Encoding.UTF8, "application/json");
        using var postB = await clientA.PostAsync(HarvestGradeTestData.GradesUrl(seededB.OrchardId, seededB.VarietyId), postContentB);
        using var docPostB = await AssertProblemAsync(postB, HttpStatusCode.NotFound, "MemberOrchard.NotFound");

        using var postContentMissing = new StringContent(
            """{"gradeName":"Grade Post","gradeOrder":1}""",
            Encoding.UTF8, "application/json");
        using var postMissing = await clientA.PostAsync(HarvestGradeTestData.GradesUrl(missingOrchardId, seededB.VarietyId), postContentMissing);
        using var docPostMissing = await AssertProblemAsync(postMissing, HttpStatusCode.NotFound, "MemberOrchard.NotFound");

        // 4. PUT
        using var putContentB = new StringContent(
            """{"gradeName":"Grade Put","gradeOrder":1,"rowVersion":"AAAAAAAAAAA="}""",
            Encoding.UTF8, "application/json");
        using var putB = await clientA.PutAsync(HarvestGradeTestData.GradeUrl(seededB.OrchardId, seededB.VarietyId, gradeBId), putContentB);
        using var docPutB = await AssertProblemAsync(putB, HttpStatusCode.NotFound, "MemberOrchard.NotFound");

        using var putContentMissing = new StringContent(
            """{"gradeName":"Grade Put","gradeOrder":1,"rowVersion":"AAAAAAAAAAA="}""",
            Encoding.UTF8, "application/json");
        using var putMissing = await clientA.PutAsync(HarvestGradeTestData.GradeUrl(missingOrchardId, seededB.VarietyId, gradeBId), putContentMissing);
        using var docPutMissing = await AssertProblemAsync(putMissing, HttpStatusCode.NotFound, "MemberOrchard.NotFound");

        // 5. POST retire
        using var retireContentB = new StringContent(
            """{"rowVersion":"AAAAAAAAAAA="}""",
            Encoding.UTF8, "application/json");
        using var retireB = await clientA.PostAsync(HarvestGradeTestData.RetireUrl(seededB.OrchardId, seededB.VarietyId, gradeBId), retireContentB);
        using var docRetireB = await AssertProblemAsync(retireB, HttpStatusCode.NotFound, "MemberOrchard.NotFound");

        using var retireContentMissing = new StringContent(
            """{"rowVersion":"AAAAAAAAAAA="}""",
            Encoding.UTF8, "application/json");
        using var retireMissing = await clientA.PostAsync(HarvestGradeTestData.RetireUrl(missingOrchardId, seededB.VarietyId, gradeBId), retireContentMissing);
        using var docRetireMissing = await AssertProblemAsync(retireMissing, HttpStatusCode.NotFound, "MemberOrchard.NotFound");

        // 6. DELETE
        using var deleteB = await clientA.DeleteAsync(HarvestGradeTestData.DeleteUrl(seededB.OrchardId, seededB.VarietyId, gradeBId, "AAAAAAAAAAA="));
        using var docDeleteB = await AssertProblemAsync(deleteB, HttpStatusCode.NotFound, "MemberOrchard.NotFound");

        using var deleteMissing = await clientA.DeleteAsync(HarvestGradeTestData.DeleteUrl(missingOrchardId, seededB.VarietyId, gradeBId, "AAAAAAAAAAA="));
        using var docDeleteMissing = await AssertProblemAsync(deleteMissing, HttpStatusCode.NotFound, "MemberOrchard.NotFound");

        Assert.Multiple(() =>
        {
            Assert.That(docGetListB.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(docGetListMissing.RootElement.GetProperty("errorCode").GetString()));
            Assert.That(docGetByIdB.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(docGetByIdMissing.RootElement.GetProperty("errorCode").GetString()));
            Assert.That(docPostB.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(docPostMissing.RootElement.GetProperty("errorCode").GetString()));
            Assert.That(docPutB.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(docPutMissing.RootElement.GetProperty("errorCode").GetString()));
            Assert.That(docRetireB.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(docRetireMissing.RootElement.GetProperty("errorCode").GetString()));
            Assert.That(docDeleteB.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(docDeleteMissing.RootElement.GetProperty("errorCode").GetString()));
        });

        var (gradeB, _) = await HarvestGradeTestData.ReloadAsync(_factory, gradeBId);
        Assert.Multiple(() =>
        {
            Assert.That(gradeB, Is.Not.Null);
            Assert.That(gradeB!.GradeName, Is.EqualTo("Grade B"));
            Assert.That(gradeB.Status, Is.EqualTo(HarvestGradeStatus.Active));
        });

        var writesB = await HarvestGradeTestData.CountWritesAsync(_factory, seededB.OrchardId, ownerBId);
        var writesA = await HarvestGradeTestData.CountWritesAsync(_factory, seededA.OrchardId, ownerAId);
        Assert.Multiple(() =>
        {
            Assert.That(writesB, Is.EqualTo((1, 0)));
            Assert.That(writesA, Is.EqualTo((0, 0)));
        });
    }

    [Test]
    public async Task HarvestGrades_VarietyMissing_Returns404()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var seeded = await HarvestGradeTestData.SeedOrchardAsync(_factory, ownerId);
        var gradeId = await HarvestGradeTestData.SeedGradeAsync(
            _factory, seeded.OrchardId, seeded.VarietyId, "Real Grade", 1);
        var missingVarietyId = Guid.NewGuid();

        // 1. GET list
        using var getListRes = await client.GetAsync(HarvestGradeTestData.GradesUrl(seeded.OrchardId, missingVarietyId));
        using var docList = await AssertProblemAsync(getListRes, HttpStatusCode.NotFound, "Variety.NotFound");

        // 2. POST
        using var postContent = new StringContent(
            """{"gradeName":"New Grade","gradeOrder":1}""",
            Encoding.UTF8, "application/json");
        using var postRes = await client.PostAsync(HarvestGradeTestData.GradesUrl(seeded.OrchardId, missingVarietyId), postContent);
        using var docPost = await AssertProblemAsync(postRes, HttpStatusCode.NotFound, "Variety.NotFound");

        // 3. PUT
        using var putContent = new StringContent(
            """{"gradeName":"Updated Grade","gradeOrder":1,"rowVersion":"AAAAAAAAAAA="}""",
            Encoding.UTF8, "application/json");
        using var putRes = await client.PutAsync(HarvestGradeTestData.GradeUrl(seeded.OrchardId, missingVarietyId, gradeId), putContent);
        using var docPut = await AssertProblemAsync(putRes, HttpStatusCode.NotFound, "Variety.NotFound");

        var writes = await HarvestGradeTestData.CountWritesAsync(_factory, seeded.OrchardId, ownerId);
        Assert.That(writes, Is.EqualTo((1, 0)));

        var (grade, _) = await HarvestGradeTestData.ReloadAsync(_factory, gradeId);
        Assert.Multiple(() =>
        {
            Assert.That(grade, Is.Not.Null);
            Assert.That(grade!.GradeName, Is.EqualTo("Real Grade"));
        });
    }

    [Test]
    public async Task HarvestGrades_GradeMissingOrOutOfScope_Returns404()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var seeded = await HarvestGradeTestData.SeedOrchardAsync(_factory, ownerId);
        var gradeRealId = await HarvestGradeTestData.SeedGradeAsync(
            _factory, seeded.OrchardId, seeded.VarietyId, "Real Grade", 1);

        // (a) random gradeId
        var randomGradeId = Guid.NewGuid();

        // (b) grade belongs to another variety of the same orchard
        var otherVarietyId = await HarvestGradeTestData.SeedVarietyAsync(_factory, active: true);
        var gradeOtherVarietyId = await HarvestGradeTestData.SeedGradeAsync(
            _factory, seeded.OrchardId, otherVarietyId, "Other Variety Grade", 1);

        // (c) grade belongs to orchard of another owner
        var (_, otherOwnerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var otherSeeded = await HarvestGradeTestData.SeedOrchardAsync(_factory, otherOwnerId);
        var gradeOtherOwnerId = await HarvestGradeTestData.SeedGradeAsync(
            _factory, otherSeeded.OrchardId, otherSeeded.VarietyId, "Other Owner Grade", 1);

        var targetGradeIds = new[] { randomGradeId, gradeOtherVarietyId, gradeOtherOwnerId };

        foreach (var targetId in targetGradeIds)
        {
            // GET by id
            using var getRes = await client.GetAsync(HarvestGradeTestData.GradeUrl(seeded.OrchardId, seeded.VarietyId, targetId));
            using var docGet = await AssertProblemAsync(getRes, HttpStatusCode.NotFound, "HarvestGrade.NotFound");

            // PUT
            using var putContent = new StringContent(
                """{"gradeName":"Updated","gradeOrder":1,"rowVersion":"AAAAAAAAAAA="}""",
                Encoding.UTF8, "application/json");
            using var putRes = await client.PutAsync(HarvestGradeTestData.GradeUrl(seeded.OrchardId, seeded.VarietyId, targetId), putContent);
            using var docPut = await AssertProblemAsync(putRes, HttpStatusCode.NotFound, "HarvestGrade.NotFound");

            // POST retire
            using var retireContent = new StringContent(
                """{"rowVersion":"AAAAAAAAAAA="}""",
                Encoding.UTF8, "application/json");
            using var retireRes = await client.PostAsync(HarvestGradeTestData.RetireUrl(seeded.OrchardId, seeded.VarietyId, targetId), retireContent);
            using var docRetire = await AssertProblemAsync(retireRes, HttpStatusCode.NotFound, "HarvestGrade.NotFound");

            // DELETE
            using var deleteRes = await client.DeleteAsync(HarvestGradeTestData.DeleteUrl(seeded.OrchardId, seeded.VarietyId, targetId, "AAAAAAAAAAA="));
            using var docDelete = await AssertProblemAsync(deleteRes, HttpStatusCode.NotFound, "HarvestGrade.NotFound");
        }

        var (gradeReal, _) = await HarvestGradeTestData.ReloadAsync(_factory, gradeRealId);
        var (gradeOtherV, _) = await HarvestGradeTestData.ReloadAsync(_factory, gradeOtherVarietyId);
        var (gradeOtherO, _) = await HarvestGradeTestData.ReloadAsync(_factory, gradeOtherOwnerId);

        Assert.Multiple(() =>
        {
            Assert.That(gradeReal, Is.Not.Null);
            Assert.That(gradeReal!.GradeName, Is.EqualTo("Real Grade"));
            Assert.That(gradeOtherV, Is.Not.Null);
            Assert.That(gradeOtherV!.GradeName, Is.EqualTo("Other Variety Grade"));
            Assert.That(gradeOtherO, Is.Not.Null);
            Assert.That(gradeOtherO!.GradeName, Is.EqualTo("Other Owner Grade"));
        });

        var writes = await HarvestGradeTestData.CountWritesAsync(_factory, seeded.OrchardId, ownerId);
        Assert.That(writes, Is.EqualTo((2, 0)));
    }

    [Test]
    public async Task Create_InvalidFields_Returns400()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var seeded = await HarvestGradeTestData.SeedOrchardAsync(_factory, ownerId);
        var url = HarvestGradeTestData.GradesUrl(seeded.OrchardId, seeded.VarietyId);

        // 1. Missing gradeName
        using (var content = new StringContent("""{"gradeOrder":1}""", Encoding.UTF8, "application/json"))
        {
            using var res = await client.PostAsync(url, content);
            await AssertValidationErrorAsync(res, "gradeName", "HarvestGrade.GradeName.Required");
        }

        // 2. gradeName whitespace only
        using (var content = new StringContent("""{"gradeName":"   ","gradeOrder":1}""", Encoding.UTF8, "application/json"))
        {
            using var res = await client.PostAsync(url, content);
            await AssertValidationErrorAsync(res, "gradeName", "HarvestGrade.GradeName.Required");
        }

        // 3. gradeName 51 chars
        var longName = new string('A', 51);
        using (var content = new StringContent($$"""{"gradeName":"{{longName}}","gradeOrder":1}""", Encoding.UTF8, "application/json"))
        {
            using var res = await client.PostAsync(url, content);
            await AssertValidationErrorAsync(res, "gradeName", "HarvestGrade.GradeName.TooLong");
        }

        // 4. Missing gradeOrder
        using (var content = new StringContent("""{"gradeName":"Grade A"}""", Encoding.UTF8, "application/json"))
        {
            using var res = await client.PostAsync(url, content);
            await AssertValidationErrorAsync(res, "gradeOrder", "HarvestGrade.GradeOrder.Required");
        }

        // 5. gradeOrder = 0
        using (var content = new StringContent("""{"gradeName":"Grade A","gradeOrder":0}""", Encoding.UTF8, "application/json"))
        {
            using var res = await client.PostAsync(url, content);
            await AssertValidationErrorAsync(res, "gradeOrder", "HarvestGrade.GradeOrder.OutOfRange");
        }

        // 6. gradeOrder = 1001
        using (var content = new StringContent("""{"gradeName":"Grade A","gradeOrder":1001}""", Encoding.UTF8, "application/json"))
        {
            using var res = await client.PostAsync(url, content);
            await AssertValidationErrorAsync(res, "gradeOrder", "HarvestGrade.GradeOrder.OutOfRange");
        }

        // 7. description 501 chars
        var longDesc = new string('D', 501);
        using (var content = new StringContent($$"""{"gradeName":"Grade A","gradeOrder":1,"description":"{{longDesc}}"}""", Encoding.UTF8, "application/json"))
        {
            using var res = await client.PostAsync(url, content);
            await AssertValidationErrorAsync(res, "description", "HarvestGrade.Description.TooLong");
        }

        var writes = await HarvestGradeTestData.CountWritesAsync(_factory, seeded.OrchardId, ownerId);
        Assert.That(writes, Is.EqualTo((0, 0)));
    }

    [Test]
    public async Task Create_MalformedBody_Returns400()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var seeded = await HarvestGradeTestData.SeedOrchardAsync(_factory, ownerId);
        var url = HarvestGradeTestData.GradesUrl(seeded.OrchardId, seeded.VarietyId);

        using (var contentAbc = new StringContent(
            """{"gradeName":"A","gradeOrder":"abc"}""",
            Encoding.UTF8, "application/json"))
        {
            using var resAbc = await client.PostAsync(url, contentAbc);
            await AssertValidationErrorAsync(resAbc, "gradeOrder", "Common.InvalidInputType");
        }

        using (var contentBroken = new StringContent(
            """{"gradeOrder":""",
            Encoding.UTF8, "application/json"))
        {
            using var resBroken = await client.PostAsync(url, contentBroken);
            await AssertValidationErrorAsync(resBroken, null, "Common.InvalidJsonFormat");
        }

        var writes = await HarvestGradeTestData.CountWritesAsync(_factory, seeded.OrchardId, ownerId);
        Assert.That(writes, Is.EqualTo((0, 0)));
    }

    [Test]
    public async Task Update_InvalidFieldsOrRowVersion_Returns400()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var seeded = await HarvestGradeTestData.SeedOrchardAsync(_factory, ownerId);
        var gradeId = await HarvestGradeTestData.SeedGradeAsync(
            _factory, seeded.OrchardId, seeded.VarietyId, "Initial Grade", 1);

        var gradeUrl = HarvestGradeTestData.GradeUrl(seeded.OrchardId, seeded.VarietyId, gradeId);
        var initialDto = await HarvestGradeTestData.GetAsync<HarvestGradeResponse>(client, gradeUrl);
        var rowVersionBase64 = Convert.ToBase64String(initialDto.RowVersion);

        // 1. Missing rowVersion
        using (var content = new StringContent(
            """{"gradeName":"Updated","gradeOrder":1}""",
            Encoding.UTF8, "application/json"))
        {
            using var res = await client.PutAsync(gradeUrl, content);
            await AssertValidationErrorAsync(res, "rowVersion", "HarvestGrade.RowVersion.Required");
        }

        // 2. rowVersion = base64 of 7 bytes
        var sevenBytesBase64 = Convert.ToBase64String(new byte[7]);
        using (var content = new StringContent(
            $$"""{"gradeName":"Updated","gradeOrder":1,"rowVersion":"{{sevenBytesBase64}}"}""",
            Encoding.UTF8, "application/json"))
        {
            using var res = await client.PutAsync(gradeUrl, content);
            await AssertValidationErrorAsync(res, "rowVersion", "HarvestGrade.RowVersion.InvalidFormat");
        }

        // 3. rowVersion = "not-base64!"
        using (var content = new StringContent(
            """{"gradeName":"Updated","gradeOrder":1,"rowVersion":"not-base64!"}""",
            Encoding.UTF8, "application/json"))
        {
            using var res = await client.PutAsync(gradeUrl, content);
            await AssertValidationErrorAsync(res, "rowVersion", "Common.InvalidInputType");
        }

        // 4. gradeName empty
        using (var content = new StringContent(
            $$"""{"gradeName":"","gradeOrder":1,"rowVersion":"{{rowVersionBase64}}"}""",
            Encoding.UTF8, "application/json"))
        {
            using var res = await client.PutAsync(gradeUrl, content);
            await AssertValidationErrorAsync(res, "gradeName", "HarvestGrade.GradeName.Required");
        }

        var (grade, _) = await HarvestGradeTestData.ReloadAsync(_factory, gradeId);
        Assert.Multiple(() =>
        {
            Assert.That(grade, Is.Not.Null);
            Assert.That(grade!.GradeName, Is.EqualTo("Initial Grade"));
        });
    }

    [Test]
    public async Task Retire_MissingRowVersion_Returns400()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var seeded = await HarvestGradeTestData.SeedOrchardAsync(_factory, ownerId);
        var gradeId = await HarvestGradeTestData.SeedGradeAsync(
            _factory, seeded.OrchardId, seeded.VarietyId, "Grade To Retire", 1);

        using var content = new StringContent("{}", Encoding.UTF8, "application/json");
        using var res = await client.PostAsync(
            HarvestGradeTestData.RetireUrl(seeded.OrchardId, seeded.VarietyId, gradeId), content);
        await AssertValidationErrorAsync(res, "rowVersion", "HarvestGrade.RowVersion.Required");

        var (grade, _) = await HarvestGradeTestData.ReloadAsync(_factory, gradeId);
        Assert.Multiple(() =>
        {
            Assert.That(grade, Is.Not.Null);
            Assert.That(grade!.Status, Is.EqualTo(HarvestGradeStatus.Active));
        });
    }

    [Test]
    public async Task Delete_MissingOrMalformedRowVersion_Returns400()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var seeded = await HarvestGradeTestData.SeedOrchardAsync(_factory, ownerId);
        var gradeId = await HarvestGradeTestData.SeedGradeAsync(
            _factory, seeded.OrchardId, seeded.VarietyId, "Grade To Delete", 1);

        var gradeUrl = HarvestGradeTestData.GradeUrl(seeded.OrchardId, seeded.VarietyId, gradeId);

        // 1. Missing rowVersion query
        using (var resNoQuery = await client.DeleteAsync(gradeUrl))
        {
            await AssertValidationErrorAsync(resNoQuery, "rowVersion", "HarvestGrade.RowVersion.Required");
        }

        // 2. Malformed rowVersion query (?rowVersion=abc)
        using (var resMalformed = await client.DeleteAsync(gradeUrl + "?rowVersion=abc"))
        {
            await AssertValidationErrorAsync(resMalformed, "rowVersion", "HarvestGrade.RowVersion.InvalidFormat");
        }

        var (grade, _) = await HarvestGradeTestData.ReloadAsync(_factory, gradeId);
        Assert.That(grade, Is.Not.Null);
    }

    [Test]
    public async Task GetList_InvalidStatus_Returns400()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var seeded = await HarvestGradeTestData.SeedOrchardAsync(_factory, ownerId);
        var baseUrl = HarvestGradeTestData.GradesUrl(seeded.OrchardId, seeded.VarietyId);

        using (var resFoo = await client.GetAsync(baseUrl + "?status=Foo"))
        {
            await AssertValidationErrorAsync(resFoo, "status", "Common.InvalidInputType");
        }

        using (var res99 = await client.GetAsync(baseUrl + "?status=99"))
        {
            await AssertValidationErrorAsync(res99, "status", "Common.InvalidInputType");
        }
    }

    [Test]
    public async Task Create_UnsupportedMediaType_Returns415()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var seeded = await HarvestGradeTestData.SeedOrchardAsync(_factory, ownerId);

        using var content = new StringContent("gradeName=A", Encoding.UTF8, "text/plain");
        using var res = await client.PostAsync(
            HarvestGradeTestData.GradesUrl(seeded.OrchardId, seeded.VarietyId), content);
        using var doc = await AssertProblemAsync(res, HttpStatusCode.UnsupportedMediaType, "Common.UnsupportedMediaType");

        var writes = await HarvestGradeTestData.CountWritesAsync(_factory, seeded.OrchardId, ownerId);
        Assert.That(writes, Is.EqualTo((0, 0)));
    }

    [Test]
    public async Task Create_IdentityFieldsInBody_AreIgnored()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var seeded = await HarvestGradeTestData.SeedOrchardAsync(_factory, ownerId);

        var fakeOrchardId = Guid.NewGuid();
        var fakeOwnerId = Guid.NewGuid();
        var fakeUserId = Guid.NewGuid();
        var fakeChangedBy = Guid.NewGuid();

        var body = new
        {
            gradeName = "Identity Grade",
            gradeOrder = 1,
            description = "Identity ignored test",
            memberOrchardId = fakeOrchardId,
            ownerId = fakeOwnerId,
            userId = fakeUserId,
            changedBy = fakeChangedBy
        };

        var url = HarvestGradeTestData.GradesUrl(seeded.OrchardId, seeded.VarietyId);
        using var response = await client.PostAsJsonAsync(url, body, HarvestGradeTestData.JsonOptions);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        var id = await HarvestGradeTestData.ReadCreatedIdAsync(response);
        var (grade, history) = await HarvestGradeTestData.ReloadAsync(_factory, id);

        Assert.Multiple(() =>
        {
            Assert.That(grade, Is.Not.Null);
            Assert.That(grade!.MemberOrchardId, Is.EqualTo(seeded.OrchardId));
            Assert.That(grade.MemberOrchardId, Is.Not.EqualTo(fakeOrchardId));
            Assert.That(history, Has.Count.EqualTo(1));
            Assert.That(history[0].Action, Is.EqualTo("Create"));
            Assert.That(history[0].ChangedBy, Is.EqualTo(ownerId));
            Assert.That(history[0].ChangedBy, Is.Not.EqualTo(fakeChangedBy));
            Assert.That(history[0].ChangedBy, Is.Not.EqualTo(fakeUserId));
            Assert.That(history[0].ChangedBy, Is.Not.EqualTo(fakeOwnerId));
            Assert.That(history[0].NewValues, Does.Not.Contain(fakeOrchardId.ToString()));
            Assert.That(history[0].NewValues, Does.Not.Contain(fakeOwnerId.ToString()));
            Assert.That(history[0].NewValues, Does.Not.Contain(fakeUserId.ToString()));
            Assert.That(history[0].NewValues, Does.Not.Contain(fakeChangedBy.ToString()));
        });
    }
}
