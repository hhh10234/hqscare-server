using System.Collections.Concurrent;
using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.OrchardMap;
using HQSCare.Application.Features.OrchardMap.DTOs;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Orchards.DTOs;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Services;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.ParityGaps;

[TestFixture]
public sealed class SliceI5SpatialSummaryAndSearchDeltaIntegrationTests
{
    private static readonly JsonSerializerOptions _jsonOptions = CreateEnumJsonOptions();
    private static readonly GeometryFactory _geometryFactory = new(new PrecisionModel(), 4326);
    private static readonly Regex _hex32Regex = new("^[0-9a-f]{32}$", RegexOptions.Compiled);
    private static readonly Regex _topParamRegex = new(@"TOP\s*\((@\w+)\)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex _topLiteralRegex = new(@"TOP\s*\((\d+)\)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly OrchardObjectType[] _zoneObjectTypeOnly = [OrchardObjectType.Zone];
    private static readonly OrchardObjectType[] _rowObjectTypeOnly = [OrchardObjectType.Row];
    private static readonly OrchardObjectType[] _positionObjectTypeOnly = [OrchardObjectType.Position];
    private static readonly OrchardObjectType[] _plantObjectTypeOnly = [OrchardObjectType.Plant];
    private static readonly PlantLifecycleStatus[] _activeLifecycleOnly = [PlantLifecycleStatus.Active];

    private CustomWebApplicationFactory _factory = null!;
    private HttpClient _client = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        _factory = new CustomWebApplicationFactory(
            redisKeyPrefix: $"w3-i5-{Guid.NewGuid():N}"[..15],
            permitLimit: 10000);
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
    public void OneTimeTearDown()
    {
        _factory.Dispose();
    }

    // -------------------------------------------------------------------------
    // Part 1: UC-042 Search Delta Parity Gaps (IT-SRC-023 .. IT-SRC-024)
    // -------------------------------------------------------------------------

    [Test]
    public async Task IT_SRC_023_Search_StandaloneIsEmptyPositionFruitTypeValidationNormalizationAndRepeatedKeys()
    {
        var (token, orchardId, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        var suffix = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var today = PlantSpatialSeeder.VietnamToday();

        var durianCode = $"DUR_{suffix}";
        var max50Prefix = $"F{suffix}_";
        var max50FruitCode = max50Prefix + new string('A', 50 - max50Prefix.Length);

        Guid zoneId;
        Guid pos1Id;
        Guid pos2Id;
        Guid pos3Id;
        Guid plant1Id;
        Guid plant3Id;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var ftDurian = FruitType.Create($"Durian {suffix}");
            var ftMax50 = FruitType.Create($"Fruit Max 50 {suffix}");
            var varDurian = Variety.Create(ftDurian.Id, $"Ri6 {suffix}");
            var varMax50 = Variety.Create(ftMax50.Id, $"Max50 Variety {suffix}");

            var zoneLegacyCode = "ZN-01";
            var zone = Zone.Create(orchardId, "Zone 1", CreateNtsPolygon(105.71, 10.01, 105.79, 10.09));
            var rowLegacyCode = "ROW-01";
            var row = PlantingRow.Create(zone.Id, "Row 1", CreateNtsLineString(105.72, 10.02, 105.78, 10.02));
            var pos1 = PlantPosition.Create(row.Id, 1, CreateNtsPoint(105.72, 10.02));
            var pos2 = PlantPosition.Create(row.Id, 2, CreateNtsPoint(105.74, 10.02));
            var pos3 = PlantPosition.Create(row.Id, 3, CreateNtsPoint(105.76, 10.02));

            var plant1 = Plant.Create(pos1.Id, varDurian.Id, today.AddDays(-20), today).Value;
            var plant3 = Plant.Create(pos3.Id, varMax50.Id, today.AddDays(-10), today).Value;

            await db.FruitTypes.AddRangeAsync(ftDurian, ftMax50);
            db.Entry(ftDurian).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize(durianCode);
            db.Entry(ftMax50).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize(max50FruitCode);
            await db.Varieties.AddRangeAsync(varDurian, varMax50);
            db.Entry(varDurian).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VR_DUR_{suffix}");
            db.Entry(varMax50).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VR_M50_{suffix}");
            db.Zones.Add(zone);
            db.Entry(zone).Property<string>("ZoneCode").CurrentValue = zoneLegacyCode;
            db.PlantingRows.Add(row);
            db.Entry(row).Property<string>("RowCode").CurrentValue = rowLegacyCode;
            await db.PlantPositions.AddRangeAsync(pos1, pos2, pos3);
            await db.Plants.AddRangeAsync(plant1, plant3);
            await db.SaveChangesAsync();

            zoneId = zone.Id;
            pos1Id = pos1.Id;
            pos2Id = pos2.Id;
            pos3Id = pos3.Id;
            plant1Id = plant1.Id;
            plant3Id = plant3.Id;
        }

        using var ownerClient = CreateAuthorizedClient(token);

        // (a) Standalone isEmptyPosition=true
        using var emptyRes = await ownerClient.GetAsync("/api/orchardmap/search?isEmptyPosition=true");
        Assert.That(emptyRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var emptyDto = await emptyRes.Content.ReadFromJsonAsync<MapSearchResultDto>(_jsonOptions);

        // (b) Standalone isEmptyPosition=false
        using var occupiedRes = await ownerClient.GetAsync("/api/orchardmap/search?isEmptyPosition=false");
        Assert.That(occupiedRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var occupiedDto = await occupiedRes.Content.ReadFromJsonAsync<MapSearchResultDto>(_jsonOptions);

        // (c) Standalone untrimmed lowercase fruitType -> trimmed + normalized uppercase
        var untrimmedLowerFruit = $"  {durianCode.ToLowerInvariant()}  ";
        using var normRes = await ownerClient.GetAsync($"/api/orchardmap/search?fruitType={Uri.EscapeDataString(untrimmedLowerFruit)}");
        Assert.That(normRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var normDto = await normRes.Content.ReadFromJsonAsync<MapSearchResultDto>(_jsonOptions);

        // (d) Boundary 50-char fruitType
        using var len50Res = await ownerClient.GetAsync($"/api/orchardmap/search?fruitType={Uri.EscapeDataString(max50FruitCode)}");
        Assert.That(len50Res.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var len50Dto = await len50Res.Content.ReadFromJsonAsync<MapSearchResultDto>(_jsonOptions);

        // (e) 51-char fruitType -> 400 OrchardMap.FruitType.TooLong
        var len51Fruit = new string('B', 51);
        using var len51Res = await ownerClient.GetAsync($"/api/orchardmap/search?fruitType={Uri.EscapeDataString(len51Fruit)}");
        await AssertValidationProblemAsync(len51Res, "fruitType", OrchardMapValidationCodes.FruitTypeTooLong);

        // (f) Invalid bool -> 400 Common.InvalidInputType
        using var badBoolRes = await ownerClient.GetAsync("/api/orchardmap/search?isEmptyPosition=invalid-bool");
        await AssertValidationProblemAsync(badBoolRes, "isEmptyPosition", "Common.InvalidInputType");

        // (g) Repeated array query keys combined with valid zoneId criterion
        using var repeatedRes = await ownerClient.GetAsync($"/api/orchardmap/search?zoneId={zoneId}&objectTypes=Position&objectTypes=Plant");
        Assert.That(repeatedRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var repeatedDto = await repeatedRes.Content.ReadFromJsonAsync<MapSearchResultDto>(_jsonOptions);

        // Standalone objectTypes without criteria still rejects with OrchardMap.SearchTerm.Required
        using var objectTypesOnlyRes = await ownerClient.GetAsync("/api/orchardmap/search?objectTypes=Position");
        await AssertValidationProblemAsync(objectTypesOnlyRes, null, OrchardMapValidationCodes.SearchTermRequired);

        Assert.Multiple(() =>
        {
            Assert.That(emptyDto!.HasBoundary, Is.True);
            Assert.That(emptyDto.Zones, Is.Empty);
            Assert.That(emptyDto.Rows, Is.Empty);
            Assert.That(emptyDto.Plants, Is.Empty);
            Assert.That(emptyDto.Positions.Select(static p => p.Id), Is.EqualTo((Guid[])[ pos2Id ]));
            Assert.That(emptyDto.Positions[0].CurrentPlant, Is.Null);

            Assert.That(occupiedDto!.Zones, Is.Empty);
            Assert.That(occupiedDto.Rows, Is.Empty);
            Assert.That(occupiedDto.Plants, Is.Empty);
            Assert.That(occupiedDto.Positions.Select(static p => p.Id), Is.EqualTo((Guid[])[ pos1Id, pos3Id ]));
            Assert.That(occupiedDto.Positions.All(static p => p.CurrentPlant is not null), Is.True);

            Assert.That(normDto!.Zones, Is.Empty);
            Assert.That(normDto.Rows, Is.Empty);
            Assert.That(normDto.Positions, Is.Empty);
            Assert.That(normDto.Plants.Select(static p => p.Id), Is.EqualTo((Guid[])[ plant1Id ]));

            Assert.That(len50Dto!.Plants.Select(static p => p.Id), Is.EqualTo((Guid[])[ plant3Id ]));

            Assert.That(repeatedDto!.Zones, Is.Empty);
            Assert.That(repeatedDto.Rows, Is.Empty);
            Assert.That(repeatedDto.Positions.Select(static p => p.Id), Is.EqualTo((Guid[])[ pos1Id, pos2Id, pos3Id ]));
            Assert.That(repeatedDto.Plants.Select(static p => p.Id), Is.EqualTo((Guid[])[ plant1Id, plant3Id ]));
        });
    }

    [Test]
    public async Task IT_SRC_024_Search_FruitTypeFilteringEmptinessScopingAndConjunctiveAnd()
    {
        var (token, orchardId, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        var suffix = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var today = PlantSpatialSeeder.VietnamToday();

        var durianCode = $"DUR_{suffix}";
        var mangoCode = $"MNG_{suffix}";

        Guid pos1Id;
        Guid pos2Id;
        Guid pos3Id;
        Guid pos4Id;
        Guid activeDurianId;
        Guid removedDurianId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var ftDurian = FruitType.Create($"Durian {suffix}");
            var ftMango = FruitType.Create($"Mango {suffix}");
            var varDur1 = Variety.Create(ftDurian.Id, $"Ri6 {suffix}");
            var varDur2 = Variety.Create(ftDurian.Id, $"Monthong {suffix}");
            var varMango = Variety.Create(ftMango.Id, $"Cat Hoa Loc {suffix}");

            var zoneLegacyCode = "ZN-01";
            var zone = Zone.Create(orchardId, "Zone 1", CreateNtsPolygon(105.71, 10.01, 105.79, 10.09));
            var rowLegacyCode = "ROW-01";
            var row = PlantingRow.Create(zone.Id, "Row 1", CreateNtsLineString(105.72, 10.02, 105.78, 10.02));
            var pos1 = PlantPosition.Create(row.Id, 1, CreateNtsPoint(105.72, 10.02));
            var pos2 = PlantPosition.Create(row.Id, 2, CreateNtsPoint(105.74, 10.02));
            var pos3 = PlantPosition.Create(row.Id, 3, CreateNtsPoint(105.76, 10.02));
            var pos4 = PlantPosition.Create(row.Id, 4, CreateNtsPoint(105.78, 10.02));

            var activeDurian = Plant.Create(pos1.Id, varDur1.Id, today.AddDays(-30), today).Value;
            var removedDurian = Plant.CreateHistorical(
                pos2.Id,
                varDur2.Id,
                today.AddDays(-25),
                PlantLifecycleStatus.Removed,
                today.AddDays(-5),
                today,
                "Removed for replanting").Value;
            var activeMango = Plant.Create(pos3.Id, varMango.Id, today.AddDays(-20), today).Value;

            await db.FruitTypes.AddRangeAsync(ftDurian, ftMango);
            db.Entry(ftDurian).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize(durianCode);
            db.Entry(ftMango).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize(mangoCode);
            await db.Varieties.AddRangeAsync(varDur1, varDur2, varMango);
            db.Entry(varDur1).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VD1_{suffix}");
            db.Entry(varDur2).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VD2_{suffix}");
            db.Entry(varMango).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VM1_{suffix}");
            db.Zones.Add(zone);
            db.Entry(zone).Property<string>("ZoneCode").CurrentValue = zoneLegacyCode;
            db.PlantingRows.Add(row);
            db.Entry(row).Property<string>("RowCode").CurrentValue = rowLegacyCode;
            await db.PlantPositions.AddRangeAsync(pos1, pos2, pos3, pos4);
            await db.Plants.AddRangeAsync(activeDurian, removedDurian, activeMango);
            await db.SaveChangesAsync();

            pos1Id = pos1.Id;
            pos2Id = pos2.Id;
            pos3Id = pos3.Id;
            pos4Id = pos4.Id;
            activeDurianId = activeDurian.Id;
            removedDurianId = removedDurian.Id;
        }

        using var ownerClient = CreateAuthorizedClient(token);

        // Step 2: fruitType=DURIAN -> active + ended Durian plants only
        using var durianRes = await ownerClient.GetAsync($"/api/orchardmap/search?fruitType={Uri.EscapeDataString(durianCode)}");
        Assert.That(durianRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var durianDto = await durianRes.Content.ReadFromJsonAsync<MapSearchResultDto>(_jsonOptions);

        // Step 3: isEmptyPosition=true -> Pos2 (terminal Removed plant) and Pos4 (unplanted)
        using var emptyRes = await ownerClient.GetAsync("/api/orchardmap/search?isEmptyPosition=true");
        Assert.That(emptyRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var emptyDto = await emptyRes.Content.ReadFromJsonAsync<MapSearchResultDto>(_jsonOptions);

        // Step 4: isEmptyPosition=false -> Pos1 and Pos3 (active plants only)
        using var occupiedRes = await ownerClient.GetAsync("/api/orchardmap/search?isEmptyPosition=false");
        Assert.That(occupiedRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var occupiedDto = await occupiedRes.Content.ReadFromJsonAsync<MapSearchResultDto>(_jsonOptions);

        // Step 5: unknown fruitType -> 200 OK with empty groups (never 404 on search)
        using var unknownRes = await ownerClient.GetAsync($"/api/orchardmap/search?fruitType=UNKNOWN_FRUIT_{suffix}");
        Assert.That(unknownRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var unknownDto = await unknownRes.Content.ReadFromJsonAsync<MapSearchResultDto>(_jsonOptions);

        // Step 6: conflicting AND conjunction fruitType=DURIAN & isEmptyPosition=true -> all groups empty
        using var conflictRes = await ownerClient.GetAsync($"/api/orchardmap/search?fruitType={Uri.EscapeDataString(durianCode)}&isEmptyPosition=true");
        Assert.That(conflictRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var conflictDto = await conflictRes.Content.ReadFromJsonAsync<MapSearchResultDto>(_jsonOptions);

        Assert.Multiple(() =>
        {
            Assert.That(durianDto!.Zones, Is.Empty);
            Assert.That(durianDto.Rows, Is.Empty);
            Assert.That(durianDto.Positions, Is.Empty);
            Assert.That(durianDto.Plants.Select(static p => p.Id), Is.EquivalentTo((Guid[])[ activeDurianId, removedDurianId ]));

            Assert.That(emptyDto!.Plants, Is.Empty);
            Assert.That(emptyDto.Positions.Select(static p => p.Id), Is.EqualTo((Guid[])[ pos2Id, pos4Id ]));
            Assert.That(emptyDto.Positions.All(static p => p.CurrentPlant is null), Is.True);

            Assert.That(occupiedDto!.Plants, Is.Empty);
            Assert.That(occupiedDto.Positions.Select(static p => p.Id), Is.EqualTo((Guid[])[ pos1Id, pos3Id ]));
            Assert.That(occupiedDto.Positions.All(static p => p.CurrentPlant is not null), Is.True);

            Assert.That(unknownDto!.HasBoundary, Is.True);
            Assert.That(unknownDto.Zones, Is.Empty);
            Assert.That(unknownDto.Rows, Is.Empty);
            Assert.That(unknownDto.Positions, Is.Empty);
            Assert.That(unknownDto.Plants, Is.Empty);
            Assert.That(unknownDto.TruncatedTypes, Is.Empty);

            Assert.That(conflictDto!.HasBoundary, Is.True);
            Assert.That(conflictDto.Zones, Is.Empty);
            Assert.That(conflictDto.Rows, Is.Empty);
            Assert.That(conflictDto.Positions, Is.Empty);
            Assert.That(conflictDto.Plants, Is.Empty);
        });
    }

    // -------------------------------------------------------------------------
    // Part 2: UC-044 Orchard Spatial Summary (IT-SUM-001 .. IT-SUM-016)
    // -------------------------------------------------------------------------

    [Test]
    public async Task IT_SUM_001_GetSpatialSummary_AuthenticationAndRoleAuthorization()
    {
        var (ownerToken, orchardId, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);

        // (a) Anonymous -> 401 Unauthorized
        using var anonRes = await _client.GetAsync($"/api/orchards/{orchardId}/spatial-summary");
        await AssertProblemDetailsAsync(anonRes, HttpStatusCode.Unauthorized, "Auth.Unauthorized");

        // (b) CooperativeRepresentative -> 403 Forbidden
        var (coopToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        using (var coopClient = CreateAuthorizedClient(coopToken))
        {
            using var coopRes = await coopClient.GetAsync($"/api/orchards/{orchardId}/spatial-summary");
            await AssertProblemDetailsAsync(coopRes, HttpStatusCode.Forbidden, "Auth.Forbidden");
        }

        // (c) OrchardOwner -> 200 OK
        using var ownerClient = CreateAuthorizedClient(ownerToken);
        using var ownerRes = await ownerClient.GetAsync($"/api/orchards/{orchardId}/spatial-summary");
        Assert.That(ownerRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var dto = await ownerRes.Content.ReadFromJsonAsync<OrchardSpatialSummaryDto>(_jsonOptions);

        Assert.Multiple(() =>
        {
            Assert.That(dto, Is.Not.Null);
            Assert.That(dto!.OrchardId, Is.EqualTo(orchardId));
            Assert.That(dto.HasBoundary, Is.True);
            Assert.That(dto.HasSpatialData, Is.False);
        });
    }

    [Test]
    public async Task IT_SUM_002_GetSpatialSummary_MultiTenantIdorMaskingAndInactiveOrchard()
    {
        var (ownerAToken, _, _) = await SetupOwnerAndOrchardAsync(withBoundary: true, active: true);
        var (_, foreignOrchardId, _) = await SetupOwnerAndOrchardAsync(withBoundary: true, active: true);
        var (ownerCToken, inactiveOrchardId, _) = await SetupOwnerAndOrchardAsync(withBoundary: true, active: false);

        using var ownerAClient = CreateAuthorizedClient(ownerAToken);

        // (a) Foreign orchard owned by OwnerB -> 404 MemberOrchard.NotFound
        using var foreignRes = await ownerAClient.GetAsync($"/api/orchards/{foreignOrchardId}/spatial-summary");
        await AssertProblemDetailsAsync(foreignRes, HttpStatusCode.NotFound, MemberOrchardErrors.NotFoundCode);

        // (b) Random absent orchard -> 404 MemberOrchard.NotFound
        using var missingRes = await ownerAClient.GetAsync($"/api/orchards/{Guid.NewGuid()}/spatial-summary");
        await AssertProblemDetailsAsync(missingRes, HttpStatusCode.NotFound, MemberOrchardErrors.NotFoundCode);

        // (c) Owned Inactive orchard -> 200 OK
        using var ownerCClient = CreateAuthorizedClient(ownerCToken);
        using var inactiveRes = await ownerCClient.GetAsync($"/api/orchards/{inactiveOrchardId}/spatial-summary");
        Assert.That(inactiveRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var dto = await inactiveRes.Content.ReadFromJsonAsync<OrchardSpatialSummaryDto>(_jsonOptions);

        Assert.Multiple(() =>
        {
            Assert.That(dto, Is.Not.Null);
            Assert.That(dto!.OrchardId, Is.EqualTo(inactiveOrchardId));
            Assert.That(dto.HasBoundary, Is.True);
        });
    }

    [Test]
    public async Task IT_SUM_003_GetSpatialSummary_Tier1UnconfiguredBoundaryAndForeignLookupPrecedence()
    {
        var (ownerAToken, unboundedOrchardId, _) = await SetupOwnerAndOrchardAsync(withBoundary: false);
        var (_, _, foreignZoneId, _) = await SetupOwnerOrchardAndZoneAsync();

        using var ownerAClient = CreateAuthorizedClient(ownerAToken);

        // Step 1: Tier 1 (unconfigured boundary) -> 200 OK short-circuit with zero metrics
        using var tier1Res = await ownerAClient.GetAsync($"/api/orchards/{unboundedOrchardId}/spatial-summary");
        Assert.That(tier1Res.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var tier1Dto = await tier1Res.Content.ReadFromJsonAsync<OrchardSpatialSummaryDto>(_jsonOptions);

        // Step 2: Foreign zone on unbounded orchard -> 404 Zone.NotFound precedes boundary short-circuit
        using var foreignZoneRes = await ownerAClient.GetAsync($"/api/orchards/{unboundedOrchardId}/spatial-summary?zoneId={foreignZoneId}");
        await AssertProblemDetailsAsync(foreignZoneRes, HttpStatusCode.NotFound, ZoneErrors.NotFoundCode);

        // Absent zoneId -> 404 Zone.NotFound
        using var absentZoneRes = await ownerAClient.GetAsync($"/api/orchards/{unboundedOrchardId}/spatial-summary?zoneId={Guid.NewGuid()}");
        await AssertProblemDetailsAsync(absentZoneRes, HttpStatusCode.NotFound, ZoneErrors.NotFoundCode);

        // Step 3: Non-existent fruitType -> 404 FruitType.NotFound precedes boundary short-circuit
        var missingFruit = $"NON_EXISTENT_{Guid.NewGuid():N}"[..30];
        using var absentFruitRes = await ownerAClient.GetAsync($"/api/orchards/{unboundedOrchardId}/spatial-summary?fruitType={missingFruit}");
        await AssertProblemDetailsAsync(absentFruitRes, HttpStatusCode.NotFound, FruitTypeErrors.NotFoundCode);

        Assert.Multiple(() =>
        {
            Assert.That(tier1Dto!.OrchardId, Is.EqualTo(unboundedOrchardId));
            Assert.That(tier1Dto.HasBoundary, Is.False);
            Assert.That(tier1Dto.HasSpatialData, Is.False);
            Assert.That(tier1Dto.PhysicalMetrics.TotalZones, Is.EqualTo(0));
            Assert.That(tier1Dto.PhysicalMetrics.TotalPlantingRows, Is.EqualTo(0));
            Assert.That(tier1Dto.PhysicalMetrics.TotalTreePositions, Is.EqualTo(0));
            Assert.That(tier1Dto.PhysicalMetrics.PhysicalOccupiedPositions, Is.EqualTo(0));
            Assert.That(tier1Dto.PhysicalMetrics.PhysicalEmptyPositions, Is.EqualTo(0));
            Assert.That(tier1Dto.PhysicalMetrics.PhysicalOccupancyRatePercentage, Is.EqualTo(0m));
            Assert.That(tier1Dto.FilteredPlantMetrics.MatchingActivePlantsCount, Is.EqualTo(0));
            Assert.That(tier1Dto.FilteredPlantMetrics.MatchingPlantsLifecycleBreakdown.TotalHistoricalPlantsCount, Is.EqualTo(0));
            Assert.That(tier1Dto.VarietyBreakdown, Is.Empty);
            Assert.That(tier1Dto.FruitTypeBreakdown, Is.Empty);
            Assert.That(tier1Dto.ZoneBreakdown, Is.Empty);
            Assert.That(tier1Dto.RowBreakdown, Is.Empty);
            Assert.That(tier1Dto.TotalZonesInScope, Is.EqualTo(0));
            Assert.That(tier1Dto.TotalRowsInScope, Is.EqualTo(0));
            Assert.That(tier1Dto.TotalVarietiesInScope, Is.EqualTo(0));
            Assert.That(tier1Dto.TotalFruitTypesInScope, Is.EqualTo(0));
            Assert.That(tier1Dto.IsZoneBreakdownTruncated, Is.False);
            Assert.That(tier1Dto.IsRowBreakdownTruncated, Is.False);
            Assert.That(tier1Dto.IsVarietyBreakdownTruncated, Is.False);
            Assert.That(tier1Dto.IsFruitTypeBreakdownTruncated, Is.False);
        });
    }

    [Test]
    public async Task IT_SUM_004_GetSpatialSummary_IntermediateEmptinessTiers2_3_And3b()
    {
        // Tier 2: valid boundary, 0 zones
        var (tokenT2, orchardT2Id, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);

        // Tier 3: valid boundary, 1 zone Z1, 0 rows
        var (tokenT3, orchardT3Id, z3Id, _) = await SetupOwnerOrchardAndZoneAsync();

        // Tier 3b: valid boundary, 1 zone Z1, 1 row R1, 0 positions
        var (tokenT3b, orchardT3bId, z3bId, r3bId, _, _) = await SetupOwnerOrchardZoneAndRowAsync();

        using var clientT2 = CreateAuthorizedClient(tokenT2);
        using var clientT3 = CreateAuthorizedClient(tokenT3);
        using var clientT3b = CreateAuthorizedClient(tokenT3b);

        using var resT2 = await clientT2.GetAsync($"/api/orchards/{orchardT2Id}/spatial-summary");
        using var resT3 = await clientT3.GetAsync($"/api/orchards/{orchardT3Id}/spatial-summary");
        using var resT3b = await clientT3b.GetAsync($"/api/orchards/{orchardT3bId}/spatial-summary?includeRowBreakdown=true");

        Assert.That(resT2.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(resT3.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(resT3b.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var dtoT2 = await resT2.Content.ReadFromJsonAsync<OrchardSpatialSummaryDto>(_jsonOptions);
        var dtoT3 = await resT3.Content.ReadFromJsonAsync<OrchardSpatialSummaryDto>(_jsonOptions);
        var dtoT3b = await resT3b.Content.ReadFromJsonAsync<OrchardSpatialSummaryDto>(_jsonOptions);

        Assert.Multiple(() =>
        {
            // Tier 2
            Assert.That(dtoT2!.HasBoundary, Is.True);
            Assert.That(dtoT2.HasSpatialData, Is.False);
            Assert.That(dtoT2.PhysicalMetrics.TotalZones, Is.EqualTo(0));
            Assert.That(dtoT2.ZoneBreakdown, Is.Empty);
            Assert.That(dtoT2.RowBreakdown, Is.Empty);
            Assert.That(dtoT2.VarietyBreakdown, Is.Empty);
            Assert.That(dtoT2.FruitTypeBreakdown, Is.Empty);

            // Tier 3
            Assert.That(dtoT3!.HasBoundary, Is.True);
            Assert.That(dtoT3.HasSpatialData, Is.True);
            Assert.That(dtoT3.PhysicalMetrics.TotalZones, Is.EqualTo(1));
            Assert.That(dtoT3.PhysicalMetrics.TotalPlantingRows, Is.EqualTo(0));
            Assert.That(dtoT3.TotalZonesInScope, Is.EqualTo(1));
            Assert.That(dtoT3.ZoneBreakdown, Has.Count.EqualTo(1));
            Assert.That(dtoT3.ZoneBreakdown[0].ZoneId, Is.EqualTo(z3Id));
            Assert.That(dtoT3.ZoneBreakdown[0].RowCount, Is.EqualTo(0));
            Assert.That(dtoT3.ZoneBreakdown[0].TotalPositions, Is.EqualTo(0));
            Assert.That(dtoT3.ZoneBreakdown[0].OccupiedPositions, Is.EqualTo(0));
            Assert.That(dtoT3.ZoneBreakdown[0].ActivePlantCount, Is.EqualTo(0));

            // Tier 3b
            Assert.That(dtoT3b!.HasSpatialData, Is.True);
            Assert.That(dtoT3b.PhysicalMetrics.TotalZones, Is.EqualTo(1));
            Assert.That(dtoT3b.PhysicalMetrics.TotalPlantingRows, Is.EqualTo(1));
            Assert.That(dtoT3b.PhysicalMetrics.TotalTreePositions, Is.EqualTo(0));
            Assert.That(dtoT3b.ZoneBreakdown, Has.Count.EqualTo(1));
            Assert.That(dtoT3b.ZoneBreakdown[0].ZoneId, Is.EqualTo(z3bId));
            Assert.That(dtoT3b.ZoneBreakdown[0].RowCount, Is.EqualTo(1));
            Assert.That(dtoT3b.ZoneBreakdown[0].TotalPositions, Is.EqualTo(0));
            Assert.That(dtoT3b.RowBreakdown, Has.Count.EqualTo(1));
            Assert.That(dtoT3b.RowBreakdown[0].RowId, Is.EqualTo(r3bId));
            Assert.That(dtoT3b.RowBreakdown[0].TotalPositions, Is.EqualTo(0));
            Assert.That(dtoT3b.RowBreakdown[0].OccupiedPositions, Is.EqualTo(0));
            Assert.That(dtoT3b.RowBreakdown[0].EmptyPositions, Is.EqualTo(0));
            Assert.That(dtoT3b.RowBreakdown[0].ActivePlantCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task IT_SUM_005_GetSpatialSummary_PhysicalDenominatorInvariant10Trees4A6B()
    {
        var (token, orchardId, zoneId, rowId, _, _) = await SetupOwnerOrchardZoneAndRowAsync();
        var suffix = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var today = PlantSpatialSeeder.VietnamToday();

        var durianCode = $"DUR_{suffix}";
        var mangoCode = $"MNG_{suffix}";
        Guid varietyAId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var ftDurian = FruitType.Create($"Durian {suffix}");
            var ftMango = FruitType.Create($"Mango {suffix}");
            var varietyA = Variety.Create(ftDurian.Id, $"Variety A {suffix}");
            var varietyB = Variety.Create(ftMango.Id, $"Variety B {suffix}");

            List<PlantPosition> positions = [];
            for (var i = 1; i <= 10; i++)
            {
                positions.Add(PlantPosition.Create(rowId, i, CreateNtsPoint(105.72 + (i * 0.001), 10.02 + (i * 0.001))));
            }

            List<Plant> plants = [];
            for (var i = 0; i < 10; i++)
            {
                var varietyId = i < 4 ? varietyA.Id : varietyB.Id;
                plants.Add(Plant.Create(positions[i].Id, varietyId, today.AddDays(-20), today).Value);
            }

            await db.FruitTypes.AddRangeAsync(ftDurian, ftMango);
            db.Entry(ftDurian).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize(durianCode);
            db.Entry(ftMango).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize(mangoCode);
            await db.Varieties.AddRangeAsync(varietyA, varietyB);
            db.Entry(varietyA).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VRA_{suffix}");
            db.Entry(varietyB).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VRB_{suffix}");
            await db.PlantPositions.AddRangeAsync(positions);
            await db.Plants.AddRangeAsync(plants);
            await db.SaveChangesAsync();

            varietyAId = varietyA.Id;
        }

        using var ownerClient = CreateAuthorizedClient(token);
        using var res = await ownerClient.GetAsync($"/api/orchards/{orchardId}/spatial-summary?varietyId={varietyAId}");
        Assert.That(res.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var dto = await res.Content.ReadFromJsonAsync<OrchardSpatialSummaryDto>(_jsonOptions);

        Assert.Multiple(() =>
        {
            Assert.That(dto!.PhysicalMetrics.TotalZones, Is.EqualTo(1));
            Assert.That(dto.PhysicalMetrics.TotalPlantingRows, Is.EqualTo(1));
            Assert.That(dto.PhysicalMetrics.TotalTreePositions, Is.EqualTo(10));
            Assert.That(dto.PhysicalMetrics.PhysicalOccupiedPositions, Is.EqualTo(10));
            Assert.That(dto.PhysicalMetrics.PhysicalEmptyPositions, Is.EqualTo(0));
            Assert.That(dto.PhysicalMetrics.PhysicalOccupancyRatePercentage, Is.EqualTo(100.00m));

            Assert.That(dto.FilteredPlantMetrics.MatchingActivePlantsCount, Is.EqualTo(4));
            Assert.That(dto.VarietyBreakdown, Has.Count.EqualTo(1));
            Assert.That(dto.VarietyBreakdown[0].VarietyId, Is.EqualTo(varietyAId));
            Assert.That(dto.VarietyBreakdown[0].ActivePlantCount, Is.EqualTo(4));
            Assert.That(dto.VarietyBreakdown[0].PercentageOfActivePlants, Is.EqualTo(40.00m));

            Assert.That(dto.FruitTypeBreakdown, Has.Count.EqualTo(1));
            Assert.That(dto.FruitTypeBreakdown[0].FruitTypeCode, Is.EqualTo(durianCode));
            Assert.That(dto.FruitTypeBreakdown[0].ActivePlantCount, Is.EqualTo(4));
            Assert.That(dto.FruitTypeBreakdown[0].PercentageOfActivePlants, Is.EqualTo(40.00m));
            Assert.That(dto.ZoneBreakdown[0].ZoneId, Is.EqualTo(zoneId));
            Assert.That(dto.ZoneBreakdown[0].OccupiedPositions, Is.EqualTo(10));
            Assert.That(dto.ZoneBreakdown[0].ActivePlantCount, Is.EqualTo(4));
        });
    }

    [Test]
    public async Task IT_SUM_006_GetSpatialSummary_LifecycleBreakdownAndReplacementHistory()
    {
        var (token, orchardId, _, rowId, _, _) = await SetupOwnerOrchardZoneAndRowAsync();
        var suffix = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var today = PlantSpatialSeeder.VietnamToday();

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var ft = FruitType.Create($"Durian {suffix}");
            var variety = Variety.Create(ft.Id, $"Ri6 {suffix}");

            var pos1 = PlantPosition.Create(rowId, 1, CreateNtsPoint(105.721, 10.021));
            var pos2 = PlantPosition.Create(rowId, 2, CreateNtsPoint(105.722, 10.022));
            var pos3 = PlantPosition.Create(rowId, 3, CreateNtsPoint(105.723, 10.023));

            var deadPos1 = Plant.CreateHistorical(pos1.Id, variety.Id, today.AddDays(-40), PlantLifecycleStatus.Dead, today.AddDays(-20), today, "Fungal wilt").Value;
            var replacementPos1 = Plant.ReplacePlant(deadPos1, variety.Id, today.AddDays(-10), today, oldPlantStatusReason: null, newPlantNotes: "Replaced dead tree").Value.newPlant;
            var removedPos2 = Plant.CreateHistorical(pos2.Id, variety.Id, today.AddDays(-35), PlantLifecycleStatus.Removed, today.AddDays(-15), today, "Thinned out").Value;
            var endedPos3 = Plant.CreateHistorical(pos3.Id, variety.Id, today.AddDays(-30), PlantLifecycleStatus.Ended, today.AddDays(-5), today, "Cycle complete").Value;

            db.FruitTypes.Add(ft);
            db.Entry(ft).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT_{suffix}");
            db.Varieties.Add(variety);
            db.Entry(variety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VR_{suffix}");
            await db.PlantPositions.AddRangeAsync(pos1, pos2, pos3);
            await db.Plants.AddRangeAsync(deadPos1, replacementPos1, removedPos2, endedPos3);
            await db.SaveChangesAsync();
        }

        using var ownerClient = CreateAuthorizedClient(token);
        using var res = await ownerClient.GetAsync($"/api/orchards/{orchardId}/spatial-summary");
        Assert.That(res.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var dto = await res.Content.ReadFromJsonAsync<OrchardSpatialSummaryDto>(_jsonOptions);

        Assert.Multiple(() =>
        {
            Assert.That(dto!.PhysicalMetrics.TotalTreePositions, Is.EqualTo(3));
            Assert.That(dto.PhysicalMetrics.PhysicalOccupiedPositions, Is.EqualTo(1));
            Assert.That(dto.PhysicalMetrics.PhysicalEmptyPositions, Is.EqualTo(2));
            Assert.That(dto.PhysicalMetrics.PhysicalOccupancyRatePercentage, Is.EqualTo(33.33m));

            Assert.That(dto.FilteredPlantMetrics.MatchingActivePlantsCount, Is.EqualTo(1));
            var lifecycle = dto.FilteredPlantMetrics.MatchingPlantsLifecycleBreakdown;
            Assert.That(lifecycle.ActiveCount, Is.EqualTo(1));
            Assert.That(lifecycle.DeadCount, Is.EqualTo(1));
            Assert.That(lifecycle.RemovedCount, Is.EqualTo(1));
            Assert.That(lifecycle.RemovedCount, Is.GreaterThan(0));
            Assert.That(lifecycle.EndedCount, Is.EqualTo(1));
            Assert.That(lifecycle.TotalHistoricalPlantsCount, Is.EqualTo(4));
        });
    }

    [Test]
    public async Task IT_SUM_007_GetSpatialSummary_FruitTypeIdentityVarietyCountAndPercentages()
    {
        var (token, orchardId, _, rowId, _, _) = await SetupOwnerOrchardZoneAndRowAsync();
        var suffix = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var today = PlantSpatialSeeder.VietnamToday();

        var durianCode = $"DURIAN_{suffix}";
        var mangoCode = $"MANGO_{suffix}";

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var ftDurian = FruitType.Create($"Durian {suffix}");
            var ftMango = FruitType.Create($"Mango {suffix}");
            var varRi6 = Variety.Create(ftDurian.Id, $"Ri6 {suffix}");
            var varMonthong = Variety.Create(ftDurian.Id, $"Monthong {suffix}");
            var varXoaiCat = Variety.Create(ftMango.Id, $"Xoai Cat {suffix}");

            var pos1 = PlantPosition.Create(rowId, 1, CreateNtsPoint(105.721, 10.021));
            var pos2 = PlantPosition.Create(rowId, 2, CreateNtsPoint(105.722, 10.022));
            var pos3 = PlantPosition.Create(rowId, 3, CreateNtsPoint(105.723, 10.023));

            var tree1 = Plant.Create(pos1.Id, varRi6.Id, today.AddDays(-20), today).Value;
            var tree2 = Plant.Create(pos2.Id, varMonthong.Id, today.AddDays(-20), today).Value;
            var tree3 = Plant.Create(pos3.Id, varXoaiCat.Id, today.AddDays(-20), today).Value;

            await db.FruitTypes.AddRangeAsync(ftDurian, ftMango);
            db.Entry(ftDurian).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize(durianCode);
            db.Entry(ftMango).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize(mangoCode);
            await db.Varieties.AddRangeAsync(varRi6, varMonthong, varXoaiCat);
            db.Entry(varRi6).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"RI6_{suffix}");
            db.Entry(varMonthong).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"MON_{suffix}");
            db.Entry(varXoaiCat).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"XOAI_{suffix}");
            await db.PlantPositions.AddRangeAsync(pos1, pos2, pos3);
            await db.Plants.AddRangeAsync(tree1, tree2, tree3);
            await db.SaveChangesAsync();
        }

        using var ownerClient = CreateAuthorizedClient(token);

        // Step 2: Unfiltered -> DURIAN (2 active, 2 varieties, 66.67%) & MANGO (1 active, 1 variety, 33.33%)
        using var unfilteredRes = await ownerClient.GetAsync($"/api/orchards/{orchardId}/spatial-summary");
        Assert.That(unfilteredRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var unfilteredDto = await unfilteredRes.Content.ReadFromJsonAsync<OrchardSpatialSummaryDto>(_jsonOptions);

        // Step 3: Filtered ?fruitType=DURIAN -> only DURIAN group, physicalOccupiedPositions stays 3
        using var filteredRes = await ownerClient.GetAsync($"/api/orchards/{orchardId}/spatial-summary?fruitType={Uri.EscapeDataString(durianCode)}");
        Assert.That(filteredRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var filteredDto = await filteredRes.Content.ReadFromJsonAsync<OrchardSpatialSummaryDto>(_jsonOptions);

        Assert.Multiple(() =>
        {
            Assert.That(unfilteredDto!.FruitTypeBreakdown, Has.Count.EqualTo(2));
            Assert.That(unfilteredDto.FruitTypeBreakdown[0].FruitTypeCode, Is.EqualTo(durianCode));
            Assert.That(unfilteredDto.FruitTypeBreakdown[0].ActivePlantCount, Is.EqualTo(2));
            Assert.That(unfilteredDto.FruitTypeBreakdown[0].VarietyCount, Is.EqualTo(2));
            Assert.That(unfilteredDto.FruitTypeBreakdown[0].PercentageOfActivePlants, Is.EqualTo(66.67m));

            Assert.That(unfilteredDto.FruitTypeBreakdown[1].FruitTypeCode, Is.EqualTo(mangoCode));
            Assert.That(unfilteredDto.FruitTypeBreakdown[1].ActivePlantCount, Is.EqualTo(1));
            Assert.That(unfilteredDto.FruitTypeBreakdown[1].VarietyCount, Is.EqualTo(1));
            Assert.That(unfilteredDto.FruitTypeBreakdown[1].PercentageOfActivePlants, Is.EqualTo(33.33m));

            Assert.That(filteredDto!.PhysicalMetrics.PhysicalOccupiedPositions, Is.EqualTo(3));
            Assert.That(filteredDto.PhysicalMetrics.PhysicalEmptyPositions, Is.EqualTo(0));
            Assert.That(filteredDto.FilteredPlantMetrics.MatchingActivePlantsCount, Is.EqualTo(2));
            Assert.That(filteredDto.FruitTypeBreakdown, Has.Count.EqualTo(1));
            Assert.That(filteredDto.FruitTypeBreakdown[0].FruitTypeCode, Is.EqualTo(durianCode));
            Assert.That(filteredDto.FruitTypeBreakdown[0].ActivePlantCount, Is.EqualTo(2));
            Assert.That(filteredDto.FruitTypeBreakdown[0].VarietyCount, Is.EqualTo(2));
            Assert.That(filteredDto.FruitTypeBreakdown[0].PercentageOfActivePlants, Is.EqualTo(66.67m));
        });
    }

    [Test]
    public async Task IT_SUM_008_GetSpatialSummary_LocateCriteriaForwardingToSearch()
    {
        var (token, orchardId, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        var suffix = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var today = PlantSpatialSeeder.VietnamToday();

        var durianCode = $"DURIAN_{suffix}";
        var mangoCode = $"MANGO_{suffix}";

        Guid z1Id;
        Guid r1Id;
        Guid v1Id;
        Guid[] z1EmptyPositionIds;
        Guid[] z1AllPositionIds;
        Guid[] z1AllPlantIds;
        Guid tree1Id;
        Guid tree2Id;
        Guid tree3Id;
        Guid tree4Id;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var ftDurian = FruitType.Create($"Durian {suffix}");
            var ftMango = FruitType.Create($"Mango {suffix}");
            var v1 = Variety.Create(ftDurian.Id, $"Ri6 {suffix}");
            var v2 = Variety.Create(ftDurian.Id, $"Monthong {suffix}");
            var v3 = Variety.Create(ftMango.Id, $"Cat Hoa Loc {suffix}");
            var v4 = Variety.Create(ftMango.Id, $"Cat Chu {suffix}");

            var z1LegacyCode = "ZN-01";
            var z1 = Zone.Create(orchardId, "Zone 1", CreateNtsPolygon(105.71, 10.01, 105.75, 10.09));
            var z2LegacyCode = "ZN-02";
            var z2 = Zone.Create(orchardId, "Zone 2", CreateNtsPolygon(105.76, 10.01, 105.79, 10.09));

            var r1LegacyCode = "ROW-01";
            var r1 = PlantingRow.Create(z1.Id, "Row 1", CreateNtsLineString(105.72, 10.02, 105.74, 10.02));
            var r2LegacyCode = "ROW-02";
            var r2 = PlantingRow.Create(z1.Id, "Row 2", CreateNtsLineString(105.72, 10.05, 105.74, 10.05));
            var r3LegacyCode = "ROW-03";
            var r3 = PlantingRow.Create(z2.Id, "Row 3", CreateNtsLineString(105.77, 10.02, 105.78, 10.02));
            var r4LegacyCode = "ROW-04";
            var r4 = PlantingRow.Create(z2.Id, "Row 4", CreateNtsLineString(105.77, 10.05, 105.78, 10.05));

            var z1R1Positions = Enumerable.Range(1, 5)
                .Select(i => PlantPosition.Create(r1.Id, i, CreateNtsPoint(105.72 + (i * 0.002), 10.02)))
                .ToArray();
            var z1R2Positions = Enumerable.Range(6, 5)
                .Select(i => PlantPosition.Create(r2.Id, i, CreateNtsPoint(105.72 + ((i - 5) * 0.002), 10.05)))
                .ToArray();
            var z2R3Positions = Enumerable.Range(11, 5)
                .Select(i => PlantPosition.Create(r3.Id, i, CreateNtsPoint(105.77 + ((i - 10) * 0.001), 10.02)))
                .ToArray();
            var z2R4Positions = Enumerable.Range(16, 5)
                .Select(i => PlantPosition.Create(r4.Id, i, CreateNtsPoint(105.77 + ((i - 15) * 0.001), 10.05)))
                .ToArray();

            var tree1 = Plant.Create(z1R1Positions[0].Id, v1.Id, today.AddDays(-30), today).Value;
            var tree2 = Plant.CreateHistorical(z1R1Positions[1].Id, v1.Id, today.AddDays(-28), PlantLifecycleStatus.Dead, today.AddDays(-10), today, "Dead").Value;
            var tree3 = Plant.CreateHistorical(z1R1Positions[2].Id, v2.Id, today.AddDays(-26), PlantLifecycleStatus.Removed, today.AddDays(-8), today, "Removed").Value;
            var tree4 = Plant.CreateHistorical(z1R1Positions[3].Id, v3.Id, today.AddDays(-24), PlantLifecycleStatus.Ended, today.AddDays(-6), today, "Ended").Value;
            // P5 (index 4) unplanted
            var tree5 = Plant.Create(z1R2Positions[0].Id, v2.Id, today.AddDays(-20), today).Value;
            var tree6 = Plant.Create(z1R2Positions[1].Id, v3.Id, today.AddDays(-18), today).Value;
            // P8..P10 unplanted
            var tree7 = Plant.Create(z2R3Positions[0].Id, v2.Id, today.AddDays(-16), today).Value;
            var tree8 = Plant.Create(z2R3Positions[1].Id, v4.Id, today.AddDays(-14), today).Value;
            // P13..P15 unplanted
            var tree9 = Plant.Create(z2R4Positions[0].Id, v1.Id, today.AddDays(-12), today).Value;
            var tree10 = Plant.Create(z2R4Positions[1].Id, v4.Id, today.AddDays(-10), today).Value;
            // P18..P20 unplanted

            await db.FruitTypes.AddRangeAsync(ftDurian, ftMango);
            db.Entry(ftDurian).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize(durianCode);
            db.Entry(ftMango).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize(mangoCode);
            await db.Varieties.AddRangeAsync(v1, v2, v3, v4);
            db.Entry(v1).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"V1_{suffix}");
            db.Entry(v2).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"V2_{suffix}");
            db.Entry(v3).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"V3_{suffix}");
            db.Entry(v4).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"V4_{suffix}");
            await db.Zones.AddRangeAsync(z1, z2);
            db.Entry(z1).Property<string>("ZoneCode").CurrentValue = z1LegacyCode;
            db.Entry(z2).Property<string>("ZoneCode").CurrentValue = z2LegacyCode;
            await db.PlantingRows.AddRangeAsync(r1, r2, r3, r4);
            db.Entry(r1).Property<string>("RowCode").CurrentValue = r1LegacyCode;
            db.Entry(r2).Property<string>("RowCode").CurrentValue = r2LegacyCode;
            db.Entry(r3).Property<string>("RowCode").CurrentValue = r3LegacyCode;
            db.Entry(r4).Property<string>("RowCode").CurrentValue = r4LegacyCode;
            await db.PlantPositions.AddRangeAsync([.. z1R1Positions, .. z1R2Positions, .. z2R3Positions, .. z2R4Positions]);
            await db.Plants.AddRangeAsync(tree1, tree2, tree3, tree4, tree5, tree6, tree7, tree8, tree9, tree10);
            await db.SaveChangesAsync();

            z1Id = z1.Id;
            r1Id = r1.Id;
            v1Id = v1.Id;
            z1EmptyPositionIds =
            [
                z1R1Positions[1].Id, z1R1Positions[2].Id, z1R1Positions[3].Id, z1R1Positions[4].Id,
                z1R2Positions[2].Id, z1R2Positions[3].Id, z1R2Positions[4].Id
            ];
            z1AllPositionIds = [.. z1R1Positions.Select(static p => p.Id), .. z1R2Positions.Select(static p => p.Id)];
            z1AllPlantIds = [tree1.Id, tree2.Id, tree3.Id, tree4.Id, tree5.Id, tree6.Id];
            tree1Id = tree1.Id;
            tree2Id = tree2.Id;
            tree3Id = tree3.Id;
            tree4Id = tree4.Id;
        }

        using var ownerClient = CreateAuthorizedClient(token);

        // Request 1: ?zoneId={Z1.Id}&includeRowBreakdown=true
        using var req1Res = await ownerClient.GetAsync($"/api/orchards/{orchardId}/spatial-summary?zoneId={z1Id}&includeRowBreakdown=true");
        Assert.That(req1Res.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var req1Dto = await req1Res.Content.ReadFromJsonAsync<OrchardSpatialSummaryDto>(_jsonOptions);

        // (a) Zone locate
        var zoneLocate = req1Dto!.ZoneBreakdown[0].LocateCriteria;
        var searchZoneDto = await ExecuteLocateSearchAsync(ownerClient, zoneLocate);

        // (b) Row R1 locate
        var rowLocate = req1Dto.RowBreakdown[0].LocateCriteria;
        var searchRowDto = await ExecuteLocateSearchAsync(ownerClient, rowLocate);

        // (c) Empty positions locate in Z1
        var emptyLocate = req1Dto.PhysicalMetrics.EmptyPositionsLocateCriteria;
        var searchEmptyDto = await ExecuteLocateSearchAsync(ownerClient, emptyLocate);

        // (d) Terminal plant locates from Request 1 (Dead=Tree2, Removed=Tree3, Ended=Tree4)
        var lifecycle1 = req1Dto.FilteredPlantMetrics.MatchingPlantsLifecycleBreakdown;
        var searchDead1 = await ExecuteLocateSearchAsync(ownerClient, lifecycle1.DeadPlantsLocateCriteria);
        var searchRemoved1 = await ExecuteLocateSearchAsync(ownerClient, lifecycle1.RemovedPlantsLocateCriteria);
        var searchEnded1 = await ExecuteLocateSearchAsync(ownerClient, lifecycle1.EndedPlantsLocateCriteria);

        // (e) Repeated keys ?zoneId={Z1}&objectTypes=Position&objectTypes=Plant
        using var repeatedRes = await ownerClient.GetAsync($"/api/orchardmap/search?zoneId={z1Id}&objectTypes=Position&objectTypes=Plant");
        Assert.That(repeatedRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var repeatedDto = await repeatedRes.Content.ReadFromJsonAsync<MapSearchResultDto>(_jsonOptions);

        // Request 2: ?zoneId={Z1}&varietyId={V1}&fruitType={DURIAN}&includeRowBreakdown=true
        using var req2Res = await ownerClient.GetAsync(
            $"/api/orchards/{orchardId}/spatial-summary?zoneId={z1Id}&varietyId={v1Id}&fruitType={Uri.EscapeDataString(durianCode)}&includeRowBreakdown=true");
        Assert.That(req2Res.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var req2Dto = await req2Res.Content.ReadFromJsonAsync<OrchardSpatialSummaryDto>(_jsonOptions);

        // (f) Fruit group locate from Request 2 -> strictly Tree1
        var fruitLocate2 = req2Dto!.FruitTypeBreakdown[0].LocateCriteria;
        var searchFruit2 = await ExecuteLocateSearchAsync(ownerClient, fruitLocate2);

        // (g) Terminal plant locates retaining zoneId + varietyId + fruitType AND intersection
        var lifecycle2 = req2Dto.FilteredPlantMetrics.MatchingPlantsLifecycleBreakdown;
        var searchDead2 = await ExecuteLocateSearchAsync(ownerClient, lifecycle2.DeadPlantsLocateCriteria);
        var searchRemoved2 = await ExecuteLocateSearchAsync(ownerClient, lifecycle2.RemovedPlantsLocateCriteria);
        var searchEnded2 = await ExecuteLocateSearchAsync(ownerClient, lifecycle2.EndedPlantsLocateCriteria);

        Assert.Multiple(() =>
        {
            Assert.That(zoneLocate.ZoneId, Is.EqualTo(z1Id));
            Assert.That(zoneLocate.ObjectTypes, Is.EqualTo(_zoneObjectTypeOnly));
            Assert.That(zoneLocate.VarietyId, Is.Null);
            Assert.That(zoneLocate.FruitType, Is.Null);
            Assert.That(searchZoneDto.Zones.Select(static z => z.Id), Is.EqualTo((Guid[])[ z1Id ]));
            Assert.That(searchZoneDto.Rows, Is.Empty);
            Assert.That(searchZoneDto.Positions, Is.Empty);
            Assert.That(searchZoneDto.Plants, Is.Empty);

            Assert.That(rowLocate.ZoneId, Is.EqualTo(z1Id));
            Assert.That(rowLocate.RowId, Is.EqualTo(r1Id));
            Assert.That(rowLocate.ObjectTypes, Is.EqualTo(_rowObjectTypeOnly));
            Assert.That(searchRowDto.Zones, Is.Empty);
            Assert.That(searchRowDto.Rows.Select(static r => r.Id), Is.EqualTo((Guid[])[ r1Id ]));
            Assert.That(searchRowDto.Positions, Is.Empty);
            Assert.That(searchRowDto.Plants, Is.Empty);

            Assert.That(emptyLocate.ZoneId, Is.EqualTo(z1Id));
            Assert.That(emptyLocate.IsEmptyPosition, Is.True);
            Assert.That(emptyLocate.ObjectTypes, Is.EqualTo(_positionObjectTypeOnly));
            Assert.That(searchEmptyDto.Positions.Select(static p => p.Id), Is.EquivalentTo(z1EmptyPositionIds));

            Assert.That(searchDead1.Plants.Select(static p => p.Id), Is.EqualTo((Guid[])[ tree2Id ]));
            Assert.That(searchRemoved1.Plants.Select(static p => p.Id), Is.EqualTo((Guid[])[ tree3Id ]));
            Assert.That(searchEnded1.Plants.Select(static p => p.Id), Is.EqualTo((Guid[])[ tree4Id ]));

            Assert.That(repeatedDto!.Zones, Is.Empty);
            Assert.That(repeatedDto.Rows, Is.Empty);
            Assert.That(repeatedDto.Positions.Select(static p => p.Id), Is.EquivalentTo(z1AllPositionIds));
            Assert.That(repeatedDto.Plants.Select(static p => p.Id), Is.EquivalentTo(z1AllPlantIds));

            Assert.That(fruitLocate2.ZoneId, Is.EqualTo(z1Id));
            Assert.That(fruitLocate2.VarietyId, Is.EqualTo(v1Id));
            Assert.That(fruitLocate2.FruitType, Is.EqualTo(durianCode));
            Assert.That(fruitLocate2.LifecycleStatuses, Is.EqualTo(_activeLifecycleOnly));
            Assert.That(fruitLocate2.ObjectTypes, Is.EqualTo(_plantObjectTypeOnly));
            Assert.That(searchFruit2.Plants.Select(static p => p.Id), Is.EqualTo((Guid[])[ tree1Id ]));

            Assert.That(lifecycle2.DeadPlantsLocateCriteria.ZoneId, Is.EqualTo(z1Id));
            Assert.That(lifecycle2.DeadPlantsLocateCriteria.VarietyId, Is.EqualTo(v1Id));
            Assert.That(lifecycle2.DeadPlantsLocateCriteria.FruitType, Is.EqualTo(durianCode));
            Assert.That(searchDead2.Plants.Select(static p => p.Id), Is.EqualTo((Guid[])[ tree2Id ]));
            Assert.That(searchRemoved2.Plants, Is.Empty);
            Assert.That(searchEnded2.Plants, Is.Empty);
        });
    }

    [Test]
    public async Task IT_SUM_009_GetSpatialSummary_TruncationCaps50_50_20_200_SortOrdersAndSqlObservation()
    {
        var (token, orchardId, _) = await SetupOwnerAndOrchardAsync(withBoundary: false);
        var suffix = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        var today = PlantSpatialSeeder.VietnamToday();

        // Update orchard boundary large enough to encompass 51 zones cleanly
        using (var boundaryScope = _factory.Services.CreateScope())
        {
            var bDb = boundaryScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var orchard = await bDb.MemberOrchards.SingleAsync(o => o.Id == orchardId);
            orchard.UpdateBoundary(CreateNtsPolygon(105.0, 10.0, 107.0, 12.0));
            await bDb.SaveChangesAsync();
        }

        List<(FruitType Entity, string Code)> fruitTypes = [];
        List<(Variety Entity, string Code)> varieties = [];
        List<(Zone Entity, string Code)> zones = [];
        List<(PlantingRow Entity, string Code)> rows = [];
        List<PlantPosition> positions = [];
        List<Plant> plants = [];

        // Variant (a) Exact-cap dataset:
        // 50 zones (ZN-001..ZN-050), 200 rows (ROW-001..ROW-200, 4 per zone),
        // 20 fruit types (F01..F10 with 3 varieties = 6 trees each; F11..F20 with 2 varieties = 4 trees each),
        // 50 varieties (V01..V50 with 2 active trees each = 100 active trees total).
        for (var i = 1; i <= 20; i++)
        {
            var ordinal = i.ToString("D2", CultureInfo.InvariantCulture);
            fruitTypes.Add((FruitType.Create($"Fruit {ordinal} {suffix}"), $"F{suffix}_{ordinal}"));
        }

        var vIdx = 1;
        for (var fIdx = 0; fIdx < 20; fIdx++)
        {
            var varietyCountForFruit = fIdx < 10 ? 3 : 2;
            for (var k = 0; k < varietyCountForFruit; k++)
            {
                var ordinal = vIdx.ToString("D2", CultureInfo.InvariantCulture);
                varieties.Add((Variety.Create(fruitTypes[fIdx].Entity.Id, $"Variety {ordinal} {suffix}"), $"V{suffix}_{ordinal}"));
                vIdx++;
            }
        }

        var rowCounter = 1;
        for (var z = 1; z <= 50; z++)
        {
            var lonBase = 105.05 + ((z - 1) % 10 * 0.15);
            var latBase = 10.05 + ((z - 1) / 10 * 0.15);
            var zoneLegacyCode = ($"ZN-{z.ToString("D3", CultureInfo.InvariantCulture)}").Trim().ToUpperInvariant();
            var zone = Zone.Create(
                orchardId,
                $"Zone {z.ToString("D3", CultureInfo.InvariantCulture)}",
                CreateNtsPolygon(lonBase, latBase, lonBase + 0.1, latBase + 0.1));
            zones.Add((zone, zoneLegacyCode));

            for (var rOffset = 0; rOffset < 4; rOffset++)
            {
                var y = latBase + 0.01 + (rOffset * 0.02);
                var rowLegacyCode = ($"ROW-{rowCounter.ToString("D3", CultureInfo.InvariantCulture)}").Trim().ToUpperInvariant();
                var row = PlantingRow.Create(
                    zone.Id,
                    $"Row {rowCounter.ToString("D3", CultureInfo.InvariantCulture)}",
                    CreateNtsLineString(lonBase + 0.01, y, lonBase + 0.09, y));
                rows.Add((row, rowLegacyCode));
                rowCounter++;
            }
        }

        // Seed 100 active plants (2 per variety across first 100 rows)
        for (var pIdx = 0; pIdx < 100; pIdx++)
        {
            var row = rows[pIdx].Entity;
            var variety = varieties[pIdx / 2].Entity;
            var coord = row.RowLineGeometry.Coordinates[0];
            var pos = PlantPosition.Create(row.Id, 1, CreateNtsPoint(coord.X + 0.005, coord.Y));
            var plant = Plant.Create(pos.Id, variety.Id, today.AddDays(-20), today).Value;
            positions.Add(pos);
            plants.Add(plant);
        }

        await SeedBulkInChunksAsync(fruitTypes, varieties, zones, rows, positions, plants);

        var capObserver = new SpatialCapSqlObserver();
        await using var observedFactory = CreateFactoryWithInterceptor(capObserver);
        using var observedClient = CreateAuthorizedClient(observedFactory, token);

        capObserver.Reset();
        using var exactCapRes = await observedClient.GetAsync($"/api/orchards/{orchardId}/spatial-summary?includeRowBreakdown=true");
        Assert.That(exactCapRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var exactDto = await exactCapRes.Content.ReadFromJsonAsync<OrchardSpatialSummaryDto>(_jsonOptions);

        // Variant (b) Cap+1 additions: ZN-051, ROW-201, F21 (FRUIT-21), V51 + 2 Active trees in ROW-201
        var fruit21 = FruitType.Create($"Fruit 21 {suffix}");
        var variety51 = Variety.Create(fruit21.Id, $"Variety 51 {suffix}");
        var zone51 = Zone.Create(orchardId, "Zone 051", CreateNtsPolygon(106.70, 11.70, 106.80, 11.80));
        var row201 = PlantingRow.Create(zone51.Id, "Row 201", CreateNtsLineString(106.71, 11.75, 106.79, 11.75));
        var pos101 = PlantPosition.Create(row201.Id, 1, CreateNtsPoint(106.72, 11.75));
        var pos102 = PlantPosition.Create(row201.Id, 2, CreateNtsPoint(106.74, 11.75));
        var plant101 = Plant.Create(pos101.Id, variety51.Id, today.AddDays(-15), today).Value;
        var plant102 = Plant.Create(pos102.Id, variety51.Id, today.AddDays(-15), today).Value;

        await SeedBulkInChunksAsync([(fruit21, $"F{suffix}_21")], [(variety51, $"V{suffix}_51")], [(zone51, "ZN-051")], [(row201, "ROW-201")], [pos101, pos102], [plant101, plant102]);

        capObserver.Reset();
        using var capPlus1Res = await observedClient.GetAsync($"/api/orchards/{orchardId}/spatial-summary?includeRowBreakdown=true");
        Assert.That(capPlus1Res.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var capPlus1Dto = await capPlus1Res.Content.ReadFromJsonAsync<OrchardSpatialSummaryDto>(_jsonOptions);

        var expectedZoneCodes50 = Enumerable.Range(1, 50)
            .Select(static i => $"ZN-{i.ToString("D3", CultureInfo.InvariantCulture)}")
            .ToArray();
        var expectedRowCodes200 = Enumerable.Range(1, 200)
            .Select(static i => $"ROW-{i.ToString("D3", CultureInfo.InvariantCulture)}")
            .ToArray();
        var expectedVarietyNames50 = Enumerable.Range(1, 50)
            .Select(i => $"Variety {i.ToString("D2", CultureInfo.InvariantCulture)} {suffix}")
            .ToArray();
        var expectedFruitCodes20 = Enumerable.Range(1, 20)
            .Select(i => $"F{suffix}_{i.ToString("D2", CultureInfo.InvariantCulture)}")
            .ToArray();

        Assert.Multiple(() =>
        {
            // Variant (a) exact caps
            Assert.That(exactDto!.ZoneBreakdown, Has.Count.EqualTo(50));
            Assert.That(exactDto.VarietyBreakdown, Has.Count.EqualTo(50));
            Assert.That(exactDto.FruitTypeBreakdown, Has.Count.EqualTo(20));
            Assert.That(exactDto.RowBreakdown, Has.Count.EqualTo(200));
            Assert.That(exactDto.TotalZonesInScope, Is.EqualTo(50));
            Assert.That(exactDto.TotalVarietiesInScope, Is.EqualTo(50));
            Assert.That(exactDto.TotalFruitTypesInScope, Is.EqualTo(20));
            Assert.That(exactDto.TotalRowsInScope, Is.EqualTo(200));
            Assert.That(exactDto.IsZoneBreakdownTruncated, Is.False);
            Assert.That(exactDto.IsRowBreakdownTruncated, Is.False);
            Assert.That(exactDto.IsVarietyBreakdownTruncated, Is.False);
            Assert.That(exactDto.IsFruitTypeBreakdownTruncated, Is.False);

            // Variant (b) cap + 1 truncation, full-scope counts, and deterministic sort orders
            Assert.That(capPlus1Dto!.ZoneBreakdown, Has.Count.EqualTo(50));
            Assert.That(capPlus1Dto.VarietyBreakdown, Has.Count.EqualTo(50));
            Assert.That(capPlus1Dto.FruitTypeBreakdown, Has.Count.EqualTo(20));
            Assert.That(capPlus1Dto.RowBreakdown, Has.Count.EqualTo(200));
            Assert.That(capPlus1Dto.TotalZonesInScope, Is.EqualTo(51));
            Assert.That(capPlus1Dto.TotalVarietiesInScope, Is.EqualTo(51));
            Assert.That(capPlus1Dto.TotalFruitTypesInScope, Is.EqualTo(21));
            Assert.That(capPlus1Dto.TotalRowsInScope, Is.EqualTo(201));
            Assert.That(capPlus1Dto.IsZoneBreakdownTruncated, Is.True);
            Assert.That(capPlus1Dto.IsRowBreakdownTruncated, Is.True);
            Assert.That(capPlus1Dto.IsVarietyBreakdownTruncated, Is.True);
            Assert.That(capPlus1Dto.IsFruitTypeBreakdownTruncated, Is.True);

            Assert.That(capPlus1Dto.ZoneBreakdown.Select(static z => z.ZoneCode), Is.EqualTo(expectedZoneCodes50));
            Assert.That(capPlus1Dto.RowBreakdown.Select(static r => r.RowCode), Is.EqualTo(expectedRowCodes200));
            Assert.That(capPlus1Dto.VarietyBreakdown.Select(static v => v.VarietyName), Is.EqualTo(expectedVarietyNames50));
            Assert.That(capPlus1Dto.VarietyBreakdown.All(static v => v.ActivePlantCount == 2), Is.True);
            Assert.That(capPlus1Dto.FruitTypeBreakdown.Select(static f => f.FruitTypeCode), Is.EqualTo(expectedFruitCodes20));
            Assert.That(capPlus1Dto.FruitTypeBreakdown.Take(10).All(static f => f.ActivePlantCount == 6), Is.True);
            Assert.That(capPlus1Dto.FruitTypeBreakdown.Skip(10).All(static f => f.ActivePlantCount == 4), Is.True);

            // SQL projection & TOP pushdown observation
            Assert.That(capObserver.ObservedCommands.Any(static c =>
                c.CommandText.Contains("GROUP BY", StringComparison.OrdinalIgnoreCase) &&
                c.CommandText.Contains("ORDER BY", StringComparison.OrdinalIgnoreCase) &&
                c.TopBounds.Contains(50)), Is.True);
            Assert.That(capObserver.ObservedCommands.Any(static c =>
                c.CommandText.Contains("GROUP BY", StringComparison.OrdinalIgnoreCase) &&
                c.CommandText.Contains("ORDER BY", StringComparison.OrdinalIgnoreCase) &&
                c.TopBounds.Contains(20)), Is.True);
            Assert.That(capObserver.ObservedCommands.Any(static c =>
                c.CommandText.Contains("[Zones]", StringComparison.OrdinalIgnoreCase) &&
                c.CommandText.Contains("ORDER BY", StringComparison.OrdinalIgnoreCase) &&
                c.TopBounds.Contains(50)), Is.True);
            Assert.That(capObserver.ObservedCommands.Any(static c =>
                c.CommandText.Contains("[PlantingRows]", StringComparison.OrdinalIgnoreCase) &&
                c.CommandText.Contains("ORDER BY", StringComparison.OrdinalIgnoreCase) &&
                c.TopBounds.Contains(200)), Is.True);
            Assert.That(capObserver.ObservedCommands.Any(static c =>
                c.CommandText.Contains("COUNT(", StringComparison.OrdinalIgnoreCase)), Is.True);
        });
    }

    [Test]
    public async Task IT_SUM_010_GetSpatialSummary_OptionalRowBreakdownOmittedOrFalse()
    {
        var (token, _, zoneId, _) = await SetupOwnerOrchardAndZoneAsync();
        Guid orchardId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var zone = await db.Zones.AsNoTracking().SingleAsync(z => z.Id == zoneId);
            orchardId = zone.MemberOrchardId;

            for (var i = 1; i <= 25; i++)
            {
                var y = 10.011 + (i * 0.0014);
                var ordinal = i.ToString("D2", CultureInfo.InvariantCulture);
                var row = PlantingRow.Create(zoneId, $"Row {ordinal}", CreateNtsLineString(105.72, y, 105.74, y));
                db.PlantingRows.Add(row).Property<string>("RowCode").CurrentValue = $"ROW-{ordinal}";
            }

            await db.SaveChangesAsync();
        }

        using var ownerClient = CreateAuthorizedClient(token);
        using var omittedRes = await ownerClient.GetAsync($"/api/orchards/{orchardId}/spatial-summary");
        using var falseRes = await ownerClient.GetAsync($"/api/orchards/{orchardId}/spatial-summary?includeRowBreakdown=false");

        Assert.That(omittedRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(falseRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var omittedDto = await omittedRes.Content.ReadFromJsonAsync<OrchardSpatialSummaryDto>(_jsonOptions);
        var falseDto = await falseRes.Content.ReadFromJsonAsync<OrchardSpatialSummaryDto>(_jsonOptions);

        Assert.Multiple(() =>
        {
            Assert.That(omittedDto!.RowBreakdown, Is.Empty);
            Assert.That(omittedDto.TotalRowsInScope, Is.EqualTo(25));
            Assert.That(omittedDto.IsRowBreakdownTruncated, Is.False);

            Assert.That(falseDto!.RowBreakdown, Is.Empty);
            Assert.That(falseDto.TotalRowsInScope, Is.EqualTo(25));
            Assert.That(falseDto.IsRowBreakdownTruncated, Is.False);
        });
    }

    [Test]
    public async Task IT_SUM_011_GetSpatialSummary_CompetingErrorPrecedenceBindingBeforeValidationBeforeLookup()
    {
        var (token, orchardId, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        var invalid51Fruit = new string('F', 51);

        using var ownerClient = CreateAuthorizedClient(token);

        // Step 1: malformed zoneId GUID + 51-char fruitType -> model binding wins (Common.InvalidInputType on zoneId)
        using var step1Res = await ownerClient.GetAsync($"/api/orchards/{orchardId}/spatial-summary?zoneId=not-a-guid&fruitType={invalid51Fruit}");
        await AssertValidationProblemAsync(step1Res, "zoneId", "Common.InvalidInputType");

        // Step 2: malformed includeRowBreakdown bool + 51-char fruitType -> model binding wins
        using var step2Res = await ownerClient.GetAsync($"/api/orchards/{orchardId}/spatial-summary?includeRowBreakdown=not-a-bool&fruitType={invalid51Fruit}");
        await AssertValidationProblemAsync(step2Res, "includeRowBreakdown", "Common.InvalidInputType");

        // Step 3: malformed varietyId GUID + 51-char fruitType -> model binding wins
        using var step3Res = await ownerClient.GetAsync($"/api/orchards/{orchardId}/spatial-summary?varietyId=not-a-guid&fruitType={invalid51Fruit}");
        await AssertValidationProblemAsync(step3Res, "varietyId", "Common.InvalidInputType");

        // Step 4: non-existent orchard + 51-char fruitType -> FluentValidation wins BEFORE 404 lookup
        using var step4Res = await ownerClient.GetAsync($"/api/orchards/{Guid.NewGuid()}/spatial-summary?fruitType={invalid51Fruit}");
        await AssertValidationProblemAsync(step4Res, "fruitType", OrchardValidationCodes.FruitTypeTooLong);
    }

    [Test]
    public async Task IT_SUM_012_GetSpatialSummary_LookupCascadePriorityAndGuidEmpty404()
    {
        var (token, orchardId, zoneId, _) = await SetupOwnerOrchardAndZoneAsync();
        var suffix = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        Guid varietyId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var ft = FruitType.Create($"Durian {suffix}");
            var v = Variety.Create(ft.Id, $"Ri6 {suffix}");
            db.FruitTypes.Add(ft);
            db.Entry(ft).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT_{suffix}");
            db.Varieties.Add(v);
            db.Entry(v).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VR_{suffix}");
            await db.SaveChangesAsync();
            varietyId = v.Id;
        }

        const string zeroGuid = "00000000-0000-0000-0000-000000000000";
        var missingFruit = $"NON_EXISTENT_{suffix}";

        using var ownerClient = CreateAuthorizedClient(token);

        // Step 1: Empty orchardId + empty zoneId + empty varietyId + unknown fruitType -> 404 MemberOrchard.NotFound
        using var step1Res = await ownerClient.GetAsync(
            $"/api/orchards/{zeroGuid}/spatial-summary?zoneId={zeroGuid}&varietyId={zeroGuid}&fruitType={missingFruit}");
        await AssertProblemDetailsAsync(step1Res, HttpStatusCode.NotFound, MemberOrchardErrors.NotFoundCode);

        // Step 2: Valid orchardId + empty zoneId + empty varietyId + unknown fruitType -> 404 Zone.NotFound
        using var step2Res = await ownerClient.GetAsync(
            $"/api/orchards/{orchardId}/spatial-summary?zoneId={zeroGuid}&varietyId={zeroGuid}&fruitType={missingFruit}");
        await AssertProblemDetailsAsync(step2Res, HttpStatusCode.NotFound, ZoneErrors.NotFoundCode);

        // Step 3: Valid orchardId + zoneId + empty varietyId + unknown fruitType -> 404 Variety.NotFound
        using var step3Res = await ownerClient.GetAsync(
            $"/api/orchards/{orchardId}/spatial-summary?zoneId={zoneId}&varietyId={zeroGuid}&fruitType={missingFruit}");
        await AssertProblemDetailsAsync(step3Res, HttpStatusCode.NotFound, VarietyErrors.NotFoundCode);

        // Step 4: Valid orchardId + zoneId + varietyId + unknown fruitType -> 404 FruitType.NotFound
        using var step4Res = await ownerClient.GetAsync(
            $"/api/orchards/{orchardId}/spatial-summary?zoneId={zoneId}&varietyId={varietyId}&fruitType={missingFruit}");
        await AssertProblemDetailsAsync(step4Res, HttpStatusCode.NotFound, FruitTypeErrors.NotFoundCode);
    }

    [Test]
    public async Task IT_SUM_013_GetSpatialSummary_ValidCatalogZeroMatchesAndFiltersAndNormalization()
    {
        var (token, orchardId, _, rowId, _, _) = await SetupOwnerOrchardZoneAndRowAsync();
        var suffix = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var today = PlantSpatialSeeder.VietnamToday();

        var mangoCode = $"MANGO_{suffix}";
        var durianCode = $"DURIAN_{suffix}";
        var code50Prefix = $"F{suffix}_";
        var code50 = code50Prefix + new string('A', 50 - code50Prefix.Length);

        Guid vMangoId;
        Guid vUnusedId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var ftMango = FruitType.Create($"Mango {suffix}");
            var ftDurian = FruitType.Create($"Durian {suffix}");
            var ft50 = FruitType.Create($"Max50 {suffix}");

            var vMango = Variety.Create(ftMango.Id, $"Cat Chu {suffix}");
            var vUnused = Variety.Create(ft50.Id, $"Unused {suffix}");

            var pos = PlantPosition.Create(rowId, 1, CreateNtsPoint(105.721, 10.021));
            var plant = Plant.Create(pos.Id, vMango.Id, today.AddDays(-20), today).Value;

            await db.FruitTypes.AddRangeAsync(ftMango, ftDurian, ft50);
            db.Entry(ftMango).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize(mangoCode);
            db.Entry(ftDurian).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize(durianCode);
            db.Entry(ft50).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize(code50);
            await db.Varieties.AddRangeAsync(vMango, vUnused);
            db.Entry(vMango).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VM_{suffix}");
            db.Entry(vUnused).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VU_{suffix}");
            db.PlantPositions.Add(pos);
            db.Plants.Add(plant);
            await db.SaveChangesAsync();

            vMangoId = vMango.Id;
            vUnusedId = vUnused.Id;
        }

        using var ownerClient = CreateAuthorizedClient(token);

        // Step 1: Valid catalog variety with 0 active plants in orchard
        using var step1Res = await ownerClient.GetAsync($"/api/orchards/{orchardId}/spatial-summary?varietyId={vUnusedId}&includeRowBreakdown=true");
        Assert.That(step1Res.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var step1Dto = await step1Res.Content.ReadFromJsonAsync<OrchardSpatialSummaryDto>(_jsonOptions);

        // Step 2: Conflicting filters (Mango varietyId + Durian fruitType)
        using var step2Res = await ownerClient.GetAsync(
            $"/api/orchards/{orchardId}/spatial-summary?varietyId={vMangoId}&fruitType={Uri.EscapeDataString(durianCode)}&includeRowBreakdown=true");
        Assert.That(step2Res.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var step2Dto = await step2Res.Content.ReadFromJsonAsync<OrchardSpatialSummaryDto>(_jsonOptions);

        // Step 3: Whitespace-only ?fruitType=%20%20%20 -> normalized to null (unfiltered)
        using var step3Res = await ownerClient.GetAsync($"/api/orchards/{orchardId}/spatial-summary?fruitType=%20%20%20");
        Assert.That(step3Res.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var step3Dto = await step3Res.Content.ReadFromJsonAsync<OrchardSpatialSummaryDto>(_jsonOptions);

        // Step 4: Padded 50-char code matching catalog entity -> 200 OK
        var padded50 = $"  {code50.ToLowerInvariant()}  ";
        using var step4Res = await ownerClient.GetAsync($"/api/orchards/{orchardId}/spatial-summary?fruitType={Uri.EscapeDataString(padded50)}");
        Assert.That(step4Res.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var step4Dto = await step4Res.Content.ReadFromJsonAsync<OrchardSpatialSummaryDto>(_jsonOptions);

        // Step 5: Padded 51-char code -> 400 Orchard.FruitType.TooLong
        var padded51 = $"  {new string('Z', 51)}  ";
        using var step5Res = await ownerClient.GetAsync($"/api/orchards/{orchardId}/spatial-summary?fruitType={Uri.EscapeDataString(padded51)}");
        await AssertValidationProblemAsync(step5Res, "fruitType", OrchardValidationCodes.FruitTypeTooLong);

        // Step 6: Untrimmed lowercase matching mango code -> normalized uppercase, 1 active plant
        var paddedMangoLower = $"  {mangoCode.ToLowerInvariant()}  ";
        using var step6Res = await ownerClient.GetAsync($"/api/orchards/{orchardId}/spatial-summary?fruitType={Uri.EscapeDataString(paddedMangoLower)}");
        Assert.That(step6Res.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var step6Dto = await step6Res.Content.ReadFromJsonAsync<OrchardSpatialSummaryDto>(_jsonOptions);

        Assert.Multiple(() =>
        {
            Assert.That(step1Dto!.FilterApplied, Is.EqualTo(new SpatialFilterAppliedDto(null, vUnusedId, null)));
            Assert.That(step1Dto.FilteredPlantMetrics.MatchingActivePlantsCount, Is.EqualTo(0));
            Assert.That(step1Dto.VarietyBreakdown, Is.Empty);
            Assert.That(step1Dto.FruitTypeBreakdown, Is.Empty);
            Assert.That(step1Dto.PhysicalMetrics.PhysicalOccupiedPositions, Is.EqualTo(1));
            Assert.That(step1Dto.ZoneBreakdown, Has.Count.EqualTo(1));
            Assert.That(step1Dto.RowBreakdown, Has.Count.EqualTo(1));

            Assert.That(step2Dto!.FilterApplied, Is.EqualTo(new SpatialFilterAppliedDto(null, vMangoId, durianCode)));
            Assert.That(step2Dto.FilteredPlantMetrics.MatchingActivePlantsCount, Is.EqualTo(0));
            Assert.That(step2Dto.VarietyBreakdown, Is.Empty);
            Assert.That(step2Dto.FruitTypeBreakdown, Is.Empty);
            Assert.That(step2Dto.PhysicalMetrics.PhysicalOccupiedPositions, Is.EqualTo(1));
            Assert.That(step2Dto.ZoneBreakdown, Has.Count.EqualTo(1));
            Assert.That(step2Dto.RowBreakdown, Has.Count.EqualTo(1));

            Assert.That(step3Dto!.FilterApplied, Is.EqualTo(new SpatialFilterAppliedDto(null, null, null)));
            Assert.That(step3Dto.FilteredPlantMetrics.MatchingActivePlantsCount, Is.EqualTo(1));

            Assert.That(step4Dto!.FilterApplied, Is.EqualTo(new SpatialFilterAppliedDto(null, null, code50)));
            Assert.That(step4Dto.FilteredPlantMetrics.MatchingActivePlantsCount, Is.EqualTo(0));

            Assert.That(step6Dto!.FilterApplied, Is.EqualTo(new SpatialFilterAppliedDto(null, null, mangoCode)));
            Assert.That(step6Dto.FilteredPlantMetrics.MatchingActivePlantsCount, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task IT_SUM_014_GetSpatialSummary_IdempotentAndReadOnlyAcross8TablesAndFullDatabase()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerId);
        await PlantSpatialSeeder.SeedOpenCorrectiveTaskAsync(_factory.Services, seeded);

        Guid zoneId;
        string fruitCode;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var row = await db.PlantingRows.AsNoTracking().FirstAsync(r => r.Positions.Any(p => p.Id == seeded.PositionId));
            zoneId = row.ZoneId;
            fruitCode = await db.Plants.AsNoTracking()
                .Where(p => p.Id == seeded.PlantId)
                .Select(p => EF.Property<string>(p.Variety!.FruitType!, "Code"))
                .SingleAsync();

            db.ChangeHistories.Add(ChangeHistory.Create(
                "MemberOrchard",
                seeded.OrchardId,
                "Update",
                "Boundary",
                null,
                "{}",
                null,
                ownerId,
                ActorType.User,
                DateTimeOffset.UtcNow));
            await db.SaveChangesAsync();
        }

        var preSnapshot = await Capture8TableSnapshotAsync(seeded.OrchardId);

        var observer = new ReadOnlySqlWriteObserver();
        await using var observedFactory = CreateFactoryWithInterceptor(observer, removeRetentionWorker: true);
        using var observedClient = CreateAuthorizedClient(observedFactory, token);
        observer.Reset();

        var baseUrl = $"/api/orchards/{seeded.OrchardId}/spatial-summary";
        using var resA = await observedClient.GetAsync(baseUrl);
        var bodyA = await resA.Content.ReadAsStringAsync();

        using var resB = await observedClient.GetAsync(baseUrl);
        var bodyB = await resB.Content.ReadAsStringAsync();

        string[] variedQueries =
        [
            $"{baseUrl}?includeRowBreakdown=true",
            $"{baseUrl}?zoneId={zoneId}",
            $"{baseUrl}?varietyId={seeded.VarietyId}",
            $"{baseUrl}?fruitType={Uri.EscapeDataString(fruitCode)}",
            $"{baseUrl}?zoneId={zoneId}&varietyId={seeded.VarietyId}&fruitType={Uri.EscapeDataString(fruitCode)}&includeRowBreakdown=true"
        ];

        foreach (var queryUrl in variedQueries)
        {
            using var qRes = await observedClient.GetAsync(queryUrl);
            Assert.That(qRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        }

        var postSnapshot = await Capture8TableSnapshotAsync(seeded.OrchardId);

        Assert.Multiple(() =>
        {
            Assert.That(resA.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(resB.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(bodyB, Is.EqualTo(bodyA));
            Assert.That(observer.WriteCommands, Is.Empty);
            Assert.That(postSnapshot, Is.EqualTo(preSnapshot));
        });
    }

    [Test]
    public async Task IT_SUM_015_GetSpatialSummary_SerializableSnapshotInterleaving()
    {
        var (token, orchardId, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        var suffix = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var today = PlantSpatialSeeder.VietnamToday();

        var durianCode = $"DUR_{suffix}";
        var mangoCode = $"MNG_{suffix}";
        Guid v1Id;
        Guid v2Id;
        Guid v3Id;
        Guid[] writerPositions;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var ftDurian = FruitType.Create($"Durian {suffix}");
            var ftMango = FruitType.Create($"Mango {suffix}");
            var v1 = Variety.Create(ftDurian.Id, $"Ri6 {suffix}");
            var v2 = Variety.Create(ftDurian.Id, $"Monthong {suffix}");
            var v3 = Variety.Create(ftMango.Id, $"Cat Hoa Loc {suffix}");

            var z1LegacyCode = "ZN-01";
            var z1 = Zone.Create(orchardId, "Zone 1", CreateNtsPolygon(105.71, 10.01, 105.75, 10.09));
            var z2LegacyCode = "ZN-02";
            var z2 = Zone.Create(orchardId, "Zone 2", CreateNtsPolygon(105.76, 10.01, 105.79, 10.09));
            var r1LegacyCode = "ROW-01";
            var r1 = PlantingRow.Create(z1.Id, "Row 1", CreateNtsLineString(105.72, 10.02, 105.74, 10.02));
            var r2LegacyCode = "ROW-02";
            var r2 = PlantingRow.Create(z1.Id, "Row 2", CreateNtsLineString(105.72, 10.05, 105.74, 10.05));
            var r3LegacyCode = "ROW-03";
            var r3 = PlantingRow.Create(z2.Id, "Row 3", CreateNtsLineString(105.77, 10.02, 105.78, 10.02));
            var r4LegacyCode = "ROW-04";
            var r4 = PlantingRow.Create(z2.Id, "Row 4", CreateNtsLineString(105.77, 10.05, 105.78, 10.05));

            var z1P = Enumerable.Range(1, 10)
                .Select(i => PlantPosition.Create(
                    i <= 5 ? r1.Id : r2.Id,
                    i,
                    CreateNtsPoint(105.72 + (i * 0.002), i <= 5 ? 10.02 : 10.05)))
                .ToArray();
            var z2P = Enumerable.Range(11, 10)
                .Select(i => PlantPosition.Create(
                    i <= 15 ? r3.Id : r4.Id,
                    i,
                    CreateNtsPoint(105.77 + ((i - 10) * 0.001), i <= 15 ? 10.02 : 10.05)))
                .ToArray();

            // Pre-mutation: 10 Active trees (6 V1 Durian, 4 V2 Durian); 10 unplanted (P7..P10, P15..P20)
            Plant[] initialPlants =
            [
                Plant.Create(z1P[0].Id, v1.Id, today.AddDays(-20), today).Value,
                Plant.Create(z1P[1].Id, v1.Id, today.AddDays(-20), today).Value,
                Plant.Create(z1P[2].Id, v1.Id, today.AddDays(-20), today).Value,
                Plant.Create(z1P[3].Id, v1.Id, today.AddDays(-20), today).Value,
                Plant.Create(z2P[0].Id, v1.Id, today.AddDays(-20), today).Value,
                Plant.Create(z2P[1].Id, v1.Id, today.AddDays(-20), today).Value,
                Plant.Create(z1P[4].Id, v2.Id, today.AddDays(-20), today).Value,
                Plant.Create(z1P[5].Id, v2.Id, today.AddDays(-20), today).Value,
                Plant.Create(z2P[2].Id, v2.Id, today.AddDays(-20), today).Value,
                Plant.Create(z2P[3].Id, v2.Id, today.AddDays(-20), today).Value
            ];

            await db.FruitTypes.AddRangeAsync(ftDurian, ftMango);
            db.Entry(ftDurian).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize(durianCode);
            db.Entry(ftMango).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize(mangoCode);
            await db.Varieties.AddRangeAsync(v1, v2, v3);
            db.Entry(v1).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"V1_{suffix}");
            db.Entry(v2).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"V2_{suffix}");
            db.Entry(v3).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"V3_{suffix}");
            await db.Zones.AddRangeAsync(z1, z2);
            db.Entry(z1).Property<string>("ZoneCode").CurrentValue = z1LegacyCode;
            db.Entry(z2).Property<string>("ZoneCode").CurrentValue = z2LegacyCode;
            await db.PlantingRows.AddRangeAsync(r1, r2, r3, r4);
            db.Entry(r1).Property<string>("RowCode").CurrentValue = r1LegacyCode;
            db.Entry(r2).Property<string>("RowCode").CurrentValue = r2LegacyCode;
            db.Entry(r3).Property<string>("RowCode").CurrentValue = r3LegacyCode;
            db.Entry(r4).Property<string>("RowCode").CurrentValue = r4LegacyCode;
            await db.PlantPositions.AddRangeAsync([.. z1P, .. z2P]);
            await db.Plants.AddRangeAsync(initialPlants);
            await db.SaveChangesAsync();

            v1Id = v1.Id;
            v2Id = v2.Id;
            v3Id = v3.Id;
            // Writer targets P7..P9 in Z1 (z1P[6..8]) and P15..P16 in Z2 (z2P[4..5])
            writerPositions = [z1P[6].Id, z1P[7].Id, z1P[8].Id, z2P[4].Id, z2P[5].Id];
        }

        var readerInterceptor = new SummarySerializableInterleavingInterceptor();
        await using var gatedFactory = CreateFactoryWithInterceptor(readerInterceptor);
        using var gatedClient = CreateAuthorizedClient(gatedFactory, token);

        var readTask = gatedClient.GetAsync($"/api/orchards/{orchardId}/spatial-summary");
        await readerInterceptor.FirstPlantPositionsSelectCompleted.Task.WaitAsync(TimeSpan.FromSeconds(10));

        // Trigger concurrent Writer right after Reader's first PlantPositions SELECT finishes;
        // do NOT wait synchronously inside Reader's callback (which would deadlock SQL Server Serializable).
        var writerTask = Task.Run(async () =>
        {
            using var writerScope = _factory.Services.CreateScope();
            var writerDb = writerScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var newMangoPlants = writerPositions
                .Select(posId => Plant.Create(posId, v3Id, today.AddDays(-1), today).Value)
                .ToArray();
            await writerDb.Plants.AddRangeAsync(newMangoPlants);
            await writerDb.SaveChangesAsync();
        });

        using var readResponse = await readTask.WaitAsync(TimeSpan.FromSeconds(15));
        Assert.That(readResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var readDto = await readResponse.Content.ReadFromJsonAsync<OrchardSpatialSummaryDto>(_jsonOptions);

        await writerTask.WaitAsync(TimeSpan.FromSeconds(15));

        int postActiveCount;
        using (var verifyScope = _factory.Services.CreateScope())
        {
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            postActiveCount = await verifyDb.Plants
                .AsNoTracking()
                .CountAsync(p =>
                    p.PlantPosition!.PlantingRow!.Zone!.MemberOrchardId == orchardId &&
                    p.LifecycleStatus == PlantLifecycleStatus.Active);
        }

        Assert.Multiple(() =>
        {
            Assert.That(readerInterceptor.CapturedIsolationLevel, Is.EqualTo(IsolationLevel.Serializable));
            Assert.That(readDto!.PhysicalMetrics.TotalTreePositions, Is.EqualTo(20));
            Assert.That(readDto.PhysicalMetrics.PhysicalOccupiedPositions, Is.EqualTo(10));
            Assert.That(readDto.PhysicalMetrics.PhysicalEmptyPositions, Is.EqualTo(10));
            Assert.That(readDto.PhysicalMetrics.PhysicalOccupancyRatePercentage, Is.EqualTo(50.00m));
            Assert.That(readDto.FilteredPlantMetrics.MatchingActivePlantsCount, Is.EqualTo(10));

            Assert.That(readDto.VarietyBreakdown, Has.Count.EqualTo(2));
            Assert.That(readDto.VarietyBreakdown[0].VarietyId, Is.EqualTo(v1Id));
            Assert.That(readDto.VarietyBreakdown[0].ActivePlantCount, Is.EqualTo(6));
            Assert.That(readDto.VarietyBreakdown[0].PercentageOfActivePlants, Is.EqualTo(60.00m));
            Assert.That(readDto.VarietyBreakdown[1].VarietyId, Is.EqualTo(v2Id));
            Assert.That(readDto.VarietyBreakdown[1].ActivePlantCount, Is.EqualTo(4));
            Assert.That(readDto.VarietyBreakdown[1].PercentageOfActivePlants, Is.EqualTo(40.00m));
            Assert.That(readDto.VarietyBreakdown.Any(v => v.VarietyId == v3Id), Is.False);

            Assert.That(readDto.FruitTypeBreakdown, Has.Count.EqualTo(1));
            Assert.That(readDto.FruitTypeBreakdown[0].FruitTypeCode, Is.EqualTo(durianCode));
            Assert.That(readDto.FruitTypeBreakdown[0].VarietyCount, Is.EqualTo(2));
            Assert.That(readDto.FruitTypeBreakdown[0].ActivePlantCount, Is.EqualTo(10));
            Assert.That(readDto.FruitTypeBreakdown[0].PercentageOfActivePlants, Is.EqualTo(100.00m));
            Assert.That(readDto.FruitTypeBreakdown.Any(f => string.Equals(f.FruitTypeCode, mangoCode, StringComparison.Ordinal)), Is.False);
            Assert.That(readDto.ZoneBreakdown.Sum(static z => z.ActivePlantCount), Is.EqualTo(10));

            Assert.That(postActiveCount, Is.EqualTo(15));
        });
    }

    [Test]
    public async Task IT_SUM_016_GetSpatialSummary_ZoneFilterNarrowsStructuralScope()
    {
        var (token, orchardId, _) = await SetupOwnerAndOrchardAsync(withBoundary: true);
        var suffix = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var today = PlantSpatialSeeder.VietnamToday();
        Guid zone1Id;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var ft = FruitType.Create($"Durian {suffix}");
            var variety = Variety.Create(ft.Id, $"Ri6 {suffix}");

            var z1LegacyCode = "ZN-01";
            var z1 = Zone.Create(orchardId, "Zone 1", CreateNtsPolygon(105.71, 10.01, 105.75, 10.09));
            var z2LegacyCode = "ZN-02";
            var z2 = Zone.Create(orchardId, "Zone 2", CreateNtsPolygon(105.76, 10.01, 105.79, 10.09));

            (PlantingRow Entity, string Code)[] z1Rows = [
                (PlantingRow.Create(z1.Id, "Z1 Row 1", CreateNtsLineString(105.72, 10.02, 105.74, 10.02)), "ROW-01"),
                (PlantingRow.Create(z1.Id, "Z1 Row 2", CreateNtsLineString(105.72, 10.05, 105.74, 10.05)), "ROW-02")
            ];
            (PlantingRow Entity, string Code)[] z2Rows = [
                (PlantingRow.Create(z2.Id, "Z2 Row 1", CreateNtsLineString(105.77, 10.02, 105.78, 10.02)), "ROW-03"),
                (PlantingRow.Create(z2.Id, "Z2 Row 2", CreateNtsLineString(105.77, 10.04, 105.78, 10.04)), "ROW-04"),
                (PlantingRow.Create(z2.Id, "Z2 Row 3", CreateNtsLineString(105.77, 10.06, 105.78, 10.06)), "ROW-05")
            ];

            List<PlantPosition> positions = [];
            List<Plant> plants = [];

            // Zone 1: 2 rows x 10 positions = 20 positions, 15 active plants
            var z1ActiveCount = 0;
            foreach (var (r, _) in z1Rows)
            {
                for (var i = 1; i <= 10; i++)
                {
                    var coord = r.RowLineGeometry.Coordinates[0];
                    var pos = PlantPosition.Create(r.Id, i, CreateNtsPoint(coord.X + (i * 0.001), coord.Y));
                    positions.Add(pos);
                    if (z1ActiveCount < 15)
                    {
                        plants.Add(Plant.Create(pos.Id, variety.Id, today.AddDays(-20), today).Value);
                        z1ActiveCount++;
                    }
                }
            }

            // Zone 2: 3 rows x 10 positions = 30 positions, 25 active plants
            var z2ActiveCount = 0;
            foreach (var (r, _) in z2Rows)
            {
                for (var i = 1; i <= 10; i++)
                {
                    var coord = r.RowLineGeometry.Coordinates[0];
                    var pos = PlantPosition.Create(r.Id, i, CreateNtsPoint(coord.X + (i * 0.0005), coord.Y));
                    positions.Add(pos);
                    if (z2ActiveCount < 25)
                    {
                        plants.Add(Plant.Create(pos.Id, variety.Id, today.AddDays(-20), today).Value);
                        z2ActiveCount++;
                    }
                }
            }

            db.FruitTypes.Add(ft);
            db.Entry(ft).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT_{suffix}");
            db.Varieties.Add(variety);
            db.Entry(variety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VR_{suffix}");
            await db.Zones.AddRangeAsync(z1, z2);
            db.Entry(z1).Property<string>("ZoneCode").CurrentValue = z1LegacyCode;
            db.Entry(z2).Property<string>("ZoneCode").CurrentValue = z2LegacyCode;
            foreach (var (row, code) in z1Rows.Concat(z2Rows))
            {
                db.PlantingRows.Add(row).Property<string>("RowCode").CurrentValue = code;
            }

            await db.PlantPositions.AddRangeAsync(positions);
            await db.Plants.AddRangeAsync(plants);
            await db.SaveChangesAsync();

            zone1Id = z1.Id;
        }

        using var ownerClient = CreateAuthorizedClient(token);
        using var unfilteredRes = await ownerClient.GetAsync($"/api/orchards/{orchardId}/spatial-summary");
        using var filteredRes = await ownerClient.GetAsync($"/api/orchards/{orchardId}/spatial-summary?zoneId={zone1Id}");

        Assert.That(unfilteredRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(filteredRes.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var unfilteredDto = await unfilteredRes.Content.ReadFromJsonAsync<OrchardSpatialSummaryDto>(_jsonOptions);
        var filteredDto = await filteredRes.Content.ReadFromJsonAsync<OrchardSpatialSummaryDto>(_jsonOptions);

        Assert.Multiple(() =>
        {
            Assert.That(unfilteredDto!.PhysicalMetrics.TotalZones, Is.EqualTo(2));
            Assert.That(unfilteredDto.PhysicalMetrics.TotalPlantingRows, Is.EqualTo(5));
            Assert.That(unfilteredDto.PhysicalMetrics.TotalTreePositions, Is.EqualTo(50));
            Assert.That(unfilteredDto.PhysicalMetrics.PhysicalOccupiedPositions, Is.EqualTo(40));
            Assert.That(unfilteredDto.PhysicalMetrics.PhysicalEmptyPositions, Is.EqualTo(10));
            Assert.That(unfilteredDto.ZoneBreakdown, Has.Count.EqualTo(2));

            Assert.That(filteredDto!.FilterApplied.ZoneId, Is.EqualTo(zone1Id));
            Assert.That(filteredDto.PhysicalMetrics.TotalZones, Is.EqualTo(1));
            Assert.That(filteredDto.PhysicalMetrics.TotalPlantingRows, Is.EqualTo(2));
            Assert.That(filteredDto.PhysicalMetrics.TotalTreePositions, Is.EqualTo(20));
            Assert.That(filteredDto.PhysicalMetrics.PhysicalOccupiedPositions, Is.EqualTo(15));
            Assert.That(filteredDto.PhysicalMetrics.PhysicalEmptyPositions, Is.EqualTo(5));
            Assert.That(filteredDto.ZoneBreakdown, Has.Count.EqualTo(1));
            Assert.That(filteredDto.ZoneBreakdown[0].ZoneId, Is.EqualTo(zone1Id));
        });
    }

    // -------------------------------------------------------------------------
    // Helpers, Seeders, Snapshot & SQL Interceptors
    // -------------------------------------------------------------------------

    private static JsonSerializerOptions CreateEnumJsonOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new JsonStringEnumConverter());
        return options;
    }

    private static Polygon CreateNtsPolygon(double minX, double minY, double maxX, double maxY) =>
        _geometryFactory.CreatePolygon([
            new Coordinate(minX, minY),
            new Coordinate(maxX, minY),
            new Coordinate(maxX, maxY),
            new Coordinate(minX, maxY),
            new Coordinate(minX, minY)
        ]);

    private static LineString CreateNtsLineString(double x1, double y1, double x2, double y2) =>
        _geometryFactory.CreateLineString([
            new Coordinate(x1, y1),
            new Coordinate(x2, y2)
        ]);

    private static Point CreateNtsPoint(double x, double y) =>
        _geometryFactory.CreatePoint(new Coordinate(x, y));

    private HttpClient CreateAuthorizedClient(string token) =>
        CreateAuthorizedClient(_factory, token);

    private static HttpClient CreateAuthorizedClient(WebApplicationFactory<Program> factory, string token)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private WebApplicationFactory<Program> CreateFactoryWithInterceptor(IInterceptor interceptor, bool removeRetentionWorker = false)
    {
        return _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureTestServices(services =>
            {
                if (removeRetentionWorker)
                {
                    var workerDescriptors = services
                        .Where(static d =>
                            d.ServiceType == typeof(IHostedService) &&
                            (d.ImplementationType == typeof(AuditIpRetentionWorker) ||
                             string.Equals(d.ImplementationType?.Name, nameof(AuditIpRetentionWorker), StringComparison.Ordinal)))
                        .ToList();
                    foreach (var descriptor in workerDescriptors)
                    {
                        services.Remove(descriptor);
                    }
                }

                services.AddSingleton<IInterceptor>(interceptor);
            });
        });
    }

    private async Task<(string Token, Guid OrchardId, Guid OwnerId)> SetupOwnerAndOrchardAsync(
        bool withBoundary = true,
        bool active = true)
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var orchardLegacyCode = $"VO_{suffix}".Trim().ToUpperInvariant();
        var orchard = MemberOrchard.Create(
            $"Orchard {suffix}",
            "Ben Tre",
            approximateArea: 5000m,
            contactInformation: "0901234567",
            ownerId: ownerId);

        if (withBoundary)
        {
            orchard.UpdateBoundary(CreateNtsPolygon(105.70, 10.00, 105.80, 10.10));
        }

        if (!active)
        {
            orchard.Deactivate("Inactive for test.");
        }

        db.MemberOrchards.Add(orchard);
        db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = orchardLegacyCode;
        await db.SaveChangesAsync();

        return (token, orchard.Id, ownerId);
    }

    private async Task<(string Token, Guid OrchardId, Guid ZoneId, Guid OwnerId)> SetupOwnerOrchardAndZoneAsync()
    {
        var (token, orchardId, ownerId) = await SetupOwnerAndOrchardAsync(withBoundary: true);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var zoneLegacyCode = ($"ZN-{suffix}").Trim().ToUpperInvariant();
        var zone = Zone.Create(
            orchardId,
            $"Zone {suffix}",
            CreateNtsPolygon(105.71, 10.01, 105.79, 10.09));
        db.Zones.Add(zone);
        db.Entry(zone).Property<string>("ZoneCode").CurrentValue = zoneLegacyCode;
        await db.SaveChangesAsync();

        return (token, orchardId, zone.Id, ownerId);
    }

    private async Task<(string Token, Guid OrchardId, Guid ZoneId, Guid RowId, string RowVersion, Guid OwnerId)> SetupOwnerOrchardZoneAndRowAsync()
    {
        var (token, orchardId, zoneId, ownerId) = await SetupOwnerOrchardAndZoneAsync();

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var rowLegacyCode = ($"ROW-{Guid.NewGuid():N}"[..12]).Trim().ToUpperInvariant();
        var row = PlantingRow.Create(
            zoneId,
            "Seeded Planting Row",
            CreateNtsLineString(105.72, 10.02, 105.78, 10.02));
        db.PlantingRows.Add(row);
        db.Entry(row).Property<string>("RowCode").CurrentValue = rowLegacyCode;
        await db.SaveChangesAsync();

        return (token, orchardId, zoneId, row.Id, RowVersionHelper.ToBase64(row.RowVersion), ownerId);
    }

    private async Task SeedBulkInChunksAsync(
        IReadOnlyList<(FruitType Entity, string Code)> fruitTypes,
        IReadOnlyList<(Variety Entity, string Code)> varieties,
        IReadOnlyList<(Zone Entity, string Code)> zones,
        IReadOnlyList<(PlantingRow Entity, string Code)> rows,
        IReadOnlyList<PlantPosition> positions,
        IReadOnlyList<Plant> plants)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        db.Database.SetCommandTimeout(180);

        await AddLegacyCodedInChunksAsync(db, db.FruitTypes, fruitTypes, "Code");
        await AddLegacyCodedInChunksAsync(db, db.Varieties, varieties, "Code");
        await AddLegacyCodedInChunksAsync(db, db.Zones, zones, "ZoneCode");
        await AddLegacyCodedInChunksAsync(db, db.PlantingRows, rows, "RowCode");
        await AddInChunksAsync(db, db.PlantPositions, positions);
        await AddInChunksAsync(db, db.Plants, plants);
    }

    private static async Task AddLegacyCodedInChunksAsync<TEntity>(
        DbContext db, DbSet<TEntity> set, IReadOnlyList<(TEntity Entity, string Code)> entities, string propertyName)
        where TEntity : class
    {
        foreach (var chunk in entities.Chunk(50))
        {
            foreach (var (entity, code) in chunk)
            {
                set.Add(entity).Property<string>(propertyName).CurrentValue = LegacyCatalogCode.Normalize(code);
            }
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
        }
    }

    private static async Task AddInChunksAsync<TEntity>(
        DbContext db,
        DbSet<TEntity> set,
        IReadOnlyList<TEntity> entities)
        where TEntity : class
    {
        const int chunkSize = 50;
        for (var offset = 0; offset < entities.Count; offset += chunkSize)
        {
            var chunk = entities.Skip(offset).Take(chunkSize).ToArray();
            await set.AddRangeAsync(chunk);
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
        }
    }

    private static async Task<MapSearchResultDto> ExecuteLocateSearchAsync(
        HttpClient client,
        SpatialLocateCriteriaDto criteria)
    {
        var query = BuildSearchQuery(criteria);
        using var response = await client.GetAsync(query);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), $"Search URL '{query}' failed.");
        var dto = await response.Content.ReadFromJsonAsync<MapSearchResultDto>(_jsonOptions);
        Assert.That(dto, Is.Not.Null);
        return dto!;
    }

    private static string BuildSearchQuery(SpatialLocateCriteriaDto criteria)
    {
        List<string> parts = [];
        if (criteria.ZoneId is { } zoneId)
        {
            parts.Add($"zoneId={zoneId}");
        }

        if (criteria.RowId is { } rowId)
        {
            parts.Add($"rowId={rowId}");
        }

        if (criteria.VarietyId is { } varietyId)
        {
            parts.Add($"varietyId={varietyId}");
        }

        if (!string.IsNullOrEmpty(criteria.FruitType))
        {
            parts.Add($"fruitType={Uri.EscapeDataString(criteria.FruitType)}");
        }

        if (criteria.IsEmptyPosition is { } isEmpty)
        {
            parts.Add(isEmpty ? "isEmptyPosition=true" : "isEmptyPosition=false");
        }

        foreach (var status in criteria.LifecycleStatuses)
        {
            parts.Add($"lifecycleStatuses={status}");
        }

        foreach (var objectType in criteria.ObjectTypes)
        {
            parts.Add($"objectTypes={objectType}");
        }

        return "/api/orchardmap/search?" + string.Join("&", parts);
    }

    private static async Task AssertProblemDetailsAsync(
        HttpResponseMessage response,
        HttpStatusCode expectedStatus,
        string expectedErrorCode)
    {
        var body = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(expectedStatus), $"Body: {body}");
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
            Assert.That(root.GetProperty("status").GetInt32(), Is.EqualTo((int)expectedStatus));
            Assert.That(root.GetProperty("type").GetString(), Is.EqualTo("https://datatracker.ietf.org/doc/html/rfc9457"));
            Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo(expectedErrorCode));
            Assert.That(root.TryGetProperty("traceId", out var traceIdProp), Is.True);
            Assert.That(_hex32Regex.IsMatch(traceIdProp.GetString() ?? string.Empty), Is.True);
        });
    }

    private static async Task AssertValidationProblemAsync(
        HttpResponseMessage response,
        string? expectedField,
        params string[] expectedCodes)
    {
        var body = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest), $"Body: {body}");
            Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
            Assert.That(root.GetProperty("status").GetInt32(), Is.EqualTo(400));
            Assert.That(root.GetProperty("type").GetString(), Is.EqualTo("https://datatracker.ietf.org/doc/html/rfc9457"));
            Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ValidationFailed"));
            Assert.That(root.TryGetProperty("traceId", out var traceIdProp), Is.True);
            Assert.That(_hex32Regex.IsMatch(traceIdProp.GetString() ?? string.Empty), Is.True);

            var items = root.GetProperty("validationErrors").EnumerateArray().ToList();
            foreach (var expectedCode in expectedCodes)
            {
                var found = items.Any(e =>
                    e.GetProperty("code").GetString() == expectedCode &&
                    (expectedField is null || e.GetProperty("field").GetString() == expectedField));
                Assert.That(found, Is.True, $"Missing validationError field='{expectedField}' code='{expectedCode}'. Body: {body}");
            }
        });
    }

    private sealed record EightTableSnapshot(
        string OrchardToken,
        string ZonesSignature,
        string RowsSignature,
        string PositionsSignature,
        string PlantsSignature,
        string CareTasksSignature,
        string FindingsSignature,
        string HistoriesSignature,
        int GlobalOrchards,
        int GlobalZones,
        int GlobalRows,
        int GlobalPositions,
        int GlobalPlants,
        int GlobalCareTasks,
        int GlobalFindings,
        int GlobalHistories);

    private async Task<EightTableSnapshot> Capture8TableSnapshotAsync(Guid orchardId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var orchard = await db.MemberOrchards.AsNoTracking().SingleAsync(o => o.Id == orchardId);
        var zones = await db.Zones.AsNoTracking().Where(z => z.MemberOrchardId == orchardId).OrderBy(z => z.Id).Select(z => new { z.Id, Rv = RowVersionHelper.ToBase64(z.RowVersion) }).ToListAsync();
        var rows = await db.PlantingRows.AsNoTracking().Where(r => r.Zone!.MemberOrchardId == orchardId).OrderBy(r => r.Id).Select(r => new { r.Id, Rv = RowVersionHelper.ToBase64(r.RowVersion) }).ToListAsync();
        var positions = await db.PlantPositions.AsNoTracking().Where(p => p.PlantingRow!.Zone!.MemberOrchardId == orchardId).OrderBy(p => p.Id).Select(p => new { p.Id, Rv = RowVersionHelper.ToBase64(p.RowVersion) }).ToListAsync();
        var plants = await db.Plants.AsNoTracking().Where(p => p.PlantPosition!.PlantingRow!.Zone!.MemberOrchardId == orchardId).OrderBy(p => p.Id).Select(p => new { p.Id, Rv = RowVersionHelper.ToBase64(p.RowVersion) }).ToListAsync();
        var careTasks = await db.CareTasks.AsNoTracking().Where(t => t.MemberOrchardId == orchardId).OrderBy(t => t.Id).Select(t => new { t.Id, Rv = RowVersionHelper.ToBase64(t.RowVersion) }).ToListAsync();
        var findings = await db.Findings.AsNoTracking().Where(f => f.MemberOrchardId == orchardId).OrderBy(f => f.Id).Select(f => new { f.Id, Rv = RowVersionHelper.ToBase64(f.RowVersion) }).ToListAsync();
        var histories = await db.ChangeHistories.AsNoTracking().Where(h => h.EntityId == orchardId).OrderBy(h => h.Id).Select(h => new { h.Id, h.Action }).ToListAsync();

        return new EightTableSnapshot(
            $"{orchard.Id}:{RowVersionHelper.ToBase64(orchard.RowVersion)}",
            string.Join(";", zones.Select(static x => $"{x.Id}:{x.Rv}")),
            string.Join(";", rows.Select(static x => $"{x.Id}:{x.Rv}")),
            string.Join(";", positions.Select(static x => $"{x.Id}:{x.Rv}")),
            string.Join(";", plants.Select(static x => $"{x.Id}:{x.Rv}")),
            string.Join(";", careTasks.Select(static x => $"{x.Id}:{x.Rv}")),
            string.Join(";", findings.Select(static x => $"{x.Id}:{x.Rv}")),
            string.Join(";", histories.Select(static x => $"{x.Id}:{x.Action}")),
            await db.MemberOrchards.AsNoTracking().CountAsync(),
            await db.Zones.AsNoTracking().CountAsync(),
            await db.PlantingRows.AsNoTracking().CountAsync(),
            await db.PlantPositions.AsNoTracking().CountAsync(),
            await db.Plants.AsNoTracking().CountAsync(),
            await db.CareTasks.AsNoTracking().CountAsync(),
            await db.Findings.AsNoTracking().CountAsync(),
            await db.ChangeHistories.AsNoTracking().CountAsync());
    }

    private sealed class ReadOnlySqlWriteObserver : DbCommandInterceptor
    {
        public ConcurrentBag<string> WriteCommands { get; } = [];

        public void Reset()
        {
            WriteCommands.Clear();
        }

        private void Observe(string commandText)
        {
            if (commandText.Contains("__EFMigrationsHistory", StringComparison.OrdinalIgnoreCase) ||
                commandText.Contains("sp_getapplock", StringComparison.OrdinalIgnoreCase) ||
                commandText.Contains("PasswordResetDeliveries", StringComparison.OrdinalIgnoreCase) ||
                commandText.Contains("SecurityOperations", StringComparison.OrdinalIgnoreCase) ||
                (commandText.Contains("[ChangeHistories]", StringComparison.OrdinalIgnoreCase) &&
                 commandText.Contains("[ClientIp] = NULL", StringComparison.OrdinalIgnoreCase)))
            {
                return;
            }

            if (commandText.Contains("INSERT INTO", StringComparison.OrdinalIgnoreCase) ||
                commandText.Contains("UPDATE ", StringComparison.OrdinalIgnoreCase) ||
                commandText.Contains("DELETE FROM", StringComparison.OrdinalIgnoreCase) ||
                commandText.Contains("MERGE ", StringComparison.OrdinalIgnoreCase))
            {
                WriteCommands.Add(commandText);
            }
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            Observe(command.CommandText);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            Observe(command.CommandText);
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<object> result,
            CancellationToken cancellationToken = default)
        {
            Observe(command.CommandText);
            return base.ScalarExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    private sealed record ObservedSqlCommand(string CommandText, IReadOnlyList<int> TopBounds);

    private sealed class SpatialCapSqlObserver : DbCommandInterceptor
    {
        public ConcurrentQueue<ObservedSqlCommand> ObservedCommands { get; } = [];

        public void Reset()
        {
            ObservedCommands.Clear();
        }

        private void Observe(DbCommand command)
        {
            var text = command.CommandText;
            if (text.Contains("__EFMigrationsHistory", StringComparison.OrdinalIgnoreCase) ||
                text.Contains("sp_getapplock", StringComparison.OrdinalIgnoreCase) ||
                text.Contains("PasswordResetDeliveries", StringComparison.OrdinalIgnoreCase) ||
                text.Contains("SecurityOperations", StringComparison.OrdinalIgnoreCase) ||
                text.Contains("[ChangeHistories]", StringComparison.OrdinalIgnoreCase) ||
                text.Contains("CooperativeRepresentative", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            List<int> topBounds = [];
            foreach (Match match in _topParamRegex.Matches(text))
            {
                var paramName = match.Groups[1].Value;
                foreach (DbParameter parameter in command.Parameters)
                {
                    if (string.Equals(parameter.ParameterName, paramName, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(parameter.ParameterName, paramName.TrimStart('@'), StringComparison.OrdinalIgnoreCase))
                    {
                        if (parameter.Value is int intVal)
                        {
                            topBounds.Add(intVal);
                        }
                        else if (int.TryParse(
                            parameter.Value?.ToString(),
                            NumberStyles.Integer,
                            CultureInfo.InvariantCulture,
                            out var parsedInt))
                        {
                            topBounds.Add(parsedInt);
                        }

                        break;
                    }
                }
            }

            foreach (Match match in _topLiteralRegex.Matches(text))
            {
                if (int.TryParse(
                    match.Groups[1].Value,
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out var literalVal))
                {
                    topBounds.Add(literalVal);
                }
            }

            ObservedCommands.Enqueue(new ObservedSqlCommand(text, topBounds));
        }

        public override ValueTask<DbDataReader> ReaderExecutedAsync(
            DbCommand command,
            CommandExecutedEventData eventData,
            DbDataReader result,
            CancellationToken cancellationToken = default)
        {
            Observe(command);
            return base.ReaderExecutedAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<object?> ScalarExecutedAsync(
            DbCommand command,
            CommandExecutedEventData eventData,
            object? result,
            CancellationToken cancellationToken = default)
        {
            Observe(command);
            return base.ScalarExecutedAsync(command, eventData, result, cancellationToken);
        }
    }

    private sealed class SummarySerializableInterleavingInterceptor : DbCommandInterceptor
    {
        private int _signaled;

        public TaskCompletionSource<bool> FirstPlantPositionsSelectCompleted { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public IsolationLevel? CapturedIsolationLevel { get; private set; }

        private void ObserveCompleted(DbCommand command)
        {
            if (command.Transaction is not null)
            {
                CapturedIsolationLevel = command.Transaction.IsolationLevel;
            }

            if (command.CommandText.Contains("[PlantPositions]", StringComparison.OrdinalIgnoreCase) &&
                Interlocked.Exchange(ref _signaled, 1) == 0)
            {
                FirstPlantPositionsSelectCompleted.TrySetResult(true);
            }
        }

        public override ValueTask<DbDataReader> ReaderExecutedAsync(
            DbCommand command,
            CommandExecutedEventData eventData,
            DbDataReader result,
            CancellationToken cancellationToken = default)
        {
            ObserveCompleted(command);
            return base.ReaderExecutedAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<object?> ScalarExecutedAsync(
            DbCommand command,
            CommandExecutedEventData eventData,
            object? result,
            CancellationToken cancellationToken = default)
        {
            ObserveCompleted(command);
            return base.ScalarExecutedAsync(command, eventData, result, cancellationToken);
        }
    }
}
