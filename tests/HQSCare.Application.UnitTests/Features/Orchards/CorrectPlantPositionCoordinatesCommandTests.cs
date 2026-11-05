using FluentValidation.TestHelper;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Orchards.Commands.CorrectPlantPositionCoordinates;
using HQSCare.Application.Features.Orchards.DTOs;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Orchards;

[TestFixture]
public class CorrectPlantPositionCoordinatesCommandTests
{
    private static readonly GeometryFactory Factory = new(new PrecisionModel(), 4326);

    private static Polygon CreateStandardZonePolygon()
    {
        return Factory.CreatePolygon(
        [
            new Coordinate(105.0, 10.0),
            new Coordinate(106.0, 10.0),
            new Coordinate(106.0, 11.0),
            new Coordinate(105.0, 11.0),
            new Coordinate(105.0, 10.0)
        ]);
    }

    private static LineString CreateStandardRowLine()
    {
        return Factory.CreateLineString(
        [
            new Coordinate(105.2, 10.2),
            new Coordinate(105.8, 10.8)
        ]);
    }

    [Test]
    public void Validator_WhenValidCommand_ShouldPass()
    {
        var validator = new CorrectPlantPositionCoordinatesCommandValidator();
        var rowVersionBase64 = Convert.ToBase64String(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });
        var command = new CorrectPlantPositionCoordinatesCommand(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            new PositionCoordinatesDto(105.5, 10.5), rowVersionBase64);

