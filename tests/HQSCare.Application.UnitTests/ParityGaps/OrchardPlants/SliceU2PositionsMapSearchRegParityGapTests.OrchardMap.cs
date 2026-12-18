using FluentValidation.TestHelper;
using HQSCare.Application.Features.OrchardMap.Contracts;
using HQSCare.Application.Features.OrchardMap.Queries.GetOrchardMap;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Enums;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;
using MapGeoJsonLineStringDto = HQSCare.Application.Features.OrchardMap.Contracts.GeoJsonLineString;
using MapGeoJsonPointDto = HQSCare.Application.Features.OrchardMap.Contracts.GeoJsonPoint;
using HQSCare.Application.Features.OrchardMap.Common;
using HQSCare.Application.Features.OrchardMap.Validation;

namespace HQSCare.Application.UnitTests.ParityGaps;

public sealed partial class SliceU2PositionsMapSearchRegParityGapTests
{
    // =========================================================================
    // Orchard-Map.md Parity Gaps (UT-MAP-008, 011, 012, 013, 018)
    // =========================================================================

    // UT-MAP-008: Inactive orchard allows map reads per SPEC 12.3
    [Test]
    public async Task GetOrchardMapHandler_WhenOrchardIsInactive_ShouldReturnSuccessWithLayers()
    {
        var ownerId = Guid.NewGuid();
        var orchardId = Guid.NewGuid();
        var zone = new MapZoneResponse(Guid.NewGuid(), "Zone 1", _mapBoundaryDto, 1, 0);
        var queries = new FakeOrchardMapQueries
        {
            LayersResult = new OrchardMapLayersResponse([zone], [], [], [])
        };
        queries.OrchardsByOwnerId[ownerId] =
            new OrchardMapHeaderResponse(orchardId, "Dormant Orchard", OrchardStatus.Inactive, _mapBoundaryDto);

        var handler = new GetOrchardMapQueryHandler(queries, new FakeCurrentUser(ownerId), new FakeTimeProvider(_fixedUtcNow));
        var result = await handler.Handle(new GetOrchardMapQuery(null, null, null, null, null), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.OrchardId, Is.EqualTo(orchardId));
            Assert.That(result.Value.Status, Is.EqualTo(OrchardStatus.Inactive));
            Assert.That(result.Value.HasBoundary, Is.True);
            Assert.That(result.Value.Boundary, Is.EqualTo(_mapBoundaryDto));
            Assert.That(result.Value.Zones, Has.Count.EqualTo(1));
            Assert.That(queries.GetMapLayersCallCount, Is.EqualTo(1));
        });
    }

    // UT-MAP-011 gap: symmetric single-bound subsets (MinLatitude only, MaxLongitude only, MaxLatitude only)
    [Test]
    public void GetOrchardMapValidator_WhenSingleBoundProvided_ShouldRequireOtherThreeBounds()
    {
        var validator = new GetOrchardMapQueryValidator();

        var onlyMinLat = validator.TestValidate(new GetOrchardMapQuery(null, null, 10.1, null, null));
        onlyMinLat.ShouldHaveValidationErrorFor(x => x.MinLongitude).WithErrorCode(OrchardMapValidationCodes.MinLongitudeRequired);
        onlyMinLat.ShouldHaveValidationErrorFor(x => x.MaxLongitude).WithErrorCode(OrchardMapValidationCodes.MaxLongitudeRequired);
        onlyMinLat.ShouldHaveValidationErrorFor(x => x.MaxLatitude).WithErrorCode(OrchardMapValidationCodes.MaxLatitudeRequired);
        onlyMinLat.ShouldNotHaveValidationErrorFor(x => x.MinLatitude);

        var onlyMaxLon = validator.TestValidate(new GetOrchardMapQuery(null, null, null, 106.4, null));
        onlyMaxLon.ShouldHaveValidationErrorFor(x => x.MinLongitude).WithErrorCode(OrchardMapValidationCodes.MinLongitudeRequired);
        onlyMaxLon.ShouldHaveValidationErrorFor(x => x.MinLatitude).WithErrorCode(OrchardMapValidationCodes.MinLatitudeRequired);
        onlyMaxLon.ShouldHaveValidationErrorFor(x => x.MaxLatitude).WithErrorCode(OrchardMapValidationCodes.MaxLatitudeRequired);
        onlyMaxLon.ShouldNotHaveValidationErrorFor(x => x.MaxLongitude);

        var onlyMaxLat = validator.TestValidate(new GetOrchardMapQuery(null, null, null, null, 10.4));
        onlyMaxLat.ShouldHaveValidationErrorFor(x => x.MinLongitude).WithErrorCode(OrchardMapValidationCodes.MinLongitudeRequired);
        onlyMaxLat.ShouldHaveValidationErrorFor(x => x.MinLatitude).WithErrorCode(OrchardMapValidationCodes.MinLatitudeRequired);
        onlyMaxLat.ShouldHaveValidationErrorFor(x => x.MaxLongitude).WithErrorCode(OrchardMapValidationCodes.MaxLongitudeRequired);
        onlyMaxLat.ShouldNotHaveValidationErrorFor(x => x.MaxLatitude);
    }

    // UT-MAP-012 gap: symmetric out-of-range variants (MinLongitude=181, MinLatitude=91, MaxLongitude=-181, MaxLatitude=-91)
    [Test]
    public void GetOrchardMapValidator_SymmetricOutOfRangeBounds_ShouldFailWithOutOfRangeCodes()
    {
        var validator = new GetOrchardMapQueryValidator();
        var validArea = new GetOrchardMapQuery(null, 106.1, 10.1, 106.4, 10.4);

        validator.TestValidate(new GetOrchardMapQuery(null, -180.0, -90.0, 180.0, 90.0))
            .ShouldNotHaveAnyValidationErrors();

        validator.TestValidate(validArea with { MinLongitude = 181.0 })
            .ShouldHaveValidationErrorFor(x => x.MinLongitude)
            .WithErrorCode(OrchardMapValidationCodes.MinLongitudeOutOfRange);

        validator.TestValidate(validArea with { MinLatitude = 91.0 })
            .ShouldHaveValidationErrorFor(x => x.MinLatitude)
            .WithErrorCode(OrchardMapValidationCodes.MinLatitudeOutOfRange);

        validator.TestValidate(validArea with { MaxLongitude = -181.0 })
            .ShouldHaveValidationErrorFor(x => x.MaxLongitude)
            .WithErrorCode(OrchardMapValidationCodes.MaxLongitudeOutOfRange);

        validator.TestValidate(validArea with { MaxLatitude = -91.0 })
            .ShouldHaveValidationErrorFor(x => x.MaxLatitude)
            .WithErrorCode(OrchardMapValidationCodes.MaxLatitudeOutOfRange);
    }

    // UT-MAP-013 gap: MaxLongitude < MinLongitude and MaxLatitude == MinLatitude
    [Test]
    public void GetOrchardMapValidator_RemainingRelativeOrderingViolations_ShouldFail()
    {
        var validator = new GetOrchardMapQueryValidator();

        validator.TestValidate(new GetOrchardMapQuery(null, 106.1, 10.1, 106.0, 10.4))
            .ShouldHaveValidationErrorFor(x => x.MaxLongitude)
            .WithErrorCode(OrchardMapValidationCodes.MaxLongitudeOutOfRange);

        validator.TestValidate(new GetOrchardMapQuery(null, 106.1, 10.0, 106.4, 10.0))
            .ShouldHaveValidationErrorFor(x => x.MaxLatitude)
            .WithErrorCode(OrchardMapValidationCodes.MaxLatitudeOutOfRange);
    }

    // UT-MAP-018: OrchardMapResponse, child DTOs, nullability, and shallow record 'with' semantics
    [Test]
    public void OrchardMapDtos_ConstructionNullabilityAndShallowWith_ShouldPreserveContract()
    {
        var orchardId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var rowId = Guid.NewGuid();
        var posId1 = Guid.NewGuid();
        var posId2 = Guid.NewGuid();
        var plantId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();

        var lineDto = new MapGeoJsonLineStringDto("LineString", [[106.1, 10.1], [106.2, 10.2]]);
        var pointDto = new MapGeoJsonPointDto("Point", [106.15, 10.15]);
        var plantDto = new MapPlantResponse(plantId, varietyId, "Pomelo", PlantLifecycleStatus.Active, _defaultPlantingDate);
        var zoneDto = new MapZoneResponse(zoneId, "North", _mapBoundaryDto, 2, 1);
        var rowDto = new MapRowResponse(rowId, zoneId, "Row 1", lineDto, 1, 0);
        var posWithPlant = new MapPositionResponse(posId1, rowId, 1, pointDto, plantDto, 1, 0);
        var posWithoutPlant = new MapPositionResponse(posId2, rowId, 2, pointDto, null, 0, 0);
        var layersDto = new OrchardMapLayersResponse([zoneDto], [rowDto], [posWithPlant, posWithoutPlant], [OrchardMapLayer.Positions]);
        var bbox = new MapBoundingBox(106.1, 10.1, 106.4, 10.4);

        var populatedMap = new OrchardMapResponse(
            orchardId, "Orchard 1", OrchardStatus.Active, true, _mapBoundaryDto,
            [zoneDto], [rowDto], [posWithPlant, posWithoutPlant], [OrchardMapLayer.Positions]);
        var emptyMap = new OrchardMapResponse(
            orchardId, "Orchard 1", OrchardStatus.Inactive, false, null, [], [], [], []);

        var renamedMap = populatedMap with { OrchardName = "Renamed Orchard" };
        var clearedPosition = posWithPlant with { CurrentPlant = null };

        Assert.Multiple(() =>
        {
            Assert.That(populatedMap.Boundary, Is.SameAs(_mapBoundaryDto));
            Assert.That(populatedMap.Zones[0], Is.SameAs(zoneDto));
            Assert.That(populatedMap.Rows[0], Is.SameAs(rowDto));
            Assert.That(populatedMap.Positions[0].CurrentPlant, Is.SameAs(plantDto));
            Assert.That(populatedMap.Positions[1].CurrentPlant, Is.Null);
            Assert.That(layersDto.TruncatedLayers, Has.Count.EqualTo(1));
            Assert.That(bbox.MinLongitude, Is.EqualTo(106.1));
            Assert.That(bbox.MaxLatitude, Is.EqualTo(10.4));

            Assert.That(emptyMap.HasBoundary, Is.False);
            Assert.That(emptyMap.Boundary, Is.Null);
            Assert.That(emptyMap.Zones, Is.Empty);
            Assert.That(emptyMap.Rows, Is.Empty);
            Assert.That(emptyMap.Positions, Is.Empty);
            Assert.That(emptyMap.TruncatedLayers, Is.Empty);

            Assert.That(renamedMap.OrchardName, Is.EqualTo("Renamed Orchard"));
            Assert.That(renamedMap.Boundary, Is.SameAs(_mapBoundaryDto));
            Assert.That(clearedPosition.CurrentPlant, Is.Null);
            Assert.That(clearedPosition.Id, Is.EqualTo(posId1));
        });
    }
}
