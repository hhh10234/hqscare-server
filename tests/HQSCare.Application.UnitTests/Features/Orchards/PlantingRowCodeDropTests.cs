#if NAME_KEY_DROP
using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Orchards.Commands.CreatePlantingRow;
using HQSCare.Application.Features.Orchards.Commands.DeletePlantingRow;
using HQSCare.Application.Features.Orchards.DTOs;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Orchards;

[TestFixture]
public sealed class PlantingRowCodeDropTests
{
    private const string RowName = "North row";
    private const string LineStringType = "LineString";
    private static readonly byte[] RowVersion = [1, 2, 3, 4, 5, 6, 7, 8];

    [Test]
    public async Task Create_WhenLegacyAdapterIsAbsent_StagesRowAndCodeFreeAudit()
    {
        var data = CreateOrchard();
        var handler = TestHandlerFactory.Create<CreatePlantingRowCommandHandler>(data.CreateServices());
        var geometry = new GeoJsonLineStringDto(LineStringType, Coordinates());
        var command = new CreatePlantingRowCommand(data.Orchard.Id, data.Zone.Id, RowName, geometry);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        var row = data.Rows.PlantingRows.Single();
        var audit = data.History.Histories.Single();
        Assert.Multiple(() =>
        {
            Assert.That(result.Value.Id, Is.EqualTo(row.Id));
            Assert.That(row.ZoneId, Is.EqualTo(data.Zone.Id));
            Assert.That(row.RowName, Is.EqualTo(RowName));
            Assert.That(row.RowLineGeometry.SRID, Is.EqualTo(4326));
            Assert.That(audit.OldValues, Is.Null);
        });
        AssertAudit(audit, row, data.ActorId, "Create", audit.NewValues);
    }