        var result = validator.TestValidate(command);
        result.ShouldNotHaveAnyValidationErrors();
    }

    [TestCase(-181.0)]
    [TestCase(181.0)]
    public void Validator_WhenLongitudeOutOfRange_ShouldFail(double lon)
    {
        var validator = new CorrectPlantPositionCoordinatesCommandValidator();
        var rowVersionBase64 = Convert.ToBase64String(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });
        var command = new CorrectPlantPositionCoordinatesCommand(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            new PositionCoordinatesDto(lon, 10.5), rowVersionBase64);

        var result = validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.Coordinates.Longitude)
            .WithErrorCode(PlantPositionValidationCodes.CoordinatesLongitudeOutOfRange);
    }

    [Test]
    public void Validator_WhenRowVersionInvalidFormat_ShouldFail()
    {
        var validator = new CorrectPlantPositionCoordinatesCommandValidator();
        var command = new CorrectPlantPositionCoordinatesCommand(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            new PositionCoordinatesDto(105.5, 10.5), "invalid-base64");

        var result = validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(PlantPositionValidationCodes.RowVersionInvalidFormat);
    }

    [Test]
    public async Task Handler_WhenOrchardNotFound_ShouldReturnNotFound()
    {
        var orchardRepo = new FakeMemberOrchardRepository();
        var zoneRepo = new FakeZoneRepository();
        var rowRepo = new FakePlantingRowRepository();
        var posRepo = new FakePlantPositionRepository();
        var plantRepo = new FakePlantRepository();
        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(Guid.NewGuid());
        var handler = new CorrectPlantPositionCoordinatesCommandHandler(
            orchardRepo, zoneRepo, rowRepo, posRepo, plantRepo, historyRepo, currentUser, TimeProvider.System);

        var rowVersionBase64 = Convert.ToBase64String(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });
        var command = new CorrectPlantPositionCoordinatesCommand(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            new PositionCoordinatesDto(105.5, 10.5), rowVersionBase64);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFound(command.OrchardId).Code));
    }

    [Test]
    public async Task Handler_WhenRowVersionMismatch_ShouldReturnConcurrencyConflict()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("VO-01", "Vườn 1", "Bến Tre");
        orchard.AssignOwner(ownerId);

        var zone = Zone.Create(orchard.Id, "ZONE-01", "Khu 1", CreateStandardZonePolygon());
        var row = PlantingRow.Create(zone.Id, "ROW-01", "Hàng 1", CreateStandardRowLine());
        var position = PlantPosition.Create(row.Id, 1, Factory.CreatePoint(new Coordinate(105.2, 10.2)));
        typeof(PlantPosition).GetProperty(nameof(PlantPosition.RowVersion))!
            .SetValue(position, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Zones.Add(zone);
        var rowRepo = new FakePlantingRowRepository();
        rowRepo.PlantingRows.Add(row);
        var posRepo = new FakePlantPositionRepository();
        posRepo.Positions.Add(position);
        var plantRepo = new FakePlantRepository();
        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(ownerId);
        var handler = new CorrectPlantPositionCoordinatesCommandHandler(
            orchardRepo, zoneRepo, rowRepo, posRepo, plantRepo, historyRepo, currentUser, TimeProvider.System);

        var staleRowVersion = Convert.ToBase64String(new byte[] { 8, 7, 6, 5, 4, 3, 2, 1 });
        var command = new CorrectPlantPositionCoordinatesCommand(
            orchard.Id, zone.Id, row.Id, position.Id,
            new PositionCoordinatesDto(105.3, 10.3), staleRowVersion);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(PlantPositionErrors.ConcurrencyConflict));
    }

    [Test]
    public async Task Handler_WhenPointOutsideZonePolygon_ShouldReturnNotWithinZonePolygon()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("VO-01", "Vườn 1", "Bến Tre");
        orchard.AssignOwner(ownerId);

        var zone = Zone.Create(orchard.Id, "ZONE-01", "Khu 1", CreateStandardZonePolygon());
        var row = PlantingRow.Create(zone.Id, "ROW-01", "Hàng 1", CreateStandardRowLine());
        var position = PlantPosition.Create(row.Id, 1, Factory.CreatePoint(new Coordinate(105.2, 10.2)));
        typeof(PlantPosition).GetProperty(nameof(PlantPosition.RowVersion))!
            .SetValue(position, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Zones.Add(zone);
        var rowRepo = new FakePlantingRowRepository();
        rowRepo.PlantingRows.Add(row);
        var posRepo = new FakePlantPositionRepository();
        posRepo.Positions.Add(position);
        var plantRepo = new FakePlantRepository();
        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(ownerId);
        var handler = new CorrectPlantPositionCoordinatesCommandHandler(
            orchardRepo, zoneRepo, rowRepo, posRepo, plantRepo, historyRepo, currentUser, TimeProvider.System);

        var validRowVersion = Convert.ToBase64String(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });
        // Point (100.0, 5.0) is far outside zone (105..106, 10..11)
        var command = new CorrectPlantPositionCoordinatesCommand(
            orchard.Id, zone.Id, row.Id, position.Id,
            new PositionCoordinatesDto(100.0, 5.0), validRowVersion);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(PlantPositionErrors.NotWithinZonePolygon));
    }

    [Test]
    public async Task Handler_WhenExactCoordinateEquality_ShouldReturnNoOpWithoutAudit()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("VO-01", "Vườn 1", "Bến Tre");
        orchard.AssignOwner(ownerId);

        var zone = Zone.Create(orchard.Id, "ZONE-01", "Khu 1", CreateStandardZonePolygon());
        var row = PlantingRow.Create(zone.Id, "ROW-01", "Hàng 1", CreateStandardRowLine());
        var position = PlantPosition.Create(row.Id, 1, Factory.CreatePoint(new Coordinate(105.2, 10.2)));
        typeof(PlantPosition).GetProperty(nameof(PlantPosition.RowVersion))!
            .SetValue(position, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Zones.Add(zone);
        var rowRepo = new FakePlantingRowRepository();
        rowRepo.PlantingRows.Add(row);
        var posRepo = new FakePlantPositionRepository();
        posRepo.Positions.Add(position);
        var plantRepo = new FakePlantRepository();
        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(ownerId);
        var handler = new CorrectPlantPositionCoordinatesCommandHandler(
            orchardRepo, zoneRepo, rowRepo, posRepo, plantRepo, historyRepo, currentUser, TimeProvider.System);

        var validRowVersion = Convert.ToBase64String(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });
        var command = new CorrectPlantPositionCoordinatesCommand(
            orchard.Id, zone.Id, row.Id, position.Id,
            new PositionCoordinatesDto(105.2, 10.2), validRowVersion);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.Coordinates.Longitude, Is.EqualTo(105.2));
        Assert.That(result.Value.Coordinates.Latitude, Is.EqualTo(10.2));
        Assert.That(historyRepo.Histories, Is.Empty);
    }

    [Test]
    public async Task Handler_WhenValidCorrection_ShouldUpdateCoordinatesAndRecordAudit()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("VO-01", "Vườn 1", "Bến Tre");
        orchard.AssignOwner(ownerId);

        var zone = Zone.Create(orchard.Id, "ZONE-01", "Khu 1", CreateStandardZonePolygon());
        var row = PlantingRow.Create(zone.Id, "ROW-01", "Hàng 1", CreateStandardRowLine());
        var position = PlantPosition.Create(row.Id, 1, Factory.CreatePoint(new Coordinate(105.2, 10.2)));
        typeof(PlantPosition).GetProperty(nameof(PlantPosition.RowVersion))!
            .SetValue(position, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Zones.Add(zone);
        var rowRepo = new FakePlantingRowRepository();
        rowRepo.PlantingRows.Add(row);
        var posRepo = new FakePlantPositionRepository();
        posRepo.Positions.Add(position);
        var plantRepo = new FakePlantRepository();
        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(ownerId);
        var handler = new CorrectPlantPositionCoordinatesCommandHandler(
            orchardRepo, zoneRepo, rowRepo, posRepo, plantRepo, historyRepo, currentUser, TimeProvider.System);

        var validRowVersion = Convert.ToBase64String(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });
        var command = new CorrectPlantPositionCoordinatesCommand(
            orchard.Id, zone.Id, row.Id, position.Id,
            new PositionCoordinatesDto(105.3, 10.3), validRowVersion);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(position.Coordinates.X, Is.EqualTo(105.3));
        Assert.That(position.Coordinates.Y, Is.EqualTo(10.3));
        Assert.That(rowRepo.ExistsInZoneCallCount, Is.EqualTo(1));
        Assert.That(rowRepo.GetByIdCallCount, Is.EqualTo(0));
        Assert.That(posRepo.GetByIdCallCount, Is.EqualTo(1));
        Assert.That(posRepo.GetByRowIdCallCount, Is.EqualTo(0));
        Assert.That(historyRepo.Histories, Has.Count.EqualTo(1));
        var history = historyRepo.Histories.Single();
        Assert.That(history.Action, Is.EqualTo("Update"));
        Assert.That(history.ChangedFields, Is.EqualTo("Coordinates"));
    }

    [Test]
    public async Task Handler_WhenRowBelongsToDifferentZone_ShouldReturnRowNotFoundWithoutHydratingRowOrPosition()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("VO-01", "Vườn 1", "Bến Tre");
        orchard.AssignOwner(ownerId);

        var zone = Zone.Create(orchard.Id, "ZONE-01", "Khu 1", CreateStandardZonePolygon());
        var foreignZone = Zone.Create(orchard.Id, "ZONE-02", "Khu 2", CreateStandardZonePolygon());
        var foreignRow = PlantingRow.Create(foreignZone.Id, "ROW-01", "Hàng 1", CreateStandardRowLine());
        var position = PlantPosition.Create(foreignRow.Id, 1, Factory.CreatePoint(new Coordinate(105.2, 10.2)));
        typeof(PlantPosition).GetProperty(nameof(PlantPosition.RowVersion))!
            .SetValue(position, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Zones.Add(zone);
        zoneRepo.Zones.Add(foreignZone);
        var rowRepo = new FakePlantingRowRepository();
        rowRepo.PlantingRows.Add(foreignRow);
        var posRepo = new FakePlantPositionRepository();
        posRepo.Positions.Add(position);
        var plantRepo = new FakePlantRepository();
        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(ownerId);
        var handler = new CorrectPlantPositionCoordinatesCommandHandler(
            orchardRepo, zoneRepo, rowRepo, posRepo, plantRepo, historyRepo, currentUser, TimeProvider.System);

        var validRowVersion = Convert.ToBase64String(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });
        var command = new CorrectPlantPositionCoordinatesCommand(
            orchard.Id, zone.Id, foreignRow.Id, position.Id,
            new PositionCoordinatesDto(105.3, 10.3), validRowVersion);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(PlantingRowErrors.NotFound(foreignRow.Id).Code));
            Assert.That(rowRepo.ExistsInZoneCallCount, Is.EqualTo(1));
            Assert.That(rowRepo.GetByIdCallCount, Is.EqualTo(0));
            Assert.That(posRepo.GetByIdCallCount, Is.EqualTo(0));
            Assert.That(posRepo.GetByRowIdCallCount, Is.EqualTo(0));
            Assert.That(historyRepo.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handler_WhenZoneVerticesExceed500_ReturnsResourceBudgetExceeded()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("VO-01", "Vườn 1", "Bến Tre");
        orchard.AssignOwner(ownerId);

        var zone = Zone.Create(orchard.Id, "ZONE-01", "Khu 1", CreateStandardZonePolygon());
        var row = PlantingRow.Create(zone.Id, "ROW-01", "Hàng 1", CreateStandardRowLine());
        var position = PlantPosition.Create(row.Id, 1, Factory.CreatePoint(new Coordinate(105.2, 10.2)));

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var zoneRepo = new FakeZoneRepository
        {
            CustomVertexCount = 501
        };
        zoneRepo.Zones.Add(zone);
        var rowRepo = new FakePlantingRowRepository();
        rowRepo.PlantingRows.Add(row);
        var posRepo = new FakePlantPositionRepository();
        posRepo.Positions.Add(position);
        var plantRepo = new FakePlantRepository();
        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(ownerId);
        var handler = new CorrectPlantPositionCoordinatesCommandHandler(
            orchardRepo, zoneRepo, rowRepo, posRepo, plantRepo, historyRepo, currentUser, TimeProvider.System);

        var validRowVersion = Convert.ToBase64String(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });
        var command = new CorrectPlantPositionCoordinatesCommand(
            orchard.Id, zone.Id, row.Id, position.Id,
            new PositionCoordinatesDto(105.3, 10.3), validRowVersion);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(PlantPositionErrors.ResourceBudgetExceeded.Code));
    }

    [Test]
    public async Task Handler_WhenPositionHasEndedPlant_ResponseHasPlantIsTrue()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("VO-01", "Vườn 1", "Bến Tre");
        orchard.AssignOwner(ownerId);

        var zone = Zone.Create(orchard.Id, "ZONE-01", "Khu 1", CreateStandardZonePolygon());
        var row = PlantingRow.Create(zone.Id, "ROW-01", "Hàng 1", CreateStandardRowLine());
        var position = PlantPosition.Create(row.Id, 1, Factory.CreatePoint(new Coordinate(105.2, 10.2)));
        typeof(PlantPosition).GetProperty(nameof(PlantPosition.RowVersion))!
            .SetValue(position, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Zones.Add(zone);
        var rowRepo = new FakePlantingRowRepository();
        rowRepo.PlantingRows.Add(row);
        var posRepo = new FakePlantPositionRepository();
        posRepo.Positions.Add(position);

        var plantRepo = new FakePlantRepository();
        // Seed ended plant
        var endedPlant = Plant.CreateHistorical(
            position.Id, Guid.NewGuid(), new DateOnly(2025, 1, 1),
            Domain.Enums.PlantLifecycleStatus.Ended, new DateOnly(2025, 6, 1), new DateOnly(2026, 1, 1),
            "Row decommissioned").Value;
        await plantRepo.AddAsync(endedPlant);

        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(ownerId);
        var handler = new CorrectPlantPositionCoordinatesCommandHandler(
            orchardRepo, zoneRepo, rowRepo, posRepo, plantRepo, historyRepo, currentUser, TimeProvider.System);

        var validRowVersion = Convert.ToBase64String(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });
        var command = new CorrectPlantPositionCoordinatesCommand(
            orchard.Id, zone.Id, row.Id, position.Id,
            new PositionCoordinatesDto(105.3, 10.3), validRowVersion);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.HasPlant, Is.True);
    }

    [Test]
    public void Handler_WhenCancellationRequested_ThrowsOperationCanceledException()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("VO-01", "Vườn 1", "Bến Tre");
        orchard.AssignOwner(ownerId);

        var zone = Zone.Create(orchard.Id, "ZONE-01", "Khu 1", CreateStandardZonePolygon());
        var row = PlantingRow.Create(zone.Id, "ROW-01", "Hàng 1", CreateStandardRowLine());
        var position = PlantPosition.Create(row.Id, 1, Factory.CreatePoint(new Coordinate(105.2, 10.2)));

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var zoneRepo = new FakeZoneRepository();
        var rowRepo = new FakePlantingRowRepository();
        var posRepo = new FakePlantPositionRepository();
        var plantRepo = new FakePlantRepository();
        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(ownerId);
        var handler = new CorrectPlantPositionCoordinatesCommandHandler(
            orchardRepo, zoneRepo, rowRepo, posRepo, plantRepo, historyRepo, currentUser, TimeProvider.System);

        var cts = new CancellationTokenSource();
        cts.Cancel();

        var validRowVersion = Convert.ToBase64String(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });
        var command = new CorrectPlantPositionCoordinatesCommand(
            orchard.Id, zone.Id, row.Id, position.Id,
            new PositionCoordinatesDto(105.3, 10.3), validRowVersion);

        Assert.ThrowsAsync<OperationCanceledException>(async () =>
            await handler.Handle(command, cts.Token));
    }
}
