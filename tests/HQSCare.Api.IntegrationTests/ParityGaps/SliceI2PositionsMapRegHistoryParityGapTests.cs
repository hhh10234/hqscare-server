using System.Data.Common;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using HQSCare.Api.Controllers;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Interfaces;
#if !NAME_KEY_DROP
using HQSCare.Application.Common.Models;
#endif
using HQSCare.Application.Features.OrchardMap.DTOs;
using HQSCare.Application.Features.Orchards.DTOs;
using HQSCare.Application.Features.Plants;
using HQSCare.Application.Features.Plants.DTOs;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Persistence.Repositories;
using HQSCare.Infrastructure.Persistence.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.ParityGaps;

[TestFixture]
public sealed class SliceI2PositionsMapRegHistoryParityGapTests
{
    private static readonly JsonSerializerOptions _jsonOptions = TestJsonOptions.CaseInsensitive;
    private static readonly GeometryFactory _geometryFactory = new(new PrecisionModel(), 4326);
    private static readonly byte[] _mismatchedRowVersionBytes = [8, 7, 6, 5, 4, 3, 2, 1];
    private static readonly string[] _plantPositionsPreviewExpectedProps =
        ["mode", "count", "layoutSnapshotToken", "positions", "surplusCount", "surplusPositionIds", "cannotReduceDueToHistory", "cannotRegenerateDueToPlants", "boundingBox"];
    private static readonly string[] _configurePositionsExpectedProps =
        ["rowId", "mode", "totalPositions", "rowVersion", "positions"];
    private static readonly string[] _plantPositionListExpectedProps =
        ["rowId", "rowCount", "positions"];
    private static readonly string[] _plantPositionResponseExpectedProps =
        ["id", "positionCode", "coordinates", "rowVersion", "hasPlant"];
    private static readonly string[] _orchardMapExpectedProps =
        ["orchardId", "orchardName", "status", "hasBoundary", "boundary", "zones", "rows", "positions", "truncatedLayers"];
    private static readonly string[] _registerPlantsExpectedProps =
        ["registeredCount", "registeredPlantIds", "registeredPositionIds", "skippedOccupiedCount", "skippedOccupiedPositionIds"];
    private static readonly string[] _plantDetailExpectedProps =
        ["id", "rowVersion", "location", "varietyId", "varietyName", "plantingDate", "lifecycleStatus", "isEnded", "statusEffectiveDate", "statusReason", "notes", "replacesPlantId", "statusHistory", "positionHistoryCount", "positionHistory", "linkedHistory"];
    private static readonly string[] _plantPositionHistoryExpectedProps =
        ["location", "plants", "plantCount", "isPositionDeleted"];
    private static readonly CareTaskStatus[] _allTaskStatuses =
    [
        CareTaskStatus.Scheduled,
        CareTaskStatus.InProgress,
        CareTaskStatus.Completed,
        CareTaskStatus.Verified,
        CareTaskStatus.Cancelled
    ];
    private static readonly int[] _oneTwoThreeCodes = [1, 2, 3];
    private static readonly int[] _oneTwoCodes = [1, 2];
    private static readonly int[] _nonPositiveCounts = [0, -1];
    private static readonly int[] _topBound50 = [50];
    private static readonly bool[] _falseTrueValues = [false, true];
    private static readonly string[] _blankStrings = ["", "   "];
    private static readonly string[] _openApiProblemStatusesAll = ["400", "401", "403", "404", "409", "415"];
    private static readonly string[] _openApiProblemStatuses409 = ["400", "401", "403", "404", "409"];
    private static readonly string[] _openApiProblemStatuses404 = ["400", "401", "403", "404"];
    private static readonly string[] _truncatedZonesOnly = ["Zones"];
    private static readonly string[] _truncatedRowsOnly = ["Rows"];
    private static readonly string[] _truncatedPositionsOnly = ["Positions"];
    private static readonly string[] _tokenRequiredCodeOnly = ["Plant.ConfirmationSnapshotToken.Required"];
    private static readonly string[] _replacementStatuses = ["Active", "Removed", "Removed"];
    private static readonly string[] _forbiddenTokenVariants = ["", "   ", new string('A', 43)];
    private static readonly HttpStatusCode[] _createdAndConflict = [HttpStatusCode.Created, HttpStatusCode.Conflict];

    private const string ExternalLockDiagnosticHeader = "X-Integration-RegisterPlants-External-Lock";