    [Test]
    public async Task Create_WhenLineIsOutsideZone_DoesNotStageRowOrAudit()
    {
        var data = CreateOrchard();
        var handler = TestHandlerFactory.Create<CreatePlantingRowCommandHandler>(data.CreateServices());
        var geometry = new GeoJsonLineStringDto(LineStringType, [[106.0, 10.02], [106.01, 10.04]]);
        var command = new CreatePlantingRowCommand(data.Orchard.Id, data.Zone.Id, RowName, geometry);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(PlantingRowErrors.NotWithinZonePolygon));
            Assert.That(data.Rows.PlantingRows, Is.Empty);
            Assert.That(data.History.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Delete_WhenRowHasNoLegacyCode_StagesRemovalAndCodeFreeAudit()
    {
        var data = CreateOrchard();
        var row = SeedRow(data);
        var handler = TestHandlerFactory.Create<DeletePlantingRowCommandHandler>(data.CreateServices());
        var command = new DeletePlantingRowCommand(data.Orchard.Id, data.Zone.Id, row.Id, Convert.ToBase64String(RowVersion));

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        var audit = data.History.Histories.Single();
        Assert.Multiple(() =>
        {
            Assert.That(data.Rows.PlantingRows, Is.Empty);
            Assert.That(data.Rows.OriginalRowVersions.GetValueOrDefault(row.Id), Is.EqualTo(RowVersion));
            Assert.That(audit.NewValues, Is.Null);
        });
        AssertAudit(audit, row, data.ActorId, "Delete", audit.OldValues);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Delete_WhenRowHasPositionsOrAssociatedHistory_BehavesAsHybridDelete(bool hasPositions)
    {
        var data = CreateOrchard();
        var row = SeedRow(data);
        if (hasPositions)
        {
            var point = row.RowLineGeometry.Factory.CreatePoint(new Coordinate(105.73, 10.03));
            row.AddPosition(PlantPosition.Create(row.Id, 1, point));
        }
        else
        {
            data.Rows.HasHistoryResponse = true;
        }

        var handler = TestHandlerFactory.Create<DeletePlantingRowCommandHandler>(data.CreateServices());
        var command = new DeletePlantingRowCommand(data.Orchard.Id, data.Zone.Id, row.Id, Convert.ToBase64String(RowVersion));

        var result = await handler.Handle(command, CancellationToken.None);

        if (hasPositions)
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(result.Error, Is.EqualTo(PlantingRowErrors.CannotDeleteWithPositions));
                Assert.That(row.IsDeleted, Is.False);
                Assert.That(data.Rows.PlantingRows.Single(), Is.SameAs(row));
                Assert.That(data.History.Histories, Is.Empty);
            });
        }
        else
        {
            Assert.That(result.IsSuccess, Is.True);
            var audit = data.History.Histories.Single();
            Assert.Multiple(() =>
            {
                Assert.That(row.IsDeleted, Is.True);
                Assert.That(row.DeletedAt, Is.Not.Null);
                Assert.That(row.RowName, Is.EqualTo(PlantingRow.BuildArchivedRowName(RowName, row.Id)));
                Assert.That(data.Rows.PlantingRows.Single(), Is.SameAs(row));
                Assert.That(audit.NewValues, Is.Null);
            });
            AssertAudit(audit, row, data.ActorId, "Delete", audit.OldValues);
        }
    }

    private static void AssertAudit(ChangeHistory audit, PlantingRow row, Guid actorId, string action, string? values)
    {
        Assert.That(values, Is.Not.Null);
        using var snapshot = JsonDocument.Parse(values!);
        var payload = snapshot.RootElement;
        var geometry = payload.GetProperty("RowLineGeometry");
        var coordinates = geometry.GetProperty("Coordinates").EnumerateArray()
            .Select(point => point.EnumerateArray().Select(value => value.GetDouble()).ToArray()).ToArray();
        string[] fields = ["RowName", "RowLineGeometry"];

        Assert.Multiple(() =>
        {
            Assert.That(audit.EntityType, Is.EqualTo("PlantingRow"));
            Assert.That(audit.EntityId, Is.EqualTo(row.Id));
            Assert.That(audit.ChangedBy, Is.EqualTo(actorId));
            Assert.That(audit.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(audit.Action, Is.EqualTo(action));
            Assert.That(audit.ChangedFields?.Split(','), Is.EquivalentTo(fields));
            Assert.That(payload.TryGetProperty("RowCode", out _), Is.False);
            Assert.That(payload.GetProperty("RowName").GetString(), Is.EqualTo(RowName));
            Assert.That(geometry.GetProperty("Type").GetString(), Is.EqualTo(LineStringType));
            Assert.That(coordinates, Is.EqualTo(Coordinates()));
        });
    }

    private static OrchardData CreateOrchard()
    {
        var actorId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Test orchard", "Test address", ownerId: actorId);
        var geometry = new GeometryFactory(new PrecisionModel(), 4326);
        var zone = Zone.Create(orchard.Id, "Test zone", geometry.CreatePolygon([
            new Coordinate(105.70, 10.00), new Coordinate(105.80, 10.00), new Coordinate(105.80, 10.10),
            new Coordinate(105.70, 10.10), new Coordinate(105.70, 10.00)]));
        return new OrchardData(actorId, orchard, zone);
    }

    private static PlantingRow SeedRow(OrchardData data)
    {
        var line = data.Zone.ZonePolygon.Factory.CreateLineString(
            Coordinates().Select(point => new Coordinate(point[0], point[1])).ToArray());
        var row = PlantingRow.Create(data.Zone.Id, RowName, line);
        data.Rows.PlantingRows.Add(row);
        return row;
    }

    private static double[][] Coordinates() => [[105.72, 10.02], [105.74, 10.04]];

    private sealed record OrchardData(Guid ActorId, MemberOrchard Orchard, Zone Zone)
    {
        public FakePlantingRowRepository Rows { get; } = new();
        public FakePlantPositionRepository Positions { get; } = new();
        public FakeChangeHistoryRepository History { get; } = new();

        public TestServiceProvider CreateServices()
        {
            var orchards = new FakeMemberOrchardRepository();
            orchards.Orchards.Add(Orchard);
            var zones = new FakeZoneRepository();
            zones.Zones.Add(Zone);

            // Do not register any legacy-code interface, even when a historical fake implements it.
            return new TestServiceProvider()
                .Register<IMemberOrchardRepository>(orchards)
                .Register<IZoneRepository>(zones)
                .Register<IPlantingRowRepository>(Rows)
                .Register<IPlantPositionRepository>(Positions)
                .Register<IChangeHistoryRepository>(History)
                .Register<ICurrentUser>(new FakeCurrentUser(ActorId))
                .Register(TimeProvider.System);
        }
    }
}
#endif
