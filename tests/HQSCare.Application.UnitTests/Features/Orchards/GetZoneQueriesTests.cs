using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Orchards.DTOs;
using HQSCare.Application.Features.Orchards.Queries.GetZoneById;
using HQSCare.Application.Features.Orchards.Queries.GetZonesPaged;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Orchards;

[TestFixture]
public class GetZoneQueriesTests
{
    [Test]
    public async Task GetZoneById_WhenOrchardDoesNotBelongToOwner_ShouldReturnNotFound()
    {
        var queries = new FakeOrchardQueries { OrchardBelongsToOwnerResult = false };
        var currentUser = new FakeCurrentUser(Guid.NewGuid());
        var handler = new GetZoneByIdQueryHandler(queries, currentUser);

        var orchardId = Guid.NewGuid();
        var result = await handler.Handle(new GetZoneByIdQuery(orchardId, Guid.NewGuid()), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFound(orchardId).Code));
        });
    }

    [Test]
    public async Task GetZoneById_WhenZoneNotFound_ShouldReturnNotFound()
    {
        var queries = new FakeOrchardQueries
        {
            OrchardBelongsToOwnerResult = true,
            ZoneResponse = null
        };
        var currentUser = new FakeCurrentUser(Guid.NewGuid());
        var handler = new GetZoneByIdQueryHandler(queries, currentUser);

        var zoneId = Guid.NewGuid();
        var result = await handler.Handle(new GetZoneByIdQuery(Guid.NewGuid(), zoneId), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(ZoneErrors.NotFound(zoneId).Code));
        });
    }

    [Test]
    public async Task GetZonesPaged_WhenOrchardDoesNotBelongToOwner_ShouldReturnNotFound()
    {
        var queries = new FakeOrchardQueries { OrchardBelongsToOwnerResult = false };
        var currentUser = new FakeCurrentUser(Guid.NewGuid());
        var handler = new GetZonesPagedQueryHandler(queries, currentUser);

        var orchardId = Guid.NewGuid();
        var result = await handler.Handle(new GetZonesPagedQuery(orchardId, 1, 10), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFound(orchardId).Code));
        });
    }

    [Test]
    public async Task GetZonesPaged_WhenValid_ShouldReturnPaginatedList()
    {
        var orchardId = Guid.NewGuid();
        var zoneDto = new ZoneDto(
            Guid.NewGuid(),
            orchardId,
            "ZN-01",
            "Khu 1",
            new GeoJsonPolygonDto("Polygon", []),
            "token");

        var queries = new FakeOrchardQueries
        {
            OrchardBelongsToOwnerResult = true,
            ZonesPagedResponse = new PaginatedList<ZoneDto>([zoneDto], 1, 1, 10)
        };
        var currentUser = new FakeCurrentUser(Guid.NewGuid());
        var handler = new GetZonesPagedQueryHandler(queries, currentUser);

        var result = await handler.Handle(new GetZonesPagedQuery(orchardId, 1, 10), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.Metadata.TotalCount, Is.EqualTo(1));
            Assert.That(result.Value.Items.Count, Is.EqualTo(1));
            Assert.That(result.Value.Items[0].ZoneCode, Is.EqualTo("ZN-01"));
        });
    }
}
