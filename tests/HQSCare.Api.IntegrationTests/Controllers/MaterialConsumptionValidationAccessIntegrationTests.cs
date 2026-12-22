using System.Net;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using HQSCare.Application.Features.MaterialConsumption.Validation;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class MaterialConsumptionValidationAccessIntegrationTests
{
    private const string ReportPath = "/api/orchards/{orchardId}/material-consumption";

    private static readonly string[] ExpectedQueryParameters =
        ["cropSeasonId", "zoneId", "inventoryItemId", "fromDate", "toDate", "pageNumber", "pageSize"];

    private static readonly string[] ExpectedReportProperties =
    [
        "cropSeasonId", "zoneId", "inventoryItemId", "fromDate", "toDate", "hasConsumption", "itemCount", "taskCount",
        "totalEstimatedCost", "hasUnknownCostBasis", "rows"
    ];

    private static readonly string[] ExpectedRowProperties =
    [
        "inventoryItemId", "itemName", "itemStatus", "inputProductId", "stockUnitId", "stockUnitCode", "stockUnitName",
        "quantityUsed", "taskCount", "estimatedCost", "hasUnknownCostBasis", "unknownCostQuantity"
    ];

    private static readonly string[] DeclaredErrorStatuses = ["400", "401", "403", "404"];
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
        await MaterialConsumptionTestData.DeleteVerifiedTasksAsync(_factory);
        await OperationalCostSummaryTestData.DeleteVerifiedTasksAsync(_factory);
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

    private static async Task AssertValidationErrorAsync(HttpResponseMessage response, string field, string code)
    {
        using var doc = await AssertProblemAsync(response, HttpStatusCode.BadRequest, "Common.ValidationFailed");
        Assert.That(doc.RootElement.TryGetProperty("validationErrors", out var validationErrorsProp), Is.True,
            "ProblemDetails must contain validationErrors.");
        var matches = validationErrorsProp.EnumerateArray()
            .Where(e => string.Equals(e.GetProperty("field").GetString(), field, StringComparison.OrdinalIgnoreCase))
            .Select(e => e.GetProperty("code").GetString())
            .ToList();
        Assert.That(matches, Does.Contain(code), $"Field '{field}' must report validation code '{code}'.");
    }

    private static void AssertSameNotFoundShape(JsonDocument first, JsonDocument second)
    {
        // Titles embed the requested id, so indistinguishable 404s are compared on status, errorCode and type only.
        Assert.Multiple(() =>
        {
            Assert.That(first.RootElement.GetProperty("status").GetInt32(), Is.EqualTo(second.RootElement.GetProperty("status").GetInt32()));
            Assert.That(first.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo(second.RootElement.GetProperty("errorCode").GetString()));
            Assert.That(first.RootElement.GetProperty("type").GetString(), Is.EqualTo(second.RootElement.GetProperty("type").GetString()));
        });
    }

    private async Task<(HttpClient Client, Guid OwnerId, CostOrchard Orchard)> CreateOwnerWithOrchardAsync()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var orchard = await OperationalCostSummaryTestData.SeedOrchardAsync(_factory, ownerId);
        return (client, ownerId, orchard);
    }

    private static string Url(Guid orchardId, string? query = null) => MaterialConsumptionTestData.ReportUrl(orchardId, query);

    [Test]
    public async Task InvalidFilterIdsOrDates_Returns400()
    {
        var (client, _, orchard) = await CreateOwnerWithOrchardAsync();
        var cases = new (string Query, string Field, string Code)[]
        {
            ("cropSeasonId=00000000-0000-0000-0000-000000000000", "cropSeasonId", MaterialConsumptionValidationCodes.CropSeasonIdInvalidValue),
            ("zoneId=00000000-0000-0000-0000-000000000000", "zoneId", MaterialConsumptionValidationCodes.ZoneIdInvalidValue),
            ("inventoryItemId=00000000-0000-0000-0000-000000000000", "inventoryItemId", MaterialConsumptionValidationCodes.InventoryItemIdInvalidValue),
            ("fromDate=1999-12-31", "fromDate", MaterialConsumptionValidationCodes.FromDateOutOfRange),
            ("toDate=2101-01-01", "toDate", MaterialConsumptionValidationCodes.ToDateOutOfRange),
            ("fromDate=2026-10-31&toDate=2026-10-01", "toDate", MaterialConsumptionValidationCodes.ToDateBeforeFromDate)
        };

        foreach (var (query, field, code) in cases)
        {
            using var response = await client.GetAsync(Url(orchard.OrchardId, query));
            await AssertValidationErrorAsync(response, field, code);
        }
    }

    [TestCase("cropSeasonId=not-a-guid", "cropSeasonId")]
    [TestCase("zoneId=xyz", "zoneId")]
    [TestCase("inventoryItemId=123", "inventoryItemId")]
    [TestCase("fromDate=2026-13-45", "fromDate")]
    [TestCase("toDate=yesterday", "toDate")]
    [TestCase("pageNumber=abc", "pageNumber")]
    public async Task MalformedQuery_Returns400InvalidInputType(string query, string field)
    {
        var (client, _, orchard) = await CreateOwnerWithOrchardAsync();
        using var response = await client.GetAsync(Url(orchard.OrchardId, query));
        await AssertValidationErrorAsync(response, field, "Common.InvalidInputType");
    }

    [Test]
    public async Task InvalidPaging_Returns400()
    {
        var (client, _, orchard) = await CreateOwnerWithOrchardAsync();
        var cases = new (string Query, string Field, string Code)[]
        {
            ("pageNumber=0", "pageNumber", CommonValidationCodes.PageNumberOutOfRange),
            ("pageSize=0", "pageSize", CommonValidationCodes.PageSizeOutOfRange),
            ("pageSize=101", "pageSize", CommonValidationCodes.PageSizeOutOfRange)
        };

        foreach (var (query, field, code) in cases)
        {
            using var response = await client.GetAsync(Url(orchard.OrchardId, query));
            await AssertValidationErrorAsync(response, field, code);
        }
    }

    [Test]
    public async Task FilterTargetMissingOrFromAnotherOrchard_Returns404PerTarget()
    {
        var (clientA, _, orchardA) = await CreateOwnerWithOrchardAsync();
        var (_, _, orchardB) = await CreateOwnerWithOrchardAsync();
        var (seasonB, _) = await OperationalCostSummaryTestData.SeedSeasonAsync(_factory, orchardB);
        var itemB = await MaterialConsumptionTestData.SeedMaterialAsync(_factory, orchardB.OrchardId, orchardB.UnitId, "Bravo", 1000m);
        var cases = new (string Parameter, Guid ForeignId, string ErrorCode)[]
        {
            ("cropSeasonId", seasonB, "CropSeason.NotFound"),
            ("zoneId", orchardB.ZoneId, "Zone.NotFound"),
            ("inventoryItemId", itemB, "InventoryItem.NotFound")
        };

        foreach (var (parameter, foreignId, errorCode) in cases)
        {
            using var missingResponse = await clientA.GetAsync(Url(orchardA.OrchardId, $"{parameter}={Guid.NewGuid()}"));
            using var missingDoc = await AssertProblemAsync(missingResponse, HttpStatusCode.NotFound, errorCode);
            using var foreignResponse = await clientA.GetAsync(Url(orchardA.OrchardId, $"{parameter}={foreignId}"));
            using var foreignDoc = await AssertProblemAsync(foreignResponse, HttpStatusCode.NotFound, errorCode);
            AssertSameNotFoundShape(missingDoc, foreignDoc);
        }
    }

    [Test]
    public async Task ToolItemFilter_Returns400InvalidItemType()
    {
        var (client, _, orchard) = await CreateOwnerWithOrchardAsync();
        var tool = await MaterialConsumptionTestData.SeedToolAsync(_factory, orchard.OrchardId, orchard.UnitId, "Tool");
        using var response = await client.GetAsync(Url(orchard.OrchardId, $"inventoryItemId={tool}"));
        using var doc = await AssertProblemAsync(response, HttpStatusCode.BadRequest, "InventoryItem.InvalidItemType");
    }

    [Test]
    public async Task Report_Anonymous_Returns401()
    {
        using var response = await _client.GetAsync(Url(Guid.NewGuid()));
        using var doc = await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "Auth.Unauthorized");
    }

    [Test]
    public async Task Report_CooperativeRepresentative_Returns403()
    {
        var (_, _, orchard) = await CreateOwnerWithOrchardAsync();
        var (coopClient, _) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.CooperativeRepresentative);
        using var response = await coopClient.GetAsync(Url(orchard.OrchardId));
        using var doc = await AssertProblemAsync(response, HttpStatusCode.Forbidden, "Auth.Forbidden");
    }

    [Test]
    public async Task Report_OrchardOfAnotherOwnerOrMissing_Returns404()
    {
        var (clientA, _, _) = await CreateOwnerWithOrchardAsync();
        var (_, ownerB, orchardB) = await CreateOwnerWithOrchardAsync();
        var (seasonB, stageB) = await OperationalCostSummaryTestData.SeedSeasonAsync(_factory, orchardB);
        var itemB = await MaterialConsumptionTestData.SeedMaterialAsync(_factory, orchardB.OrchardId, orchardB.UnitId, "Bravo secret", 1000m);
        await MaterialConsumptionTestData.SeedSeasonTaskAsync(
            _factory, orchardB, ownerB, seasonB, stageB, CareTaskTargetScope.Zone, CareTaskStatus.Verified,
            OperationalCostSummaryTestData.Day, [new ItemUse(itemB, 2m, 1m)]);

        using var foreignResponse = await clientA.GetAsync(Url(orchardB.OrchardId));
        var foreignBody = await foreignResponse.Content.ReadAsStringAsync();
        using var foreignDoc = await AssertProblemAsync(foreignResponse, HttpStatusCode.NotFound, "MemberOrchard.NotFound");
        using var missingResponse = await clientA.GetAsync(Url(Guid.NewGuid()));
        using var missingDoc = await AssertProblemAsync(missingResponse, HttpStatusCode.NotFound, "MemberOrchard.NotFound");

        AssertSameNotFoundShape(foreignDoc, missingDoc);
        Assert.Multiple(() =>
        {
            Assert.That(foreignBody, Does.Not.Contain("Bravo secret"));
            Assert.That(foreignBody, Does.Not.Contain("quantityUsed"));
        });
    }

    [Test]
    public async Task Report_OpenApi_DeclaresOperationSchemasAndErrors()
    {
        using var response = await _client.GetAsync("/openapi/v1.json");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        var operation = root.GetProperty("paths").GetProperty(ReportPath).GetProperty("get");
        var responses = operation.GetProperty("responses");
        var successSchema = responses.GetProperty("200").GetProperty("content").GetProperty("application/json").GetProperty("schema");
        var parameterNames = operation.GetProperty("parameters").EnumerateArray()
            .Where(p => p.GetProperty("in").GetString() == "query")
            .Select(p => p.GetProperty("name").GetString()!)
            .ToList();
        var schemas = root.GetProperty("components").GetProperty("schemas");

        Assert.Multiple(() =>
        {
            Assert.That(operation.GetProperty("operationId").GetString(), Is.EqualTo("MaterialConsumption_Get"));
            Assert.That(successSchema.TryGetProperty("$ref", out var refProp)
                        && refProp.GetString()!.EndsWith("MaterialConsumptionReportResponse", StringComparison.Ordinal),
                Is.True, "Response 200 schema must reference MaterialConsumptionReportResponse.");
            foreach (var status in DeclaredErrorStatuses)
            {
                Assert.That(responses.TryGetProperty(status, out _), Is.True, $"GET must declare {status}.");
            }

            Assert.That(responses.TryGetProperty("409", out _), Is.False, "Read-only GET must not declare 409.");
            Assert.That(responses.TryGetProperty("415", out _), Is.False, "GET without body must not declare 415.");
            Assert.That(parameterNames, Is.EquivalentTo(ExpectedQueryParameters));
            Assert.That(PropertyNames(schemas, "MaterialConsumptionReportResponse"), Is.EquivalentTo(ExpectedReportProperties));
            Assert.That(PropertyNames(schemas, "MaterialConsumptionRowResponse"), Is.EquivalentTo(ExpectedRowProperties));
        });
    }

    [Test]
    public async Task Report_DoesNotChangeData()
    {
        var (client, ownerId, orchard) = await CreateOwnerWithOrchardAsync();
        var (seasonId, stageId) = await OperationalCostSummaryTestData.SeedSeasonAsync(_factory, orchard);
        var itemId = await MaterialConsumptionTestData.SeedMaterialAsync(_factory, orchard.OrchardId, orchard.UnitId, "Alpha", 1000m);
        var taskId = await MaterialConsumptionTestData.SeedSeasonTaskAsync(
            _factory, orchard, ownerId, seasonId, stageId, CareTaskTargetScope.Zone, CareTaskStatus.Verified,
            OperationalCostSummaryTestData.Day, [new ItemUse(itemId, 2m, 1m)]);
        var before = await SnapshotAsync(orchard.OrchardId, taskId, itemId);

        foreach (var query in new string?[] { null, $"cropSeasonId={seasonId}", $"inventoryItemId={itemId}&fromDate=2026-10-01&toDate=2026-10-31" })
        {
            var report = await MaterialConsumptionTestData.GetReportAsync(client, orchard.OrchardId, query);
            Assert.That(report.HasConsumption, Is.True);
        }

        var after = await SnapshotAsync(orchard.OrchardId, taskId, itemId);
        Assert.Multiple(() =>
        {
            Assert.That(after.ChangeHistories, Is.EqualTo(before.ChangeHistories));
            Assert.That(after.Movements, Is.EqualTo(before.Movements));
            Assert.That(after.Tasks, Is.EqualTo(before.Tasks));
            Assert.That(after.TaskRowVersion, Is.EqualTo(before.TaskRowVersion));
            Assert.That(after.ItemRowVersion, Is.EqualTo(before.ItemRowVersion));
            Assert.That(after.OnHandQuantity, Is.EqualTo(before.OnHandQuantity));
        });
    }

    private static List<string> PropertyNames(JsonElement schemas, string name) =>
        schemas.GetProperty(name).GetProperty("properties").EnumerateObject().Select(p => p.Name).ToList();

    private async Task<(int ChangeHistories, int Movements, int Tasks, byte[] TaskRowVersion, byte[] ItemRowVersion, decimal OnHandQuantity)> SnapshotAsync(
        Guid orchardId, Guid taskId, Guid itemId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var changeHistories = await db.ChangeHistories.AsNoTracking().CountAsync();
        var movements = await db.InventoryMovements.AsNoTracking().CountAsync(m => m.InventoryItem!.MemberOrchardId == orchardId);
        var tasks = await db.CareTasks.AsNoTracking().CountAsync(t => t.MemberOrchardId == orchardId);
        var taskRowVersion = await db.CareTasks.AsNoTracking().Where(t => t.Id == taskId).Select(t => t.RowVersion).SingleAsync();
        var item = await db.InventoryItems.AsNoTracking().Where(i => i.Id == itemId).Select(i => new { i.RowVersion, i.OnHandQuantity }).SingleAsync();
        return (changeHistories, movements, tasks, taskRowVersion, item.RowVersion, item.OnHandQuantity);
    }
}
