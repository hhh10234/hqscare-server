using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.OrchardMap;
using HQSCare.Application.Features.OrchardMap.DTOs;
using HQSCare.Application.Features.OrchardMap.Queries.GetOrchardMap;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.OrchardMap;

[TestFixture]
public class GetOrchardMapQueryHandlerTests
{
    // 2026-10-28 17:30 UTC is already 2026-10-29 in Vietnam (UTC+7).
    private static readonly DateTimeOffset _utcNow = new(2026, 10, 28, 17, 30, 0, TimeSpan.Zero);
    private static readonly DateOnly _vietnamToday = new(2026, 10, 29);

    private static readonly GeoJsonPolygonDto _boundary = new(
        "Polygon",
        [[[106.0, 10.0], [106.5, 10.0], [106.5, 10.5], [106.0, 10.5], [106.0, 10.0]]]);

    private static readonly OrchardMapLayer[] _allLayers =
        [OrchardMapLayer.Boundary, OrchardMapLayer.Zones, OrchardMapLayer.Rows, OrchardMapLayer.Positions];

    private static readonly OrchardMapLayer[] _zonesAndRows = [OrchardMapLayer.Zones, OrchardMapLayer.Rows];

    private static readonly OrchardMapLayer[] _positionsOnly = [OrchardMapLayer.Positions];

    private FakeOrchardMapQueries _orchardMapQueries = null!;
    private FakeTimeProvider _timeProvider = null!;
    private Guid _ownerId;
    private Guid _orchardId;

    [SetUp]
    public void SetUp()
    {
        _orchardMapQueries = new FakeOrchardMapQueries();
        _timeProvider = new FakeTimeProvider(_utcNow);
        _ownerId = Guid.NewGuid();
        _orchardId = Guid.NewGuid();
    }

    private GetOrchardMapQueryHandler CreateHandler()
    {
        var provider = new TestServiceProvider();
        provider.Register<IOrchardMapQueries>(_orchardMapQueries);
        provider.Register<ICurrentUser>(new FakeCurrentUser(_ownerId));
        provider.Register<TimeProvider>(_timeProvider);
        return TestHandlerFactory.Create<GetOrchardMapQueryHandler>(provider);
    }

    private void SeedOwnOrchard(GeoJsonPolygonDto? boundary)
    {
        _orchardMapQueries.OrchardsByOwnerId[_ownerId] =
            new OrchardMapHeaderDto(_orchardId, "ORC-01", "Green Valley Orchard", OrchardStatus.Active, boundary);
    }

    private static GetOrchardMapQuery NoFilters() => new(null, null, null, null, null);

