using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.OrchardMap;
using HQSCare.Application.Features.OrchardMap.Contracts;
using HQSCare.Application.Features.OrchardMap.Queries.SearchOrchardObjects;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NUnit.Framework;
using HQSCare.Application.Features.OrchardMap.Common;

namespace HQSCare.Application.UnitTests.Features.OrchardMap;

[TestFixture]
public class SearchOrchardObjectsQueryHandlerTests
{
    private static readonly GeoJsonPolygon _boundary = new(
        "Polygon",
        [[[106.0, 10.0], [106.5, 10.0], [106.5, 10.5], [106.0, 10.5], [106.0, 10.0]]]);

    private static readonly OrchardObjectType[] _allTypes =
        [OrchardObjectType.Zone, OrchardObjectType.Row, OrchardObjectType.Position, OrchardObjectType.Plant];

    private FakeOrchardMapQueries _orchardMapQueries = null!;
    private Guid _ownerId;
    private Guid _orchardId;

    [SetUp]
    public void SetUp()
    {
        _orchardMapQueries = new FakeOrchardMapQueries();
        _ownerId = Guid.NewGuid();
        _orchardId = Guid.NewGuid();
    }

    private SearchOrchardObjectsQueryHandler CreateHandler()
    {
        var provider = new TestServiceProvider();
        provider.Register<IOrchardMapQueries>(_orchardMapQueries);
        provider.Register<ICurrentUser>(new FakeCurrentUser(_ownerId));
        return TestHandlerFactory.Create<SearchOrchardObjectsQueryHandler>(provider);
    }

    private void SeedOwnOrchard(GeoJsonPolygon? boundary)
    {
        _orchardMapQueries.OrchardsByOwnerId[_ownerId] =
            new OrchardMapHeaderResponse(_orchardId, "Green Valley Orchard", OrchardStatus.Active, boundary);
    }

    private static SearchOrchardObjectsQuery BySearchTerm(string? searchTerm) => new(searchTerm, null, null, null, null, null);