    private RegistrationParityFactory _factory = null!;
    private HttpClient _client = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        _factory = new RegistrationParityFactory();
    }

    [SetUp]
    public void SetUp()
    {
        _client = _factory.CreateClient();
    }

    [TearDown]
    public void TearDown()
    {
        _client.Dispose();
    }

    [OneTimeTearDown]
    public async Task OneTimeTearDown()
    {
        await _factory.DisposeAsync();
    }

    private sealed class RegistrationParityFactory()
        : CustomWebApplicationFactory(redisKeyPrefix: "w2b-i2-" + Guid.NewGuid().ToString("N")[..8], permitLimit: 10000)
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureServices(services => RequestFailureDiagnostics.Register(services, context =>
                context.Request.Headers.ContainsKey(ExternalLockDiagnosticHeader)));
        }
    }

    private static Polygon CreatePolygon(double minX, double minY, double maxX, double maxY) =>
        _geometryFactory.CreatePolygon([
            new Coordinate(minX, minY),
            new Coordinate(maxX, minY),
            new Coordinate(maxX, maxY),
            new Coordinate(minX, maxY),
            new Coordinate(minX, minY)
        ]);

    private static LineString CreateLineString(double x1, double y1, double x2, double y2) =>
        _geometryFactory.CreateLineString([
            new Coordinate(x1, y1),
            new Coordinate(x2, y2)
        ]);

    private static Point CreatePoint(double x, double y) =>
        _geometryFactory.CreatePoint(new Coordinate(x, y));

    private HttpClient CreateBearerClient(string token, WebApplicationFactory<Program>? customFactory = null)
    {
        var client = (customFactory ?? _factory).CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private string CreateSyntheticPrincipalToken(string role)
    {
        using var scope = _factory.Services.CreateScope();
        var jwtGenerator = scope.ServiceProvider.GetRequiredService<IJwtTokenGenerator>();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var syntheticUser = User.Create(
            $"synth_{suffix}",
            $"synth_{suffix}@hqscare.com",
            "NotUsedHash123!",
            "Synthetic NonOwner",
            role: role);
        return jwtGenerator.GenerateAccessToken(syntheticUser, Guid.NewGuid()).Token;
    }

    private async Task<(string Token, MemberOrchard Orchard, Zone Zone, PlantingRow Row, Guid OwnerId)> SetupPositionHierarchyAsync(bool orchardInactive = false)
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var orchard = MemberOrchard.Create(
            $"Orchard {suffix}",
            "Ben Tre",
            approximateArea: 5000m,
            contactInformation: "0901234567",
            ownerId: ownerId);

        orchard.UpdateBoundary(CreatePolygon(105.70, 10.00, 105.80, 10.10));
        if (orchardInactive)
        {
            orchard.Deactivate("Suspended for parity verification.");
        }

        var zone = Zone.Create(orchard.Id, $"Zone {suffix}", CreatePolygon(105.71, 10.01, 105.75, 10.05));
        var row = PlantingRow.Create(zone.Id, $"Row {suffix}", CreateLineString(105.72, 10.02, 105.74, 10.04));
        await db.AddRangeAsync(orchard, zone, row);
#if !NAME_KEY_DROP
        db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = $"VO_{suffix}".ToUpperInvariant();
        db.Entry(zone).Property<string>("ZoneCode").CurrentValue = $"ZN_{suffix}".ToUpperInvariant();
        db.Entry(row).Property<string>("RowCode").CurrentValue = $"ROW_{suffix}".ToUpperInvariant();
#endif

        await db.SaveChangesAsync();

        return (token, orchard, zone, row, ownerId);
    }

    private static string PositionsBaseRoute(Guid orchardId, Guid zoneId, Guid rowId) =>
        $"/api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}/positions";

    private static async Task<HttpResponseMessage> SendRawJsonAsync(
        HttpClient client,
        HttpMethod method,
        string url,
        string rawBody,
        string mediaType = "application/json",
        string? token = null)
    {
        using var request = new HttpRequestMessage(method, url)
        {
            Content = new StringContent(rawBody, Encoding.UTF8, mediaType)
        };
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return await client.SendAsync(request);
    }

    private static async Task<JsonDocument> AssertProblemDetailsAsync(
        HttpResponseMessage response,
        HttpStatusCode expectedStatus,
        string expectedErrorCode,
        string? failureDiagnostics = null)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(expectedStatus),
            failureDiagnostics is null ? body : $"{body}{Environment.NewLine}{failureDiagnostics}");
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"), body);

        var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;
        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("type").GetString(), Is.EqualTo("https://datatracker.ietf.org/doc/html/rfc9457"));
            Assert.That(root.GetProperty("status").GetInt32(), Is.EqualTo((int)expectedStatus));
            Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo(expectedErrorCode));
            Assert.That(root.TryGetProperty("traceId", out var traceProp), Is.True);
            Assert.That(traceProp.GetString(), Is.Not.Null.And.Not.Empty);
        });

        return doc;
    }

    private static async Task AssertProblemDetailsCodeAsync(
        HttpResponseMessage response,
        HttpStatusCode expectedStatus,
        string expectedErrorCode,
        string? failureDiagnostics = null)
    {
        using var _ = await AssertProblemDetailsAsync(response, expectedStatus, expectedErrorCode, failureDiagnostics);
    }

    private static async Task AssertValidationProblemAsync(
        HttpResponseMessage response,
        params (string? Field, string Code)[] expectedErrors)
    {
        using var doc = await AssertProblemDetailsAsync(response, HttpStatusCode.BadRequest, "Common.ValidationFailed");
        Assert.That(doc.RootElement.TryGetProperty("validationErrors", out var itemsEl), Is.True);
        var items = itemsEl.EnumerateArray().ToList();
        foreach (var (field, code) in expectedErrors)
        {
            var matched = items.Any(item =>
                item.GetProperty("code").GetString() == code &&
                (field is null || string.Equals(item.GetProperty("field").GetString(), field, StringComparison.OrdinalIgnoreCase)));
            Assert.That(matched, Is.True, $"Expected validationErrors item ({field ?? "*"}, {code}) in {doc.RootElement.GetRawText()}");
        }
    }

    private static List<string> ReadValidationCodes(JsonDocument doc) =>
        doc.RootElement.GetProperty("validationErrors").EnumerateArray()
            .Select(e => e.GetProperty("code").GetString()!)
            .ToList();

    private async Task<JsonDocument> FetchOpenApiDocumentAsync()
    {
        using var response = await _client.GetAsync("/openapi/v1.json");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var content = await response.Content.ReadAsStringAsync();
        return JsonDocument.Parse(content);
    }

    private static void AssertOpenApiSchemaHasProperties(JsonElement root, string schemaName, string[] expectedProperties)
    {
        var schemas = root.GetProperty("components").GetProperty("schemas");
        Assert.That(schemas.TryGetProperty(schemaName, out var schema), Is.True, $"Schema {schemaName} must exist in OpenAPI document.");
        var props = schema.GetProperty("properties");
        foreach (var prop in expectedProperties)
        {
            Assert.That(props.TryGetProperty(prop, out _), Is.True, $"Schema {schemaName} must define property '{prop}'.");
        }
    }

    private static void AssertOpenApiProblemJsonResponse(JsonElement responses, string statusCode)
    {
        Assert.That(responses.TryGetProperty(statusCode, out var response), Is.True, $"Expected OpenAPI response status {statusCode}.");
        var content = response.GetProperty("content");
        Assert.That(content.TryGetProperty("application/problem+json", out var problemContent), Is.True, $"Status {statusCode} must declare application/problem+json.");
        Assert.That(problemContent.GetProperty("schema").GetProperty("$ref").GetString(), Is.EqualTo("#/components/schemas/ProblemDetails"));
    }

    private static void AssertOpenApiJsonResponse(JsonElement responses, string statusCode, string expectedSchemaName)
    {
        Assert.That(responses.TryGetProperty(statusCode, out var response), Is.True, $"Expected OpenAPI response status {statusCode}.");
        var content = response.GetProperty("content");
        Assert.That(content.TryGetProperty("application/json", out var jsonContent), Is.True, $"Status {statusCode} must declare application/json.");
        Assert.That(jsonContent.GetProperty("schema").GetProperty("$ref").GetString(), Is.EqualTo($"#/components/schemas/{expectedSchemaName}"));
    }

    private async Task<SeededPosition> SeedEmptyHierarchyForPlantAsync(Guid ownerId, int extraPositionsCount = 0)
    {
        var seeded = await PlantSpatialSeeder.SeedPositionWithoutPlantAsync(_factory.Services, ownerId);
        if (extraPositionsCount > 0)
        {
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.Database.SetCommandTimeout(180);
            var existingPos = await db.PlantPositions.SingleAsync(p => p.Id == seeded.PositionId);
            var list = new List<PlantPosition>(extraPositionsCount);
            for (var i = 2; i <= extraPositionsCount + 1; i++)
            {
                list.Add(PlantPosition.Create(existingPos.PlantingRowId, i, CreatePoint(106.15 + (i * 0.0001), 10.15 + (i * 0.0001))));
            }

            await db.PlantPositions.AddRangeAsync(list);
            await db.SaveChangesAsync();
        }

        return seeded;
    }

    private async Task<Guid> SeedEmptyPositionOnSameRowAsync(Guid existingPositionId, int positionCode, double lon = 106.18, double lat = 10.18)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var existing = await db.PlantPositions.SingleAsync(p => p.Id == existingPositionId);
        var newPosition = PlantPosition.Create(existing.PlantingRowId, positionCode, CreatePoint(lon, lat));
        db.PlantPositions.Add(newPosition);
        await db.SaveChangesAsync();
        return newPosition.Id;
    }

    private async Task<(Guid OrchardId, Guid ZoneId, Guid RowId, Guid PositionId, Guid VarietyId)> GetHierarchyForPositionAsync(Guid positionId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var pos = await db.PlantPositions
            .Include(p => p.PlantingRow!)
            .ThenInclude(r => r.Zone!)
            .SingleAsync(p => p.Id == positionId);
        var varietyId = await db.Varieties.OrderBy(v => v.Id).Select(v => v.Id).FirstAsync();
        return (pos.PlantingRow!.Zone!.MemberOrchardId, pos.PlantingRow.ZoneId, pos.PlantingRowId, pos.Id, varietyId);
    }

    private static async Task<string> CaptureEightTablesSnapshotJsonAsync(ApplicationDbContext db)
    {
        var orchards = await db.MemberOrchards.AsNoTracking()
            .OrderBy(x => x.Id)
            .Select(x => new
            {
                x.Id,
#if NAME_KEY_DROP
                NormalizedNameKey = EF.Property<byte[]>(x, "NormalizedNameKey"),
#else
                OrchardCode = EF.Property<string>(x, "OrchardCode"),
#endif
                x.OrchardName,
                x.Status,
                x.OwnerId,
                RowVersion = Convert.ToHexString(x.RowVersion)
            })
            .ToListAsync();
        var zones = await db.Zones.AsNoTracking()
            .OrderBy(x => x.Id)
            .Select(x => new
            {
                x.Id,
                x.MemberOrchardId,
#if NAME_KEY_DROP
                NormalizedNameKey = EF.Property<byte[]>(x, "NormalizedNameKey"),
#else
                ZoneCode = EF.Property<string>(x, "ZoneCode"),
#endif
                x.ZoneName,
                RowVersion = Convert.ToHexString(x.RowVersion)
            })
            .ToListAsync();
        var rows = await db.PlantingRows.AsNoTracking()
            .OrderBy(x => x.Id)
            .Select(x => new
            {
                x.Id,
                x.ZoneId,
#if NAME_KEY_DROP
                NormalizedNameKey = EF.Property<byte[]>(x, "NormalizedNameKey"),
#else
                RowCode = EF.Property<string>(x, "RowCode"),
#endif
                x.RowName,
                RowVersion = Convert.ToHexString(x.RowVersion)
            })
            .ToListAsync();
        var positions = await db.PlantPositions.AsNoTracking()
            .OrderBy(x => x.Id)
            .Select(x => new { x.Id, x.PlantingRowId, x.PositionCode, RowVersion = Convert.ToHexString(x.RowVersion) })
            .ToListAsync();
        var plants = await db.Plants.AsNoTracking()
            .OrderBy(x => x.Id)
            .Select(x => new { x.Id, x.PlantPositionId, x.VarietyId, x.PlantingDate, x.LifecycleStatus, x.StatusEffectiveDate, x.StatusReason, x.Notes, x.ReplacesPlantId, RowVersion = Convert.ToHexString(x.RowVersion) })
            .ToListAsync();
        var tasks = await db.CareTasks.AsNoTracking()
            .OrderBy(x => x.Id)
            .Select(x => new { x.Id, x.MemberOrchardId, x.TaskType, x.TargetScope, x.Status, x.ExecutionDate, RowVersion = Convert.ToHexString(x.RowVersion) })
            .ToListAsync();
        var findings = await db.Findings.AsNoTracking()
            .OrderBy(x => x.Id)
            .Select(x => new { x.Id, x.MemberOrchardId, x.Status, x.RecordedDate, x.Description, RowVersion = Convert.ToHexString(x.RowVersion) })
            .ToListAsync();
        var histories = await db.ChangeHistories.AsNoTracking()
            .OrderBy(x => x.Id)
            .Select(x => new { x.Id, x.EntityType, x.EntityId, x.Action, x.ChangedFields, x.OldValues, x.NewValues, x.Reason, x.ChangedBy, x.ActorType, x.ChangedAt })
            .ToListAsync();

        return JsonSerializer.Serialize(new
        {
            orchards,
            zones,
            rows,
            positions,
            plants,
            tasks,
            findings,
            histories
        });
    }

    // =========================================================================
    // GROUP 1: Plant Position Configuration (IT-PLP-001 .. IT-PLP-032)
    // =========================================================================

    [Test]
    public async Task PlantPositions_PreviewGenerate_CaseSensitiveToken_NoDbWrites_AndOpenApiSchema_Verified()
    {
        var (token, orchard, zone, row, ownerId) = await SetupPositionHierarchyAsync();
        using var client = CreateBearerClient(token);
        var baseUrl = PositionsBaseRoute(orchard.Id, zone.Id, row.Id);

        using var previewResp = await client.PostAsJsonAsync($"{baseUrl}/preview", new PreviewPlantPositionsRequest("Generate", 3));
        Assert.That(previewResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var preview = await previewResp.Content.ReadFromJsonAsync<PlantPositionPreviewResponse>(_jsonOptions);
        Assert.That(preview, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(preview!.Mode, Is.EqualTo("Generate"));
            Assert.That(preview.Count, Is.EqualTo(3));
            Assert.That(preview.Positions.Select(p => p.PositionCode), Is.EqualTo(_oneTwoThreeCodes));
            Assert.That(preview.Positions.Select(p => p.ExpectedAction), Is.All.EqualTo("Create"));
            Assert.That(preview.LayoutSnapshotToken, Has.Length.EqualTo(43));
            Assert.That(preview.BoundingBox, Is.Not.Null);
            Assert.That(preview.BoundingBox!.MinLongitude, Is.LessThan(preview.BoundingBox.MaxLongitude));
            Assert.That(preview.BoundingBox.MinLatitude, Is.LessThan(preview.BoundingBox.MaxLatitude));
            Assert.That(preview.SurplusCount, Is.Zero);
            Assert.That(preview.SurplusPositionIds, Is.Empty);
            Assert.That(preview.CannotReduceDueToHistory, Is.False);
            Assert.That(preview.CannotRegenerateDueToPlants, Is.False);
        });

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var posCount = await db.PlantPositions.AsNoTracking().CountAsync(p => p.PlantingRowId == row.Id);
            var auditCount = await db.ChangeHistories.AsNoTracking().CountAsync(h => h.EntityType == "PlantPosition" && h.ChangedBy == ownerId);
            Assert.That(posCount, Is.Zero);
            Assert.That(auditCount, Is.Zero);
        }

        using var lowerPreviewResp = await client.PostAsJsonAsync($"{baseUrl}/preview", new PreviewPlantPositionsRequest("generate", 3));
        Assert.That(lowerPreviewResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var lowerPreview = await lowerPreviewResp.Content.ReadFromJsonAsync<PlantPositionPreviewResponse>(_jsonOptions);
        Assert.That(lowerPreview, Is.Not.Null);

        using var mismatchedConfigResp = await client.PostAsJsonAsync(
            baseUrl,
            new ConfigurePlantPositionsRequest("Generate", 3, lowerPreview!.LayoutSnapshotToken));
        await AssertProblemDetailsCodeAsync(mismatchedConfigResp, HttpStatusCode.Conflict, PlantPositionErrors.LayoutStale.Code);

        using var openApiDoc = await FetchOpenApiDocumentAsync();
        var root = openApiDoc.RootElement;
        var paths = root.GetProperty("paths");

        var previewPath = paths.GetProperty("/api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}/positions/preview");
        var previewOp = previewPath.GetProperty("post");
        Assert.That(previewOp.GetProperty("operationId").GetString(), Is.EqualTo("PlantPositions_PreviewPositions"));
        var previewResponses = previewOp.GetProperty("responses");
        AssertOpenApiJsonResponse(previewResponses, "200", nameof(PlantPositionPreviewResponse));
        foreach (var errStatus in _openApiProblemStatusesAll)
        {
            AssertOpenApiProblemJsonResponse(previewResponses, errStatus);
        }

        var collectionPath = paths.GetProperty("/api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}/positions");
        var configOp = collectionPath.GetProperty("post");
        Assert.That(configOp.GetProperty("operationId").GetString(), Is.EqualTo("PlantPositions_ConfigurePositions"));
        var configResponses = configOp.GetProperty("responses");
        AssertOpenApiJsonResponse(configResponses, "200", nameof(ConfigurePlantPositionsResponse));
        AssertOpenApiJsonResponse(configResponses, "201", nameof(ConfigurePlantPositionsResponse));
        foreach (var errStatus in _openApiProblemStatusesAll)
        {
            AssertOpenApiProblemJsonResponse(configResponses, errStatus);
        }

        var getOp = collectionPath.GetProperty("get");
        Assert.That(getOp.GetProperty("operationId").GetString(), Is.EqualTo("PlantPositions_GetPositions"));
        var getResponses = getOp.GetProperty("responses");
        AssertOpenApiJsonResponse(getResponses, "200", nameof(PlantPositionListResponse));
        foreach (var errStatus in _openApiProblemStatuses409)
        {
            AssertOpenApiProblemJsonResponse(getResponses, errStatus);
        }

        var itemPath = paths.GetProperty("/api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}/positions/{positionId}");
        var patchOp = itemPath.GetProperty("patch");
        Assert.That(patchOp.GetProperty("operationId").GetString(), Is.EqualTo("PlantPositions_CorrectPositionCoordinates"));
        var patchResponses = patchOp.GetProperty("responses");
        AssertOpenApiJsonResponse(patchResponses, "200", nameof(PlantPositionResponse));
        foreach (var errStatus in _openApiProblemStatusesAll)
        {
            AssertOpenApiProblemJsonResponse(patchResponses, errStatus);
        }

        AssertOpenApiSchemaHasProperties(root, nameof(PlantPositionPreviewResponse), _plantPositionsPreviewExpectedProps);
        AssertOpenApiSchemaHasProperties(root, nameof(ConfigurePlantPositionsResponse), _configurePositionsExpectedProps);
        AssertOpenApiSchemaHasProperties(root, nameof(PlantPositionListResponse), _plantPositionListExpectedProps);
        AssertOpenApiSchemaHasProperties(root, nameof(PlantPositionResponse), _plantPositionResponseExpectedProps);
    }

    [Test]
    public async Task PlantPositions_ConfigureInitialGenerate_AndExpand3To5_VerifiesLocationRowVersionUnchangedAndExactAudits()
    {
        var (token, orchard, zone, row, ownerId) = await SetupPositionHierarchyAsync();
        using var client = CreateBearerClient(token);
        var baseUrl = PositionsBaseRoute(orchard.Id, zone.Id, row.Id);

        byte[] preRowVersion;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            preRowVersion = await db.PlantingRows.AsNoTracking().Where(r => r.Id == row.Id).Select(r => r.RowVersion).SingleAsync();
        }

        using var preview1Resp = await client.PostAsJsonAsync($"{baseUrl}/preview", new PreviewPlantPositionsRequest("Generate", 3));
        var preview1 = await preview1Resp.Content.ReadFromJsonAsync<PlantPositionPreviewResponse>(_jsonOptions);
        using var config1Resp = await client.PostAsJsonAsync(baseUrl, new ConfigurePlantPositionsRequest("Generate", 3, preview1!.LayoutSnapshotToken));
        Assert.That(config1Resp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        Assert.That(config1Resp.Headers.Location?.OriginalString, Is.EqualTo(baseUrl));
        var config1 = await config1Resp.Content.ReadFromJsonAsync<ConfigurePlantPositionsResponse>(_jsonOptions);
        Assert.That(config1!.Positions, Has.Count.EqualTo(3));

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var postRowVersion = await db.PlantingRows.AsNoTracking().Where(r => r.Id == row.Id).Select(r => r.RowVersion).SingleAsync();
            Assert.That(postRowVersion, Is.EqualTo(preRowVersion));

            var positions = await db.PlantPositions.AsNoTracking().Where(p => p.PlantingRowId == row.Id).OrderBy(p => p.PositionCode).ToListAsync();
            Assert.That(positions, Has.Count.EqualTo(3));

            var posIds = positions.Select(p => p.Id).ToList();
            var histories = await db.ChangeHistories.AsNoTracking().Where(h => posIds.Contains(h.EntityId)).ToListAsync();
            Assert.That(histories, Has.Count.EqualTo(3));
            foreach (var pos in positions)
            {
                var h = histories.Single(x => x.EntityId == pos.Id);
                Assert.Multiple(() =>
                {
                    Assert.That(h.EntityType, Is.EqualTo("PlantPosition"));
                    Assert.That(h.Action, Is.EqualTo("Create"));
                    Assert.That(h.ChangedFields, Is.EqualTo("PositionCode,Coordinates"));
                    Assert.That(h.OldValues, Is.Null);
                    Assert.That(h.Reason, Is.Null);
                    Assert.That(h.ChangedBy, Is.EqualTo(ownerId));
                    Assert.That(h.ActorType, Is.EqualTo(ActorType.User));
                });

                using var newDoc = JsonDocument.Parse(h.NewValues!);
                Assert.That(newDoc.RootElement.GetProperty("PositionCode").GetInt32(), Is.EqualTo(pos.PositionCode));
                var coords = newDoc.RootElement.GetProperty("Coordinates");
                Assert.That(coords.GetProperty("Longitude").GetDouble(), Is.EqualTo(pos.Coordinates.X).Within(1e-12));
                Assert.That(coords.GetProperty("Latitude").GetDouble(), Is.EqualTo(pos.Coordinates.Y).Within(1e-12));
            }
        }

        // Expand 3 -> 5
        using var preview2Resp = await client.PostAsJsonAsync($"{baseUrl}/preview", new PreviewPlantPositionsRequest("Generate", 5));
        var preview2 = await preview2Resp.Content.ReadFromJsonAsync<PlantPositionPreviewResponse>(_jsonOptions);
        using var config2Resp = await client.PostAsJsonAsync(baseUrl, new ConfigurePlantPositionsRequest("Generate", 5, preview2!.LayoutSnapshotToken));
        Assert.That(config2Resp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        Assert.That(config2Resp.Headers.Location?.OriginalString, Is.EqualTo(baseUrl));
        var config2 = await config2Resp.Content.ReadFromJsonAsync<ConfigurePlantPositionsResponse>(_jsonOptions);

        Assert.Multiple(() =>
        {
            Assert.That(config2!.TotalPositions, Is.EqualTo(5));
            Assert.That(config2.Positions.Count(p => p.ActionTaken == "Updated"), Is.GreaterThanOrEqualTo(1));
            Assert.That(config2.Positions.Count(p => p.ActionTaken == "Created"), Is.EqualTo(2));
        });

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var postExpandRowVersion = await db.PlantingRows.AsNoTracking().Where(r => r.Id == row.Id).Select(r => r.RowVersion).SingleAsync();
            Assert.That(postExpandRowVersion, Is.EqualTo(preRowVersion));

            var posIds = await db.PlantPositions.AsNoTracking().Where(p => p.PlantingRowId == row.Id).Select(p => p.Id).ToListAsync();
            var updateAudits = await db.ChangeHistories.AsNoTracking().Where(h => posIds.Contains(h.EntityId) && h.Action == "Update").ToListAsync();
            var createAudits = await db.ChangeHistories.AsNoTracking().Where(h => posIds.Contains(h.EntityId) && h.Action == "Create").ToListAsync();
            Assert.That(createAudits, Has.Count.EqualTo(5));
            Assert.That(updateAudits, Has.Count.GreaterThanOrEqualTo(1));

            foreach (var upd in updateAudits)
            {
                Assert.That(upd.ChangedFields, Is.EqualTo("Coordinates"));
                Assert.That(upd.OldValues, Is.Not.Null);
                Assert.That(upd.NewValues, Is.Not.Null);
                using var oldDoc = JsonDocument.Parse(upd.OldValues!);
                using var newDoc = JsonDocument.Parse(upd.NewValues!);
                Assert.That(oldDoc.RootElement.TryGetProperty("Coordinates", out var oldC), Is.True);
                Assert.That(oldC.TryGetProperty("Longitude", out _), Is.True);
                Assert.That(oldC.TryGetProperty("Latitude", out _), Is.True);
                Assert.That(newDoc.RootElement.TryGetProperty("Coordinates", out var newC), Is.True);
                Assert.That(newC.TryGetProperty("Longitude", out _), Is.True);
                Assert.That(newC.TryGetProperty("Latitude", out _), Is.True);
            }
        }
    }

    [Test]
    public async Task PlantPositions_ConfigureExactEqualityNoOp_Returns200WithoutLocationHeader()
    {
        var (token, orchard, zone, row, ownerId) = await SetupPositionHierarchyAsync();
        using var client = CreateBearerClient(token);
        var baseUrl = PositionsBaseRoute(orchard.Id, zone.Id, row.Id);

        using var preview1Resp = await client.PostAsJsonAsync($"{baseUrl}/preview", new PreviewPlantPositionsRequest("Generate", 3));
        var preview1 = await preview1Resp.Content.ReadFromJsonAsync<PlantPositionPreviewResponse>(_jsonOptions);
        using var config1Resp = await client.PostAsJsonAsync(baseUrl, new ConfigurePlantPositionsRequest("Generate", 3, preview1!.LayoutSnapshotToken));
        Assert.That(config1Resp.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        int auditsBefore;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            auditsBefore = await db.ChangeHistories.AsNoTracking().CountAsync(h => h.EntityType == "PlantPosition" && h.ChangedBy == ownerId);
        }

        using var preview2Resp = await client.PostAsJsonAsync($"{baseUrl}/preview", new PreviewPlantPositionsRequest("Generate", 3));
        var preview2 = await preview2Resp.Content.ReadFromJsonAsync<PlantPositionPreviewResponse>(_jsonOptions);
        using var config2Resp = await client.PostAsJsonAsync(baseUrl, new ConfigurePlantPositionsRequest("Generate", 3, preview2!.LayoutSnapshotToken));

        Assert.That(config2Resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(config2Resp.Headers.Location, Is.Null);
        var config2 = await config2Resp.Content.ReadFromJsonAsync<ConfigurePlantPositionsResponse>(_jsonOptions);
        Assert.That(config2!.Positions, Has.Count.EqualTo(3));
        Assert.That(config2.Positions.All(p => p.ActionTaken == "Unchanged"), Is.True);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var auditsAfter = await db.ChangeHistories.AsNoTracking().CountAsync(h => h.EntityType == "PlantPosition" && h.ChangedBy == ownerId);
            Assert.That(auditsAfter, Is.EqualTo(auditsBefore));
        }
    }

    [Test]
    public async Task PlantPositions_ConfigureAppend_PreservesExistingAndVerifiesExactCreateAuditJson()
    {
        var (token, orchard, zone, row, ownerId) = await SetupPositionHierarchyAsync();
        using var client = CreateBearerClient(token);
        var baseUrl = PositionsBaseRoute(orchard.Id, zone.Id, row.Id);

        using var p1Resp = await client.PostAsJsonAsync($"{baseUrl}/preview", new PreviewPlantPositionsRequest("Generate", 1));
        var p1 = await p1Resp.Content.ReadFromJsonAsync<PlantPositionPreviewResponse>(_jsonOptions);
        using var r1Resp = await client.PostAsJsonAsync(baseUrl, new ConfigurePlantPositionsRequest("Generate", 1, p1!.LayoutSnapshotToken));
        var c1 = await r1Resp.Content.ReadFromJsonAsync<ConfigurePlantPositionsResponse>(_jsonOptions);
        var originalPos = c1!.Positions.Single();

        using var pAppendResp = await client.PostAsJsonAsync($"{baseUrl}/preview", new PreviewPlantPositionsRequest("Append", 2));
        var pAppend = await pAppendResp.Content.ReadFromJsonAsync<PlantPositionPreviewResponse>(_jsonOptions);
        using var cAppendResp = await client.PostAsJsonAsync(baseUrl, new ConfigurePlantPositionsRequest("Append", 2, pAppend!.LayoutSnapshotToken));
        Assert.That(cAppendResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        var cAppend = await cAppendResp.Content.ReadFromJsonAsync<ConfigurePlantPositionsResponse>(_jsonOptions);
        Assert.Multiple(() =>
        {
            Assert.That(cAppend!.Positions, Has.Count.EqualTo(3));
            Assert.That(cAppend.Positions[0].Id, Is.EqualTo(originalPos.Id));
            Assert.That(cAppend.Positions[0].PositionCode, Is.EqualTo(1));
            Assert.That(cAppend.Positions[0].ActionTaken, Is.EqualTo("Unchanged"));
            Assert.That(cAppend.Positions[1].PositionCode, Is.EqualTo(2));
            Assert.That(cAppend.Positions[1].ActionTaken, Is.EqualTo("Created"));
            Assert.That(cAppend.Positions[2].PositionCode, Is.EqualTo(3));
            Assert.That(cAppend.Positions[2].ActionTaken, Is.EqualTo("Created"));
        });

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Guid[] appendedIds = [cAppend!.Positions[1].Id, cAppend.Positions[2].Id];
        var createAudits = await db.ChangeHistories.AsNoTracking()
            .Where(h => appendedIds.Contains(h.EntityId) && h.Action == "Create")
            .ToListAsync();
        Assert.That(createAudits, Has.Count.EqualTo(2));
        foreach (var item in cAppend.Positions.Skip(1))
        {
            var audit = createAudits.Single(a => a.EntityId == item.Id);
            Assert.Multiple(() =>
            {
                Assert.That(audit.EntityType, Is.EqualTo("PlantPosition"));
                Assert.That(audit.ChangedFields, Is.EqualTo("PositionCode,Coordinates"));
                Assert.That(audit.OldValues, Is.Null);
                Assert.That(audit.Reason, Is.Null);
                Assert.That(audit.ChangedBy, Is.EqualTo(ownerId));
                Assert.That(audit.ActorType, Is.EqualTo(ActorType.User));
            });

            using var newDoc = JsonDocument.Parse(audit.NewValues!);
            Assert.That(newDoc.RootElement.GetProperty("PositionCode").GetInt32(), Is.EqualTo(item.PositionCode));
            var coords = newDoc.RootElement.GetProperty("Coordinates");
            Assert.That(coords.GetProperty("Longitude").GetDouble(), Is.EqualTo(item.Coordinates.Longitude).Within(1e-12));
            Assert.That(coords.GetProperty("Latitude").GetDouble(), Is.EqualTo(item.Coordinates.Latitude).Within(1e-12));
        }
    }

    [Test]
    public async Task PlantPositions_AppendWhenRowLengthExhausted_AndEndAnchored_PreservesSqlState()
    {
        var (token, orchard, zone, row, _) = await SetupPositionHierarchyAsync();
        using var client = CreateBearerClient(token);
        var baseUrl = PositionsBaseRoute(orchard.Id, zone.Id, row.Id);

        using var p1Resp = await client.PostAsJsonAsync($"{baseUrl}/preview", new PreviewPlantPositionsRequest("Generate", 2));
        var p1 = await p1Resp.Content.ReadFromJsonAsync<PlantPositionPreviewResponse>(_jsonOptions);
        using var r1Resp = await client.PostAsJsonAsync(baseUrl, new ConfigurePlantPositionsRequest("Generate", 2, p1!.LayoutSnapshotToken));
        Assert.That(r1Resp.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        using var exhaustedPreviewResp = await client.PostAsJsonAsync($"{baseUrl}/preview", new PreviewPlantPositionsRequest("Append", 1));
        await AssertProblemDetailsCodeAsync(exhaustedPreviewResp, HttpStatusCode.Conflict, PlantPositionErrors.RowLengthExhausted.Code);

        using var exhaustedConfigResp = await client.PostAsJsonAsync(baseUrl, new ConfigurePlantPositionsRequest("Append", 1, new string('A', 43)));
        await AssertProblemDetailsCodeAsync(exhaustedConfigResp, HttpStatusCode.Conflict, PlantPositionErrors.RowLengthExhausted.Code);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var count = await db.PlantPositions.AsNoTracking().CountAsync(p => p.PlantingRowId == row.Id);
            Assert.That(count, Is.EqualTo(2));
        }

        // End-anchored row seeded directly at endpoint (105.74, 10.04)
        var (token2, orchard2, zone2, row2, _) = await SetupPositionHierarchyAsync();
        using var client2 = CreateBearerClient(token2);
        var endPosId = Guid.Empty;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var endPos = PlantPosition.Create(row2.Id, 1, CreatePoint(105.74, 10.04));
            db.PlantPositions.Add(endPos);
            await db.SaveChangesAsync();
            endPosId = endPos.Id;
        }

        var baseUrl2 = PositionsBaseRoute(orchard2.Id, zone2.Id, row2.Id);
        using var endAnchorPreviewResp = await client2.PostAsJsonAsync($"{baseUrl2}/preview", new PreviewPlantPositionsRequest("Append", 1));
        await AssertProblemDetailsCodeAsync(endAnchorPreviewResp, HttpStatusCode.Conflict, PlantPositionErrors.RowLengthExhausted.Code);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var remaining = await db.PlantPositions.AsNoTracking().Where(p => p.PlantingRowId == row2.Id).ToListAsync();
            Assert.That(remaining, Has.Count.EqualTo(1));
            Assert.That(remaining[0].Id, Is.EqualTo(endPosId));
        }
    }

    [Test]
    public async Task PlantPositions_AppendOnEmptyRow_Returns400AppendRequiresExistingPositions_WithoutDbWrites()
    {
        var (token, orchard, zone, row, ownerId) = await SetupPositionHierarchyAsync();
        using var client = CreateBearerClient(token);
        var baseUrl = PositionsBaseRoute(orchard.Id, zone.Id, row.Id);

        using var previewResp = await client.PostAsJsonAsync($"{baseUrl}/preview", new PreviewPlantPositionsRequest("Append", 1));
        await AssertProblemDetailsCodeAsync(previewResp, HttpStatusCode.BadRequest, PlantPositionErrors.AppendRequiresExistingPositions.Code);

        using var configResp = await client.PostAsJsonAsync(baseUrl, new ConfigurePlantPositionsRequest("Append", 1, new string('A', 43)));
        await AssertProblemDetailsCodeAsync(configResp, HttpStatusCode.BadRequest, PlantPositionErrors.AppendRequiresExistingPositions.Code);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await db.PlantPositions.AsNoTracking().CountAsync(p => p.PlantingRowId == row.Id), Is.Zero);
        Assert.That(await db.ChangeHistories.AsNoTracking().CountAsync(h => h.EntityType == "PlantPosition" && h.ChangedBy == ownerId), Is.Zero);
    }

    [Test]
    public async Task PlantPositions_PatchCoordinates_ValidAndIdempotentNoOp_VerifiesAuditsRepoCallsAndRowVersion()
    {
        var (token, orchard, zone, row, ownerId) = await SetupPositionHierarchyAsync();
        using var client = CreateBearerClient(token);
        var baseUrl = PositionsBaseRoute(orchard.Id, zone.Id, row.Id);

        using var previewResp = await client.PostAsJsonAsync($"{baseUrl}/preview", new PreviewPlantPositionsRequest("Generate", 2));
        var preview = await previewResp.Content.ReadFromJsonAsync<PlantPositionPreviewResponse>(_jsonOptions);
        using var configResp = await client.PostAsJsonAsync(baseUrl, new ConfigurePlantPositionsRequest("Generate", 2, preview!.LayoutSnapshotToken));
        var config = await configResp.Content.ReadFromJsonAsync<ConfigurePlantPositionsResponse>(_jsonOptions);
        var pos = config!.Positions[0];

        byte[] preRowVersion;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var lineCoords = new Coordinate[205];
            for (var i = 0; i < 205; i++)
            {
                lineCoords[i] = new Coordinate(105.72 + (i * 0.00008), 10.02 + (i * 0.00008));
            }

            var dbRow = await db.PlantingRows.SingleAsync(r => r.Id == row.Id);
            dbRow.UpdateGeometry(_geometryFactory.CreateLineString(lineCoords));
            await db.SaveChangesAsync();
            preRowVersion = dbRow.RowVersion;
        }

        var rowGetByIdCalls = 0;
        var rowExistsInZoneCalls = 0;
        var posGetByIdCalls = 0;
        var posGetByRowIdCalls = 0;

        using var observedFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IPlantingRowRepository>();
                services.AddScoped<IPlantingRowRepository>(sp =>
                    new ObservingPlantingRowRepository(
                        new PlantingRowRepository(sp.GetRequiredService<ApplicationDbContext>()),
                        () => Interlocked.Increment(ref rowGetByIdCalls),
                        () => Interlocked.Increment(ref rowExistsInZoneCalls)));

                services.RemoveAll<IPlantPositionRepository>();
                services.AddScoped<IPlantPositionRepository>(sp =>
                    new ObservingPlantPositionRepository(
                        new PlantPositionRepository(sp.GetRequiredService<ApplicationDbContext>()),
                        () => Interlocked.Increment(ref posGetByIdCalls),
                        () => Interlocked.Increment(ref posGetByRowIdCalls)));
            });
        });

        using var observedClient = observedFactory.CreateClient();
        observedClient.DefaultRequestHeaders.Authorization = client.DefaultRequestHeaders.Authorization;

        var newCoords = new PositionCoordinatesDto(105.725, 10.025);
        using var patch1Resp = await observedClient.PatchAsJsonAsync(
            $"{baseUrl}/{pos.Id}",
            new CorrectPlantPositionCoordinatesRequest(newCoords, pos.RowVersion));
        Assert.That(patch1Resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var patch1 = await patch1Resp.Content.ReadFromJsonAsync<PlantPositionResponse>(_jsonOptions);

        Assert.Multiple(() =>
        {
            Assert.That(patch1, Is.Not.Null);
            Assert.That(patch1!.Coordinates.Longitude, Is.EqualTo(105.725));
            Assert.That(patch1.Coordinates.Latitude, Is.EqualTo(10.025));
            Assert.That(patch1.RowVersion, Is.Not.EqualTo(pos.RowVersion));
            Assert.That(rowExistsInZoneCalls, Is.EqualTo(1));
            Assert.That(rowGetByIdCalls, Is.Zero);
            Assert.That(posGetByIdCalls, Is.EqualTo(1));
            Assert.That(posGetByRowIdCalls, Is.Zero);
        });

        int updateCountAfterFirst;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var postRowVersion = await db.PlantingRows.AsNoTracking().Where(r => r.Id == row.Id).Select(r => r.RowVersion).SingleAsync();
            Assert.That(postRowVersion, Is.EqualTo(preRowVersion));

            var updateAudits = await db.ChangeHistories.AsNoTracking()
                .Where(h => h.EntityId == pos.Id && h.Action == "Update")
                .ToListAsync();
            Assert.That(updateAudits, Has.Count.EqualTo(1));
            updateCountAfterFirst = updateAudits.Count;
            var upd = updateAudits[0];
            Assert.Multiple(() =>
            {
                Assert.That(upd.EntityType, Is.EqualTo("PlantPosition"));
                Assert.That(upd.ChangedFields, Is.EqualTo("Coordinates"));
                Assert.That(upd.Reason, Is.Null);
                Assert.That(upd.ChangedBy, Is.EqualTo(ownerId));
                Assert.That(upd.ActorType, Is.EqualTo(ActorType.User));
            });

            using var oldDoc = JsonDocument.Parse(upd.OldValues!);
            using var newDoc = JsonDocument.Parse(upd.NewValues!);
            Assert.That(oldDoc.RootElement.GetProperty("Coordinates").GetProperty("Longitude").GetDouble(), Is.EqualTo(pos.Coordinates.Longitude).Within(1e-12));
            Assert.That(oldDoc.RootElement.GetProperty("Coordinates").GetProperty("Latitude").GetDouble(), Is.EqualTo(pos.Coordinates.Latitude).Within(1e-12));
            Assert.That(newDoc.RootElement.GetProperty("Coordinates").GetProperty("Longitude").GetDouble(), Is.EqualTo(105.725).Within(1e-12));
            Assert.That(newDoc.RootElement.GetProperty("Coordinates").GetProperty("Latitude").GetDouble(), Is.EqualTo(10.025).Within(1e-12));
        }

        // Second identical-coords PATCH -> 200 OK without adding audit
        using var patch2Resp = await observedClient.PatchAsJsonAsync(
            $"{baseUrl}/{pos.Id}",
            new CorrectPlantPositionCoordinatesRequest(newCoords, patch1!.RowVersion));
        Assert.That(patch2Resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var updateCountAfterSecond = await db.ChangeHistories.AsNoTracking().CountAsync(h => h.EntityId == pos.Id && h.Action == "Update");
            Assert.That(updateCountAfterSecond, Is.EqualTo(updateCountAfterFirst));
        }
    }

    [Test]
    public async Task PlantPositions_PatchCoordinates_RejectsStaleRowVersionAndOutOfZoneCoordinates()
    {
        var (token, orchard, zone, row, _) = await SetupPositionHierarchyAsync();
        using var client = CreateBearerClient(token);
        var baseUrl = PositionsBaseRoute(orchard.Id, zone.Id, row.Id);

        using var previewResp = await client.PostAsJsonAsync($"{baseUrl}/preview", new PreviewPlantPositionsRequest("Generate", 1));
        var preview = await previewResp.Content.ReadFromJsonAsync<PlantPositionPreviewResponse>(_jsonOptions);
        using var configResp = await client.PostAsJsonAsync(baseUrl, new ConfigurePlantPositionsRequest("Generate", 1, preview!.LayoutSnapshotToken));
        var config = await configResp.Content.ReadFromJsonAsync<ConfigurePlantPositionsResponse>(_jsonOptions);
        var pos = config!.Positions.Single();

        using var staleResp = await client.PatchAsJsonAsync(
            $"{baseUrl}/{pos.Id}",
            new CorrectPlantPositionCoordinatesRequest(new PositionCoordinatesDto(105.725, 10.025), Convert.ToBase64String(_mismatchedRowVersionBytes)));
        await AssertProblemDetailsCodeAsync(staleResp, HttpStatusCode.Conflict, PlantPositionErrors.ConcurrencyConflict.Code);

        using var outOfZoneResp = await client.PatchAsJsonAsync(
            $"{baseUrl}/{pos.Id}",
            new CorrectPlantPositionCoordinatesRequest(new PositionCoordinatesDto(105.78, 10.08), pos.RowVersion));
        await AssertProblemDetailsCodeAsync(outOfZoneResp, HttpStatusCode.BadRequest, PlantPositionErrors.NotWithinZonePolygon.Code);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var dbPos = await db.PlantPositions.AsNoTracking().SingleAsync(p => p.Id == pos.Id);
        Assert.That(dbPos.Coordinates.X, Is.EqualTo(pos.Coordinates.Longitude).Within(1e-12));
        Assert.That(dbPos.Coordinates.Y, Is.EqualTo(pos.Coordinates.Latitude).Within(1e-12));
        Assert.That(Convert.ToBase64String(dbPos.RowVersion), Is.EqualTo(pos.RowVersion));
        Assert.That(await db.ChangeHistories.AsNoTracking().CountAsync(h => h.EntityId == pos.Id && h.Action == "Update"), Is.Zero);
    }

    [Test]
    public async Task PlantPositions_GetPositions_EmptyPopulatedAndInactiveOrchard_Returns200WithZeroWrites()
    {
        var (token, orchard, zone, row, ownerId) = await SetupPositionHierarchyAsync();
        using var client = CreateBearerClient(token);
        var baseUrl = PositionsBaseRoute(orchard.Id, zone.Id, row.Id);

        using var emptyGetResp = await client.GetAsync(baseUrl);
        Assert.That(emptyGetResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var emptyList = await emptyGetResp.Content.ReadFromJsonAsync<PlantPositionListResponse>(_jsonOptions);
        Assert.That(emptyList!.RowCount, Is.Zero);
        Assert.That(emptyList.Positions, Is.Empty);

        using var previewResp = await client.PostAsJsonAsync($"{baseUrl}/preview", new PreviewPlantPositionsRequest("Generate", 2));
        var preview = await previewResp.Content.ReadFromJsonAsync<PlantPositionPreviewResponse>(_jsonOptions);
        using var configResp = await client.PostAsJsonAsync(baseUrl, new ConfigurePlantPositionsRequest("Generate", 2, preview!.LayoutSnapshotToken));
        Assert.That(configResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        int posCountBefore;
        int auditCountBefore;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            posCountBefore = await db.PlantPositions.AsNoTracking().CountAsync(p => p.PlantingRowId == row.Id);
            auditCountBefore = await db.ChangeHistories.AsNoTracking().CountAsync(h => h.EntityType == "PlantPosition" && h.ChangedBy == ownerId);
        }

        using var populatedGetResp = await client.GetAsync(baseUrl);
        Assert.That(populatedGetResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var populatedList = await populatedGetResp.Content.ReadFromJsonAsync<PlantPositionListResponse>(_jsonOptions);
        Assert.Multiple(() =>
        {
            Assert.That(populatedList!.RowCount, Is.EqualTo(2));
            Assert.That(populatedList.Positions.Select(p => p.PositionCode), Is.EqualTo(_oneTwoCodes));
            Assert.That(populatedList.Positions.All(p => !p.HasPlant && Convert.FromBase64String(p.RowVersion).Length == 8), Is.True);
        });

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbOrchard = await db.MemberOrchards.SingleAsync(o => o.Id == orchard.Id);
            dbOrchard.Deactivate("Testing inactive GET readability.");
            await db.SaveChangesAsync();
        }

        using var inactiveGetResp = await client.GetAsync(baseUrl);
        Assert.That(inactiveGetResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var inactiveList = await inactiveGetResp.Content.ReadFromJsonAsync<PlantPositionListResponse>(_jsonOptions);
        Assert.That(inactiveList!.RowCount, Is.EqualTo(2));

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.That(await db.PlantPositions.AsNoTracking().CountAsync(p => p.PlantingRowId == row.Id), Is.EqualTo(posCountBefore));
            Assert.That(await db.ChangeHistories.AsNoTracking().CountAsync(h => h.EntityType == "PlantPosition" && h.ChangedBy == ownerId), Is.EqualTo(auditCountBefore));
        }
    }

    [Test]
    public async Task PlantPositions_NonOwnerRoles_CoopRepAndTemporaryWorker_Return403AuthForbidden()
    {
        var (_, orchard, zone, row, _) = await SetupPositionHierarchyAsync();
        var baseUrl = PositionsBaseRoute(orchard.Id, zone.Id, row.Id);

        var coopUser = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var workerUser = await _client.CreateAndLoginUserAsync(_factory, "TemporaryWorker");

        string[] roleTokens = [coopUser.Token, workerUser.Token];
        foreach (var token in roleTokens)
        {
            using var roleClient = CreateBearerClient(token);
            using var getResp = await roleClient.GetAsync(baseUrl);
            await AssertProblemDetailsCodeAsync(getResp, HttpStatusCode.Forbidden, "Auth.Forbidden");

            using var prevResp = await roleClient.PostAsJsonAsync($"{baseUrl}/preview", new PreviewPlantPositionsRequest("Generate", 2));
            await AssertProblemDetailsCodeAsync(prevResp, HttpStatusCode.Forbidden, "Auth.Forbidden");

            using var cfgResp = await roleClient.PostAsJsonAsync(baseUrl, new ConfigurePlantPositionsRequest("Generate", 2, new string('A', 43)));
            await AssertProblemDetailsCodeAsync(cfgResp, HttpStatusCode.Forbidden, "Auth.Forbidden");

            using var patchResp = await roleClient.PatchAsJsonAsync(
                $"{baseUrl}/{Guid.NewGuid()}",
                new CorrectPlantPositionCoordinatesRequest(new PositionCoordinatesDto(105.73, 10.03), Convert.ToBase64String(new byte[8])));
            await AssertProblemDetailsCodeAsync(patchResp, HttpStatusCode.Forbidden, "Auth.Forbidden");
        }
    }

    [Test]
    public async Task PlantPositions_OtherOrchardOwner_Returns404MemberOrchardNotFoundAcrossAllEndpoints()
    {
        var (_, orchardA, zoneA, rowA, _) = await SetupPositionHierarchyAsync();
        var ownerB = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        using var clientB = CreateBearerClient(ownerB.Token);
        var baseUrl = PositionsBaseRoute(orchardA.Id, zoneA.Id, rowA.Id);

        using var getResp = await clientB.GetAsync(baseUrl);
        await AssertProblemDetailsCodeAsync(getResp, HttpStatusCode.NotFound, MemberOrchardErrors.NotFoundCode);

        using var prevResp = await clientB.PostAsJsonAsync($"{baseUrl}/preview", new PreviewPlantPositionsRequest("Generate", 2));
        await AssertProblemDetailsCodeAsync(prevResp, HttpStatusCode.NotFound, MemberOrchardErrors.NotFoundCode);

        using var cfgResp = await clientB.PostAsJsonAsync(baseUrl, new ConfigurePlantPositionsRequest("Generate", 2, new string('A', 43)));
        await AssertProblemDetailsCodeAsync(cfgResp, HttpStatusCode.NotFound, MemberOrchardErrors.NotFoundCode);

        using var patchResp = await clientB.PatchAsJsonAsync(
            $"{baseUrl}/{Guid.NewGuid()}",
            new CorrectPlantPositionCoordinatesRequest(new PositionCoordinatesDto(105.73, 10.03), Convert.ToBase64String(new byte[8])));
        await AssertProblemDetailsCodeAsync(patchResp, HttpStatusCode.NotFound, MemberOrchardErrors.NotFoundCode);
    }

    [Test]
    public async Task PlantPositions_CountBounds_1And500Succeed_0Minus1And501FailValidation()
    {
        var (token1, orchard1, zone1, row1, _) = await SetupPositionHierarchyAsync();
        using var client1 = CreateBearerClient(token1);
        var baseUrl1 = PositionsBaseRoute(orchard1.Id, zone1.Id, row1.Id);

        using var prev1 = await client1.PostAsJsonAsync($"{baseUrl1}/preview", new PreviewPlantPositionsRequest("Generate", 1));
        Assert.That(prev1.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var prev1Dto = await prev1.Content.ReadFromJsonAsync<PlantPositionPreviewResponse>(_jsonOptions);
        using var cfg1 = await client1.PostAsJsonAsync(baseUrl1, new ConfigurePlantPositionsRequest("Generate", 1, prev1Dto!.LayoutSnapshotToken));
        Assert.That(cfg1.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        var (token500, orchard500, zone500, row500, _) = await SetupPositionHierarchyAsync();
        using var client500 = CreateBearerClient(token500);
        var baseUrl500 = PositionsBaseRoute(orchard500.Id, zone500.Id, row500.Id);

        using var prev500 = await client500.PostAsJsonAsync($"{baseUrl500}/preview", new PreviewPlantPositionsRequest("Generate", 500));
        Assert.That(prev500.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var prev500Dto = await prev500.Content.ReadFromJsonAsync<PlantPositionPreviewResponse>(_jsonOptions);
        using var cfg500 = await client500.PostAsJsonAsync(baseUrl500, new ConfigurePlantPositionsRequest("Generate", 500, prev500Dto!.LayoutSnapshotToken));
        Assert.That(cfg500.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var cfg500Dto = await cfg500.Content.ReadFromJsonAsync<ConfigurePlantPositionsResponse>(_jsonOptions);
        Assert.That(cfg500Dto!.TotalPositions, Is.EqualTo(500));

        foreach (var badCount in _nonPositiveCounts)
        {
            using var pZero = await client1.PostAsJsonAsync($"{baseUrl1}/preview", new PreviewPlantPositionsRequest("Generate", badCount));
            await AssertValidationProblemAsync(pZero, ("count", "PlantPosition.Count.PositiveRequired"));

            using var cZero = await client1.PostAsJsonAsync(baseUrl1, new ConfigurePlantPositionsRequest("Generate", badCount, new string('A', 43)));
            await AssertValidationProblemAsync(cZero, ("count", "PlantPosition.Count.PositiveRequired"));
        }

        using var p501 = await client1.PostAsJsonAsync($"{baseUrl1}/preview", new PreviewPlantPositionsRequest("Generate", 501));
        await AssertValidationProblemAsync(p501, ("count", "PlantPosition.Count.OutOfRange"));

        using var c501 = await client1.PostAsJsonAsync(baseUrl1, new ConfigurePlantPositionsRequest("Generate", 501, new string('A', 43)));
        await AssertValidationProblemAsync(c501, ("count", "PlantPosition.Count.OutOfRange"));
    }

    [Test]
    public async Task PlantPositions_RowCapacity2000_AppendAndGetExceeding2000Return409ResourceBudgetExceeded()
    {
        var (token, orchard, zone, row, _) = await SetupPositionHierarchyAsync();
        using var client = CreateBearerClient(token);
        var baseUrl = PositionsBaseRoute(orchard.Id, zone.Id, row.Id);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.Database.SetCommandTimeout(180);
            for (var i = 1; i <= 1999; i++)
            {
                db.PlantPositions.Add(PlantPosition.Create(row.Id, i, CreatePoint(105.72 + (i * 0.00001), 10.02 + (i * 0.00001))));
                if (i % 250 == 0 || i == 1999)
                {
                    await db.SaveChangesAsync();
                    db.ChangeTracker.Clear();
                }
            }
        }

        using var prevAppend = await client.PostAsJsonAsync($"{baseUrl}/preview", new PreviewPlantPositionsRequest("Append", 2));
        await AssertProblemDetailsCodeAsync(prevAppend, HttpStatusCode.Conflict, PlantPositionErrors.ResourceBudgetExceeded.Code);

        using var cfgAppend = await client.PostAsJsonAsync(baseUrl, new ConfigurePlantPositionsRequest("Append", 2, new string('A', 43)));
        await AssertProblemDetailsCodeAsync(cfgAppend, HttpStatusCode.Conflict, PlantPositionErrors.ResourceBudgetExceeded.Code);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.PlantPositions.Add(PlantPosition.Create(row.Id, 2000, CreatePoint(105.74, 10.04)));
            db.PlantPositions.Add(PlantPosition.Create(row.Id, 2001, CreatePoint(105.741, 10.041)));
            await db.SaveChangesAsync();
        }

        using var get2001 = await client.GetAsync(baseUrl);
        await AssertProblemDetailsCodeAsync(get2001, HttpStatusCode.Conflict, PlantPositionErrors.ResourceBudgetExceeded.Code);
    }

    [Test]
    public async Task PlantPositions_InterleavingRowOrZoneChangeBetweenPreviewAndConfigure_Returns409LayoutStale()
    {
        // Variant A: Row geometry change bumps PlantingRow.RowVersion
        var (token1, orchard1, zone1, row1, _) = await SetupPositionHierarchyAsync();
        using var client1 = CreateBearerClient(token1);
        var baseUrl1 = PositionsBaseRoute(orchard1.Id, zone1.Id, row1.Id);
        using var preview1Resp = await client1.PostAsJsonAsync($"{baseUrl1}/preview", new PreviewPlantPositionsRequest("Generate", 2));
        var preview1 = await preview1Resp.Content.ReadFromJsonAsync<PlantPositionPreviewResponse>(_jsonOptions);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbRow = await db.PlantingRows.SingleAsync(r => r.Id == row1.Id);
            dbRow.UpdateGeometry(CreateLineString(105.721, 10.021, 105.739, 10.039));
            await db.SaveChangesAsync();
        }

        using var cfg1Resp = await client1.PostAsJsonAsync(baseUrl1, new ConfigurePlantPositionsRequest("Generate", 2, preview1!.LayoutSnapshotToken));
        await AssertProblemDetailsCodeAsync(cfg1Resp, HttpStatusCode.Conflict, PlantPositionErrors.LayoutStale.Code);

        // Variant B: Zone polygon change bumps Zone.RowVersion
        var (token2, orchard2, zone2, row2, _) = await SetupPositionHierarchyAsync();
        using var client2 = CreateBearerClient(token2);
        var baseUrl2 = PositionsBaseRoute(orchard2.Id, zone2.Id, row2.Id);
        using var preview2Resp = await client2.PostAsJsonAsync($"{baseUrl2}/preview", new PreviewPlantPositionsRequest("Generate", 2));
        var preview2 = await preview2Resp.Content.ReadFromJsonAsync<PlantPositionPreviewResponse>(_jsonOptions);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbZone = await db.Zones.SingleAsync(z => z.Id == zone2.Id);
            dbZone.UpdatePolygon(CreatePolygon(105.715, 10.015, 105.749, 10.049));
            await db.SaveChangesAsync();
        }

        using var cfg2Resp = await client2.PostAsJsonAsync(baseUrl2, new ConfigurePlantPositionsRequest("Generate", 2, preview2!.LayoutSnapshotToken));
        await AssertProblemDetailsCodeAsync(cfg2Resp, HttpStatusCode.Conflict, PlantPositionErrors.LayoutStale.Code);
    }

    [Test]
    public async Task PlantPositions_HierarchyMasking_ForeignAndMissingIds_Return404WithoutBudgetOrPlantLeakAcrossAllEndpoints()
    {
        var (tokenA, orchardA, zoneA, rowA, _) = await SetupPositionHierarchyAsync();
        using var clientA = CreateBearerClient(tokenA);
        var (_, _, zoneB, rowB, _) = await SetupPositionHierarchyAsync();

        Guid posAId;
        string posARowVersion;
        Guid posBId;
        string posBRowVersion;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var posA = PlantPosition.Create(rowA.Id, 1, CreatePoint(105.725, 10.025));
            db.PlantPositions.Add(posA);

            var posB = PlantPosition.Create(rowB.Id, 1, CreatePoint(105.725, 10.025));
            db.PlantPositions.Add(posB);
            await db.SaveChangesAsync();

            posAId = posA.Id;
            posARowVersion = Convert.ToBase64String(posA.RowVersion);
            posBId = posB.Id;
            posBRowVersion = Convert.ToBase64String(posB.RowVersion);

            var coords = new Coordinate[505];
            for (var i = 0; i < 504; i++)
            {
                var angle = 2.0 * Math.PI * i / 504;
                coords[i] = new Coordinate(105.73 + (0.015 * Math.Cos(angle)), 10.03 + (0.015 * Math.Sin(angle)));
            }

            coords[504] = coords[0];
            var dbZoneB = await db.Zones.SingleAsync(z => z.Id == zoneB.Id);
            dbZoneB.UpdatePolygon(_geometryFactory.CreatePolygon(coords));

            var fruit = FruitType.Create($"Fruit {Guid.NewGuid():N}");
            var variety = Variety.Create(fruit.Id, "Cam Sanh");
            var today = PlantSpatialSeeder.VietnamToday();
            var plantB = Plant.Create(posB.Id, variety.Id, today.AddDays(-5), today).Value;
            await db.AddRangeAsync(fruit, variety);
#if !NAME_KEY_DROP
            db.Entry(fruit).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT_{Guid.NewGuid():N}"[..10]);
            db.Entry(variety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VR_{Guid.NewGuid():N}"[..10]);
#endif
            db.Plants.Add(plantB);
            await db.SaveChangesAsync();
        }

        // Foreign Zone B across all 4 endpoints -> 404 Zone.NotFound (masks >500 vertex budget)
        var foreignZoneBase = PositionsBaseRoute(orchardA.Id, zoneB.Id, rowA.Id);
        using var getFz = await clientA.GetAsync(foreignZoneBase);
        await AssertProblemDetailsCodeAsync(getFz, HttpStatusCode.NotFound, ZoneErrors.NotFoundCode);
        using var prevFz = await clientA.PostAsJsonAsync($"{foreignZoneBase}/preview", new PreviewPlantPositionsRequest("Generate", 2));
        await AssertProblemDetailsCodeAsync(prevFz, HttpStatusCode.NotFound, ZoneErrors.NotFoundCode);
        using var cfgFz = await clientA.PostAsJsonAsync(foreignZoneBase, new ConfigurePlantPositionsRequest("Generate", 2, new string('A', 43)));
        await AssertProblemDetailsCodeAsync(cfgFz, HttpStatusCode.NotFound, ZoneErrors.NotFoundCode);
        using var patchFz = await clientA.PatchAsJsonAsync($"{foreignZoneBase}/{posBId}", new CorrectPlantPositionCoordinatesRequest(new PositionCoordinatesDto(105.73, 10.03), posBRowVersion));
        await AssertProblemDetailsCodeAsync(patchFz, HttpStatusCode.NotFound, ZoneErrors.NotFoundCode);

        // Foreign Row B across all 4 endpoints -> 404 PlantingRow.NotFound (masks Plant on Row B)
        var foreignRowBase = PositionsBaseRoute(orchardA.Id, zoneA.Id, rowB.Id);
        using var getFr = await clientA.GetAsync(foreignRowBase);
        await AssertProblemDetailsCodeAsync(getFr, HttpStatusCode.NotFound, PlantingRowErrors.NotFoundCode);
        using var prevFr = await clientA.PostAsJsonAsync($"{foreignRowBase}/preview", new PreviewPlantPositionsRequest("Generate", 2));
        await AssertProblemDetailsCodeAsync(prevFr, HttpStatusCode.NotFound, PlantingRowErrors.NotFoundCode);
        using var cfgFr = await clientA.PostAsJsonAsync(foreignRowBase, new ConfigurePlantPositionsRequest("Generate", 2, new string('A', 43)));
        await AssertProblemDetailsCodeAsync(cfgFr, HttpStatusCode.NotFound, PlantingRowErrors.NotFoundCode);
        using var patchFr = await clientA.PatchAsJsonAsync($"{foreignRowBase}/{posBId}", new CorrectPlantPositionCoordinatesRequest(new PositionCoordinatesDto(105.73, 10.03), posBRowVersion));
        await AssertProblemDetailsCodeAsync(patchFr, HttpStatusCode.NotFound, PlantingRowErrors.NotFoundCode);

        // Foreign Position B on owned Row A -> 404 PlantPosition.NotFound
        var ownedBase = PositionsBaseRoute(orchardA.Id, zoneA.Id, rowA.Id);
        using var patchForeignPos = await clientA.PatchAsJsonAsync($"{ownedBase}/{posBId}", new CorrectPlantPositionCoordinatesRequest(new PositionCoordinatesDto(105.73, 10.03), posARowVersion));
        await AssertProblemDetailsCodeAsync(patchForeignPos, HttpStatusCode.NotFound, PlantPositionErrors.NotFoundCode);

        // Random missing GUIDs for Zone, Row, Position across all 4 endpoints
        var missingZoneBase = PositionsBaseRoute(orchardA.Id, Guid.NewGuid(), rowA.Id);
        using var mGetZ = await clientA.GetAsync(missingZoneBase);
        await AssertProblemDetailsCodeAsync(mGetZ, HttpStatusCode.NotFound, ZoneErrors.NotFoundCode);
        using var mPrevZ = await clientA.PostAsJsonAsync($"{missingZoneBase}/preview", new PreviewPlantPositionsRequest("Generate", 1));
        await AssertProblemDetailsCodeAsync(mPrevZ, HttpStatusCode.NotFound, ZoneErrors.NotFoundCode);
        using var mCfgZ = await clientA.PostAsJsonAsync(missingZoneBase, new ConfigurePlantPositionsRequest("Generate", 1, new string('A', 43)));
        await AssertProblemDetailsCodeAsync(mCfgZ, HttpStatusCode.NotFound, ZoneErrors.NotFoundCode);
        using var mPatchZ = await clientA.PatchAsJsonAsync($"{missingZoneBase}/{posAId}", new CorrectPlantPositionCoordinatesRequest(new PositionCoordinatesDto(105.73, 10.03), posARowVersion));
        await AssertProblemDetailsCodeAsync(mPatchZ, HttpStatusCode.NotFound, ZoneErrors.NotFoundCode);

        var missingRowBase = PositionsBaseRoute(orchardA.Id, zoneA.Id, Guid.NewGuid());
        using var mGetR = await clientA.GetAsync(missingRowBase);
        await AssertProblemDetailsCodeAsync(mGetR, HttpStatusCode.NotFound, PlantingRowErrors.NotFoundCode);
        using var mPrevR = await clientA.PostAsJsonAsync($"{missingRowBase}/preview", new PreviewPlantPositionsRequest("Generate", 1));
        await AssertProblemDetailsCodeAsync(mPrevR, HttpStatusCode.NotFound, PlantingRowErrors.NotFoundCode);
        using var mCfgR = await clientA.PostAsJsonAsync(missingRowBase, new ConfigurePlantPositionsRequest("Generate", 1, new string('A', 43)));
        await AssertProblemDetailsCodeAsync(mCfgR, HttpStatusCode.NotFound, PlantingRowErrors.NotFoundCode);
        using var mPatchR = await clientA.PatchAsJsonAsync($"{missingRowBase}/{posAId}", new CorrectPlantPositionCoordinatesRequest(new PositionCoordinatesDto(105.73, 10.03), posARowVersion));
        await AssertProblemDetailsCodeAsync(mPatchR, HttpStatusCode.NotFound, PlantingRowErrors.NotFoundCode);

        using var mPatchPos = await clientA.PatchAsJsonAsync($"{ownedBase}/{Guid.NewGuid()}", new CorrectPlantPositionCoordinatesRequest(new PositionCoordinatesDto(105.73, 10.03), posARowVersion));
        await AssertProblemDetailsCodeAsync(mPatchPos, HttpStatusCode.NotFound, PlantPositionErrors.NotFoundCode);
    }

    [Test]
    public async Task PlantPositions_InactiveOrchard_RejectsPreviewConfigureAndPatchWith409OrchardInactive()
    {
        var (token, orchard, zone, row, _) = await SetupPositionHierarchyAsync();
        using var client = CreateBearerClient(token);
        var baseUrl = PositionsBaseRoute(orchard.Id, zone.Id, row.Id);

        using var previewResp = await client.PostAsJsonAsync($"{baseUrl}/preview", new PreviewPlantPositionsRequest("Generate", 1));
        var preview = await previewResp.Content.ReadFromJsonAsync<PlantPositionPreviewResponse>(_jsonOptions);
        using var cfgResp = await client.PostAsJsonAsync(baseUrl, new ConfigurePlantPositionsRequest("Generate", 1, preview!.LayoutSnapshotToken));
        var cfg = await cfgResp.Content.ReadFromJsonAsync<ConfigurePlantPositionsResponse>(_jsonOptions);
        var pos = cfg!.Positions.Single();

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbOrchard = await db.MemberOrchards.SingleAsync(o => o.Id == orchard.Id);
            dbOrchard.Deactivate("Testing inactive orchard rejection.");
            await db.SaveChangesAsync();
        }

        using var prevInact = await client.PostAsJsonAsync($"{baseUrl}/preview", new PreviewPlantPositionsRequest("Generate", 2));
        await AssertProblemDetailsCodeAsync(prevInact, HttpStatusCode.Conflict, MemberOrchardErrors.OrchardInactive.Code);

        using var cfgInact = await client.PostAsJsonAsync(baseUrl, new ConfigurePlantPositionsRequest("Generate", 2, new string('A', 43)));
        await AssertProblemDetailsCodeAsync(cfgInact, HttpStatusCode.Conflict, MemberOrchardErrors.OrchardInactive.Code);

        using var patchInact = await client.PatchAsJsonAsync(
            $"{baseUrl}/{pos.Id}",
            new CorrectPlantPositionCoordinatesRequest(new PositionCoordinatesDto(105.725, 10.025), pos.RowVersion));
        await AssertProblemDetailsCodeAsync(patchInact, HttpStatusCode.Conflict, MemberOrchardErrors.OrchardInactive.Code);
    }

    [Test]
    public async Task PlantPositions_MalformedInputsStrictJsonEmptyGuid415AndNonGuid404_MatchContracts()
    {
        var (token, orchard, zone, row, ownerId) = await SetupPositionHierarchyAsync();
        using var client = CreateBearerClient(token);
        var baseUrl = PositionsBaseRoute(orchard.Id, zone.Id, row.Id);

        // FluentValidation token & mode & RowVersion & out-of-range coordinates
        using var badTokenChars = await client.PostAsJsonAsync(baseUrl, new ConfigurePlantPositionsRequest("Generate", 2, "AAAA+AAAA/AAAA=AAAAAAAAAAAAAAAAAAAAAAAAAAA"));
        await AssertValidationProblemAsync(badTokenChars, ("layoutSnapshotToken", "PlantPosition.LayoutSnapshotToken.InvalidFormat"));

        using var blankToken = await client.PostAsJsonAsync(baseUrl, new ConfigurePlantPositionsRequest("Generate", 2, "   "));
        await AssertValidationProblemAsync(blankToken,
            ("layoutSnapshotToken", "PlantPosition.LayoutSnapshotToken.Required"),
            ("layoutSnapshotToken", "PlantPosition.LayoutSnapshotToken.InvalidFormat"));

        using var emptyToken = await client.PostAsJsonAsync(baseUrl, new ConfigurePlantPositionsRequest("Generate", 2, ""));
        await AssertValidationProblemAsync(emptyToken,
            ("layoutSnapshotToken", "PlantPosition.LayoutSnapshotToken.Required"),
            ("layoutSnapshotToken", "PlantPosition.LayoutSnapshotToken.InvalidFormat"));

        using var invalidMode = await client.PostAsJsonAsync(baseUrl, new ConfigurePlantPositionsRequest("InvalidMode", 2, new string('A', 43)));
        await AssertValidationProblemAsync(invalidMode, ("mode", "PlantPosition.Mode.Invalid"));

        using var blankMode = await client.PostAsJsonAsync($"{baseUrl}/preview", new PreviewPlantPositionsRequest("   ", 2));
        using (var blankModeDoc = await AssertProblemDetailsAsync(blankMode, HttpStatusCode.BadRequest, "Common.ValidationFailed"))
        {
            var codes = ReadValidationCodes(blankModeDoc);
            Assert.That(codes.Count(c => c == "PlantPosition.Mode.Invalid"), Is.EqualTo(2));
        }

        var posGuid = Guid.NewGuid();
        using var badRv = await client.PatchAsJsonAsync($"{baseUrl}/{posGuid}", new CorrectPlantPositionCoordinatesRequest(new PositionCoordinatesDto(105.73, 10.03), "invalid"));
        await AssertValidationProblemAsync(badRv, ("rowVersion", "PlantPosition.RowVersion.InvalidFormat"));

        foreach (var blank in _blankStrings)
        {
            using var blankRv = await client.PatchAsJsonAsync($"{baseUrl}/{posGuid}", new CorrectPlantPositionCoordinatesRequest(new PositionCoordinatesDto(105.73, 10.03), blank));
            await AssertValidationProblemAsync(blankRv,
                ("rowVersion", "PlantPosition.RowVersion.Required"),
                ("rowVersion", "PlantPosition.RowVersion.InvalidFormat"));
        }

        using var lonOutOfRange = await client.PatchAsJsonAsync($"{baseUrl}/{posGuid}", new CorrectPlantPositionCoordinatesRequest(new PositionCoordinatesDto(181, 10.03), Convert.ToBase64String(new byte[8])));
        await AssertValidationProblemAsync(lonOutOfRange, (null, "PlantPosition.Coordinates.LongitudeOutOfRange"));

        using var latOutOfRange = await client.PatchAsJsonAsync($"{baseUrl}/{posGuid}", new CorrectPlantPositionCoordinatesRequest(new PositionCoordinatesDto(105.73, -91), Convert.ToBase64String(new byte[8])));
        await AssertValidationProblemAsync(latOutOfRange, (null, "PlantPosition.Coordinates.LatitudeOutOfRange"));

        // Guid.Empty route parameters across all 4 endpoints
        var emptyRoutesUrl = PositionsBaseRoute(Guid.Empty, Guid.Empty, Guid.Empty);
        using var getEmpty = await client.GetAsync(emptyRoutesUrl);
        await AssertValidationProblemAsync(getEmpty,
            ("orchardId", "PlantPosition.OrchardId.Required"),
            ("zoneId", "PlantPosition.ZoneId.Required"),
            ("rowId", "PlantPosition.RowId.Required"));

        using var prevEmpty = await client.PostAsJsonAsync($"{emptyRoutesUrl}/preview", new PreviewPlantPositionsRequest("Generate", 2));
        await AssertValidationProblemAsync(prevEmpty,
            ("orchardId", "PlantPosition.OrchardId.Required"),
            ("zoneId", "PlantPosition.ZoneId.Required"),
            ("rowId", "PlantPosition.RowId.Required"));

        using var cfgEmpty = await client.PostAsJsonAsync(emptyRoutesUrl, new ConfigurePlantPositionsRequest("Generate", 2, new string('A', 43)));
        await AssertValidationProblemAsync(cfgEmpty,
            ("orchardId", "PlantPosition.OrchardId.Required"),
            ("zoneId", "PlantPosition.ZoneId.Required"),
            ("rowId", "PlantPosition.RowId.Required"));

        using var patchEmpty = await client.PatchAsJsonAsync(
            $"{emptyRoutesUrl}/{Guid.Empty}",
            new CorrectPlantPositionCoordinatesRequest(new PositionCoordinatesDto(105.73, 10.03), Convert.ToBase64String(new byte[8])));
        await AssertValidationProblemAsync(patchEmpty,
            ("orchardId", "PlantPosition.OrchardId.Required"),
            ("zoneId", "PlantPosition.ZoneId.Required"),
            ("rowId", "PlantPosition.RowId.Required"),
            ("positionId", "PlantPosition.PositionId.Required"));

        // JsonNumberHandling.Strict & type mismatches & empty/malformed JSON
        var ownerToken = client.DefaultRequestHeaders.Authorization!.Parameter;
        using var strCountResp = await SendRawJsonAsync(client, HttpMethod.Post, $"{baseUrl}/preview", """{"mode":"Generate","count":"abc"}""", "application/json", ownerToken);
        await AssertValidationProblemAsync(strCountResp, ("count", "Common.InvalidInputType"));

        using var quotedNaNResp = await SendRawJsonAsync(client, HttpMethod.Patch, $"{baseUrl}/{posGuid}", $$$"""{"coordinates":{"longitude":"NaN","latitude":10.0},"rowVersion":"{{{Convert.ToBase64String(new byte[8])}}}"}""", "application/json", ownerToken);
        await AssertValidationProblemAsync(quotedNaNResp, (null, "Common.InvalidInputType"));

        using var unquotedNaNResp = await SendRawJsonAsync(client, HttpMethod.Patch, $"{baseUrl}/{posGuid}", $$$"""{"coordinates":{"longitude":NaN,"latitude":10.0},"rowVersion":"{{{Convert.ToBase64String(new byte[8])}}}"}""", "application/json", ownerToken);
        await AssertValidationProblemAsync(unquotedNaNResp, (null, "Common.InvalidJsonFormat"));

        using var badCoordsResp = await SendRawJsonAsync(client, HttpMethod.Patch, $"{baseUrl}/{posGuid}", $$$"""{"coordinates":"bad","rowVersion":"{{{Convert.ToBase64String(new byte[8])}}}"}""", "application/json", ownerToken);
        await AssertValidationProblemAsync(badCoordsResp, ("coordinates", "Common.InvalidInputType"));

        using var badLonResp = await SendRawJsonAsync(client, HttpMethod.Patch, $"{baseUrl}/{posGuid}", $$$"""{"coordinates":{"longitude":"abc","latitude":10.0},"rowVersion":"{{{Convert.ToBase64String(new byte[8])}}}"}""", "application/json", ownerToken);
        await AssertValidationProblemAsync(badLonResp, (null, "Common.InvalidInputType"));

        using var emptyBodyResp = await SendRawJsonAsync(client, HttpMethod.Post, $"{baseUrl}/preview", "", "application/json", ownerToken);
        await AssertValidationProblemAsync(emptyBodyResp, (null, "Common.InvalidInput"));

        using var malformedBodyResp = await SendRawJsonAsync(client, HttpMethod.Post, $"{baseUrl}/preview", "{bad", "application/json", ownerToken);
        await AssertValidationProblemAsync(malformedBodyResp, (null, "Common.InvalidJsonFormat"));

        using var plainTextResp = await SendRawJsonAsync(client, HttpMethod.Post, $"{baseUrl}/preview", "mode=Generate", "text/plain", ownerToken);
        await AssertProblemDetailsCodeAsync(plainTextResp, HttpStatusCode.UnsupportedMediaType, "Common.UnsupportedMediaType");

        using var nonGuidResp = await client.GetAsync("/api/orchards/not-a-guid/zones/00000000-0000-0000-0000-000000000000/rows/00000000-0000-0000-0000-000000000000/positions");
        await AssertProblemDetailsCodeAsync(nonGuidResp, HttpStatusCode.NotFound, "Common.EndpointNotFound");

        Assert.That(ownerId, Is.Not.EqualTo(Guid.Empty));
    }

    [Test]
    public async Task PlantPositions_SpatialLockTimeout_CommitFaultRollback_AndConcurrentPostSerialization()
    {
        // 1. External sp_getapplock hold > 5000ms -> 409 Common.ConcurrencyConflict on POST & PATCH
        var (token1, orchard1, zone1, row1, _) = await SetupPositionHierarchyAsync();
        using var client1 = CreateBearerClient(token1);
        var baseUrl1 = PositionsBaseRoute(orchard1.Id, zone1.Id, row1.Id);

        using var prevResp1 = await client1.PostAsJsonAsync($"{baseUrl1}/preview", new PreviewPlantPositionsRequest("Generate", 1));
        var prev1 = await prevResp1.Content.ReadFromJsonAsync<PlantPositionPreviewResponse>(_jsonOptions);
        using var cfgInitResp = await client1.PostAsJsonAsync(baseUrl1, new ConfigurePlantPositionsRequest("Generate", 1, prev1!.LayoutSnapshotToken));
        var cfgInit = await cfgInitResp.Content.ReadFromJsonAsync<ConfigurePlantPositionsResponse>(_jsonOptions);
        var pos1 = cfgInit!.Positions.Single();

        using var prevAppendResp = await client1.PostAsJsonAsync($"{baseUrl1}/preview", new PreviewPlantPositionsRequest("Append", 1));
        var prevAppend = await prevAppendResp.Content.ReadFromJsonAsync<PlantPositionPreviewResponse>(_jsonOptions);

        using (var lockScope = _factory.Services.CreateScope())
        {
            var txManager = lockScope.ServiceProvider.GetRequiredService<ISpatialTransactionManager>();
            await using var heldLock = await txManager.BeginSpatialTransactionAsync(orchard1.Id);
            Assert.That(heldLock.IsAcquired, Is.True);

            using var cfgTimeoutResp = await client1.PostAsJsonAsync(baseUrl1, new ConfigurePlantPositionsRequest("Append", 1, prevAppend!.LayoutSnapshotToken));
            await AssertProblemDetailsCodeAsync(cfgTimeoutResp, HttpStatusCode.Conflict, CommonErrors.ConcurrencyConflict.Code);

            using var patchTimeoutResp = await client1.PatchAsJsonAsync(
                $"{baseUrl1}/{pos1.Id}",
                new CorrectPlantPositionCoordinatesRequest(new PositionCoordinatesDto(105.725, 10.025), pos1.RowVersion));
            await AssertProblemDetailsCodeAsync(patchTimeoutResp, HttpStatusCode.Conflict, CommonErrors.ConcurrencyConflict.Code);

            await heldLock.CommitAsync();
        }

        using (var verifyScope = _factory.Services.CreateScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.That(await db.PlantPositions.AsNoTracking().CountAsync(p => p.PlantingRowId == row1.Id), Is.EqualTo(1));
        }

        // 2. Commit fault rolls back SQL with 500 Common.UnexpectedError & releases sp_getapplock
        var (token2, orchard2, zone2, row2, owner2) = await SetupPositionHierarchyAsync();
        using var client2 = CreateBearerClient(token2);
        var baseUrl2 = PositionsBaseRoute(orchard2.Id, zone2.Id, row2.Id);
        using var prevResp2 = await client2.PostAsJsonAsync($"{baseUrl2}/preview", new PreviewPlantPositionsRequest("Generate", 2));
        var prev2 = await prevResp2.Content.ReadFromJsonAsync<PlantPositionPreviewResponse>(_jsonOptions);

        using (var faultFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<ISpatialTransactionManager>();
                services.AddScoped<ISpatialTransactionManager>(sp =>
                    new CommitFaultSpatialTransactionManager(new SpatialTransactionManager(sp.GetRequiredService<ApplicationDbContext>())));
            });
        }))
        {
            using var faultClient = faultFactory.CreateClient();
            faultClient.DefaultRequestHeaders.Authorization = client2.DefaultRequestHeaders.Authorization;

            using var faultResp = await faultClient.PostAsJsonAsync(baseUrl2, new ConfigurePlantPositionsRequest("Generate", 2, prev2!.LayoutSnapshotToken));
            await AssertProblemDetailsCodeAsync(faultResp, HttpStatusCode.InternalServerError, "Common.UnexpectedError");
        }

        using (var verifyScope = _factory.Services.CreateScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.That(await db.PlantPositions.AsNoTracking().CountAsync(p => p.PlantingRowId == row2.Id), Is.Zero);
            Assert.That(await db.ChangeHistories.AsNoTracking().CountAsync(h => h.EntityType == "PlantPosition" && h.ChangedBy == owner2), Is.Zero);

            var txManager = verifyScope.ServiceProvider.GetRequiredService<ISpatialTransactionManager>();
            await using var probe = await txManager.BeginSpatialTransactionAsync(orchard2.Id);
            Assert.That(probe.IsAcquired, Is.True, "Advisory lock must be released after commit fault rollback.");
        }

        // 3. Concurrent POST Configure with identical token T1 serializes cleanly without duplicate rows
        var (token3, orchard3, zone3, row3, _) = await SetupPositionHierarchyAsync();
        using var client3 = CreateBearerClient(token3);
        var baseUrl3 = PositionsBaseRoute(orchard3.Id, zone3.Id, row3.Id);
        using var prevResp3 = await client3.PostAsJsonAsync($"{baseUrl3}/preview", new PreviewPlantPositionsRequest("Generate", 2));
        var prev3 = await prevResp3.Content.ReadFromJsonAsync<PlantPositionPreviewResponse>(_jsonOptions);

        var barrier = new SpatialLockBarrier();
        using var raceFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<ISpatialTransactionManager>();
                services.AddScoped<ISpatialTransactionManager>(sp =>
                    new CoordinatedBarrierSpatialTransactionManager(
                        new SpatialTransactionManager(sp.GetRequiredService<ApplicationDbContext>()),
                        barrier));
            });
        });

        using var raceClient1 = raceFactory.CreateClient();
        using var raceClient2 = raceFactory.CreateClient();
        raceClient1.DefaultRequestHeaders.Authorization = client3.DefaultRequestHeaders.Authorization;
        raceClient2.DefaultRequestHeaders.Authorization = client3.DefaultRequestHeaders.Authorization;

        var reqBody = new ConfigurePlantPositionsRequest("Generate", 2, prev3!.LayoutSnapshotToken);
        var raceTask1 = raceClient1.PostAsJsonAsync(baseUrl3, reqBody);
        var raceTask2 = raceClient2.PostAsJsonAsync(baseUrl3, reqBody);
        var responses = await Task.WhenAll(raceTask1, raceTask2);
        try
        {
            Assert.That(barrier.LoserArrivedWhileWinnerHeldLock, Is.True);
            var codes = responses.Select(r => r.StatusCode).ToList();
            Assert.That(codes, Has.Count.EqualTo(2));
            Assert.That(codes.Count(c => c == HttpStatusCode.Created), Is.EqualTo(1));
            var secondCode = codes.Single(c => c != HttpStatusCode.Created);
            Assert.That(secondCode == HttpStatusCode.OK || secondCode == HttpStatusCode.Conflict, Is.True);
            if (secondCode == HttpStatusCode.Conflict)
            {
                var conflictResp = responses.Single(r => r.StatusCode == HttpStatusCode.Conflict);
                await AssertProblemDetailsCodeAsync(conflictResp, HttpStatusCode.Conflict, PlantPositionErrors.LayoutStale.Code);
            }

            using var verifyScope = _factory.Services.CreateScope();
            var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var persisted = await db.PlantPositions.AsNoTracking().Where(p => p.PlantingRowId == row3.Id).OrderBy(p => p.PositionCode).ToListAsync();
            Assert.That(persisted.Select(p => p.PositionCode), Is.EqualTo(_oneTwoCodes));
        }
        finally
        {
            foreach (var r in responses)
            {
                r.Dispose();
            }
        }
    }

    [Test]
    public async Task PlantPositions_PersistenceConstraints_CheckConstraintsUniqueIndexAndRestrictDelete()
    {
        var (_, _, _, row, ownerId) = await SetupPositionHierarchyAsync();
        Guid pos1Id;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var pos1 = PlantPosition.Create(row.Id, 1, CreatePoint(105.73, 10.03));
            db.PlantPositions.Add(pos1);
            await db.SaveChangesAsync();
            pos1Id = pos1.Id;

            var dup = PlantPosition.Create(row.Id, 1, CreatePoint(105.731, 10.031));
            db.PlantPositions.Add(dup);
            var dupEx = Assert.ThrowsAsync<DbUpdateException>(async () => await db.SaveChangesAsync());
            var dupSql = dupEx!.InnerException as SqlException;
            Assert.That(dupSql, Is.Not.Null);
            Assert.That(dupSql!.Number, Is.EqualTo(2601).Or.EqualTo(2627));
            Assert.That(dupSql.Message, Does.Contain("IX_PlantPositions_PlantingRowId_PositionCode"));
            db.Entry(dup).State = EntityState.Detached;

            var fruit = FruitType.Create($"Fruit {Guid.NewGuid():N}");
            var variety = Variety.Create(fruit.Id, "Cam Sanh");
            var today = PlantSpatialSeeder.VietnamToday();
            var plant = Plant.Create(pos1.Id, variety.Id, today.AddDays(-5), today).Value;
            await db.AddRangeAsync(fruit, variety);
#if !NAME_KEY_DROP
            db.Entry(fruit).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT_{Guid.NewGuid():N}"[..10]);
            db.Entry(variety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VR_{Guid.NewGuid():N}"[..10]);
#endif
            db.Plants.Add(plant);
            await db.SaveChangesAsync();

            var exPosCode = Assert.ThrowsAsync<SqlException>(async () =>
                await db.Database.ExecuteSqlRawAsync(
                    "INSERT INTO [PlantPositions] ([Id], [PlantingRowId], [PositionCode], [Coordinates]) VALUES ({0}, {1}, 0, geometry::Point(105.73, 10.03, 4326))",
                    Guid.NewGuid(), row.Id));
            Assert.That(exPosCode!.Number, Is.EqualTo(547));
            Assert.That(exPosCode.Message, Does.Contain("CK_PlantPositions_PositionCode_Positive"));

            var exValid = Assert.ThrowsAsync<SqlException>(async () =>
                await db.Database.ExecuteSqlRawAsync(
                    "INSERT INTO [PlantPositions] ([Id], [PlantingRowId], [PositionCode], [Coordinates]) VALUES ({0}, {1}, 99, geometry::STGeomFromText('POLYGON((0 0, 2 2, 2 0, 0 2, 0 0))', 4326))",
                    Guid.NewGuid(), row.Id));
            Assert.That(exValid!.Number, Is.EqualTo(547));
            Assert.That(exValid.Message, Does.Contain("CK_PlantPositions_Coordinates_Valid"));

            var exSrid = Assert.ThrowsAsync<SqlException>(async () =>
                await db.Database.ExecuteSqlRawAsync(
                    "INSERT INTO [PlantPositions] ([Id], [PlantingRowId], [PositionCode], [Coordinates]) VALUES ({0}, {1}, 98, geometry::Point(105.73, 10.03, 3857))",
                    Guid.NewGuid(), row.Id));
            Assert.That(exSrid!.Number, Is.EqualTo(547));
            Assert.That(exSrid.Message, Does.Contain("CK_PlantPositions_Coordinates_Srid4326"));

            var exRestrict = Assert.ThrowsAsync<SqlException>(async () =>
                await db.Database.ExecuteSqlRawAsync("DELETE FROM [PlantPositions] WHERE [Id] = {0}", pos1Id));
            Assert.That(exRestrict!.Number, Is.EqualTo(547));
            Assert.That(exRestrict.Message, Does.Contain("FK_Plants_PlantPositions_PlantPositionId"));
        }

        Assert.That(ownerId, Is.Not.EqualTo(Guid.Empty));
    }

    // =========================================================================
    // GROUP 2: Orchard Map (IT-MAP-005 .. IT-MAP-019)
    // =========================================================================

    [Test]
    public async Task OrchardMap_GetMap_ProjectsActiveEndedAndEmptyPositionCurrentPlantOverHttp()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded1 = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var pos2Id = await SeedEmptyPositionOnSameRowAsync(seeded1.PositionId, 2, 106.16, 10.16);
        var pos3EmptyId = await SeedEmptyPositionOnSameRowAsync(seeded1.PositionId, 3, 106.17, 10.17);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var today = PlantSpatialSeeder.VietnamToday();
            var endedPlant = Plant.CreateHistorical(pos2Id, seeded1.VarietyId, today.AddDays(-20), PlantLifecycleStatus.Dead, today.AddDays(-2), today, "Died.").Value;
            db.Plants.Add(endedPlant);
            await db.SaveChangesAsync();
        }

        using var ownerClient = CreateBearerClient(owner.Token);
        using var response = await ownerClient.GetAsync("/api/orchardmap");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var map = doc.RootElement;
        var zones = map.GetProperty("zones").EnumerateArray().ToArray();
        var rows = map.GetProperty("rows").EnumerateArray().ToArray();
        var positions = map.GetProperty("positions").EnumerateArray().ToArray();
        var p1 = positions.Single(p => p.GetProperty("id").GetGuid() == seeded1.PositionId);
        var p2 = positions.Single(p => p.GetProperty("id").GetGuid() == pos2Id);
        var p3 = positions.Single(p => p.GetProperty("id").GetGuid() == pos3EmptyId);
        int[] expectedPositionCodes = [1, 2, 3];

        Assert.Multiple(() =>
        {
            Assert.That(zones, Is.Not.Empty);
            Assert.That(rows, Is.Not.Empty);
            Assert.That(positions.Select(p => p.GetProperty("positionCode").GetInt32()), Is.EquivalentTo(expectedPositionCodes));

            var cp1 = p1.GetProperty("currentPlant");
            string[] retiredKeys = ["orchardCode", "zoneCode", "rowCode", "fruitTypeCode", "varietyCode"];
            var nodes = new[] { map, cp1 }.Concat(zones).Concat(rows).Concat(positions);
            foreach (var node in nodes)
            {
                Assert.That(node.EnumerateObject().Select(p => p.Name), Has.None.Matches<string>(retiredKeys.Contains));
            }

            Assert.That(cp1.ValueKind, Is.EqualTo(JsonValueKind.Object));
            Assert.That(cp1.GetProperty("id").GetGuid(), Is.EqualTo(seeded1.PlantId));
            Assert.That(cp1.GetProperty("varietyId").GetGuid(), Is.EqualTo(seeded1.VarietyId));
            Assert.That(cp1.GetProperty("varietyName").GetString(), Is.EqualTo("Cam Sanh"));
            Assert.That(cp1.GetProperty("lifecycleStatus").GetString(), Is.EqualTo("Active"));
            Assert.That(cp1.GetProperty("plantingDate").GetString(), Is.EqualTo(seeded1.PlantingDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));

            Assert.That(p2.GetProperty("currentPlant").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(p3.GetProperty("currentPlant").ValueKind, Is.EqualTo(JsonValueKind.Null));
        });
    }

    [Test]
    public async Task OrchardMap_GetMap_InactiveOrchard_Returns200WithFullGeometry()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId, orchardInactive: true);
        using var ownerClient = CreateBearerClient(owner.Token);

        using var response = await ownerClient.GetAsync("/api/orchardmap");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("orchardId").GetGuid(), Is.EqualTo(seeded.OrchardId));
            Assert.That(root.GetProperty("status").GetString(), Is.EqualTo("Inactive"));
            Assert.That(root.GetProperty("hasBoundary").GetBoolean(), Is.True);
            Assert.That(root.GetProperty("boundary").ValueKind, Is.EqualTo(JsonValueKind.Object));
            Assert.That(root.GetProperty("zones").GetArrayLength(), Is.EqualTo(1));
            Assert.That(root.GetProperty("rows").GetArrayLength(), Is.EqualTo(1));
            Assert.That(root.GetProperty("positions").GetArrayLength(), Is.EqualTo(1));
        });
    }

    [Test]
    public async Task OrchardMap_GetMap_ReadOnlyIdempotent_Preserves8TablesAndExecutesZeroDml()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        await PlantSpatialSeeder.SeedOpenCorrectiveTaskAsync(_factory.Services, seeded);

        var observer = new ReadOnlySqlCommandObserver();
        using var observedFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IHostedService>();
                services.AddSingleton<IInterceptor>(observer);
            });
        });

        string preSnapshot;
        using (var scope = observedFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            preSnapshot = await CaptureEightTablesSnapshotJsonAsync(db);
        }

        using var obsClient = CreateBearerClient(owner.Token, observedFactory);
        observer.Reset();

        using var respA = await obsClient.GetAsync("/api/orchardmap");
        Assert.That(respA.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var payloadA = await respA.Content.ReadAsStringAsync();

        using var respB = await obsClient.GetAsync("/api/orchardmap");
        Assert.That(respB.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var payloadB = await respB.Content.ReadAsStringAsync();

        using var respFiltered1 = await obsClient.GetAsync("/api/orchardmap?layers=Zones&layers=Positions");
        Assert.That(respFiltered1.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var respFiltered2 = await obsClient.GetAsync("/api/orchardmap?minLongitude=106.0&minLatitude=10.0&maxLongitude=106.5&maxLatitude=10.5");
        Assert.That(respFiltered2.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        Assert.Multiple(() =>
        {
            Assert.That(payloadB, Is.EqualTo(payloadA));
            Assert.That(observer.DmlStatements, Is.Empty, "GET /api/orchardmap must execute zero INSERT/UPDATE/DELETE/MERGE commands.");
        });

        using (var scope = observedFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var postSnapshot = await CaptureEightTablesSnapshotJsonAsync(db);
            Assert.That(postSnapshot, Is.EqualTo(preSnapshot));
        }
    }

    [Test]
    public async Task OrchardMap_GetMap_AuthGuards_Anonymous401_AdminCoopRepAndSyntheticNonOwner403()
    {
        using var anonResp = await _client.GetAsync("/api/orchardmap");
        await AssertProblemDetailsCodeAsync(anonResp, HttpStatusCode.Unauthorized, "Auth.Unauthorized");

        var adminToken = await _client.GetAdminTokenAsync(_factory);
        var coopUser = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var synthToken = CreateSyntheticPrincipalToken("SyntheticNonOwner");

        string[] nonOwnerTokens = [adminToken, coopUser.Token, synthToken];
        foreach (var token in nonOwnerTokens)
        {
            using var nonOwnerClient = CreateBearerClient(token);
            using var resp = await nonOwnerClient.GetAsync("/api/orchardmap");
            await AssertProblemDetailsCodeAsync(resp, HttpStatusCode.Forbidden, "Auth.Forbidden");
        }
    }

    [Test]
    public async Task OrchardMap_GetMap_InvalidLayerAndNonNumericCoordinate_Return400InvalidInputType()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        using var ownerClient = CreateBearerClient(owner.Token);

        using var badLayer = await ownerClient.GetAsync("/api/orchardmap?layers=Trees");
        await AssertValidationProblemAsync(badLayer, ("layers", "Common.InvalidInputType"));

        using var badLon = await ownerClient.GetAsync("/api/orchardmap?minLongitude=not-a-number");
        await AssertValidationProblemAsync(badLon, ("minLongitude", "Common.InvalidInputType"));
    }

    [Test]
    public async Task OrchardMap_GetMap_IncompleteBoundingBox_Returns400RequiredCodes()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        using var ownerClient = CreateBearerClient(owner.Token);

        using var oneCoord = await ownerClient.GetAsync("/api/orchardmap?minLongitude=106.1");
        await AssertValidationProblemAsync(oneCoord,
            ("minLatitude", "OrchardMap.MinLatitude.Required"),
            ("maxLongitude", "OrchardMap.MaxLongitude.Required"),
            ("maxLatitude", "OrchardMap.MaxLatitude.Required"));

        using var twoCoords = await ownerClient.GetAsync("/api/orchardmap?minLongitude=106.1&minLatitude=10.1");
        using var twoDoc = await AssertProblemDetailsAsync(twoCoords, HttpStatusCode.BadRequest, "Common.ValidationFailed");
        var twoCodes = ReadValidationCodes(twoDoc);
        Assert.Multiple(() =>
        {
            Assert.That(twoCodes, Does.Contain("OrchardMap.MaxLongitude.Required"));
            Assert.That(twoCodes, Does.Contain("OrchardMap.MaxLatitude.Required"));
            Assert.That(twoCodes, Does.Not.Contain("OrchardMap.MinLatitude.Required"));
        });
    }

    [Test]
    public async Task OrchardMap_GetMap_CoordinateRangeAndOrderingBounds_Return400ValidationCodes()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        using var ownerClient = CreateBearerClient(owner.Token);

        using var rangeLon = await ownerClient.GetAsync("/api/orchardmap?minLongitude=-185&minLatitude=10.1&maxLongitude=106.4&maxLatitude=10.4");
        await AssertValidationProblemAsync(rangeLon, ("minLongitude", "OrchardMap.MinLongitude.OutOfRange"));

        using var orderLon = await ownerClient.GetAsync("/api/orchardmap?minLongitude=106.5&minLatitude=10.1&maxLongitude=106.1&maxLatitude=10.4");
        await AssertValidationProblemAsync(orderLon, ("maxLongitude", "OrchardMap.MaxLongitude.OutOfRange"));

        using var orderLat = await ownerClient.GetAsync("/api/orchardmap?minLongitude=106.1&minLatitude=10.5&maxLongitude=106.4&maxLatitude=10.1");
        await AssertValidationProblemAsync(orderLat, ("maxLatitude", "OrchardMap.MaxLatitude.OutOfRange"));
    }

    [Test]
    public async Task OrchardMap_GetMap_LayerCapacityCaps_501Zones_2001Rows_5001Positions_OrdersAndTruncates()
    {
        // 1. Zones cap: 501 -> returns 500 ordered by name, then ID.
        var ownerZones = await _client.CreateAndLoginUserAsync(_factory);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.Database.SetCommandTimeout(180);

            var orchard = MemberOrchard.Create($"Cap Zones Orchard {ownerZones.UserId:N}", "Address", ownerId: ownerZones.UserId);
            orchard.UpdateBoundary(CreatePolygon(106.0, 10.0, 107.0, 11.0));
            db.MemberOrchards.Add(orchard);
#if !NAME_KEY_DROP
            db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = $"ORC_{Guid.NewGuid():N}"[..10].ToUpperInvariant();
#endif
            await db.SaveChangesAsync();

            for (var i = 0; i < 501; i++)
            {
                var x = 106.0 + ((i % 30) * 0.002);
                var y = 10.0 + ((i / 30) * 0.002);
                var zone = Zone.Create(orchard.Id, $"Zone {500 - i:D3}", CreatePolygon(x, y, x + 0.001, y + 0.001));
                db.Zones.Add(zone);
#if !NAME_KEY_DROP
                db.Entry(zone).Property<string>("ZoneCode").CurrentValue = $"ZN-{i:D3}";
#endif
                if ((i + 1) % 50 == 0 || i == 500)
                {
                    await db.SaveChangesAsync();
                    db.ChangeTracker.Clear();
                }
            }
        }

        using var zonesClient = CreateBearerClient(ownerZones.Token);
        using var zonesResp = await zonesClient.GetAsync("/api/orchardmap?layers=Zones");
        Assert.That(zonesResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using (var zDoc = JsonDocument.Parse(await zonesResp.Content.ReadAsStringAsync()))
        {
            var zones = zDoc.RootElement.GetProperty("zones").EnumerateArray().ToList();
            var zTruncated = zDoc.RootElement.GetProperty("truncatedLayers").EnumerateArray().Select(e => e.GetString()).ToList();
            var expectedZoneNames = Enumerable.Range(0, 500).Select(i => $"Zone {i:D3}").ToList();

            Assert.Multiple(() =>
            {
                Assert.That(zones, Has.Count.EqualTo(500));
                Assert.That(zTruncated, Is.EqualTo(_truncatedZonesOnly));
                Assert.That(zones.Select(z => z.GetProperty("zoneName").GetString()).ToList(), Is.EqualTo(expectedZoneNames));
                Assert.That(zones.Any(z => z.TryGetProperty("zoneCode", out _)), Is.False);
            });
        }

        // 2. Rows cap: 2001 -> returns 2000 ordered by name, then ID.
        var ownerRows = await _client.CreateAndLoginUserAsync(_factory);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.Database.SetCommandTimeout(180);

            var orchard = MemberOrchard.Create($"Cap Rows Orchard {ownerRows.UserId:N}", "Address", ownerId: ownerRows.UserId);
            orchard.UpdateBoundary(CreatePolygon(106.0, 10.0, 107.0, 11.0));
            var zone = Zone.Create(orchard.Id, "Zone 1", CreatePolygon(106.05, 10.05, 106.95, 10.95));
            await db.AddRangeAsync(orchard, zone);
#if !NAME_KEY_DROP
            db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = $"ORC_{Guid.NewGuid():N}"[..10].ToUpperInvariant();
            db.Entry(zone).Property<string>("ZoneCode").CurrentValue = "ZN-001";
#endif
            await db.SaveChangesAsync();

            for (var i = 0; i < 2001; i++)
            {
                var y = 10.1 + (i * 0.0002);
                var row = PlantingRow.Create(zone.Id, $"Row {2000 - i:D4}", CreateLineString(106.1, y, 106.9, y));
                db.PlantingRows.Add(row);
#if !NAME_KEY_DROP
                db.Entry(row).Property<string>("RowCode").CurrentValue = $"ROW-{i:D4}";
#endif
                if ((i + 1) % 250 == 0 || i == 2000)
                {
                    await db.SaveChangesAsync();
                    db.ChangeTracker.Clear();
                }
            }
        }

        using var rowsClient = CreateBearerClient(ownerRows.Token);
        using var rowsResp = await rowsClient.GetAsync("/api/orchardmap?layers=Rows");
        Assert.That(rowsResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using (var rDoc = JsonDocument.Parse(await rowsResp.Content.ReadAsStringAsync()))
        {
            var rows = rDoc.RootElement.GetProperty("rows").EnumerateArray().ToList();
            var rTruncated = rDoc.RootElement.GetProperty("truncatedLayers").EnumerateArray().Select(e => e.GetString()).ToList();
            var expectedRowNames = Enumerable.Range(0, 2000).Select(i => $"Row {i:D4}").ToList();

            Assert.Multiple(() =>
            {
                Assert.That(rows, Has.Count.EqualTo(2000));
                Assert.That(rTruncated, Is.EqualTo(_truncatedRowsOnly));
                Assert.That(rows.Select(r => r.GetProperty("rowName").GetString()).ToList(), Is.EqualTo(expectedRowNames));
                Assert.That(rows.Any(r => r.TryGetProperty("rowCode", out _)), Is.False);
            });
        }

        // 3. Positions cap: 5001 -> returns 5000 ordered by PositionCode ASC, Id ASC + truncatedLayers = ["Positions"]
        var ownerPositions = await _client.CreateAndLoginUserAsync(_factory);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.Database.SetCommandTimeout(180);

            var orchard = MemberOrchard.Create($"Cap Pos Orchard {ownerPositions.UserId:N}", "Address", ownerId: ownerPositions.UserId);
            orchard.UpdateBoundary(CreatePolygon(106.0, 10.0, 107.0, 11.0));
            var zone = Zone.Create(orchard.Id, "Zone 1", CreatePolygon(106.05, 10.05, 106.95, 10.95));
            var row = PlantingRow.Create(zone.Id, "Row 1", CreateLineString(106.1, 10.1, 106.9, 10.1));
            await db.AddRangeAsync(orchard, zone, row);
#if !NAME_KEY_DROP
            db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = $"ORC_{Guid.NewGuid():N}"[..10].ToUpperInvariant();
            db.Entry(zone).Property<string>("ZoneCode").CurrentValue = "ZN-001";
            db.Entry(row).Property<string>("RowCode").CurrentValue = "ROW-0001";
#endif
            await db.SaveChangesAsync();

            for (var i = 1; i <= 5001; i++)
            {
                db.PlantPositions.Add(PlantPosition.Create(row.Id, i, CreatePoint(106.1 + (i * 0.0001), 10.1)));
                if (i % 500 == 0 || i == 5001)
                {
                    await db.SaveChangesAsync();
                    db.ChangeTracker.Clear();
                }
            }
        }

        using var posClient = CreateBearerClient(ownerPositions.Token);
        using var posResp = await posClient.GetAsync("/api/orchardmap?layers=Positions");
        Assert.That(posResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using (var pDoc = JsonDocument.Parse(await posResp.Content.ReadAsStringAsync()))
        {
            var positions = pDoc.RootElement.GetProperty("positions").EnumerateArray().ToList();
            var pTruncated = pDoc.RootElement.GetProperty("truncatedLayers").EnumerateArray().Select(e => e.GetString()).ToList();
            var expectedPositionCodes = Enumerable.Range(1, 5000).ToList();

            Assert.Multiple(() =>
            {
                Assert.That(positions, Has.Count.EqualTo(5000));
                Assert.That(pTruncated, Is.EqualTo(_truncatedPositionsOnly));
                Assert.That(positions.Select(p => p.GetProperty("positionCode").GetInt32()).ToList(), Is.EqualTo(expectedPositionCodes));
            });
        }
    }

    [Test]
    public async Task OrchardMap_GetMap_ZoneCareAttentionIndicators_DueOverdueInProgressFutureCompletedCancelled()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var todayBefore = PlantSpatialSeeder.VietnamToday();

        var zoneIds = new List<Guid>(6);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var orchard = MemberOrchard.Create($"Zone Indicator Orchard {owner.UserId:N}", "Ben Tre", ownerId: owner.UserId);
            orchard.UpdateBoundary(CreatePolygon(106.0, 10.0, 107.0, 11.0));
            db.MemberOrchards.Add(orchard);