    [Test]
    public async Task Handle_WhenCallerHasNoOrchard_ReturnsNotFoundForOwner()
    {
        var result = await CreateHandler().Handle(NoFilters(), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(MemberOrchardErrors.NotFoundForOwner));
            Assert.That(_orchardMapQueries.GetMapLayersCallCount, Is.Zero);
        });
    }

    [Test]
    public async Task Handle_UsesCurrentUserIdToFindOrchard()
    {
        _orchardMapQueries.OrchardsByOwnerId[Guid.NewGuid()] =
            new OrchardMapHeaderDto(Guid.NewGuid(), "ORC-99", "Other Owner Orchard", OrchardStatus.Active, _boundary);

        var result = await CreateHandler().Handle(NoFilters(), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True, "Another owner's orchard must never be returned to the caller.");
            Assert.That(result.Error, Is.EqualTo(MemberOrchardErrors.NotFoundForOwner));
            Assert.That(_orchardMapQueries.GetMapLayersCallCount, Is.Zero);
        });
    }

    [Test]
    public async Task Handle_WhenBoundaryMissing_ReturnsNoSpatialDataWithoutQueryingLayers()
    {
        SeedOwnOrchard(boundary: null);

        var result = await CreateHandler().Handle(NoFilters(), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        var map = result.Value;
        Assert.Multiple(() =>
        {
            Assert.That(map.OrchardId, Is.EqualTo(_orchardId));
            Assert.That(map.HasBoundary, Is.False);
            Assert.That(map.Boundary, Is.Null);
            Assert.That(map.Zones, Is.Empty);
            Assert.That(map.Rows, Is.Empty);
            Assert.That(map.Positions, Is.Empty);
            Assert.That(map.TruncatedLayers, Is.Empty);
            Assert.That(_orchardMapQueries.GetMapLayersCallCount, Is.Zero);
        });
    }

    [Test]
    public async Task Handle_WhenLayersEmpty_QueriesAllFourLayers()
    {
        SeedOwnOrchard(_boundary);

        var result = await CreateHandler().Handle(NoFilters() with { Layers = [] }, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.HasBoundary, Is.True);
            Assert.That(result.Value.Boundary, Is.EqualTo(_boundary));
            Assert.That(_orchardMapQueries.LastOrchardId, Is.EqualTo(_orchardId));
            Assert.That(_orchardMapQueries.LastLayers, Is.EquivalentTo(_allLayers));
        });
    }

    [Test]
    public async Task Handle_WhenLayersRepeated_QueriesEachLayerOnce()
    {
        SeedOwnOrchard(_boundary);
        var query = NoFilters() with { Layers = [OrchardMapLayer.Zones, OrchardMapLayer.Zones, OrchardMapLayer.Rows] };

        await CreateHandler().Handle(query, CancellationToken.None);

        Assert.That(_orchardMapQueries.LastLayers, Is.EquivalentTo(_zonesAndRows));
    }

    [Test]
    public async Task Handle_WhenBoundaryLayerNotRequested_ReturnsNullBoundaryButHasBoundaryTrue()
    {
        SeedOwnOrchard(_boundary);
        var query = NoFilters() with { Layers = [OrchardMapLayer.Zones] };

        var result = await CreateHandler().Handle(query, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.HasBoundary, Is.True);
            Assert.That(result.Value.Boundary, Is.Null);
        });
    }

    [Test]
    public async Task Handle_WhenAreaProvided_PassesBoundingBox()
    {
        SeedOwnOrchard(_boundary);
        var query = new GetOrchardMapQuery(null, 106.1, 10.1, 106.4, 10.4);

        await CreateHandler().Handle(query, CancellationToken.None);

        Assert.That(_orchardMapQueries.LastArea, Is.EqualTo(new MapBoundingBox(106.1, 10.1, 106.4, 10.4)));
    }

    [Test]
    public async Task Handle_WhenAreaAbsent_PassesNullBoundingBox()
    {
        SeedOwnOrchard(_boundary);

        await CreateHandler().Handle(NoFilters(), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(_orchardMapQueries.GetMapLayersCallCount, Is.EqualTo(1));
            Assert.That(_orchardMapQueries.LastArea, Is.Null);
        });
    }

    [Test]
    public async Task Handle_PassesVietnamToday()
    {
        SeedOwnOrchard(_boundary);

        await CreateHandler().Handle(NoFilters(), CancellationToken.None);

        Assert.That(_orchardMapQueries.LastToday, Is.EqualTo(_vietnamToday));
    }

    [Test]
    public async Task Handle_ReturnsLayersAndTruncatedLayersFromQueries()
    {
        SeedOwnOrchard(_boundary);
        var zone = new MapZoneDto(Guid.NewGuid(), "ZN-01", "Zone 1", _boundary, 2, 1);
        _orchardMapQueries.LayersResult = new OrchardMapLayersDto([zone], [], [], [OrchardMapLayer.Positions]);

        var result = await CreateHandler().Handle(NoFilters(), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.OrchardCode, Is.EqualTo("ORC-01"));
            Assert.That(result.Value.Status, Is.EqualTo(OrchardStatus.Active));
            Assert.That(result.Value.Zones, Has.Count.EqualTo(1));
            Assert.That(result.Value.Zones[0], Is.EqualTo(zone));
            Assert.That(result.Value.TruncatedLayers, Is.EqualTo(_positionsOnly));
        });
    }
}
