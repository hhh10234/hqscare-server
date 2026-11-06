using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.OrchardMap.DTOs;
using HQSCare.Application.Features.Plants;
using HQSCare.Application.Features.Plants.DTOs;
using HQSCare.Application.Features.Plants.Queries.GetPlantPositionHistory;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Plants;

[TestFixture]
public class GetPlantPositionHistoryQueryHandlerTests
{
    private FakePlantQueries _plantQueries = null!;
    private Guid _ownerId;
    private Guid _positionId;

    [SetUp]
    public void SetUp()
    {
        _plantQueries = new FakePlantQueries();
        _ownerId = Guid.NewGuid();
        _positionId = Guid.NewGuid();
    }

    private GetPlantPositionHistoryQueryHandler CreateHandler()
    {
        var provider = new TestServiceProvider();
        provider.Register<IPlantQueries>(_plantQueries);
        provider.Register<ICurrentUser>(new FakeCurrentUser(_ownerId));
        return TestHandlerFactory.Create<GetPlantPositionHistoryQueryHandler>(provider);
    }

    private static PlantPositionHistoryDto History(Guid positionId)
    {
        var location = new PlantLocationDto(
            positionId, 1, Guid.NewGuid(), "ROW-01", "Row 1", Guid.NewGuid(), "ZN-01", "Zone 1",
            new GeoJsonPointDto("Point", [106.15, 10.15]));
        return new PlantPositionHistoryDto(location, [], 0);
    }

    [Test]
    public async Task Handle_WhenPositionVisibleToCaller_ReturnsHistory()
    {
        var history = History(_positionId);
        _plantQueries.PositionHistories[(_ownerId, _positionId)] = history;

        var result = await CreateHandler().Handle(new GetPlantPositionHistoryQuery(_positionId), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value, Is.SameAs(history));
        });
    }

    [Test]
    public async Task Handle_WhenPositionNotVisibleToCaller_ReturnsPlantPositionNotFound()
    {
        var result = await CreateHandler().Handle(new GetPlantPositionHistoryQuery(_positionId), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(PlantPositionErrors.NotFound(_positionId)));
        });
    }

    [Test]
    public async Task Handle_UsesCurrentUserIdAsOwner()
    {
        _plantQueries.PositionHistories[(Guid.NewGuid(), _positionId)] = History(_positionId);

        var result = await CreateHandler().Handle(new GetPlantPositionHistoryQuery(_positionId), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True, "Another owner's position must not be returned to the caller.");
            Assert.That(result.Error.Code, Is.EqualTo(PlantPositionErrors.NotFoundCode));
        });
    }
}
