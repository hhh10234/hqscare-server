using System.Net;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Enums;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class ExecutedCareTasksValidationAccessIntegrationTests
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
        await ExecutedCareTaskTestData.DeleteVerifiedTasksAsync(_factory);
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
        Assert.That(matchingError.GetProperty("field").GetString(), Is.EqualTo(field));
        Assert.That(matchingError.GetProperty("code").GetString(), Is.EqualTo(code));
    }

    [Test]
    public async Task GetExecuted_InvalidStatus_Returns400()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var seeded = await ExecutedCareTaskTestData.SeedPlantOrchardAsync(_factory, ownerId);

        using (var resScheduled = await client.GetAsync(ExecutedCareTaskTestData.ExecutedUrl(seeded.OrchardId, "status=Scheduled")))
        {
            await AssertValidationErrorAsync(resScheduled, "status", "CareTask.Status.InvalidValue");
        }

        using (var resInProgress = await client.GetAsync(ExecutedCareTaskTestData.ExecutedUrl(seeded.OrchardId, "status=InProgress")))
        {
            await AssertValidationErrorAsync(resInProgress, "status", "CareTask.Status.InvalidValue");
        }

        using (var resCancelled = await client.GetAsync(ExecutedCareTaskTestData.ExecutedUrl(seeded.OrchardId, "status=Cancelled")))
        {
            await AssertValidationErrorAsync(resCancelled, "status", "CareTask.Status.InvalidValue");
        }

        using (var resFoo = await client.GetAsync(ExecutedCareTaskTestData.ExecutedUrl(seeded.OrchardId, "status=Foo")))
        {
            await AssertValidationErrorAsync(resFoo, "status", "Common.InvalidInputType");
        }
    }

    [Test]
    public async Task GetExecuted_InvalidDateRange_Returns400()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var seeded = await ExecutedCareTaskTestData.SeedPlantOrchardAsync(_factory, ownerId);

        using (var resFromOutOfRange = await client.GetAsync(ExecutedCareTaskTestData.ExecutedUrl(seeded.OrchardId, "fromDate=1999-12-31")))
        {
            await AssertValidationErrorAsync(resFromOutOfRange, "fromDate", "CareTask.FromDate.OutOfRange");
        }

        using (var resToOutOfRange = await client.GetAsync(ExecutedCareTaskTestData.ExecutedUrl(seeded.OrchardId, "toDate=2101-01-01")))
        {
            await AssertValidationErrorAsync(resToOutOfRange, "toDate", "CareTask.ToDate.OutOfRange");
        }

        using (var resInverted = await client.GetAsync(ExecutedCareTaskTestData.ExecutedUrl(seeded.OrchardId, "fromDate=2026-11-30&toDate=2026-11-01")))
        {
            await AssertValidationErrorAsync(resInverted, "fromDate", "CareTask.FromDate.GreaterThanToDate");
        }

        using (var resToOutOfRangeNoInverted = await client.GetAsync(ExecutedCareTaskTestData.ExecutedUrl(seeded.OrchardId, "fromDate=2026-11-30&toDate=2101-01-01")))
        {
            using var doc = await AssertProblemAsync(resToOutOfRangeNoInverted, HttpStatusCode.BadRequest, "Common.ValidationFailed");
            var validationErrors = doc.RootElement.GetProperty("validationErrors").EnumerateArray().ToList();
            Assert.Multiple(() =>
            {
                Assert.That(validationErrors.Any(e => e.GetProperty("field").GetString() == "toDate" && e.GetProperty("code").GetString() == "CareTask.ToDate.OutOfRange"), Is.True, "Must contain CareTask.ToDate.OutOfRange for toDate");
                Assert.That(validationErrors.Any(e => e.GetProperty("code").GetString() == "CareTask.FromDate.GreaterThanToDate"), Is.False, "Must not contain CareTask.FromDate.GreaterThanToDate");
            });
        }

        using (var resInvalidDate = await client.GetAsync(ExecutedCareTaskTestData.ExecutedUrl(seeded.OrchardId, "fromDate=2026-13-01")))
        {
            await AssertValidationErrorAsync(resInvalidDate, "fromDate", "Common.InvalidInputType");
        }
    }

    [Test]
    public async Task GetExecuted_InvalidPaging_Returns400()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var seeded = await ExecutedCareTaskTestData.SeedPlantOrchardAsync(_factory, ownerId);

        using (var resPageNumberZero = await client.GetAsync(ExecutedCareTaskTestData.ExecutedUrl(seeded.OrchardId, "pageNumber=0")))
        {
            await AssertValidationErrorAsync(resPageNumberZero, "pageNumber", "Common.PageNumber.OutOfRange");
        }

        using (var resPageSizeZero = await client.GetAsync(ExecutedCareTaskTestData.ExecutedUrl(seeded.OrchardId, "pageSize=0")))
        {
            await AssertValidationErrorAsync(resPageSizeZero, "pageSize", "Common.PageSize.OutOfRange");
        }

        using (var resPageSize101 = await client.GetAsync(ExecutedCareTaskTestData.ExecutedUrl(seeded.OrchardId, "pageSize=101")))
        {
            await AssertValidationErrorAsync(resPageSize101, "pageSize", "Common.PageSize.OutOfRange");
        }

        using (var resInvalidLaborCost = await client.GetAsync(ExecutedCareTaskTestData.ExecutedUrl(seeded.OrchardId, "laborCostRecorded=abc")))
        {
            await AssertValidationErrorAsync(resInvalidLaborCost, "laborCostRecorded", "Common.InvalidInputType");
        }

        using (var resInvalidPageNumber = await client.GetAsync(ExecutedCareTaskTestData.ExecutedUrl(seeded.OrchardId, "pageNumber=abc")))
        {
            await AssertValidationErrorAsync(resInvalidPageNumber, "pageNumber", "Common.InvalidInputType");
        }
    }

    [Test]
    public async Task GetExecuted_Anonymous_Returns401()
    {
        var (_, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var seeded = await ExecutedCareTaskTestData.SeedPlantOrchardAsync(_factory, ownerId);

        using var response = await _client.GetAsync(ExecutedCareTaskTestData.ExecutedUrl(seeded.OrchardId));
        var body = await response.Content.ReadAsStringAsync();
        using var doc = await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "Auth.Unauthorized");
        Assert.That(body, Does.Not.Contain("taskId"));
    }

    [Test]
    public async Task GetExecuted_CooperativeRepresentative_Returns403()
    {
        var (_, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var seeded = await ExecutedCareTaskTestData.SeedPlantOrchardAsync(_factory, ownerId);
        var taskIds = await ExecutedCareTaskTestData.SeedTasksAsync(
            _factory, seeded, ownerId,
            new ExecutedCareTaskTestData.TaskSpec(
                CareTaskTargetScope.Zone,
                CareTaskStatus.Completed,
                ExecutedCareTaskTestData.BaseDay,
                ExecutedCareTaskTestData.BaseTime.AddHours(1)));
        var taskId = taskIds[0];

        var (coopClient, _) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.CooperativeRepresentative);

        using var response = await coopClient.GetAsync(ExecutedCareTaskTestData.ExecutedUrl(seeded.OrchardId));
        var body = await response.Content.ReadAsStringAsync();
        using var doc = await AssertProblemAsync(response, HttpStatusCode.Forbidden, "Auth.Forbidden");
        Assert.That(body, Does.Not.Contain(taskId.ToString()));
    }

    [Test]
    public async Task GetExecuted_OrchardOfAnotherOwnerOrMissing_Returns404()
    {
        var (clientA, ownerAId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        await ExecutedCareTaskTestData.SeedPlantOrchardAsync(_factory, ownerAId);

        var (_, ownerBId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var seededB = await ExecutedCareTaskTestData.SeedPlantOrchardAsync(_factory, ownerBId);
        var taskIdsB = await ExecutedCareTaskTestData.SeedTasksAsync(
            _factory, seededB, ownerBId,
            new ExecutedCareTaskTestData.TaskSpec(
                CareTaskTargetScope.Zone,
                CareTaskStatus.Verified,
                ExecutedCareTaskTestData.BaseDay,
                ExecutedCareTaskTestData.BaseTime.AddHours(1),
                LaborCost: 500000m));
        var taskBId = taskIdsB[0];

        using var resOrchardB = await clientA.GetAsync(ExecutedCareTaskTestData.ExecutedUrl(seededB.OrchardId));
        var bodyB = await resOrchardB.Content.ReadAsStringAsync();
        using var docB = await AssertProblemAsync(resOrchardB, HttpStatusCode.NotFound, "MemberOrchard.NotFound");

        var missingOrchardId = Guid.NewGuid();
        using var resMissing = await clientA.GetAsync(ExecutedCareTaskTestData.ExecutedUrl(missingOrchardId));
        var bodyMissing = await resMissing.Content.ReadAsStringAsync();
        using var docMissing = await AssertProblemAsync(resMissing, HttpStatusCode.NotFound, "MemberOrchard.NotFound");

        Assert.Multiple(() =>
        {
            Assert.That(docMissing.RootElement.GetProperty("status").GetInt32(),
                Is.EqualTo(docB.RootElement.GetProperty("status").GetInt32()));
            Assert.That(docMissing.RootElement.GetProperty("errorCode").GetString(),
                Is.EqualTo(docB.RootElement.GetProperty("errorCode").GetString()));
            Assert.That(docB.RootElement.GetProperty("title").GetString(),
                Is.EqualTo($"Member orchard with identifier '{seededB.OrchardId}' was not found."));
            Assert.That(docMissing.RootElement.GetProperty("title").GetString(),
                Is.EqualTo($"Member orchard with identifier '{missingOrchardId}' was not found."));

            Assert.That(bodyB, Does.Not.Contain(taskBId.ToString()));
            Assert.That(bodyB, Does.Not.Contain("500000"));
            Assert.That(bodyB, Does.Not.Contain("ZN-01"));

            Assert.That(bodyMissing, Does.Not.Contain(taskBId.ToString()));
            Assert.That(bodyMissing, Does.Not.Contain("500000"));
            Assert.That(bodyMissing, Does.Not.Contain("ZN-01"));
        });
    }

    [Test]
    public async Task GetExecuted_OpenApi_DeclaresOperationQueryAndSchema()
    {
        using var response = await _client.GetAsync("/openapi/v1.json");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;

        var executedPath = root.GetProperty("paths")
            .GetProperty("/api/orchards/{orchardId}/care-tasks/executed");
        var getOperation = executedPath.GetProperty("get");

        Assert.That(getOperation.GetProperty("operationId").GetString(), Is.EqualTo("CareTasks_GetExecutedTasks"));

        var parameters = getOperation.GetProperty("parameters").EnumerateArray().ToList();
        var pathParams = parameters.Where(p => p.GetProperty("in").GetString() == "path")
            .Select(p => p.GetProperty("name").GetString()!)
            .ToList();
        var queryParams = parameters.Where(p => p.GetProperty("in").GetString() == "query")
            .Select(p => p.GetProperty("name").GetString()!)
            .ToList();

        Assert.Multiple(() =>
        {
            Assert.That(pathParams, Is.EquivalentTo(["orchardId"]));
            Assert.That(queryParams, Is.EquivalentTo(["status", "laborCostRecorded", "fromDate", "toDate", "pageNumber", "pageSize"]));
        });

        var responses = getOperation.GetProperty("responses");
        Assert.That(responses.GetProperty("200").GetProperty("content").TryGetProperty("application/json", out _), Is.True);

        string[] expectedProblemStatuses = ["400", "401", "403", "404"];
        foreach (var status in expectedProblemStatuses)
        {
            Assert.That(responses.GetProperty(status).GetProperty("content").TryGetProperty("application/problem+json", out _),
                Is.True, $"GET {status} must declare application/problem+json.");
        }

        var schemas = root.GetProperty("components").GetProperty("schemas");
        Assert.That(schemas.TryGetProperty("ExecutedCareTaskDto", out var executedCareTaskDtoSchema), Is.True);

        var properties = executedCareTaskDtoSchema.GetProperty("properties");
        var propertyNames = properties.EnumerateObject().Select(p => p.Name).ToList();

        string[] expectedProperties =
        [
            "taskId", "taskType", "status", "executionMethod", "targetScope", "executionDate",
            "completedAt", "verifiedAt", "cropSeasonId", "cropSeasonName", "zoneId", "zoneCode",
            "zoneName", "rowId", "rowCode", "rowName", "plantId", "plantPositionCode",
            "targetPlantCount", "workerCount", "totalLaborCost"
        ];

        Assert.Multiple(() =>
        {
            Assert.That(propertyNames, Has.Count.EqualTo(21));
            Assert.That(propertyNames, Is.EquivalentTo(expectedProperties));
            Assert.That(propertyNames.Any(p => p.Contains("phone", StringComparison.OrdinalIgnoreCase)), Is.False);
            Assert.That(propertyNames.Any(p => p.Contains("rowVersion", StringComparison.OrdinalIgnoreCase)), Is.False);
        });
    }
}