#if !NAME_KEY_DROP
            db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = $"IND_{Guid.NewGuid():N}"[..10].ToUpperInvariant();
#endif

            var zones = new List<Zone>(6);
            for (var i = 0; i < 6; i++)
            {
                var x = 106.1 + (i * 0.05);
                var zone = Zone.Create(orchard.Id, $"Zone {i + 1}", CreatePolygon(x, 10.1, x + 0.04, 10.2));
                zones.Add(zone);
                db.Zones.Add(zone);
#if !NAME_KEY_DROP
                db.Entry(zone).Property<string>("ZoneCode").CurrentValue = $"ZN-{i + 1:D2}";
#endif
                zoneIds.Add(zone.Id);
            }

            var finding = Finding.Create(orchard.Id, todayBefore, InspectionScope.Zone, "Leaf blight.",
                affectedZoneId: zones[0].Id, affectedZone: zones[0]).Value;
            db.Findings.Add(finding);

            CareTask MakeZoneTask(int idx, DateOnly execDate, CareTaskStatus targetStatus)
            {
                var task = CareTask.CreateCorrective(
                    orchard.Id,
                    finding.Id,
                    "Treatment",
                    CareTaskTargetScope.Zone,
                    execDate,
                    finding: finding,
                    targetZoneId: zones[idx].Id,
                    targetZone: zones[idx]).Value;
                if (targetStatus != CareTaskStatus.Scheduled)
                {
                    db.Entry(task).Property(t => t.Status).CurrentValue = targetStatus;
                }

                return task;
            }

            await db.CareTasks.AddRangeAsync(
                MakeZoneTask(0, todayBefore, CareTaskStatus.Scheduled),
                MakeZoneTask(1, todayBefore.AddDays(-1), CareTaskStatus.Scheduled),
                MakeZoneTask(2, todayBefore, CareTaskStatus.InProgress),
                MakeZoneTask(3, todayBefore.AddDays(1), CareTaskStatus.Scheduled),
                MakeZoneTask(3, todayBefore.AddDays(1), CareTaskStatus.InProgress),
                MakeZoneTask(4, todayBefore, CareTaskStatus.Completed),
                MakeZoneTask(5, todayBefore, CareTaskStatus.Cancelled));

            await db.SaveChangesAsync();
        }

        using var ownerClient = CreateBearerClient(owner.Token);
        using var response = await ownerClient.GetAsync("/api/orchardmap?layers=Zones");
        var todayAfter = PlantSpatialSeeder.VietnamToday();
        Assert.That(todayAfter, Is.EqualTo(todayBefore), "Host Vietnam date crossed midnight during indicator evaluation.");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var byZoneId = doc.RootElement.GetProperty("zones").EnumerateArray()
            .ToDictionary(z => z.GetProperty("id").GetGuid(), z => z.GetProperty("careAttentionCount").GetInt32());

        Assert.Multiple(() =>
        {
            Assert.That(byZoneId[zoneIds[0]], Is.EqualTo(1));
            Assert.That(byZoneId[zoneIds[1]], Is.EqualTo(1));
            Assert.That(byZoneId[zoneIds[2]], Is.EqualTo(1));
            Assert.That(byZoneId[zoneIds[3]], Is.Zero, "Both future Scheduled and future InProgress tasks must count zero.");
            Assert.That(byZoneId[zoneIds[4]], Is.Zero);
            Assert.That(byZoneId[zoneIds[5]], Is.Zero);
        });
    }

    [Test]
    public async Task OrchardMap_GetMap_BoundingBoxIntersectionEdgeAndGlobalExtents()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        Guid cornerZoneId, edgeRowId, cornerPosId, outsidePosId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var orchard = MemberOrchard.Create($"BBox Orchard {owner.UserId:N}", "Address", ownerId: owner.UserId);
            orchard.UpdateBoundary(CreatePolygon(105.9, 9.9, 106.6, 10.6));

            // Corner & left-edge touching zone at (106.1, 10.1)
            var zone = Zone.Create(orchard.Id, "Edge Zone", CreatePolygon(106.0, 10.0, 106.1, 10.1));
            var outerZone = Zone.Create(orchard.Id, "Outer Zone", CreatePolygon(106.42, 10.42, 106.5, 10.5));

            // Row intersecting box edge at x=106.1
            var row = PlantingRow.Create(zone.Id, "Edge Row", CreateLineString(106.05, 10.10, 106.15, 10.10));
            var outerRow = PlantingRow.Create(outerZone.Id, "Outer Row", CreateLineString(106.43, 10.43, 106.49, 10.49));
            await db.AddRangeAsync(orchard, zone, outerZone, row, outerRow);
