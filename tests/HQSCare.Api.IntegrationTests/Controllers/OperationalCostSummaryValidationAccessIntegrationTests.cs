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
using HQSCare.Application.Features.OperationalCostSummaries.Validation;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class OperationalCostSummaryValidationAccessIntegrationTests
{
    private const string SummaryPath = "/api/orchards/{orchardId}/operational-cost-summary";

    private static readonly string[] ExpectedScopeValues = ["Task", "Zone", "CropSeason"];
    // Since UC-082 references CropSeasonStatus from a non-nullable property, the shared enum no longer carries null;
    // cropSeasonStatus stays nullable through its oneOf [null, $ref] wrapper.
    private static readonly string[] ExpectedCropSeasonStatusValues = ["Active", "Closed", "Cancelled"];
    private static readonly string[] ExpectedQueryParameters = ["scope", "fromDate", "toDate", "targetId", "pageNumber", "pageSize"];

    private static readonly string[] ExpectedSummaryProperties =
    [
        "scope", "targetId", "fromDate", "toDate", "hasCostData", "allocated", "unallocated", "directExpensesByCategory",
        "toolPurchaseSpending", "toolPurchaseCount", "hasUnknownToolPurchaseAmount", "rows"
    ];

    private static readonly string[] ExpectedBreakdownProperties =
    [
        "consumableCost", "laborCost", "directExpenses", "estimatedOperationalCost", "taskCount", "unrecordedLaborTaskCount",
        "hasUnknownConsumableCost", "hasUnrecordedLaborCost", "hasInconsistentAttribution"
    ];

    private static readonly string[] ExpectedRowProperties =
    [
        "targetId", "taskType", "taskStatus", "executionDate", "zoneId", "zoneName", "cropSeasonId", "cropSeasonName",
        "cropSeasonStatus", "startDate", "endDate", "consumableCost", "laborCost", "directExpenses", "estimatedOperationalCost",
        "taskCount", "unrecordedLaborTaskCount", "hasUnknownConsumableCost", "hasUnrecordedLaborCost", "hasInconsistentAttribution"
    ];

    private static readonly string[] ExpectedCategoryAmountProperties = ["category", "amount"];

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

    private static string Url(Guid orchardId, string query) => OperationalCostSummaryTestData.SummaryUrl(orchardId, query);

    [Test]
    public async Task MissingScopeOrPeriod_Returns400()
    {
        var (client, _, o) = await CreateOwnerWithOrchardAsync();

        using (var noScope = await client.GetAsync(Url(o.OrchardId, "fromDate=2026-10-01&toDate=2026-10-31")))
        {
            await AssertValidationErrorAsync(noScope, "scope", OperationalCostSummaryValidationCodes.ScopeRequired);
        }

        using (var noFrom = await client.GetAsync(Url(o.OrchardId, "scope=Zone&toDate=2026-10-31")))
        {
            await AssertValidationErrorAsync(noFrom, "fromDate", OperationalCostSummaryValidationCodes.FromDateRequired);
        }

        using (var noTo = await client.GetAsync(Url(o.OrchardId, "scope=Zone&fromDate=2026-10-01")))
        {
            await AssertValidationErrorAsync(noTo, "toDate", OperationalCostSummaryValidationCodes.ToDateRequired);
        }
    }

    [Test]
    public async Task InvalidScopeDatesOrTarget_Returns400()
    {
        var (client, _, o) = await CreateOwnerWithOrchardAsync();

        // ASP.NET's enum model binder rejects undefined numeric values before the validator runs, so the validator's
        // Scope.InvalidValue rule is only a defensive layer for callers that bypass HTTP binding.
        using (var undefinedScope = await client.GetAsync(Url(o.OrchardId, "scope=99&fromDate=2026-10-01&toDate=2026-10-31")))
        {
            await AssertValidationErrorAsync(undefinedScope, "scope", "Common.InvalidInputType");
        }

        using (var fromTooEarly = await client.GetAsync(Url(o.OrchardId, "scope=Zone&fromDate=1999-12-31&toDate=2026-10-31")))
        {
            await AssertValidationErrorAsync(fromTooEarly, "fromDate", OperationalCostSummaryValidationCodes.FromDateOutOfRange);
        }

        using (var toTooLate = await client.GetAsync(Url(o.OrchardId, "scope=Zone&fromDate=2026-10-01&toDate=2101-01-01")))
        {
            await AssertValidationErrorAsync(toTooLate, "toDate", OperationalCostSummaryValidationCodes.ToDateOutOfRange);
        }

        using (var reversed = await client.GetAsync(Url(o.OrchardId, "scope=Zone&fromDate=2026-10-31&toDate=2026-10-01")))
        {
            await AssertValidationErrorAsync(reversed, "toDate", OperationalCostSummaryValidationCodes.ToDateBeforeFromDate);
        }

        using var emptyTarget = await client.GetAsync(Url(o.OrchardId,
            "scope=Zone&fromDate=2026-10-01&toDate=2026-10-31&targetId=00000000-0000-0000-0000-000000000000"));
        await AssertValidationErrorAsync(emptyTarget, "targetId", OperationalCostSummaryValidationCodes.TargetIdInvalidValue);
    }

    [TestCase("scope=Weekly&fromDate=2026-10-01&toDate=2026-10-31", "scope")]
    [TestCase("scope=Zone&fromDate=2026-13-45&toDate=2026-10-31", "fromDate")]
    [TestCase("scope=Zone&fromDate=2026-10-01&toDate=2026-10-31&targetId=not-a-guid", "targetId")]
    [TestCase("scope=Zone&fromDate=2026-10-01&toDate=2026-10-31&pageNumber=abc", "pageNumber")]
    public async Task MalformedQuery_Returns400(string query, string field)
    {
        var (client, _, o) = await CreateOwnerWithOrchardAsync();

        using var response = await client.GetAsync(Url(o.OrchardId, query));

        await AssertValidationErrorAsync(response, field, "Common.InvalidInputType");
    }

    [Test]
    public async Task InvalidPaging_Returns400()
    {
        var (client, _, o) = await CreateOwnerWithOrchardAsync();

        using (var pageZero = await client.GetAsync(Url(o.OrchardId, OperationalCostSummaryTestData.PeriodQuery("Zone", page: 0))))
        {
            await AssertValidationErrorAsync(pageZero, "pageNumber", CommonValidationCodes.PageNumberOutOfRange);
        }

        using (var sizeZero = await client.GetAsync(Url(o.OrchardId, OperationalCostSummaryTestData.PeriodQuery("Zone", size: 0))))
        {
            await AssertValidationErrorAsync(sizeZero, "pageSize", CommonValidationCodes.PageSizeOutOfRange);
        }

        using var sizeTooBig = await client.GetAsync(Url(o.OrchardId, OperationalCostSummaryTestData.PeriodQuery("Zone", size: 101)));
        await AssertValidationErrorAsync(sizeTooBig, "pageSize", CommonValidationCodes.PageSizeOutOfRange);
    }

    [Test]
    public async Task TargetMissingOrFromAnotherOrchard_Returns404PerScope()
    {
        var (clientA, _, orchardA) = await CreateOwnerWithOrchardAsync();
        var (_, ownerB, orchardB) = await CreateOwnerWithOrchardAsync();
        var (seasonB, _) = await OperationalCostSummaryTestData.SeedSeasonAsync(_factory, orchardB);
        var taskB = await OperationalCostSummaryTestData.SeedTaskAsync(
            _factory, orchardB, ownerB, CareTaskTargetScope.Zone, CareTaskStatus.Completed, OperationalCostSummaryTestData.Day,
            laborCost: 1m);

        var cases = new (string Scope, Guid ForeignTarget, string ErrorCode)[]
        {
            ("Task", taskB, "CareTask.NotFound"),
            ("Zone", orchardB.ZoneId, "Zone.NotFound"),
            ("CropSeason", seasonB, "CropSeason.NotFound")
        };

        foreach (var (scope, foreignTarget, errorCode) in cases)
        {
            using var missingResponse = await clientA.GetAsync(Url(orchardA.OrchardId,
                OperationalCostSummaryTestData.PeriodQuery(scope, targetId: Guid.NewGuid())));
            using var missingDoc = await AssertProblemAsync(missingResponse, HttpStatusCode.NotFound, errorCode);

            using var foreignResponse = await clientA.GetAsync(Url(orchardA.OrchardId,
                OperationalCostSummaryTestData.PeriodQuery(scope, targetId: foreignTarget)));
            using var foreignDoc = await AssertProblemAsync(foreignResponse, HttpStatusCode.NotFound, errorCode);

            AssertSameNotFoundShape(missingDoc, foreignDoc);
        }
    }

    [Test]
    public async Task Summary_Anonymous_Returns401()
    {
        using var response = await _client.GetAsync(Url(Guid.NewGuid(), OperationalCostSummaryTestData.PeriodQuery("Zone")));

        using var doc = await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "Auth.Unauthorized");
    }

    [Test]
    public async Task Summary_CooperativeRepresentative_Returns403()
    {
        var (_, _, o) = await CreateOwnerWithOrchardAsync();
        var (coopClient, _) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.CooperativeRepresentative);

        using var response = await coopClient.GetAsync(Url(o.OrchardId, OperationalCostSummaryTestData.PeriodQuery("Zone")));

        using var doc = await AssertProblemAsync(response, HttpStatusCode.Forbidden, "Auth.Forbidden");
    }

    [Test]
    public async Task Summary_OrchardOfAnotherOwnerOrMissing_Returns404()
    {
        var (clientA, _, _) = await CreateOwnerWithOrchardAsync();
        var (_, ownerB, orchardB) = await CreateOwnerWithOrchardAsync();
        await OperationalCostSummaryTestData.SeedTaskAsync(
            _factory, orchardB, ownerB, CareTaskTargetScope.Zone, CareTaskStatus.Completed, OperationalCostSummaryTestData.Day,
            laborCost: 1000m);

        using var foreignResponse = await clientA.GetAsync(Url(orchardB.OrchardId, OperationalCostSummaryTestData.PeriodQuery("Zone")));
        var foreignBody = await foreignResponse.Content.ReadAsStringAsync();
        using var foreignDoc = await AssertProblemAsync(foreignResponse, HttpStatusCode.NotFound, "MemberOrchard.NotFound");

        using var missingResponse = await clientA.GetAsync(Url(Guid.NewGuid(), OperationalCostSummaryTestData.PeriodQuery("Zone")));
        using var missingDoc = await AssertProblemAsync(missingResponse, HttpStatusCode.NotFound, "MemberOrchard.NotFound");

        AssertSameNotFoundShape(foreignDoc, missingDoc);
        Assert.That(foreignBody, Does.Not.Contain("laborCost"), "A foreign orchard's cost data must not leak into the 404 body.");
    }

    [Test]
    public async Task Summary_OpenApi_DeclaresOperationSchemasEnumAndErrors()
    {
        using var response = await _client.GetAsync("/openapi/v1.json");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;

        var operation = root.GetProperty("paths").GetProperty(SummaryPath).GetProperty("get");
        var responses = operation.GetProperty("responses");
        var successSchema = responses.GetProperty("200").GetProperty("content").GetProperty("application/json").GetProperty("schema");
        var parameterNames = operation.GetProperty("parameters").EnumerateArray()
            .Where(p => p.GetProperty("in").GetString() == "query")
            .Select(p => p.GetProperty("name").GetString()!)
            .ToList();

        var schemas = root.GetProperty("components").GetProperty("schemas");

        Assert.Multiple(() =>
        {
            Assert.That(operation.GetProperty("operationId").GetString(), Is.EqualTo("OperationalCostSummary_Get"));
            Assert.That(successSchema.TryGetProperty("$ref", out var refProp)
                        && refProp.GetString()!.EndsWith("OperationalCostSummaryResponse", StringComparison.Ordinal),
                Is.True, "Response 200 schema must reference OperationalCostSummaryResponse.");
            foreach (var status in DeclaredErrorStatuses)
            {
                Assert.That(responses.TryGetProperty(status, out _), Is.True, $"GET must declare {status}.");
            }

            Assert.That(responses.TryGetProperty("409", out _), Is.False, "Read-only GET must not declare 409.");
            Assert.That(responses.TryGetProperty("415", out _), Is.False, "GET without body must not declare 415.");
            Assert.That(parameterNames, Is.EquivalentTo(ExpectedQueryParameters));

            Assert.That(EnumValues(schemas, "CostSummaryScope"), Is.EquivalentTo(ExpectedScopeValues));
            Assert.That(EnumValues(schemas, "CropSeasonStatus"), Is.EquivalentTo(ExpectedCropSeasonStatusValues));
            Assert.That(PropertyNames(schemas, "OperationalCostSummaryResponse"), Is.EquivalentTo(ExpectedSummaryProperties));
            Assert.That(PropertyNames(schemas, "CostBreakdownResponse"), Is.EquivalentTo(ExpectedBreakdownProperties));
            Assert.That(PropertyNames(schemas, "CostSummaryRowResponse"), Is.EquivalentTo(ExpectedRowProperties));
            Assert.That(PropertyNames(schemas, "CategoryAmountResponse"), Is.EquivalentTo(ExpectedCategoryAmountProperties));
        });
    }

    [Test]
    public async Task Summary_DoesNotChangeData()
    {
        var (client, ownerId, o) = await CreateOwnerWithOrchardAsync();
        var (seasonId, stageId) = await OperationalCostSummaryTestData.SeedSeasonAsync(_factory, o);
        var taskId = await OperationalCostSummaryTestData.SeedTaskAsync(
            _factory, o, ownerId, CareTaskTargetScope.Zone, CareTaskStatus.Verified, OperationalCostSummaryTestData.Day,
            seasonId, stageId, laborCost: 500m, materials: [new MaterialUse(2m, 1m, 1000m)]);
        var expenseId = await OperationalCostSummaryTestData.SeedExpenseAsync(
            _factory, o.OrchardId, OperationalCostSummaryTestData.Day, 700m, seasonId: seasonId);
        await OperationalCostSummaryTestData.SeedToolPurchaseAsync(
            _factory, o, new DateTimeOffset(2026, 10, 15, 3, 0, 0, TimeSpan.Zero), 300m);

        var before = await SnapshotAsync(o.OrchardId, taskId, expenseId);

        foreach (var scope in new[] { "Task", "Zone", "CropSeason" })
        {
            var summary = await OperationalCostSummaryTestData.GetSummaryAsync(
                client, o.OrchardId, OperationalCostSummaryTestData.PeriodQuery(scope));
            Assert.That(summary.HasCostData, Is.True, $"{scope} summary must see the seeded costs.");
        }

        var after = await SnapshotAsync(o.OrchardId, taskId, expenseId);

        Assert.Multiple(() =>
        {
            Assert.That(after.ChangeHistories, Is.EqualTo(before.ChangeHistories));
            Assert.That(after.Expenses, Is.EqualTo(before.Expenses));
            Assert.That(after.Movements, Is.EqualTo(before.Movements));
            Assert.That(after.Tasks, Is.EqualTo(before.Tasks));
            Assert.That(after.TaskRowVersion, Is.EqualTo(before.TaskRowVersion));
            Assert.That(after.ExpenseRowVersion, Is.EqualTo(before.ExpenseRowVersion));
        });
    }

    private static List<string?> EnumValues(JsonElement schemas, string name) =>
        schemas.GetProperty(name).GetProperty("enum").EnumerateArray().Select(e => e.GetString()).ToList();

    private static List<string> PropertyNames(JsonElement schemas, string name) =>
        schemas.GetProperty(name).GetProperty("properties").EnumerateObject().Select(p => p.Name).ToList();

    private async Task<(int ChangeHistories, int Expenses, int Movements, int Tasks, byte[] TaskRowVersion, byte[] ExpenseRowVersion)> SnapshotAsync(
        Guid orchardId, Guid taskId, Guid expenseId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var changeHistories = await db.ChangeHistories.AsNoTracking().CountAsync();
        var expenses = await db.OperationalExpenses.AsNoTracking().CountAsync(e => e.MemberOrchardId == orchardId);
        var movements = await db.InventoryMovements.AsNoTracking().CountAsync(m => m.InventoryItem!.MemberOrchardId == orchardId);
        var tasks = await db.CareTasks.AsNoTracking().CountAsync(t => t.MemberOrchardId == orchardId);
        var taskRowVersion = await db.CareTasks.AsNoTracking().Where(t => t.Id == taskId).Select(t => t.RowVersion).SingleAsync();
        var expenseRowVersion = await db.OperationalExpenses.AsNoTracking().Where(e => e.Id == expenseId).Select(e => e.RowVersion).SingleAsync();

        return (changeHistories, expenses, movements, tasks, taskRowVersion, expenseRowVersion);
    }
}
