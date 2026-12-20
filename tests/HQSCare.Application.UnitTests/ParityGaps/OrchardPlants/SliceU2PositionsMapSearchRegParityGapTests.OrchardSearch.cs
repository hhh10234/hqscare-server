using FluentValidation.TestHelper;
using HQSCare.Application.Features.OrchardMap.Contracts;
using HQSCare.Application.Features.OrchardMap.Queries.SearchOrchardObjects;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Enums;
using NUnit.Framework;
using MapGeoJsonLineStringDto = HQSCare.Application.Features.OrchardMap.Contracts.GeoJsonLineString;
using MapGeoJsonPointDto = HQSCare.Application.Features.OrchardMap.Contracts.GeoJsonPoint;
using HQSCare.Application.Features.OrchardMap.Common;

namespace HQSCare.Application.UnitTests.ParityGaps;

public sealed partial class SliceU2PositionsMapSearchRegParityGapTests
{
    // =========================================================================
    // Orchard-Search.md Parity Gaps (UT-SRC-010, 011, 015, 016)
    // =========================================================================

    // UT-SRC-010: Inactive orchard allows object search per SPEC 15.3
    [Test]
    public async Task SearchOrchardObjectsHandler_WhenOrchardIsInactive_ShouldSearchAndReturnItems()
    {
        var ownerId = Guid.NewGuid();
        var orchardId = Guid.NewGuid();
        var rowLine = new MapGeoJsonLineStringDto("LineString", [[106.1, 10.1], [106.2, 10.2]]);
        var matchingRow = new MapSearchRowResponse(Guid.NewGuid(), Guid.NewGuid(), "Zone 1", "Row One", rowLine);

        var queries = new FakeOrchardMapQueries
        {
            SearchResult = new MapSearchItemsResponse([], [matchingRow], [], [], [])
        };
        queries.OrchardsByOwnerId[ownerId] =
            new OrchardMapHeaderResponse(orchardId, "Dormant Orchard", OrchardStatus.Inactive, _mapBoundaryDto);

        var handler = new SearchOrchardObjectsQueryHandler(queries, new FakeCurrentUser(ownerId));
        var result = await handler.Handle(
            new SearchOrchardObjectsQuery("ROW", null, null, null, null, null),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.HasBoundary, Is.True);
            Assert.That(result.Value.Rows, Has.Count.EqualTo(1));
            Assert.That(result.Value.Rows[0], Is.EqualTo(matchingRow));
            Assert.That(queries.SearchCallCount, Is.EqualTo(1));
            Assert.That(queries.LastSearchOrchardId, Is.EqualTo(orchardId));
        });
    }

    // UT-SRC-011 gap: only RowId or only VarietyId passes validation
    [Test]
    public void SearchOrchardObjectsValidator_WhenOnlyRowIdOrOnlyVarietyIdProvided_ShouldPass()
    {
        var validator = new SearchOrchardObjectsQueryValidator();

        validator.TestValidate(new SearchOrchardObjectsQuery(null, null, Guid.NewGuid(), null, null, null))
            .ShouldNotHaveAnyValidationErrors();

        validator.TestValidate(new SearchOrchardObjectsQuery(null, null, null, Guid.NewGuid(), null, null))
            .ShouldNotHaveAnyValidationErrors();
    }

    // UT-SRC-015: combined criteria, all criteria populated, 100-char + ObjectTypes, Vietnamese diacritics
    [Test]
    public void SearchOrchardObjectsValidator_MultiCriteriaMaxLengthAndDiacritics_ShouldPass()
    {
        var validator = new SearchOrchardObjectsQueryValidator();

        validator.TestValidate(new SearchOrchardObjectsQuery("ROW", Guid.NewGuid(), null, null, null, null))
            .ShouldNotHaveAnyValidationErrors();

        validator.TestValidate(new SearchOrchardObjectsQuery(
            "Pomelo",
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            [PlantLifecycleStatus.Active, PlantLifecycleStatus.Removed],
            _searchAllTypes))
            .ShouldNotHaveAnyValidationErrors();

        validator.TestValidate(new SearchOrchardObjectsQuery(
            new string('a', 100),
            null,
            null,
            null,
            null,
            [OrchardObjectType.Zone, OrchardObjectType.Plant]))
            .ShouldNotHaveAnyValidationErrors();

        validator.TestValidate(new SearchOrchardObjectsQuery("B\u01b0\u1edfi Di\u1ec5n", null, null, null, null, null))
            .ShouldNotHaveAnyValidationErrors();
    }

    // UT-SRC-016: MapSearchResultResponse, child search DTOs, DateOnly fields, nullability, shallow 'with' semantics
    [Test]
    public void OrchardSearchDtos_ConstructionNullabilityDateOnlyAndShallowWith_ShouldPreserveContract()
    {
        var zoneId = Guid.NewGuid();
        var rowId = Guid.NewGuid();
        var posId1 = Guid.NewGuid();
        var posId2 = Guid.NewGuid();
        var plantId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var plantingDate = new DateOnly(2026, 9, 1);
        var effectiveDate = new DateOnly(2026, 10, 15);

        var lineDto = new MapGeoJsonLineStringDto("LineString", [[106.1, 10.1], [106.2, 10.2]]);
        var pointDto = new MapGeoJsonPointDto("Point", [106.15, 10.15]);
        var currentPlant = new MapPlantResponse(plantId, varietyId, "Pomelo", PlantLifecycleStatus.Active, plantingDate);
        var searchZone = new MapSearchZoneResponse(zoneId, "Zone 1", _mapBoundaryDto);
        var searchRow = new MapSearchRowResponse(rowId, zoneId, "Zone 1", "Row 1", lineDto);
        var searchPosWithPlant = new MapSearchPositionResponse(posId1, zoneId, "Zone 1", rowId, "Row 1", 1, pointDto, currentPlant);
        var searchPosNoPlant = new MapSearchPositionResponse(posId2, zoneId, "Zone 1", rowId, "Row 1", 2, pointDto, null);
        var searchPlantActive = new MapSearchPlantResponse(
            plantId, zoneId, "Zone 1", rowId, "Row 1", posId1, 1, varietyId, "Pomelo",
            PlantLifecycleStatus.Active, plantingDate, plantingDate, pointDto);
        var searchPlantRemoved = new MapSearchPlantResponse(
            Guid.NewGuid(), zoneId, "Zone 1", rowId, "Row 1", posId2, 2, varietyId, "Pomelo",
            PlantLifecycleStatus.Removed, plantingDate, effectiveDate, pointDto);

        var searchCriteria = new OrchardSearchCriteria(
            "Pomelo", zoneId, rowId, varietyId, [PlantLifecycleStatus.Active], _searchAllTypes);

        var populatedResult = new MapSearchResultResponse(
            true, [searchZone], [searchRow], [searchPosWithPlant, searchPosNoPlant],
            [searchPlantActive, searchPlantRemoved], [OrchardObjectType.Plant]);
        var emptyResult = new MapSearchResultResponse(false, [], [], [], [], []);

        var copiedResult = populatedResult with { HasBoundary = false };
        var copiedPos = searchPosWithPlant with { CurrentPlant = null };
        var copiedPlant = searchPlantActive with { LifecycleStatus = PlantLifecycleStatus.Ended };
        var copiedCriteria = searchCriteria with { SearchTerm = "Updated" };

        Assert.Multiple(() =>
        {
            Assert.That(populatedResult.HasBoundary, Is.True);
            Assert.That(populatedResult.Positions[0].CurrentPlant, Is.SameAs(currentPlant));
            Assert.That(populatedResult.Positions[1].CurrentPlant, Is.Null);
            Assert.That(searchPlantRemoved.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Removed));
            Assert.That(searchPlantRemoved.PlantingDate, Is.EqualTo(plantingDate));
            Assert.That(searchPlantRemoved.StatusEffectiveDate, Is.EqualTo(effectiveDate));
            Assert.That(searchPlantRemoved.Location, Is.SameAs(pointDto));

            Assert.That(emptyResult.HasBoundary, Is.False);
            Assert.That(emptyResult.Zones, Is.Empty);
            Assert.That(emptyResult.Rows, Is.Empty);
            Assert.That(emptyResult.Positions, Is.Empty);
            Assert.That(emptyResult.Plants, Is.Empty);
            Assert.That(emptyResult.TruncatedTypes, Is.Empty);

            Assert.That(copiedResult.HasBoundary, Is.False);
            Assert.That(copiedResult.Zones, Has.Count.EqualTo(1));
            Assert.That(copiedPos.CurrentPlant, Is.Null);
            Assert.That(copiedPos.Id, Is.EqualTo(posId1));
            Assert.That(copiedPlant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Ended));
            Assert.That(copiedCriteria.SearchTerm, Is.EqualTo("Updated"));
            Assert.That(copiedCriteria.ZoneId, Is.EqualTo(zoneId));
        });
    }
}
