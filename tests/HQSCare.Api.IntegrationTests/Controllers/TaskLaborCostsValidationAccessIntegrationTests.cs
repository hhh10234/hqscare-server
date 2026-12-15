using System.Net;
using System.Text;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Enums;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class TaskLaborCostsValidationAccessIntegrationTests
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
    public void OneTimeTearDown() => _factory.Dispose();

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
        HttpResponseMessage response, string field, string code)
    {
        using var doc = await AssertProblemAsync(response, HttpStatusCode.BadRequest, "Common.ValidationFailed");
        var root = doc.RootElement;
        Assert.That(root.TryGetProperty("validationErrors", out var validationErrorsProp), Is.True, "ProblemDetails must contain validationErrors.");
        var validationErrors = validationErrorsProp.EnumerateArray().ToList();
        var matchingError = validationErrors.FirstOrDefault(e =>
            string.Equals(e.GetProperty("field").GetString(), field, StringComparison.OrdinalIgnoreCase));

        Assert.That(matchingError.ValueKind, Is.Not.EqualTo(JsonValueKind.Undefined),
            $"Must have validation error for field '{field}'.");
        Assert.That(matchingError.GetProperty("code").GetString(), Is.EqualTo(code));
    }

    private async Task AssertUnchangedAsync(
        Guid taskId,
        decimal? expectedCost,
        string? expectedNote,
        byte[] expectedRowVersion,
        int expectedHistoryCount)
    {
        var (task, history) = await TaskLaborCostTestData.ReloadAsync(_factory, taskId);
        Assert.Multiple(() =>
        {
            Assert.That(task.TotalLaborCost, Is.EqualTo(expectedCost));
            Assert.That(task.LaborCostNote, Is.EqualTo(expectedNote));
            Assert.That(task.RowVersion, Is.EqualTo(expectedRowVersion));
            Assert.That(history, Has.Count.EqualTo(expectedHistoryCount));
        });
    }

    private static List<string> GetDeclaredErrorCodes(JsonElement responseElement)
    {
        if (!responseElement.TryGetProperty("x-error-codes", out var errorCodesElement))
        {
            return [];
        }

        return errorCodesElement.EnumerateArray()
            .Select(e => e.GetProperty("code").GetString()!)
            .ToList();
    }

    [Test]
    public async Task RecordLaborCost_MissingAmount_Returns400()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerId);
        var taskId = await TaskLaborCostTestData.SeedCorrectiveTaskAsync(
            _factory, orchardId, ownerId, CareTaskStatus.Completed);
        var initialDto = await TaskLaborCostTestData.GetLaborCostAsync(client, orchardId, taskId);

        using (var resMissing = await TaskLaborCostTestData.PutLaborCostAsync(
            client, orchardId, taskId, new { rowVersion = initialDto.RowVersion }))
        {
            await AssertValidationErrorAsync(resMissing, "totalLaborCost", "CareTask.TotalLaborCost.Required");
        }
        await AssertUnchangedAsync(taskId, null, null, initialDto.RowVersion, 0);

        using (var resNull = await TaskLaborCostTestData.PutLaborCostAsync(
            client, orchardId, taskId, new { totalLaborCost = (decimal?)null, rowVersion = initialDto.RowVersion }))
        {
            await AssertValidationErrorAsync(resNull, "totalLaborCost", "CareTask.TotalLaborCost.Required");
        }
        await AssertUnchangedAsync(taskId, null, null, initialDto.RowVersion, 0);
    }

    [Test]
    public async Task RecordLaborCost_NegativeAmount_Returns400()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerId);
        var taskId = await TaskLaborCostTestData.SeedCorrectiveTaskAsync(
            _factory, orchardId, ownerId, CareTaskStatus.Completed);
        var initialDto = await TaskLaborCostTestData.GetLaborCostAsync(client, orchardId, taskId);

        using (var resNeg1 = await TaskLaborCostTestData.PutLaborCostAsync(
            client, orchardId, taskId, new { totalLaborCost = -1m, rowVersion = initialDto.RowVersion }))
        {
            await AssertValidationErrorAsync(resNeg1, "totalLaborCost", "CareTask.TotalLaborCost.OutOfRange");
        }
        await AssertUnchangedAsync(taskId, null, null, initialDto.RowVersion, 0);

        using (var resNegCent = await TaskLaborCostTestData.PutLaborCostAsync(
            client, orchardId, taskId, new { totalLaborCost = -0.01m, rowVersion = initialDto.RowVersion }))
        {
            await AssertValidationErrorAsync(resNegCent, "totalLaborCost", "CareTask.TotalLaborCost.OutOfRange");
        }
        await AssertUnchangedAsync(taskId, null, null, initialDto.RowVersion, 0);
    }

    [Test]
    public async Task RecordLaborCost_AmountTooPreciseOrTooLarge_Returns400()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerId);
        var taskId = await TaskLaborCostTestData.SeedCorrectiveTaskAsync(
            _factory, orchardId, ownerId, CareTaskStatus.Completed);
        var initialDto = await TaskLaborCostTestData.GetLaborCostAsync(client, orchardId, taskId);

        using (var resTooPrecise = await TaskLaborCostTestData.PutLaborCostAsync(
            client, orchardId, taskId, new { totalLaborCost = 100000.005m, rowVersion = initialDto.RowVersion }))
        {
            await AssertValidationErrorAsync(resTooPrecise, "totalLaborCost", "CareTask.TotalLaborCost.OutOfRange");
        }
        await AssertUnchangedAsync(taskId, null, null, initialDto.RowVersion, 0);

        using (var resTooLarge = await TaskLaborCostTestData.PutLaborCostAsync(
            client, orchardId, taskId, new { totalLaborCost = 10000000000000000m, rowVersion = initialDto.RowVersion }))
        {
            await AssertValidationErrorAsync(resTooLarge, "totalLaborCost", "CareTask.TotalLaborCost.OutOfRange");
        }
        await AssertUnchangedAsync(taskId, null, null, initialDto.RowVersion, 0);
    }

    [Test]
    public async Task RecordLaborCost_NoteOrReasonTooLong_Returns400()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerId);
        var taskId = await TaskLaborCostTestData.SeedCorrectiveTaskAsync(
            _factory, orchardId, ownerId, CareTaskStatus.Completed);
        var initialDto = await TaskLaborCostTestData.GetLaborCostAsync(client, orchardId, taskId);

        using (var resNoteTooLong = await TaskLaborCostTestData.PutLaborCostAsync(
            client, orchardId, taskId, new
            {
                totalLaborCost = 100000m,
                laborCostNote = new string('a', 501),
                rowVersion = initialDto.RowVersion
            }))
        {
            await AssertValidationErrorAsync(resNoteTooLong, "laborCostNote", "CareTask.LaborCostNote.TooLong");
        }
        await AssertUnchangedAsync(taskId, null, null, initialDto.RowVersion, 0);

        using (var resReasonTooLong = await TaskLaborCostTestData.PutLaborCostAsync(
            client, orchardId, taskId, new
            {
                totalLaborCost = 100000m,
                correctionReason = new string('b', 501),
                rowVersion = initialDto.RowVersion
            }))
        {
            await AssertValidationErrorAsync(resReasonTooLong, "correctionReason", "CareTask.CorrectionReason.TooLong");
        }
        await AssertUnchangedAsync(taskId, null, null, initialDto.RowVersion, 0);

        var validNote500 = new string('c', 500);
        using (var resValid = await TaskLaborCostTestData.PutLaborCostAsync(
            client, orchardId, taskId, new
            {
                totalLaborCost = 100000m,
                laborCostNote = validNote500,
                rowVersion = initialDto.RowVersion
            }))
        {
            Assert.That(resValid.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }

        var (reloadedTask, reloadedHistory) = await TaskLaborCostTestData.ReloadAsync(_factory, taskId);
        Assert.Multiple(() =>
        {
            Assert.That(reloadedTask.TotalLaborCost, Is.EqualTo(100000m));
            Assert.That(reloadedTask.LaborCostNote, Is.EqualTo(validNote500));
            Assert.That(reloadedTask.LaborCostNote?.Length, Is.EqualTo(500));
            Assert.That(reloadedHistory, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task RecordLaborCost_MissingOrMalformedRowVersion_Returns400()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerId);
        var taskId = await TaskLaborCostTestData.SeedCorrectiveTaskAsync(
            _factory, orchardId, ownerId, CareTaskStatus.Completed);
        var initialDto = await TaskLaborCostTestData.GetLaborCostAsync(client, orchardId, taskId);

        using (var resMissingRowVersion = await TaskLaborCostTestData.PutLaborCostAsync(
            client, orchardId, taskId, new { totalLaborCost = 100000m }))
        {
            await AssertValidationErrorAsync(resMissingRowVersion, "rowVersion", "CareTask.RowVersion.Required");
        }
        await AssertUnchangedAsync(taskId, null, null, initialDto.RowVersion, 0);

        var badRowVersion4Bytes = Convert.ToBase64String(new byte[4]);
        using (var resMalformedRowVersion = await TaskLaborCostTestData.PutLaborCostAsync(
            client, orchardId, taskId, new { totalLaborCost = 100000m, rowVersion = badRowVersion4Bytes }))
        {
            await AssertValidationErrorAsync(resMalformedRowVersion, "rowVersion", "CareTask.RowVersion.InvalidFormat");
        }
        await AssertUnchangedAsync(taskId, null, null, initialDto.RowVersion, 0);
    }

    [Test]
    public async Task RecordLaborCost_MalformedBody_Returns400()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerId);
        var taskId = await TaskLaborCostTestData.SeedCorrectiveTaskAsync(
            _factory, orchardId, ownerId, CareTaskStatus.Completed);
        var initialDto = await TaskLaborCostTestData.GetLaborCostAsync(client, orchardId, taskId);
        var base64RowVersion = Convert.ToBase64String(initialDto.RowVersion);
        var url = TaskLaborCostTestData.LaborCostUrl(orchardId, taskId);

        using (var stringNumberContent = new StringContent(
            $$"""{"totalLaborCost":"500000","rowVersion":"{{base64RowVersion}}"}""",
            Encoding.UTF8, "application/json"))
        {
            using var resStr = await client.PutAsync(url, stringNumberContent);
            var rawStr = await resStr.Content.ReadAsStringAsync();
            await AssertValidationErrorAsync(resStr, "totalLaborCost", "Common.InvalidInputType");
            Assert.Multiple(() =>
            {
                Assert.That(rawStr, Does.Not.Contain("System."));
                Assert.That(rawStr, Does.Not.Contain("at HQSCare"));
            });
        }
        await AssertUnchangedAsync(taskId, null, null, initialDto.RowVersion, 0);

        using (var malformedJsonContent = new StringContent(
            "{ \"totalLaborCost\": ",
            Encoding.UTF8, "application/json"))
        {
            using var resMalformed = await client.PutAsync(url, malformedJsonContent);
            var rawMalformed = await resMalformed.Content.ReadAsStringAsync();
            using var docMalformed = await AssertProblemAsync(resMalformed, HttpStatusCode.BadRequest, "Common.ValidationFailed");
            var valErrors = docMalformed.RootElement.GetProperty("validationErrors").EnumerateArray().ToList();
            Assert.That(valErrors.Any(e => e.GetProperty("code").GetString() == "Common.InvalidJsonFormat"), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(rawMalformed, Does.Not.Contain("System."));
                Assert.That(rawMalformed, Does.Not.Contain("at HQSCare"));
            });
        }
        await AssertUnchangedAsync(taskId, null, null, initialDto.RowVersion, 0);
    }

    [Test]
    public async Task RecordLaborCost_TaskNotExecuted_Returns409()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerId);
        var taskScheduledId = await TaskLaborCostTestData.SeedCorrectiveTaskAsync(
            _factory, orchardId, ownerId, CareTaskStatus.Scheduled);
        var taskInProgressId = await TaskLaborCostTestData.SeedCorrectiveTaskAsync(
            _factory, orchardId, ownerId, CareTaskStatus.InProgress);

        var dtoScheduled = await TaskLaborCostTestData.GetLaborCostAsync(client, orchardId, taskScheduledId);
        var dtoInProgress = await TaskLaborCostTestData.GetLaborCostAsync(client, orchardId, taskInProgressId);

        using (var resScheduled = await TaskLaborCostTestData.PutLaborCostAsync(
            client, orchardId, taskScheduledId, new { totalLaborCost = 100000m, rowVersion = dtoScheduled.RowVersion }))
        {
            using var doc1 = await AssertProblemAsync(resScheduled, HttpStatusCode.Conflict, "CareTask.LaborCostNotAllowed");
        }

        using (var resInProgress = await TaskLaborCostTestData.PutLaborCostAsync(
            client, orchardId, taskInProgressId, new { totalLaborCost = 100000m, rowVersion = dtoInProgress.RowVersion }))
        {
            using var doc2 = await AssertProblemAsync(resInProgress, HttpStatusCode.Conflict, "CareTask.LaborCostNotAllowed");
        }

        var reloadedScheduledDto = await TaskLaborCostTestData.GetLaborCostAsync(client, orchardId, taskScheduledId);
        var reloadedInProgressDto = await TaskLaborCostTestData.GetLaborCostAsync(client, orchardId, taskInProgressId);
        Assert.Multiple(() =>
        {
            Assert.That(reloadedScheduledDto.TotalLaborCost, Is.Null);
            Assert.That(reloadedInProgressDto.TotalLaborCost, Is.Null);
        });

        await AssertUnchangedAsync(taskScheduledId, null, null, dtoScheduled.RowVersion, 0);
        await AssertUnchangedAsync(taskInProgressId, null, null, dtoInProgress.RowVersion, 0);
    }

    [Test]
    public async Task RecordLaborCost_CancelledTask_Returns409()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerId);
        var taskId = await TaskLaborCostTestData.SeedCorrectiveTaskAsync(
            _factory, orchardId, ownerId, CareTaskStatus.Cancelled);
        var dto = await TaskLaborCostTestData.GetLaborCostAsync(client, orchardId, taskId);

        using (var res = await TaskLaborCostTestData.PutLaborCostAsync(
            client, orchardId, taskId, new { totalLaborCost = 100000m, rowVersion = dto.RowVersion }))
        {
            using var doc = await AssertProblemAsync(res, HttpStatusCode.Conflict, "CareTask.LaborCostNotAllowed");
        }

        await AssertUnchangedAsync(taskId, null, null, dto.RowVersion, 0);
    }

    [Test]
    public async Task LaborCost_Anonymous_Returns401()
    {
        var (ownerClient, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerId);
        var taskId = await TaskLaborCostTestData.SeedCorrectiveTaskAsync(
            _factory, orchardId, ownerId, CareTaskStatus.Completed);
        var dto = await TaskLaborCostTestData.GetLaborCostAsync(ownerClient, orchardId, taskId);

        using (var getRes = await _client.GetAsync(TaskLaborCostTestData.LaborCostUrl(orchardId, taskId)))
        {
            var getBody = await getRes.Content.ReadAsStringAsync();
            using var docGet = await AssertProblemAsync(getRes, HttpStatusCode.Unauthorized, "Auth.Unauthorized");
            Assert.That(getBody, Does.Not.Contain("totalLaborCost"));
        }

        using (var putRes = await TaskLaborCostTestData.PutLaborCostAsync(
            _client, orchardId, taskId, new { totalLaborCost = 100000m, rowVersion = dto.RowVersion }))
        {
            var putBody = await putRes.Content.ReadAsStringAsync();
            using var docPut = await AssertProblemAsync(putRes, HttpStatusCode.Unauthorized, "Auth.Unauthorized");
            Assert.That(putBody, Does.Not.Contain("totalLaborCost"));
        }

        await AssertUnchangedAsync(taskId, null, null, dto.RowVersion, 0);
    }

    [Test]
    public async Task LaborCost_CooperativeRepresentative_Returns403()
    {
        var (ownerClient, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerId);
        var taskId = await TaskLaborCostTestData.SeedCorrectiveTaskAsync(
            _factory, orchardId, ownerId, CareTaskStatus.Completed);
        var initialDto = await TaskLaborCostTestData.GetLaborCostAsync(ownerClient, orchardId, taskId);

        using (var putInit = await TaskLaborCostTestData.PutLaborCostAsync(
            ownerClient, orchardId, taskId, new { totalLaborCost = 500000m, rowVersion = initialDto.RowVersion }))
        {
            Assert.That(putInit.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }

        var recordedDto = await TaskLaborCostTestData.GetLaborCostAsync(ownerClient, orchardId, taskId);
        Assert.That(recordedDto.TotalLaborCost, Is.EqualTo(500000m));

        var (coopClient, _) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.CooperativeRepresentative);

        using (var getRes = await coopClient.GetAsync(TaskLaborCostTestData.LaborCostUrl(orchardId, taskId)))
        {
            var getBody = await getRes.Content.ReadAsStringAsync();
            using var docGet = await AssertProblemAsync(getRes, HttpStatusCode.Forbidden, "Auth.Forbidden");
            Assert.That(getBody, Does.Not.Contain("500000"));
        }

        using (var putRes = await TaskLaborCostTestData.PutLaborCostAsync(
            coopClient, orchardId, taskId, new
            {
                totalLaborCost = 900000m,
                correctionReason = "x",
                rowVersion = recordedDto.RowVersion
            }))
        {
            using var docPut = await AssertProblemAsync(putRes, HttpStatusCode.Forbidden, "Auth.Forbidden");
        }

        await AssertUnchangedAsync(taskId, 500000m, null, recordedDto.RowVersion, 1);
    }

    [Test]
    public async Task LaborCost_OrchardOfAnotherOwnerOrMissing_Returns404()
    {
        var (ownerClientA, ownerAId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardAId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerAId);
        var taskAId = await TaskLaborCostTestData.SeedCorrectiveTaskAsync(
            _factory, orchardAId, ownerAId, CareTaskStatus.Completed);
        var initialDto = await TaskLaborCostTestData.GetLaborCostAsync(ownerClientA, orchardAId, taskAId);

        var (ownerClientB, ownerBId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardBId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerBId);
        Assert.That(orchardBId, Is.Not.EqualTo(orchardAId), "Owner B must own a different orchard.");

        using (var getRes1 = await ownerClientB.GetAsync(TaskLaborCostTestData.LaborCostUrl(orchardAId, taskAId)))
        {
            var getBody1 = await getRes1.Content.ReadAsStringAsync();
            using var doc1 = await AssertProblemAsync(getRes1, HttpStatusCode.NotFound, "MemberOrchard.NotFound");
            Assert.Multiple(() =>
            {
                Assert.That(getBody1, Does.Not.Contain(taskAId.ToString()));
                Assert.That(getBody1, Does.Not.Contain("workers"));
            });
        }

        using (var putRes = await TaskLaborCostTestData.PutLaborCostAsync(
            ownerClientB, orchardAId, taskAId, new { totalLaborCost = 100000m, rowVersion = initialDto.RowVersion }))
        {
            var putBody = await putRes.Content.ReadAsStringAsync();
            using var doc2 = await AssertProblemAsync(putRes, HttpStatusCode.NotFound, "MemberOrchard.NotFound");
            Assert.Multiple(() =>
            {
                Assert.That(putBody, Does.Not.Contain(taskAId.ToString()));
                Assert.That(putBody, Does.Not.Contain("workers"));
            });
        }

        var missingOrchardId = Guid.NewGuid();
        using (var getRes2 = await ownerClientB.GetAsync(TaskLaborCostTestData.LaborCostUrl(missingOrchardId, taskAId)))
        {
            var getBody2 = await getRes2.Content.ReadAsStringAsync();
            using var doc3 = await AssertProblemAsync(getRes2, HttpStatusCode.NotFound, "MemberOrchard.NotFound");
            Assert.Multiple(() =>
            {
                Assert.That(getBody2, Does.Not.Contain(taskAId.ToString()));
                Assert.That(getBody2, Does.Not.Contain("workers"));
            });
        }

        await AssertUnchangedAsync(taskAId, null, null, initialDto.RowVersion, 0);
    }

    [Test]
    public async Task LaborCost_TaskMissingOrFromAnotherOrchard_Returns404()
    {
        var (ownerClientA, ownerAId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardAId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerAId);
        var taskAId = await TaskLaborCostTestData.SeedCorrectiveTaskAsync(
            _factory, orchardAId, ownerAId, CareTaskStatus.Completed);
        var initialDto = await TaskLaborCostTestData.GetLaborCostAsync(ownerClientA, orchardAId, taskAId);

        var (ownerClientB, ownerBId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchardBId = await TaskLaborCostTestData.SeedOrchardAsync(_factory, ownerBId);

        using (var getRes1 = await ownerClientB.GetAsync(TaskLaborCostTestData.LaborCostUrl(orchardBId, taskAId)))
        {
            using var doc1 = await AssertProblemAsync(getRes1, HttpStatusCode.NotFound, "CareTask.NotFound");
        }

        using (var putRes = await TaskLaborCostTestData.PutLaborCostAsync(
            ownerClientB, orchardBId, taskAId, new { totalLaborCost = 100000m, rowVersion = initialDto.RowVersion }))
        {
            using var doc2 = await AssertProblemAsync(putRes, HttpStatusCode.NotFound, "CareTask.NotFound");
        }

        var missingTaskId = Guid.NewGuid();
        using (var getRes2 = await ownerClientB.GetAsync(TaskLaborCostTestData.LaborCostUrl(orchardBId, missingTaskId)))
        {
            using var doc3 = await AssertProblemAsync(getRes2, HttpStatusCode.NotFound, "CareTask.NotFound");
        }

        await AssertUnchangedAsync(taskAId, null, null, initialDto.RowVersion, 0);
    }

    [Test]
    public async Task LaborCost_OpenApi_DeclaresOperationsSchemasAndErrors()
    {
        using var response = await _client.GetAsync("/openapi/v1.json");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;

        var laborCostPath = root.GetProperty("paths")
            .GetProperty("/api/orchards/{orchardId}/care-tasks/{taskId}/labor-cost");
        var getOperation = laborCostPath.GetProperty("get");
        var putOperation = laborCostPath.GetProperty("put");

        Assert.Multiple(() =>
        {
            Assert.That(getOperation.GetProperty("operationId").GetString(), Is.EqualTo("CareTasks_GetLaborCost"));
            Assert.That(putOperation.GetProperty("operationId").GetString(), Is.EqualTo("CareTasks_RecordLaborCost"));
        });

        var getResponses = getOperation.GetProperty("responses");
        var putResponses = putOperation.GetProperty("responses");

        Assert.Multiple(() =>
        {
            Assert.That(getResponses.GetProperty("200").GetProperty("content").TryGetProperty("application/json", out _), Is.True);
            Assert.That(putOperation.GetProperty("requestBody").GetProperty("content").TryGetProperty("application/json", out _), Is.True);
            Assert.That(putResponses.GetProperty("200").TryGetProperty("content", out _), Is.False);
        });

        string[] getExpectedStatuses = ["400", "401", "403", "404"];
        foreach (var status in getExpectedStatuses)
        {
            Assert.That(getResponses.GetProperty(status).GetProperty("content").TryGetProperty("application/problem+json", out _),
                Is.True, $"GET {status} must declare application/problem+json.");
        }

        string[] putExpectedStatuses = ["400", "401", "403", "404", "409", "415"];
        foreach (var status in putExpectedStatuses)
        {
            Assert.That(putResponses.GetProperty(status).GetProperty("content").TryGetProperty("application/problem+json", out _),
                Is.True, $"PUT {status} must declare application/problem+json.");
        }

        var schemas = root.GetProperty("components").GetProperty("schemas");
        Assert.Multiple(() =>
        {
            Assert.That(schemas.TryGetProperty("TaskLaborCostResponse", out _), Is.True);
            Assert.That(schemas.TryGetProperty("TaskLaborCostWorkerResponse", out _), Is.True);
            Assert.That(schemas.TryGetProperty("RecordTaskLaborCostRequest", out _), Is.True);
            Assert.That(schemas.TryGetProperty("CareTaskExecutionMethod", out _), Is.True);
        });

        var requestSchema = schemas.GetProperty("RecordTaskLaborCostRequest");
        var requestProperties = requestSchema.GetProperty("properties");
        Assert.Multiple(() =>
        {
            Assert.That(requestProperties.TryGetProperty("totalLaborCost", out _), Is.True);
            Assert.That(requestProperties.TryGetProperty("laborCostNote", out _), Is.True);
            Assert.That(requestProperties.TryGetProperty("correctionReason", out _), Is.True);
            Assert.That(requestProperties.TryGetProperty("rowVersion", out _), Is.True);
        });

        var executionMethodSchema = schemas.GetProperty("CareTaskExecutionMethod");
        var executionMethodEnumValues = executionMethodSchema.GetProperty("enum").EnumerateArray()
            .Select(e => e.GetString()!)
            .ToList();
        Assert.Multiple(() =>
        {
            Assert.That(executionMethodEnumValues, Does.Contain("Personal"));
            Assert.That(executionMethodEnumValues, Does.Contain("Worker"));
        });

        var get404Codes = GetDeclaredErrorCodes(getResponses.GetProperty("404"));
        Assert.Multiple(() =>
        {
            Assert.That(get404Codes, Does.Contain("MemberOrchard.NotFound"));
            Assert.That(get404Codes, Does.Contain("CareTask.NotFound"));
        });

        var put400Codes = GetDeclaredErrorCodes(putResponses.GetProperty("400"));
        Assert.Multiple(() =>
        {
            Assert.That(put400Codes, Does.Contain("CareTask.TotalLaborCost.Required"));
            Assert.That(put400Codes, Does.Contain("CareTask.LaborCostCorrectionReasonRequired"));
            Assert.That(put400Codes, Does.Contain("CareTask.LaborCostUnchanged"));
        });

        var put409Codes = GetDeclaredErrorCodes(putResponses.GetProperty("409"));
        Assert.Multiple(() =>
        {
            Assert.That(put409Codes, Does.Contain("CareTask.LaborCostNotAllowed"));
            Assert.That(put409Codes, Does.Contain("Common.ConcurrencyConflict"));
        });
    }
}