#if !NAME_KEY_DROP
            db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = $"BBOX_{Guid.NewGuid():N}"[..10].ToUpperInvariant();
            db.Entry(outerZone).Property<string>("ZoneCode").CurrentValue = "ZN-OUT";
            db.Entry(zone).Property<string>("ZoneCode").CurrentValue = "ZN-EDGE";
            db.Entry(outerRow).Property<string>("RowCode").CurrentValue = "ROW-OUT";
            db.Entry(row).Property<string>("RowCode").CurrentValue = "ROW-EDGE";
#endif

            var cornerPos = PlantPosition.Create(row.Id, 1, CreatePoint(106.1, 10.1));
            var outsidePos = PlantPosition.Create(outerRow.Id, 1, CreatePoint(106.45, 10.45));
            await db.PlantPositions.AddRangeAsync(cornerPos, outsidePos);

            await db.SaveChangesAsync();
            cornerZoneId = zone.Id;
            edgeRowId = row.Id;
            cornerPosId = cornerPos.Id;
            outsidePosId = outsidePos.Id;
        }

        using var ownerClient = CreateBearerClient(owner.Token);

        using var edgeResp = await ownerClient.GetAsync("/api/orchardmap?minLongitude=106.1&minLatitude=10.1&maxLongitude=106.4&maxLatitude=10.4");
        Assert.That(edgeResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using (var doc = JsonDocument.Parse(await edgeResp.Content.ReadAsStringAsync()))
        {
            var root = doc.RootElement;
            var zIds = root.GetProperty("zones").EnumerateArray().Select(x => x.GetProperty("id").GetGuid()).ToList();
            var rIds = root.GetProperty("rows").EnumerateArray().Select(x => x.GetProperty("id").GetGuid()).ToList();
            var pIds = root.GetProperty("positions").EnumerateArray().Select(x => x.GetProperty("id").GetGuid()).ToList();
            Assert.Multiple(() =>
            {
                Guid[] expectedZoneIds = [cornerZoneId];
                Assert.That(zIds, Is.EqualTo(expectedZoneIds));
                Guid[] expectedRowIds = [edgeRowId];
                Assert.That(rIds, Is.EqualTo(expectedRowIds));
                Assert.That(pIds, Does.Contain(cornerPosId));
                Assert.That(pIds, Does.Not.Contain(outsidePosId));
            });
        }

        using var globalResp = await ownerClient.GetAsync("/api/orchardmap?minLongitude=-180&minLatitude=-90&maxLongitude=180&maxLatitude=90");
        Assert.That(globalResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using (var globalDoc = JsonDocument.Parse(await globalResp.Content.ReadAsStringAsync()))
        {
            var root = globalDoc.RootElement;
            Assert.That(root.GetProperty("zones").GetArrayLength(), Is.EqualTo(2));
            Assert.That(root.GetProperty("rows").GetArrayLength(), Is.EqualTo(2));
            Assert.That(root.GetProperty("positions").GetArrayLength(), Is.EqualTo(2));
            Assert.That(root.GetProperty("truncatedLayers").GetArrayLength(), Is.Zero);
        }
    }

    [Test]
    public async Task OrchardMap_GetMap_OpenApiContract_OperationIdSchemasAndProblemJson()
    {
        using var openApiDoc = await FetchOpenApiDocumentAsync();
        var root = openApiDoc.RootElement;
        var mapOp = root.GetProperty("paths").GetProperty("/api/orchardmap").GetProperty("get");

        Assert.That(mapOp.GetProperty("operationId").GetString(), Is.EqualTo("OrchardMap_GetMap"));
        var responses = mapOp.GetProperty("responses");
        AssertOpenApiJsonResponse(responses, "200", nameof(OrchardMapDto));
        foreach (var status in _openApiProblemStatuses404)
        {
            AssertOpenApiProblemJsonResponse(responses, status);
        }

        AssertOpenApiSchemaHasProperties(root, nameof(OrchardMapDto), _orchardMapExpectedProps);
    }

    // =========================================================================
    // GROUP 3: Plant Registration (IT-PLG-001 .. IT-PLG-020)
    // =========================================================================

    [Test]
    public async Task RegisterPlants_SelectedPositions_OmittedAndExplicitActive_NoLocationHeaderExactSortingAuditAndOpenApi()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded1 = await SeedEmptyHierarchyForPlantAsync(owner.UserId);
        var pos2 = await SeedEmptyPositionOnSameRowAsync(seeded1.PositionId, 2);

        Guid row2Pos1, row2Pos2;
        Guid orchardId = seeded1.OrchardId;
        Guid varietyId = seeded1.VarietyId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var posEntity = await db.PlantPositions.Include(p => p.PlantingRow!).SingleAsync(p => p.Id == seeded1.PositionId);
            var row2 = PlantingRow.Create(posEntity.PlantingRow!.ZoneId, "Row 2", CreateLineString(106.12, 10.14, 106.28, 10.24));
            db.PlantingRows.Add(row2);
#if !NAME_KEY_DROP
            db.Entry(row2).Property<string>("RowCode").CurrentValue = "ROW-02";
#endif
            var pA = PlantPosition.Create(row2.Id, 1, CreatePoint(106.14, 10.16));
            var pB = PlantPosition.Create(row2.Id, 2, CreatePoint(106.16, 10.17));
            await db.PlantPositions.AddRangeAsync(pA, pB);
            await db.SaveChangesAsync();
            row2Pos1 = pA.Id;
            row2Pos2 = pB.Id;
        }

        using var ownerClient = CreateBearerClient(owner.Token);
        var today = PlantSpatialSeeder.VietnamToday();
        var todayStr = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        // 1. Omitted initialStatus on single position
        using var singleResp = await ownerClient.PostAsJsonAsync($"/api/orchards/{orchardId}/plants/registrations", new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[seeded1.PositionId],
            varietyId,
            plantingDate = todayStr
        });
        Assert.That(singleResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        Assert.That(singleResp.Headers.Location, Is.Null);
        var singleDto = await singleResp.Content.ReadFromJsonAsync<RegisterPlantsResponseDto>(_jsonOptions);
        Assert.That(singleDto!.RegisteredCount, Is.EqualTo(1));
        Assert.That(singleDto.SkippedOccupiedCount, Is.Zero);

        // 2. Multi-row explicit Active + statusEffectiveDate == plantingDate + padded notes
        Guid[] multiInputIds = [row2Pos2, pos2, row2Pos1];
        using var multiResp = await ownerClient.PostAsJsonAsync($"/api/orchards/{orchardId}/plants/registrations", new
        {
            mode = "SelectedPositions",
            positionIds = multiInputIds,
            varietyId,
            plantingDate = todayStr,
            initialStatus = "Active",
            statusEffectiveDate = todayStr,
            notes = "  Multi-row note.  "
        });
        Assert.That(multiResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        Assert.That(multiResp.Headers.Location, Is.Null);
        var multiDto = await multiResp.Content.ReadFromJsonAsync<RegisterPlantsResponseDto>(_jsonOptions);
        var expectedSortedIds = multiInputIds.OrderBy(id => id).ToList();
        Assert.Multiple(() =>
        {
            Assert.That(multiDto!.RegisteredCount, Is.EqualTo(3));
            Assert.That(multiDto.SkippedOccupiedCount, Is.Zero);
            Assert.That(multiDto.RegisteredPositionIds, Is.EqualTo(expectedSortedIds));
            Assert.That(multiDto.RegisteredPlantIds, Has.Count.EqualTo(3));
        });

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            for (var i = 0; i < 3; i++)
            {
                var pId = multiDto!.RegisteredPlantIds[i];
                var posId = multiDto.RegisteredPositionIds[i];
                var dbPlant = await db.Plants.AsNoTracking().SingleAsync(p => p.Id == pId);
                var history = await db.ChangeHistories.AsNoTracking().SingleAsync(h => h.EntityId == pId);
                Assert.Multiple(() =>
                {
                    Assert.That(dbPlant.PlantPositionId, Is.EqualTo(posId));
                    Assert.That(dbPlant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
                    Assert.That(dbPlant.Notes, Is.EqualTo("Multi-row note."));
                    Assert.That(dbPlant.ReplacesPlantId, Is.Null);
                    Assert.That(history.Action, Is.EqualTo("Create"));
                    Assert.That(history.OldValues, Is.Null);
                    Assert.That(history.ActorType, Is.EqualTo(ActorType.User));
                    Assert.That(history.ClientIp, Is.Null);
                });

                using var newDoc = JsonDocument.Parse(history.NewValues!);
                var root = newDoc.RootElement;
                Assert.That(root.GetProperty("plantPositionId").GetGuid(), Is.EqualTo(posId));
                Assert.That(root.GetProperty("varietyId").GetGuid(), Is.EqualTo(varietyId));
                Assert.That(root.GetProperty("plantingDate").GetString(), Is.EqualTo(todayStr));
                Assert.That(root.GetProperty("lifecycleStatus").GetString(), Is.EqualTo("Active"));
                Assert.That(root.GetProperty("statusEffectiveDate").GetString(), Is.EqualTo(todayStr));
                Assert.That(root.GetProperty("statusReason").ValueKind, Is.EqualTo(JsonValueKind.Null));
                Assert.That(root.GetProperty("notes").GetString(), Is.EqualTo("Multi-row note."));
            }
        }

        // OpenAPI contract verification
        using var openApiDoc = await FetchOpenApiDocumentAsync();
        var regOp = openApiDoc.RootElement.GetProperty("paths")
            .GetProperty("/api/orchards/{orchardId}/plants/registrations")
            .GetProperty("post");
        Assert.That(regOp.GetProperty("operationId").GetString(), Is.EqualTo("Plants_RegisterPlants"));
        var responses = regOp.GetProperty("responses");
        AssertOpenApiJsonResponse(responses, "201", nameof(RegisterPlantsResponseDto));
        foreach (var status in _openApiProblemStatusesAll)
        {
            AssertOpenApiProblemJsonResponse(responses, status);
        }

        AssertOpenApiSchemaHasProperties(openApiDoc.RootElement, nameof(RegisterPlantsResponseDto), _registerPlantsExpectedProps);
    }

    [Test]
    public async Task RegisterPlants_NonActiveHistoricalStatuses_DeadRemovedEnded_PersistTrimmedAndAudits()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await SeedEmptyHierarchyForPlantAsync(owner.UserId, extraPositionsCount: 2);

        List<Guid> allPosIds;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var rowId = await db.PlantPositions.Where(p => p.Id == seeded.PositionId).Select(p => p.PlantingRowId).SingleAsync();
            allPosIds = await db.PlantPositions.Where(p => p.PlantingRowId == rowId).OrderBy(p => p.PositionCode).Select(p => p.Id).ToListAsync();
        }

        var today = PlantSpatialSeeder.VietnamToday();
        var plantingDate = today.AddDays(-20);
        (Guid PosId, PlantLifecycleStatus Status, DateOnly EffectiveDate, string Reason, string Notes)[] scenarios =
        [
            (PosId: allPosIds[0], Status: PlantLifecycleStatus.Dead, EffectiveDate: plantingDate, Reason: "  Nursery frost damage  ", Notes: "  Note dead  "),
            (PosId: allPosIds[1], Status: PlantLifecycleStatus.Removed, EffectiveDate: today.AddDays(-5), Reason: "  Row thinned  ", Notes: "  Note removed  "),
            (PosId: allPosIds[2], Status: PlantLifecycleStatus.Ended, EffectiveDate: today.AddDays(-1), Reason: "  Cycle finished  ", Notes: "  Note ended  ")
        ];

        using var ownerClient = CreateBearerClient(owner.Token);
        foreach (var item in scenarios)
        {
            using var resp = await ownerClient.PostAsJsonAsync($"/api/orchards/{seeded.OrchardId}/plants/registrations", new
            {
                mode = "SelectedPositions",
                positionIds = (Guid[])[item.PosId],
                varietyId = seeded.VarietyId,
                plantingDate = plantingDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                initialStatus = item.Status.ToString(),
                statusEffectiveDate = item.EffectiveDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                statusReason = item.Reason,
                notes = item.Notes
            });
            Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
            var dto = await resp.Content.ReadFromJsonAsync<RegisterPlantsResponseDto>(_jsonOptions);
            var plantId = dto!.RegisteredPlantIds.Single();

            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbPlant = await db.Plants.AsNoTracking().SingleAsync(p => p.Id == plantId);
            var audit = await db.ChangeHistories.AsNoTracking().SingleAsync(h => h.EntityId == plantId);
            Assert.Multiple(() =>
            {
                Assert.That(dbPlant.LifecycleStatus, Is.EqualTo(item.Status));
                Assert.That(dbPlant.IsTerminal, Is.True);
                Assert.That(dbPlant.StatusEffectiveDate, Is.EqualTo(item.EffectiveDate));
                Assert.That(dbPlant.StatusReason, Is.EqualTo(item.Reason.Trim()));
                Assert.That(dbPlant.Notes, Is.EqualTo(item.Notes.Trim()));
                Assert.That(audit.Action, Is.EqualTo("Create"));
                Assert.That(audit.Reason, Is.EqualTo(item.Reason.Trim()));
            });
        }
    }

    [Test]
    public async Task RegisterPlants_AllEmptyInRow_Registers2EmptyAndLeavesActivePlantUntouched()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var empty1 = await SeedEmptyPositionOnSameRowAsync(seeded.PositionId, 2);
        var empty2 = await SeedEmptyPositionOnSameRowAsync(seeded.PositionId, 3);
        var (_, zoneId, rowId, _, _) = await GetHierarchyForPositionAsync(seeded.PositionId);

        byte[] activeRowVersionBefore;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            activeRowVersionBefore = await db.Plants.AsNoTracking().Where(p => p.Id == seeded.PlantId).Select(p => p.RowVersion).SingleAsync();
        }

        using var ownerClient = CreateBearerClient(owner.Token);
        using var resp = await ownerClient.PostAsJsonAsync($"/api/orchards/{seeded.OrchardId}/plants/registrations", new
        {
            mode = "AllEmptyInRow",
            zoneId,
            rowId,
            varietyId = seeded.VarietyId,
            plantingDate = PlantSpatialSeeder.VietnamToday().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        });
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var dto = await resp.Content.ReadFromJsonAsync<RegisterPlantsResponseDto>(_jsonOptions);
        Guid[] emptyIds = [empty1, empty2];
        var expectedSorted = emptyIds.OrderBy(id => id).ToList();

        Assert.Multiple(() =>
        {
            Assert.That(dto!.RegisteredCount, Is.EqualTo(2));
            Assert.That(dto.RegisteredPositionIds, Is.EqualTo(expectedSorted));
            Assert.That(dto.SkippedOccupiedCount, Is.Zero);
            Assert.That(dto.SkippedOccupiedPositionIds, Is.Empty);
        });

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var activeAfter = await db.Plants.AsNoTracking().SingleAsync(p => p.Id == seeded.PlantId);
            Assert.That(activeAfter.RowVersion, Is.EqualTo(activeRowVersionBefore));
            Assert.That(activeAfter.PlantPositionId, Is.EqualTo(seeded.PositionId));

            var createdPlants = await db.Plants.AsNoTracking().Where(p => dto!.RegisteredPlantIds.Contains(p.Id)).ToListAsync();
            var createdAudits = await db.ChangeHistories.AsNoTracking().Where(h => dto!.RegisteredPlantIds.Contains(h.EntityId)).ToListAsync();
            Assert.That(createdPlants, Has.Count.EqualTo(2));
            Assert.That(createdAudits, Has.Count.EqualTo(2));
        }
    }

    [Test]
    public async Task RegisterPlants_MixedOccupancyTwoStep_409TokenWith0Writes_Then201Confirmed()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var emptyPos = await SeedEmptyPositionOnSameRowAsync(seeded.PositionId, 2);
        var todayStr = PlantSpatialSeeder.VietnamToday().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        using var ownerClient = CreateBearerClient(owner.Token);

        int plantsBefore;
        int auditsBefore;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            plantsBefore = await db.Plants.AsNoTracking().CountAsync();
            auditsBefore = await db.ChangeHistories.AsNoTracking().CountAsync();
        }

        using var step1 = await ownerClient.PostAsJsonAsync($"/api/orchards/{seeded.OrchardId}/plants/registrations", new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[seeded.PositionId, emptyPos],
            varietyId = seeded.VarietyId,
            plantingDate = todayStr,
            confirmRemaining = false
        });
        using var doc1 = await AssertProblemDetailsAsync(step1, HttpStatusCode.Conflict, "Plant.OccupiedPositionsConfirmationRequired");
        var root1 = doc1.RootElement;
        var token = root1.GetProperty("confirmationSnapshotToken").GetString()!;
        Assert.Multiple(() =>
        {
            Assert.That(root1.GetProperty("occupiedCount").GetInt32(), Is.EqualTo(1));
            Assert.That(root1.GetProperty("remainingEmptyCount").GetInt32(), Is.EqualTo(1));
            Guid[] expectedOccupied = [seeded.PositionId];
            Assert.That(root1.GetProperty("occupiedPositionIds").EnumerateArray().Select(e => e.GetGuid()).ToList(), Is.EqualTo(expectedOccupied));
            Assert.That(token, Has.Length.EqualTo(43));
        });

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.That(await db.Plants.AsNoTracking().CountAsync(), Is.EqualTo(plantsBefore));
            Assert.That(await db.ChangeHistories.AsNoTracking().CountAsync(), Is.EqualTo(auditsBefore));
        }

        using var step2 = await ownerClient.PostAsJsonAsync($"/api/orchards/{seeded.OrchardId}/plants/registrations", new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[seeded.PositionId, emptyPos],
            varietyId = seeded.VarietyId,
            plantingDate = todayStr,
            confirmRemaining = true,
            confirmationSnapshotToken = token
        });
        Assert.That(step2.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var dto2 = await step2.Content.ReadFromJsonAsync<RegisterPlantsResponseDto>(_jsonOptions);
        Assert.Multiple(() =>
        {
            Assert.That(dto2!.RegisteredCount, Is.EqualTo(1));
            Assert.That(dto2.SkippedOccupiedCount, Is.EqualTo(1));
            Guid[] expectedRegistered = [emptyPos];
            Guid[] expectedSkipped = [seeded.PositionId];
            Assert.That(dto2.RegisteredPositionIds, Is.EqualTo(expectedRegistered));
            Assert.That(dto2.SkippedOccupiedPositionIds, Is.EqualTo(expectedSkipped));
        });
    }

    [Test]
    public async Task RegisterPlants_AuthGuards_Anonymous401_CoopRepAndTemporaryWorker403Forbidden()
    {
        var coop = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var worker = await _client.CreateAndLoginUserAsync(_factory, "TemporaryWorker");
        var url = $"/api/orchards/{Guid.NewGuid()}/plants/registrations";
        var payload = new { mode = "SelectedPositions", positionIds = (Guid[])[Guid.NewGuid()], varietyId = Guid.NewGuid(), plantingDate = PlantSpatialSeeder.VietnamToday() };

        using var anonResp = await _client.PostAsJsonAsync(url, payload);
        await AssertProblemDetailsCodeAsync(anonResp, HttpStatusCode.Unauthorized, "Auth.Unauthorized");

        string[] roleTokens = [coop.Token, worker.Token];
        foreach (var token in roleTokens)
        {
            using var nonOwnerClient = CreateBearerClient(token);
            using var resp = await nonOwnerClient.PostAsJsonAsync(url, payload);
            await AssertProblemDetailsCodeAsync(resp, HttpStatusCode.Forbidden, "Auth.Forbidden");
        }
    }

    [Test]
    public async Task RegisterPlants_CrossOwnerAndMissingHierarchy_Return404WithoutHydratingRow()
    {
        var ownerA = await _client.CreateAndLoginUserAsync(_factory);
        var ownerB = await _client.CreateAndLoginUserAsync(_factory);
        var seededA = await SeedEmptyHierarchyForPlantAsync(ownerA.UserId);
        var seededB = await SeedEmptyHierarchyForPlantAsync(ownerB.UserId);
        var (_, zoneA, rowA, _, _) = await GetHierarchyForPositionAsync(seededA.PositionId);
        var (_, _, rowB, _, _) = await GetHierarchyForPositionAsync(seededB.PositionId);
        var todayStr = PlantSpatialSeeder.VietnamToday().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        using var clientA = CreateBearerClient(ownerA.Token);
        using var clientB = CreateBearerClient(ownerB.Token);

        // Owner B targeting Owner A orchard
        using var foreignOrchardResp = await clientB.PostAsJsonAsync($"/api/orchards/{seededA.OrchardId}/plants/registrations", new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[seededB.PositionId],
            varietyId = seededB.VarietyId,
            plantingDate = todayStr
        });
        await AssertProblemDetailsCodeAsync(foreignOrchardResp, HttpStatusCode.NotFound, MemberOrchardErrors.NotFoundCode);

        // Missing orchard
        using var missingOrchardResp = await clientA.PostAsJsonAsync($"/api/orchards/{Guid.NewGuid()}/plants/registrations", new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[seededA.PositionId],
            varietyId = seededA.VarietyId,
            plantingDate = todayStr
        });
        await AssertProblemDetailsCodeAsync(missingOrchardResp, HttpStatusCode.NotFound, MemberOrchardErrors.NotFoundCode);

        // Foreign & missing PositionIds in SelectedPositions
        Guid[] badPositionIds = [seededB.PositionId, Guid.NewGuid()];
        foreach (var badPos in badPositionIds)
        {
            using var badPosResp = await clientA.PostAsJsonAsync($"/api/orchards/{seededA.OrchardId}/plants/registrations", new
            {
                mode = "SelectedPositions",
                positionIds = (Guid[])[badPos],
                varietyId = seededA.VarietyId,
                plantingDate = todayStr
            });
            await AssertProblemDetailsCodeAsync(badPosResp, HttpStatusCode.NotFound, PlantPositionErrors.NotFoundCode);
        }

        // Missing ZoneId or foreign RowId in AllEmptyInRow -> always PlantingRow.NotFound
        using var missingZoneResp = await clientA.PostAsJsonAsync($"/api/orchards/{seededA.OrchardId}/plants/registrations", new
        {
            mode = "AllEmptyInRow",
            zoneId = Guid.NewGuid(),
            rowId = rowA,
            varietyId = seededA.VarietyId,
            plantingDate = todayStr
        });
        await AssertProblemDetailsCodeAsync(missingZoneResp, HttpStatusCode.NotFound, PlantingRowErrors.NotFoundCode);

        using var foreignRowResp = await clientA.PostAsJsonAsync($"/api/orchards/{seededA.OrchardId}/plants/registrations", new
        {
            mode = "AllEmptyInRow",
            zoneId = zoneA,
            rowId = rowB,
            varietyId = seededA.VarietyId,
            plantingDate = todayStr
        });
        await AssertProblemDetailsCodeAsync(foreignRowResp, HttpStatusCode.NotFound, PlantingRowErrors.NotFoundCode);

        // Missing Variety
        using var missingVarietyResp = await clientA.PostAsJsonAsync($"/api/orchards/{seededA.OrchardId}/plants/registrations", new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[seededA.PositionId],
            varietyId = Guid.NewGuid(),
            plantingDate = todayStr
        });
        await AssertProblemDetailsCodeAsync(missingVarietyResp, HttpStatusCode.NotFound, VarietyErrors.NotFoundCode);
    }

    [Test]
    public async Task RegisterPlants_InactiveOrchardAndInactiveVariety_Return409WithZeroWrites()
    {
        var owner1 = await _client.CreateAndLoginUserAsync(_factory);
        var inactiveOrchardPlant = await PlantSpatialSeeder.SeedPositionWithoutPlantAsync(_factory.Services, owner1.UserId);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbOrchard = await db.MemberOrchards.SingleAsync(o => o.Id == inactiveOrchardPlant.OrchardId);
            dbOrchard.Deactivate("Inactive test orchard.");
            await db.SaveChangesAsync();
        }

        var todayStr = PlantSpatialSeeder.VietnamToday().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        using var client1 = CreateBearerClient(owner1.Token);
        using var respOrchard = await client1.PostAsJsonAsync($"/api/orchards/{inactiveOrchardPlant.OrchardId}/plants/registrations", new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[inactiveOrchardPlant.PositionId],
            varietyId = inactiveOrchardPlant.VarietyId,
            plantingDate = todayStr
        });
        await AssertProblemDetailsCodeAsync(respOrchard, HttpStatusCode.Conflict, MemberOrchardErrors.OrchardInactive.Code);

        var owner2 = await _client.CreateAndLoginUserAsync(_factory);
        var activeOrchard = await SeedEmptyHierarchyForPlantAsync(owner2.UserId);
        var retiredVarietyId = await PlantSpatialSeeder.SeedVarietyAsync(_factory.Services, retired: true);

        using var client2 = CreateBearerClient(owner2.Token);
        using var respVariety = await client2.PostAsJsonAsync($"/api/orchards/{activeOrchard.OrchardId}/plants/registrations", new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[activeOrchard.PositionId],
            varietyId = retiredVarietyId,
            plantingDate = todayStr
        });
        await AssertProblemDetailsCodeAsync(respVariety, HttpStatusCode.Conflict, "Variety.Inactive");

        using var verifyScope = _factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await verifyDb.Plants.AsNoTracking().AnyAsync(p => p.PlantPositionId == inactiveOrchardPlant.PositionId || p.PlantPositionId == activeOrchard.PositionId), Is.False);
    }

    [Test]
    public async Task RegisterPlants_SelectedPositions_HistoricalConflictAndAllOccupied_Return409WithZeroWrites()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seededActive = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var emptyPos = await SeedEmptyPositionOnSameRowAsync(seededActive.PositionId, 2);
        var historicalPos = await SeedEmptyPositionOnSameRowAsync(seededActive.PositionId, 3);
        var today = PlantSpatialSeeder.VietnamToday();
        var todayStr = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var ended = Plant.CreateHistorical(historicalPos, seededActive.VarietyId, today.AddDays(-10), PlantLifecycleStatus.Ended, today.AddDays(-2), today, "Ended tree.").Value;
            db.Plants.Add(ended);
            await db.SaveChangesAsync();
        }

        using var ownerClient = CreateBearerClient(owner.Token);

        // Policy 2A historical conflict
        using var histResp = await ownerClient.PostAsJsonAsync($"/api/orchards/{seededActive.OrchardId}/plants/registrations", new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[emptyPos, historicalPos],
            varietyId = seededActive.VarietyId,
            plantingDate = todayStr
        });
        using var histDoc = await AssertProblemDetailsAsync(histResp, HttpStatusCode.Conflict, "Plant.PositionRequiresReplacement");
        var reqReplaceIds = histDoc.RootElement.GetProperty("requiresReplacementPositionIds").EnumerateArray().Select(x => x.GetGuid()).ToList();
        Guid[] expectedReplaceIds = [historicalPos];
        Assert.That(reqReplaceIds, Is.EqualTo(expectedReplaceIds));

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.That(await db.Plants.AsNoTracking().AnyAsync(p => p.PlantPositionId == emptyPos), Is.False);
        }

        // All positions occupied (confirmRemaining false and true)
        foreach (var confirm in _falseTrueValues)
        {
            using var occResp = await ownerClient.PostAsJsonAsync($"/api/orchards/{seededActive.OrchardId}/plants/registrations", new
            {
                mode = "SelectedPositions",
                positionIds = (Guid[])[seededActive.PositionId],
                varietyId = seededActive.VarietyId,
                plantingDate = todayStr,
                confirmRemaining = confirm,
                confirmationSnapshotToken = confirm ? new string('A', 43) : null
            });
            using var occDoc = await AssertProblemDetailsAsync(occResp, HttpStatusCode.Conflict, "Plant.AllPositionsOccupied");
            Assert.That(occDoc.RootElement.GetProperty("occupiedCount").GetInt32(), Is.EqualTo(1));
            Guid[] expectedOccupiedIds = [seededActive.PositionId];
            Assert.That(occDoc.RootElement.GetProperty("occupiedPositionIds").EnumerateArray().Select(e => e.GetGuid()).ToList(), Is.EqualTo(expectedOccupiedIds));
        }
    }

    [Test]
    public async Task RegisterPlants_StaleConfirmationSnapshotToken_FabricatedMutationAndPayloadDrift_Return409SnapshotMismatch()
    {
        var todayStr = PlantSpatialSeeder.VietnamToday().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        // Variant 1: Fabricated 43-char token
        var owner1 = await _client.CreateAndLoginUserAsync(_factory);
        var s1 = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner1.UserId);
        var e1 = await SeedEmptyPositionOnSameRowAsync(s1.PositionId, 2);
        using var c1 = CreateBearerClient(owner1.Token);
        using var v1Resp = await c1.PostAsJsonAsync($"/api/orchards/{s1.OrchardId}/plants/registrations", new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[s1.PositionId, e1],
            varietyId = s1.VarietyId,
            plantingDate = todayStr,
            confirmRemaining = true,
            confirmationSnapshotToken = "stale_snapshot_token_valid_43_chars_abcdef1"
        });
        using var v1Doc = await AssertProblemDetailsAsync(v1Resp, HttpStatusCode.Conflict, "Plant.StaleConfirmationSnapshot");
        Assert.That(v1Doc.RootElement.GetProperty("staleSnapshotReason").GetString(), Is.EqualTo("SnapshotMismatch"));

        // Variant 2: Intervening DB mutation between step 1 and step 2
        var owner2 = await _client.CreateAndLoginUserAsync(_factory);
        var s2 = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner2.UserId);
        var e2a = await SeedEmptyPositionOnSameRowAsync(s2.PositionId, 2);
        var e2b = await SeedEmptyPositionOnSameRowAsync(s2.PositionId, 3);
        using var c2 = CreateBearerClient(owner2.Token);

        using var s2Step1 = await c2.PostAsJsonAsync($"/api/orchards/{s2.OrchardId}/plants/registrations", new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[s2.PositionId, e2a, e2b],
            varietyId = s2.VarietyId,
            plantingDate = todayStr,
            confirmRemaining = false
        });
        using var s2Doc1 = await AssertProblemDetailsAsync(s2Step1, HttpStatusCode.Conflict, "Plant.OccupiedPositionsConfirmationRequired");
        var tok2 = s2Doc1.RootElement.GetProperty("confirmationSnapshotToken").GetString()!;

        using var intervening = await c2.PostAsJsonAsync($"/api/orchards/{s2.OrchardId}/plants/registrations", new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[e2a],
            varietyId = s2.VarietyId,
            plantingDate = todayStr
        });
        Assert.That(intervening.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        using var v2Resp = await c2.PostAsJsonAsync($"/api/orchards/{s2.OrchardId}/plants/registrations", new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[s2.PositionId, e2a, e2b],
            varietyId = s2.VarietyId,
            plantingDate = todayStr,
            confirmRemaining = true,
            confirmationSnapshotToken = tok2
        });
        using var v2Doc = await AssertProblemDetailsAsync(v2Resp, HttpStatusCode.Conflict, "Plant.StaleConfirmationSnapshot");
        Assert.That(v2Doc.RootElement.GetProperty("staleSnapshotReason").GetString(), Is.EqualTo("SnapshotMismatch"));

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.That(await db.Plants.AsNoTracking().AnyAsync(p => p.PlantPositionId == e2b), Is.False);
        }

        // Variant 3: Payload-change-only (notes changed)
        var owner3 = await _client.CreateAndLoginUserAsync(_factory);
        var s3 = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner3.UserId);
        var e3 = await SeedEmptyPositionOnSameRowAsync(s3.PositionId, 2);
        using var c3 = CreateBearerClient(owner3.Token);

        using var s3Step1 = await c3.PostAsJsonAsync($"/api/orchards/{s3.OrchardId}/plants/registrations", new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[s3.PositionId, e3],
            varietyId = s3.VarietyId,
            plantingDate = todayStr,
            notes = "Initial notes",
            confirmRemaining = false
        });
        using var s3Doc1 = await AssertProblemDetailsAsync(s3Step1, HttpStatusCode.Conflict, "Plant.OccupiedPositionsConfirmationRequired");
        var tok3 = s3Doc1.RootElement.GetProperty("confirmationSnapshotToken").GetString()!;

        using var v3Resp = await c3.PostAsJsonAsync($"/api/orchards/{s3.OrchardId}/plants/registrations", new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[s3.PositionId, e3],
            varietyId = s3.VarietyId,
            plantingDate = todayStr,
            notes = "Altered notes",
            confirmRemaining = true,
            confirmationSnapshotToken = tok3
        });
        using var v3Doc = await AssertProblemDetailsAsync(v3Resp, HttpStatusCode.Conflict, "Plant.StaleConfirmationSnapshot");
        Assert.That(v3Doc.RootElement.GetProperty("staleSnapshotReason").GetString(), Is.EqualTo("SnapshotMismatch"));

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.That(await db.Plants.AsNoTracking().AnyAsync(p => p.PlantPositionId == e1 || p.PlantPositionId == e3), Is.False);
        }
    }

    [Test]
    public async Task RegisterPlants_SerializationOmittedModeBadEnumEmptyGuidNonGuidAnd415_FailBeforeHandler()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await SeedEmptyHierarchyForPlantAsync(owner.UserId);
        var url = $"/api/orchards/{seeded.OrchardId}/plants/registrations";
        var todayStr = PlantSpatialSeeder.VietnamToday().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        using var malformed = await SendRawJsonAsync(_client, HttpMethod.Post, url, "{bad", "application/json", owner.Token);
        await AssertValidationProblemAsync(malformed, (null, "Common.InvalidJsonFormat"));

        using var emptyBody = await SendRawJsonAsync(_client, HttpMethod.Post, url, "", "application/json", owner.Token);
        await AssertValidationProblemAsync(emptyBody, (null, "Common.InvalidInput"));

        using var nullBody = await SendRawJsonAsync(_client, HttpMethod.Post, url, "null", "application/json", owner.Token);
        await AssertValidationProblemAsync(nullBody, (null, "Common.InvalidInput"));

        var omittedModeJson = $$$"""{"positionIds":["{{{seeded.PositionId}}}"],"varietyId":"{{{seeded.VarietyId}}}","plantingDate":"{{{todayStr}}}"}""";
        using var omittedMode = await SendRawJsonAsync(_client, HttpMethod.Post, url, omittedModeJson, "application/json", owner.Token);
        await AssertValidationProblemAsync(omittedMode, ("mode", "Plant.Mode.Required"));

        var badEnumJson = $$$"""{"mode":"BadEnum","positionIds":["{{{seeded.PositionId}}}"],"varietyId":"{{{seeded.VarietyId}}}","plantingDate":"{{{todayStr}}}"}""";
        using var badEnum = await SendRawJsonAsync(_client, HttpMethod.Post, url, badEnumJson, "application/json", owner.Token);
        await AssertValidationProblemAsync(badEnum, ("mode", "Common.InvalidInputType"));

        var wrongPosTypeJson = $$$"""{"mode":"SelectedPositions","positionIds":"not-array","varietyId":"{{{seeded.VarietyId}}}","plantingDate":"{{{todayStr}}}"}""";
        using var wrongPosType = await SendRawJsonAsync(_client, HttpMethod.Post, url, wrongPosTypeJson, "application/json", owner.Token);
        await AssertValidationProblemAsync(wrongPosType, ("positionIds", "Common.InvalidInputType"));

        var wrongBoolJson = $$$"""{"mode":"SelectedPositions","positionIds":["{{{seeded.PositionId}}}"],"varietyId":"{{{seeded.VarietyId}}}","plantingDate":"{{{todayStr}}}","confirmRemaining":"yes"}""";
        using var wrongBool = await SendRawJsonAsync(_client, HttpMethod.Post, url, wrongBoolJson, "application/json", owner.Token);
        await AssertValidationProblemAsync(wrongBool, ("confirmRemaining", "Common.InvalidInputType"));

        using var ownerClient = CreateBearerClient(owner.Token);
        using var emptyGuidRoute = await ownerClient.PostAsJsonAsync($"/api/orchards/{Guid.Empty}/plants/registrations", new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[seeded.PositionId],
            varietyId = seeded.VarietyId,
            plantingDate = todayStr
        });
        await AssertValidationProblemAsync(emptyGuidRoute, ("orchardId", "Plant.OrchardId.Required"));

        using var nonGuidRoute = await ownerClient.PostAsJsonAsync("/api/orchards/not-a-guid/plants/registrations", new { mode = "SelectedPositions" });
        await AssertProblemDetailsCodeAsync(nonGuidRoute, HttpStatusCode.NotFound, "Common.EndpointNotFound");

        using var textPlain = await SendRawJsonAsync(_client, HttpMethod.Post, url, "{}", "text/plain", owner.Token);
        await AssertProblemDetailsCodeAsync(textPlain, HttpStatusCode.UnsupportedMediaType, "Common.UnsupportedMediaType");
    }

    [Test]
    public async Task RegisterPlants_SelectedPositions_ValidationErrors_EmptyNullDuplicateEmptyGuidAndZoneRowNotAllowed()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await SeedEmptyHierarchyForPlantAsync(owner.UserId);
        var url = $"/api/orchards/{seeded.OrchardId}/plants/registrations";
        var todayStr = PlantSpatialSeeder.VietnamToday().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        using var ownerClient = CreateBearerClient(owner.Token);

        using var emptyArr = await ownerClient.PostAsJsonAsync(url, new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[],
            varietyId = seeded.VarietyId,
            plantingDate = todayStr
        });
        await AssertValidationProblemAsync(emptyArr, ("positionIds", "Plant.PositionIds.Empty"));

        using var nullArr = await ownerClient.PostAsJsonAsync(url, new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[]?)null,
            varietyId = seeded.VarietyId,
            plantingDate = todayStr
        });
        await AssertValidationProblemAsync(nullArr,
            ("positionIds", "Plant.PositionIds.Required"),
            ("positionIds", "Plant.PositionIds.Empty"));

        var dupGuid = seeded.PositionId;
        using var dupArr = await ownerClient.PostAsJsonAsync(url, new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[dupGuid, dupGuid],
            varietyId = seeded.VarietyId,
            plantingDate = todayStr
        });
        await AssertValidationProblemAsync(dupArr, ("positionIds", "Plant.PositionIds.Duplicate"));

        using var emptyElemArr = await ownerClient.PostAsJsonAsync(url, new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[Guid.Empty],
            varietyId = seeded.VarietyId,
            plantingDate = todayStr
        });
        await AssertValidationProblemAsync(emptyElemArr, ("positionIds", "Plant.PositionIds.InvalidElement"));

        using var zoneRowDisallowed = await ownerClient.PostAsJsonAsync(url, new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[seeded.PositionId],
            zoneId = Guid.NewGuid(),
            rowId = Guid.NewGuid(),
            varietyId = seeded.VarietyId,
            plantingDate = todayStr
        });
        await AssertValidationProblemAsync(zoneRowDisallowed,
            ("zoneId", "Plant.ZoneId.NotAllowed"),
            ("rowId", "Plant.RowId.NotAllowed"));
    }

    [Test]
    public async Task RegisterPlants_SelectedPositions_BatchBounds_1And500Succeed201_501FailsOutOfRange()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded1 = await SeedEmptyHierarchyForPlantAsync(owner.UserId);
        var owner500 = await _client.CreateAndLoginUserAsync(_factory);
        var seeded500 = await SeedEmptyHierarchyForPlantAsync(owner500.UserId, extraPositionsCount: 499);
        var todayStr = PlantSpatialSeeder.VietnamToday().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        using var ownerClient = CreateBearerClient(owner.Token);
        using var ownerClient500 = CreateBearerClient(owner500.Token);

        // Count = 1
        using var resp1 = await ownerClient.PostAsJsonAsync($"/api/orchards/{seeded1.OrchardId}/plants/registrations", new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[seeded1.PositionId],
            varietyId = seeded1.VarietyId,
            plantingDate = todayStr
        });
        Assert.That(resp1.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var dto1 = await resp1.Content.ReadFromJsonAsync<RegisterPlantsResponseDto>(_jsonOptions);
        Assert.That(dto1!.RegisteredCount, Is.EqualTo(1));
        Assert.That(dto1.SkippedOccupiedCount, Is.Zero);

        // Count = 500
        List<Guid> ids500;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var rowId = await db.PlantPositions.Where(p => p.Id == seeded500.PositionId).Select(p => p.PlantingRowId).SingleAsync();
            ids500 = await db.PlantPositions.Where(p => p.PlantingRowId == rowId).OrderBy(p => p.Id).Select(p => p.Id).ToListAsync();
        }

        Assert.That(ids500, Has.Count.EqualTo(500));
        var expectedSortedIds500 = ids500.OrderBy(id => id).ToList();
        using var resp500 = await ownerClient500.PostAsJsonAsync($"/api/orchards/{seeded500.OrchardId}/plants/registrations", new
        {
            mode = "SelectedPositions",
            positionIds = ids500,
            varietyId = seeded500.VarietyId,
            plantingDate = todayStr
        });
        Assert.That(resp500.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var dto500 = await resp500.Content.ReadFromJsonAsync<RegisterPlantsResponseDto>(_jsonOptions);
        Assert.Multiple(() =>
        {
            Assert.That(dto500!.RegisteredCount, Is.EqualTo(500));
            Assert.That(dto500.SkippedOccupiedCount, Is.Zero);
            Assert.That(dto500.RegisteredPositionIds, Is.EqualTo(expectedSortedIds500));
            Assert.That(dto500.RegisteredPlantIds, Has.Count.EqualTo(500));
        });

        // Count = 501
        using var resp501 = await ownerClient.PostAsJsonAsync($"/api/orchards/{seeded1.OrchardId}/plants/registrations", new
        {
            mode = "SelectedPositions",
            positionIds = Enumerable.Range(0, 501).Select(_ => Guid.NewGuid()).ToArray(),
            varietyId = seeded1.VarietyId,
            plantingDate = todayStr
        });
        await AssertValidationProblemAsync(resp501, ("positionIds", "Plant.PositionIds.OutOfRange"));
    }

    [Test]
    public async Task RegisterPlants_AllEmptyInRow_EmptyRow400_500Success201_501CountAnd501Drift400BatchSizeExceeded()
    {
        var todayStr = PlantSpatialSeeder.VietnamToday().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        // 1. 0 positions on row -> 400 Plant.RowHasNoPositions
        var (token0, orchard0, zone0, emptyZeroRow, _) = await SetupPositionHierarchyAsync();
        using var client0 = CreateBearerClient(token0);
        var variety0 = await PlantSpatialSeeder.SeedVarietyAsync(_factory.Services);
        using var zeroResp = await client0.PostAsJsonAsync($"/api/orchards/{orchard0.Id}/plants/registrations", new
        {
            mode = "AllEmptyInRow",
            zoneId = zone0.Id,
            rowId = emptyZeroRow.Id,
            varietyId = variety0,
            plantingDate = todayStr
        });
        await AssertProblemDetailsCodeAsync(zeroResp, HttpStatusCode.BadRequest, "Plant.RowHasNoPositions");

        // 2. 500 empty positions -> 201 Created
        var owner500 = await _client.CreateAndLoginUserAsync(_factory);
        var seeded500 = await SeedEmptyHierarchyForPlantAsync(owner500.UserId, extraPositionsCount: 499);
        var (_, zone500, row500, _, _) = await GetHierarchyForPositionAsync(seeded500.PositionId);
        using var client500 = CreateBearerClient(owner500.Token);
        using var success500 = await client500.PostAsJsonAsync($"/api/orchards/{seeded500.OrchardId}/plants/registrations", new
        {
            mode = "AllEmptyInRow",
            zoneId = zone500,
            rowId = row500,
            varietyId = seeded500.VarietyId,
            plantingDate = todayStr
        });
        Assert.That(success500.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var dto500 = await success500.Content.ReadFromJsonAsync<RegisterPlantsResponseDto>(_jsonOptions);
        Assert.That(dto500!.RegisteredCount, Is.EqualTo(500));

        // 3. 501 scalar count AND 500 scalar + 501 projection drift -> 400 Plant.BatchSizeExceeded
        var ownerDrift = await _client.CreateAndLoginUserAsync(_factory);
        var seededDrift = await SeedEmptyHierarchyForPlantAsync(ownerDrift.UserId);
        var (_, zoneD, rowD, _, _) = await GetHierarchyForPositionAsync(seededDrift.PositionId);

        foreach (var useDrift in _falseTrueValues)
        {
            using var driftFactory = _factory.WithWebHostBuilder(builder =>
            {
                builder.ConfigureServices(services =>
                {
                    services.RemoveAll<IPlantQueries>();
                    services.AddScoped<IPlantQueries>(sp =>
                    {
                        var inner = new PlantRepository(sp.GetRequiredService<ApplicationDbContext>());
                        return new OverflowOrDriftPlantQueries(
                            inner,
                            simulatedScalarCount: useDrift ? 500 : 501,
                            simulateProjectionOverflow: useDrift);
                    });
                });
            });

            using var driftClient = CreateBearerClient(ownerDrift.Token, driftFactory);
            using var overflowResp = await driftClient.PostAsJsonAsync($"/api/orchards/{seededDrift.OrchardId}/plants/registrations", new
            {
                mode = "AllEmptyInRow",
                zoneId = zoneD,
                rowId = rowD,
                varietyId = seededDrift.VarietyId,
                plantingDate = todayStr
            });
            await AssertProblemDetailsCodeAsync(overflowResp, HttpStatusCode.BadRequest, "Plant.BatchSizeExceeded");
        }
    }

    [Test]
    public async Task RegisterPlants_AllEmptyInRowExclusivityAndStrictNullConfirmationTokenValidation()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await SeedEmptyHierarchyForPlantAsync(owner.UserId);
        var (_, zoneId, rowId, _, _) = await GetHierarchyForPositionAsync(seeded.PositionId);
        var url = $"/api/orchards/{seeded.OrchardId}/plants/registrations";
        var todayStr = PlantSpatialSeeder.VietnamToday().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        using var ownerClient = CreateBearerClient(owner.Token);

        using var missingZoneRow = await ownerClient.PostAsJsonAsync(url, new
        {
            mode = "AllEmptyInRow",
            varietyId = seeded.VarietyId,
            plantingDate = todayStr
        });
        await AssertValidationProblemAsync(missingZoneRow,
            ("zoneId", "Plant.ZoneId.Required"),
            ("rowId", "Plant.RowId.Required"));

        using var disallowedPosConfirm = await ownerClient.PostAsJsonAsync(url, new
        {
            mode = "AllEmptyInRow",
            zoneId,
            rowId,
            positionIds = (Guid[])[seeded.PositionId],
            confirmRemaining = true,
            varietyId = seeded.VarietyId,
            plantingDate = todayStr
        });
        await AssertValidationProblemAsync(disallowedPosConfirm,
            ("positionIds", "Plant.PositionIds.NotAllowed"),
            ("confirmRemaining", "Plant.Confirmation.NotAllowedForEmptyMode"));

        foreach (var tok in _forbiddenTokenVariants)
        {
            using var tokAllEmpty = await ownerClient.PostAsJsonAsync(url, new
            {
                mode = "AllEmptyInRow",
                zoneId,
                rowId,
                confirmationSnapshotToken = tok,
                varietyId = seeded.VarietyId,
                plantingDate = todayStr
            });
            await AssertValidationProblemAsync(tokAllEmpty, ("confirmationSnapshotToken", "Plant.ConfirmationSnapshotToken.NotAllowed"));

            using var tokUnconfirmed = await ownerClient.PostAsJsonAsync(url, new
            {
                mode = "SelectedPositions",
                positionIds = (Guid[])[seeded.PositionId],
                confirmRemaining = false,
                confirmationSnapshotToken = tok,
                varietyId = seeded.VarietyId,
                plantingDate = todayStr
            });
            await AssertValidationProblemAsync(tokUnconfirmed, ("confirmationSnapshotToken", "Plant.ConfirmationSnapshotToken.NotAllowed"));
        }

        // SelectedPositions + confirmRemaining=true
        using var nullTok = await ownerClient.PostAsJsonAsync(url, new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[seeded.PositionId],
            confirmRemaining = true,
            confirmationSnapshotToken = (string?)null,
            varietyId = seeded.VarietyId,
            plantingDate = todayStr
        });
        using (var nullDoc = await AssertProblemDetailsAsync(nullTok, HttpStatusCode.BadRequest, "Common.ValidationFailed"))
        {
            var codes = ReadValidationCodes(nullDoc);
            Assert.That(codes, Is.EqualTo(_tokenRequiredCodeOnly));
        }

        using var wsTok = await ownerClient.PostAsJsonAsync(url, new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[seeded.PositionId],
            confirmRemaining = true,
            confirmationSnapshotToken = "   ",
            varietyId = seeded.VarietyId,
            plantingDate = todayStr
        });
        await AssertValidationProblemAsync(wsTok,
            ("confirmationSnapshotToken", "Plant.ConfirmationSnapshotToken.Required"),
            ("confirmationSnapshotToken", "Plant.ConfirmationSnapshotToken.Invalid"));

        using var badTok = await ownerClient.PostAsJsonAsync(url, new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[seeded.PositionId],
            confirmRemaining = true,
            confirmationSnapshotToken = "bad",
            varietyId = seeded.VarietyId,
            plantingDate = todayStr
        });
        await AssertValidationProblemAsync(badTok, ("confirmationSnapshotToken", "Plant.ConfirmationSnapshotToken.Invalid"));
    }

    [Test]
    public async Task RegisterPlants_DateAndReasonValidationErrors_ReturnExactFieldCodes()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await SeedEmptyHierarchyForPlantAsync(owner.UserId);
        var url = $"/api/orchards/{seeded.OrchardId}/plants/registrations";
        var today = PlantSpatialSeeder.VietnamToday();
        var todayStr = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var pastStr = today.AddDays(-10).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var earlierStr = today.AddDays(-11).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var futureStr = today.AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        using var ownerClient = CreateBearerClient(owner.Token);

        using var missingDate = await ownerClient.PostAsJsonAsync(url, new { mode = "SelectedPositions", positionIds = (Guid[])[seeded.PositionId], varietyId = seeded.VarietyId });
        await AssertValidationProblemAsync(missingDate, ("plantingDate", "Plant.PlantingDate.Required"));

        using var futureDate = await ownerClient.PostAsJsonAsync(url, new { mode = "SelectedPositions", positionIds = (Guid[])[seeded.PositionId], varietyId = seeded.VarietyId, plantingDate = futureStr });
        await AssertValidationProblemAsync(futureDate, ("plantingDate", "Plant.PlantingDate.InFuture"));

        using var activeMismatch = await ownerClient.PostAsJsonAsync(url, new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[seeded.PositionId],
            varietyId = seeded.VarietyId,
            plantingDate = pastStr,
            initialStatus = "Active",
            statusEffectiveDate = todayStr,
            statusReason = "Disallowed reason"
        });
        await AssertValidationProblemAsync(activeMismatch,
            ("statusEffectiveDate", "Plant.StatusEffectiveDate.MismatchWithPlantingDate"),
            ("statusReason", "Plant.StatusReason.NotAllowed"));

        using var deadMissingEffAndReason = await ownerClient.PostAsJsonAsync(url, new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[seeded.PositionId],
            varietyId = seeded.VarietyId,
            plantingDate = pastStr,
            initialStatus = "Dead",
            statusReason = "   "
        });
        await AssertValidationProblemAsync(deadMissingEffAndReason,
            ("statusEffectiveDate", "Plant.StatusEffectiveDate.Required"),
            ("statusReason", "Plant.StatusReason.Required"));

        using var deadBeforePlanting = await ownerClient.PostAsJsonAsync(url, new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[seeded.PositionId],
            varietyId = seeded.VarietyId,
            plantingDate = pastStr,
            initialStatus = "Dead",
            statusEffectiveDate = earlierStr,
            statusReason = "Dead early"
        });
        await AssertValidationProblemAsync(deadBeforePlanting, ("statusEffectiveDate", "Plant.StatusEffectiveDate.BeforePlantingDate"));

        using var deadFuture = await ownerClient.PostAsJsonAsync(url, new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[seeded.PositionId],
            varietyId = seeded.VarietyId,
            plantingDate = pastStr,
            initialStatus = "Dead",
            statusEffectiveDate = futureStr,
            statusReason = "Dead future"
        });
        await AssertValidationProblemAsync(deadFuture, ("statusEffectiveDate", "Plant.StatusEffectiveDate.InFuture"));
    }

    [Test]
    public async Task RegisterPlants_StringBounds500And501WithPadding_WhitespaceNotesNormalizationAndTodayBoundary()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await SeedEmptyHierarchyForPlantAsync(owner.UserId, extraPositionsCount: 2);
        List<Guid> positions;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var rowId = await db.PlantPositions.Where(p => p.Id == seeded.PositionId).Select(p => p.PlantingRowId).SingleAsync();
            positions = await db.PlantPositions.Where(p => p.PlantingRowId == rowId).OrderBy(p => p.PositionCode).Select(p => p.Id).ToListAsync();
        }

        var today = PlantSpatialSeeder.VietnamToday();
        var todayStr = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var url = $"/api/orchards/{seeded.OrchardId}/plants/registrations";
        using var ownerClient = CreateBearerClient(owner.Token);

        var reason500 = new string('R', 500);
        using var okResp = await ownerClient.PostAsJsonAsync(url, new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[positions[0]],
            varietyId = seeded.VarietyId,
            plantingDate = todayStr,
            initialStatus = "Dead",
            statusEffectiveDate = todayStr,
            statusReason = $"  {reason500}  ",
            notes = new string(' ', 600)
        });
        Assert.That(okResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var okDto = await okResp.Content.ReadFromJsonAsync<RegisterPlantsResponseDto>(_jsonOptions);
        var createdId = okDto!.RegisteredPlantIds.Single();

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbPlant = await db.Plants.AsNoTracking().SingleAsync(p => p.Id == createdId);
            Assert.Multiple(() =>
            {
                Assert.That(dbPlant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Dead));
                Assert.That(dbPlant.StatusEffectiveDate, Is.EqualTo(today));
                Assert.That(dbPlant.StatusReason, Is.EqualTo(reason500));
                Assert.That(dbPlant.Notes, Is.Null);
            });
        }

        using var badReason501 = await ownerClient.PostAsJsonAsync(url, new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[positions[1]],
            varietyId = seeded.VarietyId,
            plantingDate = todayStr,
            initialStatus = "Dead",
            statusEffectiveDate = todayStr,
            statusReason = $"  {new string('R', 501)}  "
        });
        await AssertValidationProblemAsync(badReason501, ("statusReason", "Plant.Reason.TooLong"));

        using var badNotes501 = await ownerClient.PostAsJsonAsync(url, new
        {
            mode = "SelectedPositions",
            positionIds = (Guid[])[positions[2]],
            varietyId = seeded.VarietyId,
            plantingDate = todayStr,
            notes = $"  {new string('N', 501)}  "
        });
        await AssertValidationProblemAsync(badNotes501, ("notes", "Plant.Notes.TooLong"));
    }

    [Test]
    public async Task RegisterPlants_CooperativeSpatialLock_AndExternalLockTimeoutReturns409ConcurrencyConflict()
    {
        var todayStr = PlantSpatialSeeder.VietnamToday().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        // 1. Concurrent Active pair
        var ownerA = await _client.CreateAndLoginUserAsync(_factory);
        var seedA = await SeedEmptyHierarchyForPlantAsync(ownerA.UserId);
        var barrierA = new SpatialLockBarrier();
        using (var coopFactoryA = _factory.WithWebHostBuilder(b => b.ConfigureServices(s =>
        {
            s.RemoveAll<ISpatialTransactionManager>();
            s.AddScoped<ISpatialTransactionManager>(sp => new CoordinatedBarrierSpatialTransactionManager(new SpatialTransactionManager(sp.GetRequiredService<ApplicationDbContext>()), barrierA));
        })))
        {
            using var c1 = CreateBearerClient(ownerA.Token, coopFactoryA);
            using var c2 = CreateBearerClient(ownerA.Token, coopFactoryA);
            var body = new { mode = "SelectedPositions", positionIds = (Guid[])[seedA.PositionId], varietyId = seedA.VarietyId, plantingDate = todayStr };
            var resps = await Task.WhenAll(
                c1.PostAsJsonAsync($"/api/orchards/{seedA.OrchardId}/plants/registrations", body),
                c2.PostAsJsonAsync($"/api/orchards/{seedA.OrchardId}/plants/registrations", body));
            try
            {
                Assert.That(barrierA.LoserArrivedWhileWinnerHeldLock, Is.True);
                Assert.That(resps.Select(r => r.StatusCode), Is.EquivalentTo(_createdAndConflict));
                await AssertProblemDetailsCodeAsync(resps.Single(r => r.StatusCode == HttpStatusCode.Conflict), HttpStatusCode.Conflict, "Plant.AllPositionsOccupied");
            }
            finally
            {
                foreach (var r in resps)
                {
                    r.Dispose();
                }
            }
        }

        // 2. Concurrent Dead pair
        var ownerB = await _client.CreateAndLoginUserAsync(_factory);
        var seedB = await SeedEmptyHierarchyForPlantAsync(ownerB.UserId);
        var barrierB = new SpatialLockBarrier();
        using (var coopFactoryB = _factory.WithWebHostBuilder(b => b.ConfigureServices(s =>
        {
            s.RemoveAll<ISpatialTransactionManager>();
            s.AddScoped<ISpatialTransactionManager>(sp => new CoordinatedBarrierSpatialTransactionManager(new SpatialTransactionManager(sp.GetRequiredService<ApplicationDbContext>()), barrierB));
        })))
        {
            using var c1 = CreateBearerClient(ownerB.Token, coopFactoryB);
            using var c2 = CreateBearerClient(ownerB.Token, coopFactoryB);
            var body = new
            {
                mode = "SelectedPositions",
                positionIds = (Guid[])[seedB.PositionId],
                varietyId = seedB.VarietyId,
                plantingDate = todayStr,
                initialStatus = "Dead",
                statusEffectiveDate = todayStr,
                statusReason = "Concurrent dead"
            };
            var resps = await Task.WhenAll(
                c1.PostAsJsonAsync($"/api/orchards/{seedB.OrchardId}/plants/registrations", body),
                c2.PostAsJsonAsync($"/api/orchards/{seedB.OrchardId}/plants/registrations", body));
            try
            {
                Assert.That(barrierB.LoserArrivedWhileWinnerHeldLock, Is.True);
                Assert.That(resps.Select(r => r.StatusCode), Is.EquivalentTo(_createdAndConflict));
                await AssertProblemDetailsCodeAsync(resps.Single(r => r.StatusCode == HttpStatusCode.Conflict), HttpStatusCode.Conflict, "Plant.PositionRequiresReplacement");
            }
            finally
            {
                foreach (var r in resps)
                {
                    r.Dispose();
                }
            }
        }

        // 3. External lock held > 5000ms -> 409 Common.ConcurrencyConflict
        var ownerC = await _client.CreateAndLoginUserAsync(_factory);
        var seedC = await SeedEmptyHierarchyForPlantAsync(ownerC.UserId);
        using (var lockScope = _factory.Services.CreateScope())
        {
            var txManager = lockScope.ServiceProvider.GetRequiredService<ISpatialTransactionManager>();
            await using var heldLock = await txManager.BeginSpatialTransactionAsync(seedC.OrchardId);
            Assert.That(heldLock.IsAcquired, Is.True);

            using var clientC = CreateBearerClient(ownerC.Token);
            clientC.DefaultRequestHeaders.Add(ExternalLockDiagnosticHeader, "true");
            using var timeoutResp = await clientC.PostAsJsonAsync($"/api/orchards/{seedC.OrchardId}/plants/registrations", new
            {
                mode = "SelectedPositions",
                positionIds = (Guid[])[seedC.PositionId],
                varietyId = seedC.VarietyId,
                plantingDate = todayStr
            });
            var failureDiagnostics = (int)timeoutResp.StatusCode >= 500
                ? await _factory.Services.GetRequiredService<RequestFailureDiagnostics>().DescribeResponseAsync(timeoutResp)
                : null;
            await AssertProblemDetailsCodeAsync(timeoutResp, HttpStatusCode.Conflict, CommonErrors.ConcurrencyConflict.Code, failureDiagnostics);
            await heldLock.CommitAsync();
        }

        using var verifyScope = _factory.Services.CreateScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await db.Plants.AsNoTracking().AnyAsync(p => p.PlantPositionId == seedC.PositionId), Is.False);
    }

    [Test]
    public async Task RegisterPlants_TransactionRollback_RestrictDeleteAndCheckConstraintLifecycleStatus547()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await SeedEmptyHierarchyForPlantAsync(owner.UserId, extraPositionsCount: 1);
        var emptyPos2 = await SeedEmptyPositionOnSameRowAsync(seeded.PositionId, 10);
        var today = PlantSpatialSeeder.VietnamToday();
        var todayStr = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        int plantsBefore;
        int auditsBefore;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            plantsBefore = await db.Plants.AsNoTracking().CountAsync();
            auditsBefore = await db.ChangeHistories.AsNoTracking().CountAsync();
        }

        var rollbackState = new RollbackState();
        using (var rollbackFactory = _factory.WithWebHostBuilder(b => b.ConfigureServices(s =>
        {
            s.RemoveAll<ISpatialTransactionManager>();
            s.AddScoped<ISpatialTransactionManager>(sp =>
                new TrackingRollbackSpatialTransactionManager(new SpatialTransactionManager(sp.GetRequiredService<ApplicationDbContext>()), rollbackState));
            s.RemoveAll<IPlantRepository>();
            s.AddScoped<IPlantRepository>(sp =>
            {
                var db = sp.GetRequiredService<ApplicationDbContext>();
                return new FailingPlantRepository(new PlantRepository(db), rollbackState, failOnAddCount: 2);
            });
        })))
        {
            using var rbClient = CreateBearerClient(owner.Token, rollbackFactory);
            using var rbResp = await rbClient.PostAsJsonAsync($"/api/orchards/{seeded.OrchardId}/plants/registrations", new
            {
                mode = "SelectedPositions",
                positionIds = (Guid[])[seeded.PositionId, emptyPos2],
                varietyId = seeded.VarietyId,
                plantingDate = todayStr
            });
            Assert.That(rbResp.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
            Assert.That(rollbackState.RollbackCalled, Is.True);
            Assert.That(rollbackState.CommitCalled, Is.False);
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            Assert.That(await db.Plants.AsNoTracking().CountAsync(), Is.EqualTo(plantsBefore));
            Assert.That(await db.ChangeHistories.AsNoTracking().CountAsync(), Is.EqualTo(auditsBefore));

            var realPlant = Plant.Create(seeded.PositionId, seeded.VarietyId, today.AddDays(-1), today).Value;
            db.Plants.Add(realPlant);
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();

            var exPos = Assert.ThrowsAsync<SqlException>(async () =>
                await db.Database.ExecuteSqlRawAsync("DELETE FROM [PlantPositions] WHERE [Id] = {0}", seeded.PositionId));
            Assert.That(exPos!.Number, Is.EqualTo(547));
            Assert.That(exPos.Message, Does.Contain("FK_Plants_PlantPositions_PlantPositionId"));

            var exVar = Assert.ThrowsAsync<SqlException>(async () =>
                await db.Database.ExecuteSqlRawAsync("DELETE FROM [Varieties] WHERE [Id] = {0}", seeded.VarietyId));
            Assert.That(exVar!.Number, Is.EqualTo(547));
            Assert.That(exVar.Message, Does.Contain("FK_Plants_Varieties_VarietyId"));

            var exCkInsert = Assert.ThrowsAsync<SqlException>(async () =>
                await db.Database.ExecuteSqlRawAsync(
                    "INSERT INTO [Plants] ([Id], [PlantPositionId], [VarietyId], [PlantingDate], [LifecycleStatus], [StatusEffectiveDate]) VALUES ({0}, {1}, {2}, {3}, N'BogusLifecycle', {3})",
                    Guid.NewGuid(), emptyPos2, seeded.VarietyId, today));
            Assert.That(exCkInsert!.Number, Is.EqualTo(547));
            Assert.That(exCkInsert.Message, Does.Contain("CK_Plants_LifecycleStatus"));

            var exCkUpdate = Assert.ThrowsAsync<SqlException>(async () =>
                await db.Database.ExecuteSqlRawAsync("UPDATE [Plants] SET [LifecycleStatus] = N'BogusLifecycle' WHERE [Id] = {0}", realPlant.Id));
            Assert.That(exCkUpdate!.Number, Is.EqualTo(547));
            Assert.That(exCkUpdate.Message, Does.Contain("CK_Plants_LifecycleStatus"));
        }
    }

    // =========================================================================
    // GROUP 4: Plant Details and History (IT-PDH-001 .. IT-PDH-022)
    // =========================================================================

    [Test]
    public async Task PlantDetails_GetById_ActivePlant_VerifiesNamesNumericCoordsAnd8ByteRowVersionOverHttp()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var (_, zoneId, rowId, _, _) = await GetHierarchyForPositionAsync(seeded.PositionId);
        var expectedDate = seeded.PlantingDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        using var ownerClient = CreateBearerClient(owner.Token);
        using var response = await ownerClient.GetAsync($"/api/plants/{seeded.PlantId}");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/json"));

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        var loc = root.GetProperty("location");
        var geoCoords = loc.GetProperty("location").GetProperty("coordinates");

        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("id").GetGuid(), Is.EqualTo(seeded.PlantId));
            Assert.That(Convert.FromBase64String(root.GetProperty("rowVersion").GetString()!), Has.Length.EqualTo(8));
            Assert.That(loc.GetProperty("positionId").GetGuid(), Is.EqualTo(seeded.PositionId));
            Assert.That(loc.GetProperty("positionCode").GetInt32(), Is.EqualTo(1));
            Assert.That(loc.GetProperty("rowId").GetGuid(), Is.EqualTo(rowId));
            Assert.That(loc.TryGetProperty("rowCode", out _), Is.False);
            Assert.That(loc.GetProperty("rowName").GetString(), Is.EqualTo("Row 1"));
            Assert.That(loc.GetProperty("zoneId").GetGuid(), Is.EqualTo(zoneId));
            Assert.That(loc.TryGetProperty("zoneCode", out _), Is.False);
            Assert.That(loc.GetProperty("zoneName").GetString(), Is.EqualTo("Zone 1"));
            Assert.That(loc.GetProperty("location").GetProperty("type").GetString(), Is.EqualTo("Point"));
            Assert.That(geoCoords[0].GetDouble(), Is.EqualTo(106.15).Within(1e-9));
            Assert.That(geoCoords[1].GetDouble(), Is.EqualTo(10.15).Within(1e-9));
            Assert.That(root.GetProperty("varietyId").GetGuid(), Is.EqualTo(seeded.VarietyId));
            Assert.That(root.TryGetProperty("varietyCode", out _), Is.False);
            Assert.That(root.GetProperty("varietyName").GetString(), Is.EqualTo("Cam Sanh"));
            Assert.That(root.GetProperty("plantingDate").GetString(), Is.EqualTo(expectedDate));
            Assert.That(root.GetProperty("lifecycleStatus").GetString(), Is.EqualTo("Active"));
            Assert.That(root.GetProperty("isEnded").GetBoolean(), Is.False);
            Assert.That(root.GetProperty("statusEffectiveDate").GetString(), Is.EqualTo(expectedDate));
            Assert.That(root.GetProperty("statusReason").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(root.GetProperty("notes").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(root.GetProperty("replacesPlantId").ValueKind, Is.EqualTo(JsonValueKind.Null));

            var statusHistory = root.GetProperty("statusHistory");
            Assert.That(statusHistory.GetArrayLength(), Is.EqualTo(1));
            Assert.That(statusHistory[0].GetProperty("status").GetString(), Is.EqualTo("Active"));
            Assert.That(statusHistory[0].GetProperty("effectiveDate").GetString(), Is.EqualTo(expectedDate));

            var positionHistory = root.GetProperty("positionHistory");
            Assert.That(positionHistory.GetArrayLength(), Is.EqualTo(1));
            Assert.That(positionHistory[0].GetProperty("plantId").GetGuid(), Is.EqualTo(seeded.PlantId));
            Assert.That(root.GetProperty("positionHistoryCount").GetInt32(), Is.EqualTo(1));
            Assert.That(root.GetProperty("linkedHistory").GetProperty("harvestHistoryAvailable").GetBoolean(), Is.False);
        });
    }

    [Test]
    public async Task PlantDetails_GetById_EndedDeadPlant_VerifiesStatusHistoryEffectiveDatesOverHttp()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var today = PlantSpatialSeeder.VietnamToday();
        var effectiveStr = today.AddDays(-1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var plantingStr = seeded.PlantingDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        using var ownerClient = CreateBearerClient(owner.Token);
        using var getInit = await ownerClient.GetAsync($"/api/plants/{seeded.PlantId}");
        using var initDoc = JsonDocument.Parse(await getInit.Content.ReadAsStringAsync());
        var rowVersion = initDoc.RootElement.GetProperty("rowVersion").GetString()!;

        using var changeResp = await ownerClient.PostAsJsonAsync($"/api/plants/{seeded.PlantId}/status-changes", new
        {
            newStatus = "Dead",
            effectiveDate = effectiveStr,
            reason = "Tree died after flooding.",
            rowVersion
        });
        Assert.That(changeResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var detailResp = await ownerClient.GetAsync($"/api/plants/{seeded.PlantId}");
        Assert.That(detailResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var doc = JsonDocument.Parse(await detailResp.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        var hist = root.GetProperty("statusHistory");

        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("lifecycleStatus").GetString(), Is.EqualTo("Dead"));
            Assert.That(root.GetProperty("isEnded").GetBoolean(), Is.True);
            Assert.That(root.GetProperty("statusEffectiveDate").GetString(), Is.EqualTo(effectiveStr));
            Assert.That(root.GetProperty("statusReason").GetString(), Is.EqualTo("Tree died after flooding."));
            Assert.That(hist.GetArrayLength(), Is.EqualTo(2));
            Assert.That(hist[0].GetProperty("status").GetString(), Is.EqualTo("Dead"));
            Assert.That(hist[0].GetProperty("effectiveDate").GetString(), Is.EqualTo(effectiveStr));
            Assert.That(hist[1].GetProperty("status").GetString(), Is.EqualTo("Active"));
            Assert.That(hist[1].GetProperty("effectiveDate").GetString(), Is.EqualTo(plantingStr));
        });
    }

    [Test]
    public async Task PlantDetails_GetById_ThreePlantReplacementChain_FollowsLocationAndQueriesOldPlantOverHttp()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seededA = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var variety2 = await PlantSpatialSeeder.SeedVarietyAsync(_factory.Services);
        var today = PlantSpatialSeeder.VietnamToday();
        var plantingStr = today.AddDays(-2).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        using var ownerClient = CreateBearerClient(owner.Token);

        async Task<string> GetRvAsync(Guid id)
        {
            using var resp = await ownerClient.GetAsync($"/api/plants/{id}");
            using var d = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            return d.RootElement.GetProperty("rowVersion").GetString()!;
        }

        var rvA = await GetRvAsync(seededA.PlantId);
        using var repBResp = await ownerClient.PostAsJsonAsync($"/api/plants/positions/{seededA.PositionId}/replacements", new
        {
            currentPlantId = seededA.PlantId,
            varietyId = variety2,
            plantingDate = today.AddDays(-3).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            reason = "Replace A with B.",
            rowVersion = rvA
        });
        Assert.That(repBResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        using var repBDoc = JsonDocument.Parse(await repBResp.Content.ReadAsStringAsync());
        var plantBId = repBDoc.RootElement.GetProperty("id").GetGuid();

        var rvB = await GetRvAsync(plantBId);
        using var repCResp = await ownerClient.PostAsJsonAsync($"/api/plants/positions/{seededA.PositionId}/replacements", new
        {
            currentPlantId = plantBId,
            varietyId = seededA.VarietyId,
            plantingDate = plantingStr,
            reason = "Replace B with C.",
            rowVersion = rvB
        });
        Assert.That(repCResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var locationC = repCResp.Headers.Location!.ToString();
        using var repCDoc = JsonDocument.Parse(await repCResp.Content.ReadAsStringAsync());
        var plantCId = repCDoc.RootElement.GetProperty("id").GetGuid();

        using var getCResp = await ownerClient.GetAsync(locationC);
        Assert.That(getCResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var docC = JsonDocument.Parse(await getCResp.Content.ReadAsStringAsync());
        var posHistC = docC.RootElement.GetProperty("positionHistory").EnumerateArray().ToList();

        Assert.Multiple(() =>
        {
            Assert.That(docC.RootElement.GetProperty("id").GetGuid(), Is.EqualTo(plantCId));
            Assert.That(docC.RootElement.GetProperty("replacesPlantId").GetGuid(), Is.EqualTo(plantBId));
            Assert.That(docC.RootElement.GetProperty("positionHistoryCount").GetInt32(), Is.EqualTo(3));
            Guid[] expectedChainIds = [plantCId, plantBId, seededA.PlantId];
            Assert.That(posHistC.Select(x => x.GetProperty("plantId").GetGuid()).ToList(), Is.EqualTo(expectedChainIds));
            Assert.That(posHistC.Select(x => x.GetProperty("lifecycleStatus").GetString()).ToList(), Is.EqualTo(_replacementStatuses));
        });

        using var getAResp = await ownerClient.GetAsync($"/api/plants/{seededA.PlantId}");
        Assert.That(getAResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var docA = JsonDocument.Parse(await getAResp.Content.ReadAsStringAsync());
        var posHistA = docA.RootElement.GetProperty("positionHistory").EnumerateArray().Select(x => x.GetProperty("plantId").GetGuid()).ToList();
        Guid[] expectedChainA = [plantCId, plantBId, seededA.PlantId];
        Assert.That(posHistA, Is.EqualTo(expectedChainA));
    }

    [Test]
    public async Task PlantDetails_GetById_LinkedHistory_DirectAndSpecificPlantsIncluded_RowExcludedOverHttp()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var today = PlantSpatialSeeder.VietnamToday();
        var taskIds = await PlantSpatialSeeder.SeedRoutineCareTasksAsync(
            _factory.Services,
            seeded,
            (CareTaskTargetScope.Plant, today.AddDays(1)),
            (CareTaskTargetScope.SpecificPlants, today.AddDays(2)),
            (CareTaskTargetScope.Row, today.AddDays(3)));

        using var ownerClient = CreateBearerClient(owner.Token);
        using var resp = await ownerClient.GetAsync($"/api/plants/{seeded.PlantId}");
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        var lh = doc.RootElement.GetProperty("linkedHistory");
        var returnedIds = lh.GetProperty("careTasks").EnumerateArray().Select(t => t.GetProperty("id").GetGuid()).ToList();

        Assert.Multiple(() =>
        {
            Assert.That(lh.GetProperty("careTaskCount").GetInt32(), Is.EqualTo(2));
            Guid[] expectedTaskIds = [taskIds[1], taskIds[0]];
            Assert.That(returnedIds, Is.EqualTo(expectedTaskIds));
            Assert.That(returnedIds, Does.Not.Contain(taskIds[2]));
        });
    }

    [Test]
    public async Task PlantDetails_GetById_LinkedHistory_All5StatusesDeduplicatesOverlapExcludesRowZoneOverHttp()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var today = PlantSpatialSeeder.VietnamToday();

        var routineInputs = _allTaskStatuses
            .Select((_, idx) => (idx % 2 == 0 ? CareTaskTargetScope.Plant : CareTaskTargetScope.SpecificPlants, today.AddDays(idx + 1)))
            .Concat([(CareTaskTargetScope.Row, today.AddDays(10)), (CareTaskTargetScope.Zone, today.AddDays(11))])
            .ToArray();
        var routineIds = await PlantSpatialSeeder.SeedRoutineCareTasksAsync(_factory.Services, seeded, routineInputs);
        var correctiveIds = await PlantSpatialSeeder.SeedOpenCorrectiveTasksAsync(_factory.Services, seeded, _allTaskStatuses.Length);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var ids = routineIds.Concat(correctiveIds).ToArray();
            var tasks = await db.CareTasks.Where(t => ids.Contains(t.Id)).ToDictionaryAsync(t => t.Id);
            for (var i = 0; i < _allTaskStatuses.Length; i++)
            {
                db.Entry(tasks[routineIds[i]]).Property(t => t.Status).CurrentValue = _allTaskStatuses[i];
                db.Entry(tasks[correctiveIds[i]]).Property(t => t.Status).CurrentValue = _allTaskStatuses[i];
            }

            // OR overlap: retain CareTaskPlants junction while also setting TargetPlantId
            var overlap = tasks[routineIds[1]];
            db.Entry(overlap).Property(t => t.TargetScope).CurrentValue = CareTaskTargetScope.Plant;
            db.Entry(overlap).Property(t => t.TargetZoneId).CurrentValue = null;
            db.Entry(overlap).Property(t => t.TargetPlantId).CurrentValue = seeded.PlantId;
            await db.SaveChangesAsync();
        }

        using var ownerClient = CreateBearerClient(owner.Token);
        using var resp = await ownerClient.GetAsync($"/api/plants/{seeded.PlantId}");
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        var lh = doc.RootElement.GetProperty("linkedHistory");
        var expectedStatuses = _allTaskStatuses.Select(s => s.ToString()).Reverse().ToList();

        Assert.Multiple(() =>
        {
            Assert.That(lh.GetProperty("careTaskCount").GetInt32(), Is.EqualTo(5));
            Assert.That(lh.GetProperty("careTasks").EnumerateArray().Select(t => t.GetProperty("id").GetGuid()).ToList(), Is.EqualTo(routineIds.Take(5).Reverse().ToList()));
            Assert.That(lh.GetProperty("careTasks").EnumerateArray().Select(t => t.GetProperty("status").GetString()).ToList(), Is.EqualTo(expectedStatuses));

            Assert.That(lh.GetProperty("correctiveTaskCount").GetInt32(), Is.EqualTo(5));
            Assert.That(lh.GetProperty("correctiveTasks").EnumerateArray().Select(t => t.GetProperty("id").GetGuid()).ToList(), Is.EqualTo(correctiveIds.Reverse().ToList()));
            Assert.That(lh.GetProperty("correctiveTasks").EnumerateArray().Select(t => t.GetProperty("status").GetString()).ToList(), Is.EqualTo(expectedStatuses));
        });
    }

    [Test]
    public async Task PlantDetails_GetById_CorrectiveOnly_SeparatesFromEmptyCareTasksWithFindingIdOverHttp()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var correctiveTaskId = await PlantSpatialSeeder.SeedOpenCorrectiveTaskAsync(_factory.Services, seeded);

        using var ownerClient = CreateBearerClient(owner.Token);
        using var resp = await ownerClient.GetAsync($"/api/plants/{seeded.PlantId}");
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        var lh = doc.RootElement.GetProperty("linkedHistory");

        Assert.Multiple(() =>
        {
            Assert.That(lh.GetProperty("careTasks").GetArrayLength(), Is.Zero);
            Assert.That(lh.GetProperty("careTaskCount").GetInt32(), Is.Zero);
            Assert.That(lh.GetProperty("correctiveTaskCount").GetInt32(), Is.EqualTo(1));
            var cTask = lh.GetProperty("correctiveTasks")[0];
            Assert.That(cTask.GetProperty("id").GetGuid(), Is.EqualTo(correctiveTaskId));
            Assert.That(cTask.GetProperty("taskType").GetString(), Is.EqualTo("Corrective"));
            var findingId = lh.GetProperty("findings")[0].GetProperty("id").GetGuid();
            Assert.That(cTask.GetProperty("findingId").GetGuid(), Is.EqualTo(findingId));
        });
    }

    [Test]
    public async Task PlantDetails_GetById_SameOwnerPeerPlant_IsolatesInspectionsAndFindingsOverHttp()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var plantA = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var posBId = await SeedEmptyPositionOnSameRowAsync(plantA.PositionId, 2);
        var today = PlantSpatialSeeder.VietnamToday();

        Guid peerPlantBId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var plantB = Plant.Create(posBId, plantA.VarietyId, today.AddDays(-15), today).Value;
            db.Plants.Add(plantB);
            await db.SaveChangesAsync();
            peerPlantBId = plantB.Id;
        }

        var peerPlantB = plantA with { PositionId = posBId, PlantId = peerPlantBId, PlantingDate = today.AddDays(-15) };
        var inspAId = await PlantSpatialSeeder.SeedInspectionAsync(_factory.Services, plantA, today.AddDays(-2), InspectionScope.Plant);
        await PlantSpatialSeeder.SeedInspectionAsync(_factory.Services, plantA, today.AddDays(-1), InspectionScope.Row);
        await PlantSpatialSeeder.SeedInspectionAsync(_factory.Services, peerPlantB, today.AddDays(-1), InspectionScope.Plant);

        var findAId = await PlantSpatialSeeder.SeedFindingAsync(_factory.Services, plantA, today.AddDays(-3), InspectionScope.Plant);
        await PlantSpatialSeeder.SeedFindingAsync(_factory.Services, plantA, today.AddDays(-1), InspectionScope.Row);
        await PlantSpatialSeeder.SeedFindingAsync(_factory.Services, peerPlantB, today.AddDays(-1), InspectionScope.Plant);

        using var ownerClient = CreateBearerClient(owner.Token);
        using var resp = await ownerClient.GetAsync($"/api/plants/{plantA.PlantId}");
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        var lh = doc.RootElement.GetProperty("linkedHistory");

        Assert.Multiple(() =>
        {
            Assert.That(lh.GetProperty("inspectionCount").GetInt32(), Is.EqualTo(1));
            Assert.That(lh.GetProperty("inspections")[0].GetProperty("id").GetGuid(), Is.EqualTo(inspAId));
            Assert.That(lh.GetProperty("inspections")[0].GetProperty("notes").GetString(), Is.EqualTo("Leaves yellowing."));
            Assert.That(lh.GetProperty("findingCount").GetInt32(), Is.EqualTo(1));
            Assert.That(lh.GetProperty("findings")[0].GetProperty("id").GetGuid(), Is.EqualTo(findAId));
            Assert.That(lh.GetProperty("findings")[0].GetProperty("description").GetString(), Is.EqualTo("Leaf spots observed."));
        });
    }

    [Test]
    public async Task PlantDetails_GetById_ReplacedPlant_DoesNotInheritPredecessorLinkedHistoryOverHttp()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seededA = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var today = PlantSpatialSeeder.VietnamToday();
        await PlantSpatialSeeder.SeedOpenCorrectiveTaskAsync(_factory.Services, seededA);
        await PlantSpatialSeeder.SeedInspectionAsync(_factory.Services, seededA, today);

        using var ownerClient = CreateBearerClient(owner.Token);
        using var getAResp0 = await ownerClient.GetAsync($"/api/plants/{seededA.PlantId}");
        using var getADoc0 = JsonDocument.Parse(await getAResp0.Content.ReadAsStringAsync());
        var rvA = getADoc0.RootElement.GetProperty("rowVersion").GetString()!;

        using var unconfirmedResp = await ownerClient.PostAsJsonAsync($"/api/plants/positions/{seededA.PositionId}/replacements", new
        {
            currentPlantId = seededA.PlantId,
            varietyId = seededA.VarietyId,
            plantingDate = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            reason = "Old tree replaced.",
            rowVersion = rvA
        });
        using var unconfirmedDoc = await AssertProblemDetailsAsync(unconfirmedResp, HttpStatusCode.Conflict, PlantErrors.OpenTasksNotConfirmedCode);
        var openTasksVersion = unconfirmedDoc.RootElement.GetProperty("openTasksVersion").GetString()!;

        using var repResp = await ownerClient.PostAsJsonAsync($"/api/plants/positions/{seededA.PositionId}/replacements", new
        {
            currentPlantId = seededA.PlantId,
            varietyId = seededA.VarietyId,
            plantingDate = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            reason = "Old tree replaced.",
            confirmedOpenTasksVersion = openTasksVersion,
            rowVersion = rvA
        });
        Assert.That(repResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        using var repDoc = JsonDocument.Parse(await repResp.Content.ReadAsStringAsync());
        var plantBId = repDoc.RootElement.GetProperty("id").GetGuid();

        using var getBResp = await ownerClient.GetAsync($"/api/plants/{plantBId}");
        Assert.That(getBResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var docB = JsonDocument.Parse(await getBResp.Content.ReadAsStringAsync());
        var lhB = docB.RootElement.GetProperty("linkedHistory");
        Assert.Multiple(() =>
        {
            Assert.That(lhB.GetProperty("correctiveTaskCount").GetInt32(), Is.Zero);
            Assert.That(lhB.GetProperty("inspectionCount").GetInt32(), Is.Zero);
            Assert.That(lhB.GetProperty("findingCount").GetInt32(), Is.Zero);
        });

        using var getAResp = await ownerClient.GetAsync($"/api/plants/{seededA.PlantId}");
        Assert.That(getAResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var docA = JsonDocument.Parse(await getAResp.Content.ReadAsStringAsync());
        var lhA = docA.RootElement.GetProperty("linkedHistory");
        Assert.Multiple(() =>
        {
            Assert.That(lhA.GetProperty("correctiveTaskCount").GetInt32(), Is.EqualTo(1));
            Assert.That(lhA.GetProperty("inspectionCount").GetInt32(), Is.EqualTo(1));
            Assert.That(lhA.GetProperty("findingCount").GetInt32(), Is.EqualTo(1));
        });
    }

    [Test]
    public async Task PlantDetails_InactiveOrchard_BothDetailAndPositionHistoryReturn200OverHttp()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId, orchardInactive: true);
        using var ownerClient = CreateBearerClient(owner.Token);

        using var detailResp = await ownerClient.GetAsync($"/api/plants/{seeded.PlantId}");
        Assert.That(detailResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var detailDoc = JsonDocument.Parse(await detailResp.Content.ReadAsStringAsync());
        Assert.That(detailDoc.RootElement.GetProperty("id").GetGuid(), Is.EqualTo(seeded.PlantId));

        using var histResp = await ownerClient.GetAsync($"/api/plants/positions/{seeded.PositionId}/history");
        Assert.That(histResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var histDoc = JsonDocument.Parse(await histResp.Content.ReadAsStringAsync());
        Assert.That(histDoc.RootElement.GetProperty("plantCount").GetInt32(), Is.EqualTo(1));
        Assert.That(histDoc.RootElement.GetProperty("plants")[0].GetProperty("plantId").GetGuid(), Is.EqualTo(seeded.PlantId));
    }

    [Test]
    public async Task PlantDetails_ReadOnlyIdempotent_Preserves8TablesAndExecutesZeroDml()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        await PlantSpatialSeeder.SeedOpenCorrectiveTaskAsync(_factory.Services, seeded);

        var observer = new ReadOnlySqlCommandObserver();
        using var observedFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IHostedService>();
                services.AddSingleton<IInterceptor>(observer);
            });
        });

        string preSnapshot;
        using (var scope = observedFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            preSnapshot = await CaptureEightTablesSnapshotJsonAsync(db);
        }

        using var obsClient = CreateBearerClient(owner.Token, observedFactory);
        observer.Reset();

        using var d1 = await obsClient.GetAsync($"/api/plants/{seeded.PlantId}");
        using var d2 = await obsClient.GetAsync($"/api/plants/{seeded.PlantId}");
        using var h1 = await obsClient.GetAsync($"/api/plants/positions/{seeded.PositionId}/history");
        using var h2 = await obsClient.GetAsync($"/api/plants/positions/{seeded.PositionId}/history");

        Assert.That(d1.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(d2.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(h1.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(h2.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var bodyD1 = await d1.Content.ReadAsStringAsync();
        var bodyD2 = await d2.Content.ReadAsStringAsync();
        var bodyH1 = await h1.Content.ReadAsStringAsync();
        var bodyH2 = await h2.Content.ReadAsStringAsync();

        Assert.Multiple(() =>
        {
            Assert.That(bodyD2, Is.EqualTo(bodyD1));
            Assert.That(bodyH2, Is.EqualTo(bodyH1));
            Assert.That(observer.DmlStatements, Is.Empty, "GET plant endpoints must execute zero INSERT/UPDATE/DELETE/MERGE commands.");
        });

        using (var scope = observedFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var postSnapshot = await CaptureEightTablesSnapshotJsonAsync(db);
            Assert.That(postSnapshot, Is.EqualTo(preSnapshot));
        }
    }

    [Test]
    public async Task PlantDetails_GetById_TenancyIsolation_ForeignRandomAndOrchardlessOwnerReturn404PlantNotFound()
    {
        var ownerA = await _client.CreateAndLoginUserAsync(_factory);
        var ownerB = await _client.CreateAndLoginUserAsync(_factory);
        var ownerNoOrchard = await _client.CreateAndLoginUserAsync(_factory);
        var seededA = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerA.UserId);
        await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerB.UserId);

        using var clientA = CreateBearerClient(ownerA.Token);
        using var clientB = CreateBearerClient(ownerB.Token);
        using var clientNoOrchard = CreateBearerClient(ownerNoOrchard.Token);

        using var r1 = await clientB.GetAsync($"/api/plants/{seededA.PlantId}");
        await AssertProblemDetailsCodeAsync(r1, HttpStatusCode.NotFound, PlantErrors.NotFoundCode);

        using var r2 = await clientA.GetAsync($"/api/plants/{Guid.NewGuid()}");
        await AssertProblemDetailsCodeAsync(r2, HttpStatusCode.NotFound, PlantErrors.NotFoundCode);

        using var r3 = await clientNoOrchard.GetAsync($"/api/plants/{seededA.PlantId}");
        await AssertProblemDetailsCodeAsync(r3, HttpStatusCode.NotFound, PlantErrors.NotFoundCode);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await db.Plants.AsNoTracking().AnyAsync(p => p.Id == seededA.PlantId), Is.True);
    }

    [Test]
    public async Task PlantDetails_GetPositionHistory_AllEnded_VerifiesLocationAndVarietyNamesOverHttp()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId, plantAlreadyEnded: true);
        using var ownerClient = CreateBearerClient(owner.Token);

        using var resp = await ownerClient.GetAsync($"/api/plants/positions/{seeded.PositionId}/history");
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        var loc = root.GetProperty("location");
        var item = root.GetProperty("plants")[0];

        Assert.Multiple(() =>
        {
            Assert.That(loc.GetProperty("positionId").GetGuid(), Is.EqualTo(seeded.PositionId));
            Assert.That(loc.GetProperty("rowId").GetGuid(), Is.EqualTo(seeded.RowId));
            Assert.That(loc.GetProperty("rowName").GetString(), Is.EqualTo("Row 1"));
            Assert.That(loc.GetProperty("zoneId").GetGuid(), Is.EqualTo(seeded.ZoneId));
            Assert.That(loc.GetProperty("zoneName").GetString(), Is.EqualTo("Zone 1"));
            Assert.That(loc.TryGetProperty("rowCode", out _), Is.False);
            Assert.That(loc.TryGetProperty("zoneCode", out _), Is.False);
            Assert.That(item.GetProperty("varietyId").GetGuid(), Is.EqualTo(seeded.VarietyId));
            Assert.That(item.TryGetProperty("varietyCode", out _), Is.False);
            Assert.That(root.GetProperty("plantCount").GetInt32(), Is.EqualTo(1));
            Assert.That(item.GetProperty("plantId").GetGuid(), Is.EqualTo(seeded.PlantId));
            Assert.That(item.GetProperty("lifecycleStatus").GetString(), Is.EqualTo("Removed"));
            Assert.That(item.GetProperty("statusReason").GetString(), Is.EqualTo("Removed earlier."));
            Assert.That(item.GetProperty("varietyName").GetString(), Is.EqualTo("Cam Sanh"));
        });
    }

    [Test]
    public async Task PlantDetails_GetPositionHistory_NeverPlanted_VerifiesLocationPositionIdOverHttp()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPositionWithoutPlantAsync(_factory.Services, owner.UserId);
        using var ownerClient = CreateBearerClient(owner.Token);

        using var resp = await ownerClient.GetAsync($"/api/plants/positions/{seeded.PositionId}/history");
        Assert.That(resp.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        var root = doc.RootElement;

        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("location").GetProperty("positionId").GetGuid(), Is.EqualTo(seeded.PositionId));
            Assert.That(root.GetProperty("plants").GetArrayLength(), Is.Zero);
            Assert.That(root.GetProperty("plantCount").GetInt32(), Is.Zero);
        });
    }

    [Test]
    public async Task PlantDetails_GetPositionHistory_TenancyIsolation_ForeignRandomAndOrchardlessOwnerReturn404PositionNotFound()
    {
        var ownerA = await _client.CreateAndLoginUserAsync(_factory);
        var ownerB = await _client.CreateAndLoginUserAsync(_factory);
        var ownerNoOrchard = await _client.CreateAndLoginUserAsync(_factory);
        var seededA = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerA.UserId);
        await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerB.UserId);

        using var clientA = CreateBearerClient(ownerA.Token);
        using var clientB = CreateBearerClient(ownerB.Token);
        using var clientNoOrchard = CreateBearerClient(ownerNoOrchard.Token);

        using var r1 = await clientB.GetAsync($"/api/plants/positions/{seededA.PositionId}/history");
        await AssertProblemDetailsCodeAsync(r1, HttpStatusCode.NotFound, PlantPositionErrors.NotFoundCode);

        using var r2 = await clientA.GetAsync($"/api/plants/positions/{Guid.NewGuid()}/history");
        await AssertProblemDetailsCodeAsync(r2, HttpStatusCode.NotFound, PlantPositionErrors.NotFoundCode);

        using var r3 = await clientNoOrchard.GetAsync($"/api/plants/positions/{seededA.PositionId}/history");
        await AssertProblemDetailsCodeAsync(r3, HttpStatusCode.NotFound, PlantPositionErrors.NotFoundCode);
    }

    [Test]
    public async Task PlantDetails_AuthGuards_Anonymous401_CoopRepAdminAndSyntheticNonOwner403OnBothEndpoints()
    {
        var coopUser = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var adminRoleUser = await _client.CreateAndLoginUserAsync(_factory, "Admin");
        var synthToken = CreateSyntheticPrincipalToken("SyntheticNonOwner");

        string[] endpoints = [$"/api/plants/{Guid.NewGuid()}", $"/api/plants/positions/{Guid.NewGuid()}/history"];
        string[] nonOwnerTokens = [coopUser.Token, adminRoleUser.Token, synthToken];
        foreach (var path in endpoints)
        {
            using var anonResp = await _client.GetAsync(path);
            await AssertProblemDetailsCodeAsync(anonResp, HttpStatusCode.Unauthorized, "Auth.Unauthorized");

            foreach (var token in nonOwnerTokens)
            {
                using var roleClient = CreateBearerClient(token);
                using var resp = await roleClient.GetAsync(path);
                await AssertProblemDetailsCodeAsync(resp, HttpStatusCode.Forbidden, "Auth.Forbidden");
            }
        }
    }

    [Test]
    public async Task PlantDetails_EmptyGuidRouteParameters_AssertExactFieldAndCodeOnBothEndpoints()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        using var ownerClient = CreateBearerClient(owner.Token);

        using var detailEmpty = await ownerClient.GetAsync($"/api/plants/{Guid.Empty}");
        await AssertValidationProblemAsync(detailEmpty, ("id", "Plant.Id.Required"));

        using var histEmpty = await ownerClient.GetAsync($"/api/plants/positions/{Guid.Empty}/history");
        await AssertValidationProblemAsync(histEmpty, ("positionId", "Plant.PlantPositionId.Required"));
    }

    [Test]
    public async Task PlantDetails_PersistenceSqlQueryBudget12And3_AndOpenApiSchemaAlignment()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);

        var observer = new SqlBudgetObserver();
        using var observedFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IHostedService>();
                services.AddSingleton<IInterceptor>(observer);
            });
        });

        using (var scope = observedFactory.Services.CreateScope())
        {
            var queries = scope.ServiceProvider.GetRequiredService<IPlantQueries>();

            observer.Reset();
            var detail = await queries.GetDetailAsync(owner.UserId, seeded.PlantId);
            Assert.That(detail, Is.Not.Null);
            Assert.Multiple(() =>
            {
                Assert.That(observer.Commands, Has.Count.EqualTo(12));
                Assert.That(observer.Commands[0], Does.Contain("OwnerId"));
                foreach (var cmd in observer.Commands)
                {
                    Assert.That(cmd, Does.Not.Contain("SELECT *"));
                }

                Assert.That(observer.TopBounds, Is.Not.Empty.And.All.EqualTo(50));
                Assert.That(observer.Commands.Count(c => c.Contains("COUNT(", StringComparison.OrdinalIgnoreCase)), Is.EqualTo(5));
            });

            observer.Reset();
            var history = await queries.GetPositionHistoryAsync(owner.UserId, seeded.PositionId);
            Assert.That(history, Is.Not.Null);
            Assert.Multiple(() =>
            {
                Assert.That(observer.Commands, Has.Count.EqualTo(3));
                Assert.That(observer.Commands[0], Does.Contain("OwnerId"));
                foreach (var cmd in observer.Commands)
                {
                    Assert.That(cmd, Does.Not.Contain("SELECT *"));
                }

                Assert.That(observer.TopBounds, Is.EqualTo(_topBound50));
                Assert.That(observer.Commands[2], Does.Contain("COUNT("));
            });
        }

        using var openApiDoc = await FetchOpenApiDocumentAsync();
        var root = openApiDoc.RootElement;
        var paths = root.GetProperty("paths");

        var detailOp = paths.GetProperty("/api/plants/{id}").GetProperty("get");
        Assert.That(detailOp.GetProperty("operationId").GetString(), Is.EqualTo("Plants_GetById"));
        var detailResps = detailOp.GetProperty("responses");
        AssertOpenApiJsonResponse(detailResps, "200", nameof(PlantDetailDto));
        foreach (var status in _openApiProblemStatuses404)
        {
            AssertOpenApiProblemJsonResponse(detailResps, status);
        }

        var histOp = paths.GetProperty("/api/plants/positions/{positionId}/history").GetProperty("get");
        Assert.That(histOp.GetProperty("operationId").GetString(), Is.EqualTo("Plants_GetPositionHistory"));
        var histResps = histOp.GetProperty("responses");
        AssertOpenApiJsonResponse(histResps, "200", nameof(PlantPositionHistoryDto));
        foreach (var status in _openApiProblemStatuses404)
        {
            AssertOpenApiProblemJsonResponse(histResps, status);
        }

        AssertOpenApiSchemaHasProperties(root, nameof(PlantDetailDto), _plantDetailExpectedProps);
        AssertOpenApiSchemaHasProperties(root, nameof(PlantPositionHistoryDto), _plantPositionHistoryExpectedProps);
    }

    // =========================================================================
    // Test Doubles & Interceptors
    // =========================================================================

    private sealed class ObservingPlantingRowRepository(
        IPlantingRowRepository inner,
        Action onGetById,
        Action onExistsInZone) : IPlantingRowRepository
    {
#if NAME_KEY_DROP
        public Task AddAsync(PlantingRow plantingRow, CancellationToken ct) => inner.AddAsync(plantingRow, ct);
#endif

        public Task<PlantingRow?> GetByIdAsync(Guid id, CancellationToken ct = default)
        {
            onGetById();
            return inner.GetByIdAsync(id, ct);
        }

        public Task<bool> ExistsInZoneAsync(Guid plantingRowId, Guid zoneId, CancellationToken ct = default)
        {
            onExistsInZone();
            return inner.ExistsInZoneAsync(plantingRowId, zoneId, ct);
        }

        public Task<int?> GetVertexCountByIdAsync(Guid plantingRowId, Guid? zoneId = null, CancellationToken ct = default) => inner.GetVertexCountByIdAsync(plantingRowId, zoneId, ct);
        public Task<IReadOnlyList<PlantingRow>> GetByZoneIdAsync(Guid zoneId, CancellationToken ct = default) => inner.GetByZoneIdAsync(zoneId, ct);
        public Task<bool> HasAssociatedHistoryAsync(Guid plantingRowId, CancellationToken ct = default) => inner.HasAssociatedHistoryAsync(plantingRowId, ct);
        public void Remove(PlantingRow plantingRow) => inner.Remove(plantingRow);
        public void SetOriginalRowVersion(PlantingRow plantingRow, byte[] rowVersion) => inner.SetOriginalRowVersion(plantingRow, rowVersion);
    }

    private sealed class ObservingPlantPositionRepository(
        IPlantPositionRepository inner,
        Action onGetById,
        Action onGetByRowId) : IPlantPositionRepository
    {
        public Task<PlantPosition?> GetByIdAsync(Guid id, CancellationToken ct = default)
        {
            onGetById();
            return inner.GetByIdAsync(id, ct);
        }

        public Task<IReadOnlyList<PlantPosition>> GetByRowIdAsync(Guid rowId, CancellationToken ct = default)
        {
            onGetByRowId();
            return inner.GetByRowIdAsync(rowId, ct);
        }

        public Task<int> GetCountByRowIdAsync(Guid rowId, CancellationToken ct = default) => inner.GetCountByRowIdAsync(rowId, ct);
        public Task<int> GetMaxPositionCodeByRowIdAsync(Guid rowId, CancellationToken ct = default) => inner.GetMaxPositionCodeByRowIdAsync(rowId, ct);
        public Task<bool> HasSoftDeletedByRowIdAsync(Guid rowId, CancellationToken ct = default) => inner.HasSoftDeletedByRowIdAsync(rowId, ct);
        public Task AddAsync(PlantPosition plantPosition, CancellationToken ct = default) => inner.AddAsync(plantPosition, ct);
        public Task AddRangeAsync(IEnumerable<PlantPosition> plantPositions, CancellationToken ct = default) => inner.AddRangeAsync(plantPositions, ct);
        public void Remove(PlantPosition plantPosition) => inner.Remove(plantPosition);
        public void RemoveRange(IEnumerable<PlantPosition> plantPositions) => inner.RemoveRange(plantPositions);
        public void SetOriginalRowVersion(PlantPosition plantPosition, byte[] rowVersion) => inner.SetOriginalRowVersion(plantPosition, rowVersion);
    }

    private sealed class CommitFaultSpatialTransactionManager(ISpatialTransactionManager inner) : ISpatialTransactionManager
    {
        public async Task<ISpatialTransactionScope> BeginSpatialTransactionAsync(Guid orchardId, CancellationToken ct = default)
        {
            var innerScope = await inner.BeginSpatialTransactionAsync(orchardId, ct);
            return new CommitFaultScope(innerScope);
        }

        private sealed class CommitFaultScope(ISpatialTransactionScope innerScope) : ISpatialTransactionScope
        {
            public bool IsAcquired => innerScope.IsAcquired;
            public Task CommitAsync(CancellationToken ct = default) => throw new InvalidOperationException("Simulated commit failure.");
            public Task RollbackAsync(CancellationToken ct = default) => innerScope.RollbackAsync(ct);
            public ValueTask DisposeAsync() => innerScope.DisposeAsync();
        }
    }

    private sealed class SpatialLockBarrier
    {
        private readonly TaskCompletionSource _winnerInsideLock = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _loserWaitingForLock = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _callCount;

        public bool LoserArrivedWhileWinnerHeldLock { get; private set; }
        public int NextIndex() => Interlocked.Increment(ref _callCount);
        public void SignalWinnerInside() => _winnerInsideLock.TrySetResult();

        public async Task WaitWinnerInsideAsync(CancellationToken ct) =>
            await _winnerInsideLock.Task.WaitAsync(TimeSpan.FromSeconds(5), ct);

        public void SignalLoserArrived()
        {
            LoserArrivedWhileWinnerHeldLock = true;
            _loserWaitingForLock.TrySetResult();
        }

        public async Task WaitLoserAsync(CancellationToken ct) =>
            await _loserWaitingForLock.Task.WaitAsync(TimeSpan.FromSeconds(5), ct);
    }

    private sealed class CoordinatedBarrierSpatialTransactionManager(
        ISpatialTransactionManager inner,
        SpatialLockBarrier barrier) : ISpatialTransactionManager
    {
        public async Task<ISpatialTransactionScope> BeginSpatialTransactionAsync(Guid orchardId, CancellationToken ct = default)
        {
            if (barrier.NextIndex() == 1)
            {
                var scope = await inner.BeginSpatialTransactionAsync(orchardId, ct);
                barrier.SignalWinnerInside();
                await barrier.WaitLoserAsync(ct);
                return scope;
            }

            await barrier.WaitWinnerInsideAsync(ct);
            barrier.SignalLoserArrived();
            return await inner.BeginSpatialTransactionAsync(orchardId, ct);
        }
    }

    private sealed class RollbackState
    {
        public bool RollbackCalled { get; set; }
        public bool CommitCalled { get; set; }
        public int AddedCount { get; set; }
    }

    private sealed class TrackingRollbackSpatialTransactionManager(
        ISpatialTransactionManager inner,
        RollbackState state) : ISpatialTransactionManager
    {
        public async Task<ISpatialTransactionScope> BeginSpatialTransactionAsync(Guid orchardId, CancellationToken ct = default)
        {
            var innerScope = await inner.BeginSpatialTransactionAsync(orchardId, ct);
            return new TrackingScope(innerScope, state);
        }

        private sealed class TrackingScope(ISpatialTransactionScope innerScope, RollbackState state) : ISpatialTransactionScope
        {
            public bool IsAcquired => innerScope.IsAcquired;
            public Task CommitAsync(CancellationToken ct = default)
            {
                state.CommitCalled = true;
                return innerScope.CommitAsync(ct);
            }

            public Task RollbackAsync(CancellationToken ct = default)
            {
                state.RollbackCalled = true;
                return innerScope.RollbackAsync(ct);
            }

            public ValueTask DisposeAsync() => innerScope.DisposeAsync();
        }
    }

    private sealed class FailingPlantRepository(
        IPlantRepository inner,
        RollbackState state,
        int failOnAddCount) : IPlantRepository
    {
        public Task<Plant?> GetByIdAsync(Guid id, CancellationToken ct = default) => inner.GetByIdAsync(id, ct);
        public Task<IReadOnlyList<Plant>> GetByIdsWithHierarchyAsync(IEnumerable<Guid> ids, CancellationToken ct = default) => inner.GetByIdsWithHierarchyAsync(ids, ct);
        public Task<Plant?> GetActiveByPositionIdAsync(Guid plantPositionId, CancellationToken ct = default) => inner.GetActiveByPositionIdAsync(plantPositionId, ct);
        public Task<IReadOnlyList<Plant>> GetHistoryByPositionIdAsync(Guid plantPositionId, CancellationToken ct = default) => inner.GetHistoryByPositionIdAsync(plantPositionId, ct);
        public Task<Plant?> GetLatestByPositionIdAsync(Guid plantPositionId, CancellationToken ct = default) => inner.GetLatestByPositionIdAsync(plantPositionId, ct);
        public Task<bool> HasPlantsOnRowAsync(Guid rowId, CancellationToken ct = default) => inner.HasPlantsOnRowAsync(rowId, ct);
        public Task<bool> HasActivePlantsOnRowAsync(Guid rowId, CancellationToken ct = default) => inner.HasActivePlantsOnRowAsync(rowId, ct);
        public Task<bool> HasAnyPlantByPositionIdAsync(Guid plantPositionId, CancellationToken ct = default) => inner.HasAnyPlantByPositionIdAsync(plantPositionId, ct);
        public Task<HashSet<Guid>> GetPositionIdsWithPlantsByRowIdAsync(Guid rowId, CancellationToken ct = default) => inner.GetPositionIdsWithPlantsByRowIdAsync(rowId, ct);
        public void SetOriginalRowVersion(Plant plant, byte[] rowVersion) => inner.SetOriginalRowVersion(plant, rowVersion);

        public async Task AddAsync(Plant plant, CancellationToken ct = default)
        {
            await inner.AddAsync(plant, ct);
            state.AddedCount++;
            if (state.AddedCount >= failOnAddCount)
            {
                throw new InvalidOperationException("Simulated mid-transaction failure after staging plants.");
            }
        }
    }

    private sealed class OverflowOrDriftPlantQueries(
        IPlantQueries inner,
        long simulatedScalarCount,
        bool simulateProjectionOverflow) : IPlantQueries
    {
        public Task<PlantOpenTasksSnapshotDto> GetOpenTasksSnapshotAsync(Guid plantId, CancellationToken ct = default) => inner.GetOpenTasksSnapshotAsync(plantId, ct);
        public Task<MasterDataStatus?> GetVarietyStatusAsync(Guid varietyId, CancellationToken ct = default) => inner.GetVarietyStatusAsync(varietyId, ct);
        public Task<PlantDetailDto?> GetDetailAsync(Guid ownerId, Guid plantId, CancellationToken ct = default) => inner.GetDetailAsync(ownerId, plantId, ct);
        public Task<PlantPositionHistoryDto?> GetPositionHistoryAsync(Guid ownerId, Guid positionId, CancellationToken ct = default) => inner.GetPositionHistoryAsync(ownerId, positionId, ct);
        public Task<long> GetCandidatePositionCountByRowIdAsync(Guid orchardId, Guid zoneId, Guid rowId, CancellationToken ct = default) => Task.FromResult(simulatedScalarCount);
        public Task<long> GetTotalPositionCountByRowIdAsync(Guid orchardId, Guid zoneId, Guid rowId, CancellationToken ct = default) => inner.GetTotalPositionCountByRowIdAsync(orchardId, zoneId, rowId, ct);
        public Task<IReadOnlyList<PlantPositionSummaryDto>> GetPositionsInOrchardAsync(Guid orchardId, IReadOnlyList<Guid> positionIds, CancellationToken ct = default) => inner.GetPositionsInOrchardAsync(orchardId, positionIds, ct);
        public Task<IReadOnlyList<PositionPlantClassificationDto>> GetPositionClassificationAsync(Guid orchardId, IReadOnlyList<Guid> positionIds, CancellationToken ct = default) => inner.GetPositionClassificationAsync(orchardId, positionIds, ct);

        public async Task<IReadOnlyList<RowCandidatePositionsProjectionDto>> GetRowCandidatePositionsProjectionAsync(
            Guid orchardId, Guid zoneId, Guid rowId, int limit = 501, CancellationToken ct = default)
        {
            if (!simulateProjectionOverflow)
            {
                return await inner.GetRowCandidatePositionsProjectionAsync(orchardId, zoneId, rowId, limit, ct);
            }

            return Enumerable.Range(1, 501)
                .Select(i => new RowCandidatePositionsProjectionDto(Guid.NewGuid(), i.ToString(CultureInfo.InvariantCulture), false))
                .ToList();
        }
    }

    private sealed class ReadOnlySqlCommandObserver : DbCommandInterceptor
    {
        public List<string> DmlStatements { get; } = [];

        public void Reset() => DmlStatements.Clear();

        private void RecordIfDml(DbCommand command)
        {
            var sql = command.CommandText;
            if (sql.Contains("PasswordResetDeliveries", StringComparison.OrdinalIgnoreCase) ||
                sql.Contains("__EFMigrationsHistory", StringComparison.OrdinalIgnoreCase) ||
                sql.Contains("RefreshTokens", StringComparison.OrdinalIgnoreCase) ||
                sql.Contains("Users", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (System.Text.RegularExpressions.Regex.IsMatch(
                sql,
                @"\b(INSERT\s+INTO|UPDATE\s+\[|DELETE\s+FROM|MERGE\s+INTO)\b",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            {
                DmlStatements.Add(sql);
            }
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            RecordIfDml(command);
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            RecordIfDml(command);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<object> result,
            CancellationToken cancellationToken = default)
        {
            RecordIfDml(command);
            return base.ScalarExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    private sealed class SqlBudgetObserver : DbCommandInterceptor
    {
        public List<string> Commands { get; } = [];
        public List<int> TopBounds { get; } = [];

        public void Reset()
        {
            Commands.Clear();
            TopBounds.Clear();
        }

        public override ValueTask<DbDataReader> ReaderExecutedAsync(
            DbCommand command,
            CommandExecutedEventData eventData,
            DbDataReader result,
            CancellationToken cancellationToken = default)
        {
            if (!IsInfrastructureQuery(command.CommandText))
            {
                Commands.Add(command.CommandText);
                var match = System.Text.RegularExpressions.Regex.Match(
                    command.CommandText,
                    @"TOP\s*\((@\w+)\)",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                if (match.Success)
                {
                    var paramName = match.Groups[1].Value;
                    foreach (DbParameter p in command.Parameters)
                    {
                        if (string.Equals(p.ParameterName, paramName, StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(p.ParameterName, paramName.TrimStart('@'), StringComparison.OrdinalIgnoreCase))
                        {
                            if (p.Value is int intVal)
                            {
                                TopBounds.Add(intVal);
                            }
                            else if (int.TryParse(p.Value?.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
                            {
                                TopBounds.Add(parsed);
                            }

                            break;
                        }
                    }
                }
            }

            return base.ReaderExecutedAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<object?> ScalarExecutedAsync(
            DbCommand command,
            CommandExecutedEventData eventData,
            object? result,
            CancellationToken cancellationToken = default)
        {
            if (!IsInfrastructureQuery(command.CommandText))
            {
                Commands.Add(command.CommandText);
            }

            return base.ScalarExecutedAsync(command, eventData, result, cancellationToken);
        }

        private static bool IsInfrastructureQuery(string sql) =>
            sql.Contains("PasswordResetDeliveries", StringComparison.OrdinalIgnoreCase) ||
            sql.Contains("__EFMigrationsHistory", StringComparison.OrdinalIgnoreCase) ||
            sql.Contains("sp_getapplock", StringComparison.OrdinalIgnoreCase) ||
            sql.Contains("CooperativeRepresentative", StringComparison.OrdinalIgnoreCase);
    }
}
