using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Interfaces;
#if !NAME_KEY_DROP
using HQSCare.Application.Common.Helpers;
#endif
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Persistence.Repositories;
using HQSCare.Infrastructure.Persistence.Services;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.ParityGaps;

public sealed partial class SliceI2PositionsMapRegHistoryParityGapTests
{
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

        var newCoords = new PositionCoordinates(105.725, 10.025);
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
            new CorrectPlantPositionCoordinatesRequest(new PositionCoordinates(105.725, 10.025), Convert.ToBase64String(_mismatchedRowVersionBytes)));
        await AssertProblemDetailsCodeAsync(staleResp, HttpStatusCode.Conflict, PlantPositionErrors.ConcurrencyConflict.Code);

        using var outOfZoneResp = await client.PatchAsJsonAsync(
            $"{baseUrl}/{pos.Id}",
            new CorrectPlantPositionCoordinatesRequest(new PositionCoordinates(105.78, 10.08), pos.RowVersion));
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
                new CorrectPlantPositionCoordinatesRequest(new PositionCoordinates(105.73, 10.03), Convert.ToBase64String(new byte[8])));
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
            new CorrectPlantPositionCoordinatesRequest(new PositionCoordinates(105.73, 10.03), Convert.ToBase64String(new byte[8])));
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
        using var patchFz = await clientA.PatchAsJsonAsync($"{foreignZoneBase}/{posBId}", new CorrectPlantPositionCoordinatesRequest(new PositionCoordinates(105.73, 10.03), posBRowVersion));
        await AssertProblemDetailsCodeAsync(patchFz, HttpStatusCode.NotFound, ZoneErrors.NotFoundCode);

        // Foreign Row B across all 4 endpoints -> 404 PlantingRow.NotFound (masks Plant on Row B)
        var foreignRowBase = PositionsBaseRoute(orchardA.Id, zoneA.Id, rowB.Id);
        using var getFr = await clientA.GetAsync(foreignRowBase);
        await AssertProblemDetailsCodeAsync(getFr, HttpStatusCode.NotFound, PlantingRowErrors.NotFoundCode);
        using var prevFr = await clientA.PostAsJsonAsync($"{foreignRowBase}/preview", new PreviewPlantPositionsRequest("Generate", 2));
        await AssertProblemDetailsCodeAsync(prevFr, HttpStatusCode.NotFound, PlantingRowErrors.NotFoundCode);
        using var cfgFr = await clientA.PostAsJsonAsync(foreignRowBase, new ConfigurePlantPositionsRequest("Generate", 2, new string('A', 43)));
        await AssertProblemDetailsCodeAsync(cfgFr, HttpStatusCode.NotFound, PlantingRowErrors.NotFoundCode);
        using var patchFr = await clientA.PatchAsJsonAsync($"{foreignRowBase}/{posBId}", new CorrectPlantPositionCoordinatesRequest(new PositionCoordinates(105.73, 10.03), posBRowVersion));
        await AssertProblemDetailsCodeAsync(patchFr, HttpStatusCode.NotFound, PlantingRowErrors.NotFoundCode);

        // Foreign Position B on owned Row A -> 404 PlantPosition.NotFound
        var ownedBase = PositionsBaseRoute(orchardA.Id, zoneA.Id, rowA.Id);
        using var patchForeignPos = await clientA.PatchAsJsonAsync($"{ownedBase}/{posBId}", new CorrectPlantPositionCoordinatesRequest(new PositionCoordinates(105.73, 10.03), posARowVersion));
        await AssertProblemDetailsCodeAsync(patchForeignPos, HttpStatusCode.NotFound, PlantPositionErrors.NotFoundCode);

        // Random missing GUIDs for Zone, Row, Position across all 4 endpoints
        var missingZoneBase = PositionsBaseRoute(orchardA.Id, Guid.NewGuid(), rowA.Id);
        using var mGetZ = await clientA.GetAsync(missingZoneBase);
        await AssertProblemDetailsCodeAsync(mGetZ, HttpStatusCode.NotFound, ZoneErrors.NotFoundCode);
        using var mPrevZ = await clientA.PostAsJsonAsync($"{missingZoneBase}/preview", new PreviewPlantPositionsRequest("Generate", 1));
        await AssertProblemDetailsCodeAsync(mPrevZ, HttpStatusCode.NotFound, ZoneErrors.NotFoundCode);
        using var mCfgZ = await clientA.PostAsJsonAsync(missingZoneBase, new ConfigurePlantPositionsRequest("Generate", 1, new string('A', 43)));
        await AssertProblemDetailsCodeAsync(mCfgZ, HttpStatusCode.NotFound, ZoneErrors.NotFoundCode);
        using var mPatchZ = await clientA.PatchAsJsonAsync($"{missingZoneBase}/{posAId}", new CorrectPlantPositionCoordinatesRequest(new PositionCoordinates(105.73, 10.03), posARowVersion));
        await AssertProblemDetailsCodeAsync(mPatchZ, HttpStatusCode.NotFound, ZoneErrors.NotFoundCode);

        var missingRowBase = PositionsBaseRoute(orchardA.Id, zoneA.Id, Guid.NewGuid());
        using var mGetR = await clientA.GetAsync(missingRowBase);
        await AssertProblemDetailsCodeAsync(mGetR, HttpStatusCode.NotFound, PlantingRowErrors.NotFoundCode);
        using var mPrevR = await clientA.PostAsJsonAsync($"{missingRowBase}/preview", new PreviewPlantPositionsRequest("Generate", 1));
        await AssertProblemDetailsCodeAsync(mPrevR, HttpStatusCode.NotFound, PlantingRowErrors.NotFoundCode);
        using var mCfgR = await clientA.PostAsJsonAsync(missingRowBase, new ConfigurePlantPositionsRequest("Generate", 1, new string('A', 43)));
        await AssertProblemDetailsCodeAsync(mCfgR, HttpStatusCode.NotFound, PlantingRowErrors.NotFoundCode);
        using var mPatchR = await clientA.PatchAsJsonAsync($"{missingRowBase}/{posAId}", new CorrectPlantPositionCoordinatesRequest(new PositionCoordinates(105.73, 10.03), posARowVersion));
        await AssertProblemDetailsCodeAsync(mPatchR, HttpStatusCode.NotFound, PlantingRowErrors.NotFoundCode);

        using var mPatchPos = await clientA.PatchAsJsonAsync($"{ownedBase}/{Guid.NewGuid()}", new CorrectPlantPositionCoordinatesRequest(new PositionCoordinates(105.73, 10.03), posARowVersion));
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
            new CorrectPlantPositionCoordinatesRequest(new PositionCoordinates(105.725, 10.025), pos.RowVersion));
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
        using var badRv = await client.PatchAsJsonAsync($"{baseUrl}/{posGuid}", new CorrectPlantPositionCoordinatesRequest(new PositionCoordinates(105.73, 10.03), "invalid"));
        await AssertValidationProblemAsync(badRv, ("rowVersion", "PlantPosition.RowVersion.InvalidFormat"));

        foreach (var blank in _blankStrings)
        {
            using var blankRv = await client.PatchAsJsonAsync($"{baseUrl}/{posGuid}", new CorrectPlantPositionCoordinatesRequest(new PositionCoordinates(105.73, 10.03), blank));
            await AssertValidationProblemAsync(blankRv,
                ("rowVersion", "PlantPosition.RowVersion.Required"),
                ("rowVersion", "PlantPosition.RowVersion.InvalidFormat"));
        }

        using var lonOutOfRange = await client.PatchAsJsonAsync($"{baseUrl}/{posGuid}", new CorrectPlantPositionCoordinatesRequest(new PositionCoordinates(181, 10.03), Convert.ToBase64String(new byte[8])));
        await AssertValidationProblemAsync(lonOutOfRange, (null, "PlantPosition.Coordinates.LongitudeOutOfRange"));

        using var latOutOfRange = await client.PatchAsJsonAsync($"{baseUrl}/{posGuid}", new CorrectPlantPositionCoordinatesRequest(new PositionCoordinates(105.73, -91), Convert.ToBase64String(new byte[8])));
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
            new CorrectPlantPositionCoordinatesRequest(new PositionCoordinates(105.73, 10.03), Convert.ToBase64String(new byte[8])));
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
                new CorrectPlantPositionCoordinatesRequest(new PositionCoordinates(105.725, 10.025), pos1.RowVersion));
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
}
