using System.Data.Common;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Plants;
using HQSCare.Application.Features.Plants.Contracts;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Repositories;
using HQSCare.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.ParityGaps;

[TestFixture]
public sealed partial class SliceI2PositionsMapRegHistoryParityGapTests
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
        public Task<PlantOpenTasksSnapshotResponse> GetOpenTasksSnapshotAsync(Guid plantId, CancellationToken ct = default) => inner.GetOpenTasksSnapshotAsync(plantId, ct);
        public Task<MasterDataStatus?> GetVarietyStatusAsync(Guid varietyId, CancellationToken ct = default) => inner.GetVarietyStatusAsync(varietyId, ct);
        public Task<PlantDetailResponse?> GetDetailAsync(Guid ownerId, Guid plantId, CancellationToken ct = default) => inner.GetDetailAsync(ownerId, plantId, ct);
        public Task<PlantPositionHistoryResponse?> GetPositionHistoryAsync(Guid ownerId, Guid positionId, CancellationToken ct = default) => inner.GetPositionHistoryAsync(ownerId, positionId, ct);
        public Task<long> GetCandidatePositionCountByRowIdAsync(Guid orchardId, Guid zoneId, Guid rowId, CancellationToken ct = default) => Task.FromResult(simulatedScalarCount);
        public Task<long> GetTotalPositionCountByRowIdAsync(Guid orchardId, Guid zoneId, Guid rowId, CancellationToken ct = default) => inner.GetTotalPositionCountByRowIdAsync(orchardId, zoneId, rowId, ct);
        public Task<IReadOnlyList<PlantPositionSummaryResponse>> GetPositionsInOrchardAsync(Guid orchardId, IReadOnlyList<Guid> positionIds, CancellationToken ct = default) => inner.GetPositionsInOrchardAsync(orchardId, positionIds, ct);
        public Task<IReadOnlyList<PositionPlantClassificationResponse>> GetPositionClassificationAsync(Guid orchardId, IReadOnlyList<Guid> positionIds, CancellationToken ct = default) => inner.GetPositionClassificationAsync(orchardId, positionIds, ct);

        public async Task<IReadOnlyList<RowCandidatePositionsProjectionResponse>> GetRowCandidatePositionsProjectionAsync(
            Guid orchardId, Guid zoneId, Guid rowId, int limit = 501, CancellationToken ct = default)
        {
            if (!simulateProjectionOverflow)
            {
                return await inner.GetRowCandidatePositionsProjectionAsync(orchardId, zoneId, rowId, limit, ct);
            }

            return Enumerable.Range(1, 501)
                .Select(i => new RowCandidatePositionsProjectionResponse(Guid.NewGuid(), i.ToString(CultureInfo.InvariantCulture), false))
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