    [Test]
    public async Task Handle_WhenCallerHasNoOrchard_ReturnsNotFoundForOwner()
    {
        var result = await CreateHandler().Handle(BySearchTerm("ROW"), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(MemberOrchardErrors.NotFoundForOwner));
            Assert.That(_orchardMapQueries.SearchCallCount, Is.Zero);
        });
    }

    [Test]
    public async Task Handle_UsesCurrentUserIdToFindOrchard()
    {
        _orchardMapQueries.OrchardsByOwnerId[Guid.NewGuid()] =
            new OrchardMapHeaderResponse(Guid.NewGuid(), "Other Owner Orchard", OrchardStatus.Active, _boundary);

        var result = await CreateHandler().Handle(BySearchTerm("ROW"), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True, "Another owner's orchard must never be searched.");
            Assert.That(result.Error, Is.EqualTo(MemberOrchardErrors.NotFoundForOwner));
            Assert.That(_orchardMapQueries.SearchCallCount, Is.Zero);
        });
    }

    [Test]
    public async Task Handle_WhenBoundaryMissing_ReturnsHasBoundaryFalseWithoutSearching()
    {
        SeedOwnOrchard(boundary: null);

        var result = await CreateHandler().Handle(BySearchTerm("ROW"), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Value.HasBoundary, Is.False);
            Assert.That(result.Value.Zones, Is.Empty);
            Assert.That(result.Value.Rows, Is.Empty);
            Assert.That(result.Value.Positions, Is.Empty);
            Assert.That(result.Value.Plants, Is.Empty);
            Assert.That(result.Value.TruncatedTypes, Is.Empty);
            Assert.That(_orchardMapQueries.SearchCallCount, Is.Zero);
        });
    }

    [Test]
    public async Task Handle_SearchesInCallersOrchard()
    {
        SeedOwnOrchard(_boundary);
        var zoneId = Guid.NewGuid();
        var rowId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();

        var result = await CreateHandler().Handle(
            new SearchOrchardObjectsQuery(null, zoneId, rowId, varietyId, null, null),
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        var criteria = _orchardMapQueries.LastSearchCriteria;
        Assert.That(criteria, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(result.Value.HasBoundary, Is.True);
            Assert.That(_orchardMapQueries.SearchCallCount, Is.EqualTo(1));
            Assert.That(_orchardMapQueries.LastSearchOrchardId, Is.EqualTo(_orchardId));
            Assert.That(criteria!.ZoneId, Is.EqualTo(zoneId));
            Assert.That(criteria.RowId, Is.EqualTo(rowId));
            Assert.That(criteria.VarietyId, Is.EqualTo(varietyId));
            Assert.That(criteria.SearchTerm, Is.Null);
            Assert.That(criteria.LifecycleStatuses, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_WithFruitTypeId_ForwardsIdWithoutLegacyCode()
    {
        SeedOwnOrchard(_boundary);
        var fruitTypeId = Guid.NewGuid();

        var result = await CreateHandler().Handle(
            BySearchTerm(null) with { FruitTypeId = fruitTypeId },
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        var criteria = _orchardMapQueries.LastSearchCriteria;
        Assert.That(criteria, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(criteria!.FruitTypeId, Is.EqualTo(fruitTypeId));
            Assert.That(_orchardMapQueries.LastSearchOrchardId, Is.EqualTo(_orchardId));
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Handle_WithObsoleteFruitTypeKey_ChecksOwnershipBeforeRejecting(bool ownsOrchard)
    {
        if (ownsOrchard)
        {
            SeedOwnOrchard(boundary: null);
        }

        var result = await CreateHandler().Handle(
            BySearchTerm(null) with { FruitTypeId = Guid.NewGuid(), HasObsoleteFruitTypeQuery = true },
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(_orchardMapQueries.SearchCallCount, Is.Zero);
            if (ownsOrchard)
            {
                Assert.That(result.Error, Is.TypeOf<ValidationError>());
                Assert.That(result.Error.Code, Is.EqualTo(ValidationErrorCodes.ValidationFailed));
            }
            else
            {
                Assert.That(result.Error, Is.EqualTo(MemberOrchardErrors.NotFoundForOwner));
            }
        });
    }

    [Test]
    public async Task Handle_TrimsAndNormalizesSearchTermToFormC()
    {
        SeedOwnOrchard(_boundary);

        // "Cafe" + combining acute accent (NFD) must reach the query as the single precomposed "é" (NFC).
        await CreateHandler().Handle(BySearchTerm("  Cafe\u0301  "), CancellationToken.None);

        Assert.That(_orchardMapQueries.LastSearchCriteria?.SearchTerm, Is.EqualTo("Caf\u00E9"));
    }

    [Test]
    public async Task Handle_WhenSearchTermIsWhitespace_PassesNullSearchTerm()
    {
        SeedOwnOrchard(_boundary);

        await CreateHandler().Handle(
            new SearchOrchardObjectsQuery("   ", Guid.NewGuid(), null, null, null, null),
            CancellationToken.None);

        Assert.That(_orchardMapQueries.LastSearchCriteria?.SearchTerm, Is.Null);
    }

    [Test]
    public async Task Handle_WhenObjectTypesEmpty_SearchesAllFourTypes()
    {
        SeedOwnOrchard(_boundary);

        await CreateHandler().Handle(
            new SearchOrchardObjectsQuery("ROW", null, null, null, null, []),
            CancellationToken.None);

        Assert.That(_orchardMapQueries.LastSearchCriteria?.ObjectTypes, Is.EquivalentTo(_allTypes));
    }

    [Test]
    public async Task Handle_WhenObjectTypesRepeated_PassesDistinctTypes()
    {
        SeedOwnOrchard(_boundary);

        await CreateHandler().Handle(
            new SearchOrchardObjectsQuery("ROW", null, null, null, null, [OrchardObjectType.Row, OrchardObjectType.Row, OrchardObjectType.Plant]),
            CancellationToken.None);

        Assert.That(
            _orchardMapQueries.LastSearchCriteria?.ObjectTypes,
            Is.EquivalentTo([OrchardObjectType.Row, OrchardObjectType.Plant]));
    }

    [Test]
    public async Task Handle_WhenLifecycleStatusesRepeated_PassesDistinctStatuses()
    {
        SeedOwnOrchard(_boundary);

        await CreateHandler().Handle(
            new SearchOrchardObjectsQuery(
                null,
                null,
                null,
                null,
                [PlantLifecycleStatus.Removed, PlantLifecycleStatus.Ended, PlantLifecycleStatus.Removed],
                null),
            CancellationToken.None);

        Assert.That(
            _orchardMapQueries.LastSearchCriteria?.LifecycleStatuses,
            Is.EquivalentTo([PlantLifecycleStatus.Removed, PlantLifecycleStatus.Ended]));
    }

    [Test]
    public async Task Handle_ReturnsItemsAndTruncatedTypesFromQueries()
    {
        SeedOwnOrchard(_boundary);
        var zone = new MapSearchZoneResponse(Guid.NewGuid(), "North Zone", _boundary);
        var row = new MapSearchRowResponse(
            Guid.NewGuid(), zone.Id, zone.ZoneName, "First Row", new GeoJsonLineString("LineString", [[106.1, 10.1], [106.2, 10.2]]));
        var position = new MapSearchPositionResponse(
            Guid.NewGuid(), zone.Id, zone.ZoneName, row.Id, row.RowName, 1, new GeoJsonPoint("Point", [106.15, 10.15]), null);
        var plant = new MapSearchPlantResponse(
            Guid.NewGuid(),
            zone.Id,
            zone.ZoneName,
            row.Id,
            row.RowName,
            position.Id,
            1,
            Guid.NewGuid(),
            "Phuc Trach Pomelo",
            PlantLifecycleStatus.Dead,
            new DateOnly(2026, 1, 10),
            new DateOnly(2026, 9, 1),
            position.Location);
        _orchardMapQueries.SearchResult = new MapSearchItemsResponse([zone], [row], [position], [plant], [OrchardObjectType.Plant]);

        var result = await CreateHandler().Handle(BySearchTerm("A"), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Value.HasBoundary, Is.True);
            Assert.That(result.Value.Zones, Is.EqualTo(new[] { zone }));
            Assert.That(result.Value.Rows, Is.EqualTo(new[] { row }));
            Assert.That(result.Value.Positions, Is.EqualTo(new[] { position }));
            Assert.That(result.Value.Plants, Is.EqualTo(new[] { plant }));
            Assert.That(result.Value.TruncatedTypes, Is.EquivalentTo([OrchardObjectType.Plant]));
        });
    }
}
