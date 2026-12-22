using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.OrchardMap.Contracts;
using HQSCare.Application.Features.Plants;
using HQSCare.Application.Features.Plants.Contracts;
using HQSCare.Application.Features.Plants.Queries.GetPlantDetail;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NUnit.Framework;
using HQSCare.Application.Features.Plants.Common;

namespace HQSCare.Application.UnitTests.Features.Plants;

[TestFixture]
public class GetPlantDetailQueryHandlerTests
{
    private FakePlantQueries _plantQueries = null!;
    private Guid _ownerId;
    private Guid _plantId;

    [SetUp]
    public void SetUp()
    {
        _plantQueries = new FakePlantQueries();
        _ownerId = Guid.NewGuid();
        _plantId = Guid.NewGuid();
    }

    private GetPlantDetailQueryHandler CreateHandler()
    {
        var provider = new TestServiceProvider();
        provider.Register<IPlantQueries>(_plantQueries);
        provider.Register<ICurrentUser>(new FakeCurrentUser(_ownerId));
        return TestHandlerFactory.Create<GetPlantDetailQueryHandler>(provider);
    }

    private static PlantDetailResponse Detail(Guid plantId)
    {
        var plantingDate = new DateOnly(2026, 3, 1);
        var location = new PlantLocationResponse(
            Guid.NewGuid(), 1, Guid.NewGuid(), "Row 1", Guid.NewGuid(), "Zone 1",
            new GeoJsonPoint("Point", [106.15, 10.15]));
        var linkedHistory = new PlantLinkedHistoryResponse([], 0, [], 0, [], 0, [], 0, HarvestHistoryAvailable: false);

        return new PlantDetailResponse(
            plantId, [0, 0, 0, 0, 0, 0, 0, 1], location, Guid.NewGuid(), "Phuc Trach Pomelo", plantingDate,
            PlantLifecycleStatus.Active, false, plantingDate, null, null, null,
            PlantStatusHistory.Build(PlantLifecycleStatus.Active, plantingDate, plantingDate, null), [], 0, linkedHistory);
    }

    [Test]
    public async Task Handle_WhenPlantVisibleToCaller_ReturnsDetail()
    {
        var detail = Detail(_plantId);
        _plantQueries.Details[(_ownerId, _plantId)] = detail;

        var result = await CreateHandler().Handle(new GetPlantDetailQuery(_plantId), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value, Is.SameAs(detail));
        });
    }

    [Test]
    public async Task Handle_WhenPlantNotVisibleToCaller_ReturnsPlantNotFound()
    {
        var result = await CreateHandler().Handle(new GetPlantDetailQuery(_plantId), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(PlantErrors.NotFound(_plantId)));
        });
    }

    [Test]
    public async Task Handle_UsesCurrentUserIdAsOwner()
    {
        _plantQueries.Details[(Guid.NewGuid(), _plantId)] = Detail(_plantId);

        var result = await CreateHandler().Handle(new GetPlantDetailQuery(_plantId), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True, "Another owner's plant must not be returned to the caller.");
            Assert.That(result.Error.Code, Is.EqualTo(PlantErrors.NotFoundCode));
        });
    }
}
