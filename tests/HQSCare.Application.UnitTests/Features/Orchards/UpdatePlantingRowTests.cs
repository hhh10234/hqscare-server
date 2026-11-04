using System.Text.Json;
using FluentValidation.TestHelper;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Orchards.Commands.UpdatePlantingRow;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Orchards.DTOs;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Orchards;

[TestFixture]
public class UpdatePlantingRowTests
{
    private static readonly GeometryFactory GeometryFactory = new(new PrecisionModel(), 4326);
    private static readonly string ValidRowVersion = Convert.ToBase64String(new byte[8] { 1, 2, 3, 4, 5, 6, 7, 8 });

    private static GeoJsonLineStringDto CreateValidLineStringDto() =>
        new(
            "LineString",
            [
                [105.72, 10.02],
                [105.74, 10.04]
            ]);

    [Test]
    public void Validator_WhenValidCommand_ShouldPassValidation()
    {
        var validator = new UpdatePlantingRowCommandValidator();
        var command = new UpdatePlantingRowCommand(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Hàng mới",
            CreateValidLineStringDto(),
            ValidRowVersion);

        var result = validator.TestValidate(command);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validator_WhenRowVersionInvalidFormat_ShouldFail()
    {
        var validator = new UpdatePlantingRowCommandValidator();
        var command = new UpdatePlantingRowCommand(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Hàng mới",
            CreateValidLineStringDto(),
            "invalid-base64!");

        var result = validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(PlantingRowValidationCodes.RowVersionInvalidFormat);
    }

    [Test]
    public void Validator_WhenRowVersionWrongByteLength_ShouldFail()
    {
        var validator = new UpdatePlantingRowCommandValidator();
        var fourBytesBase64 = Convert.ToBase64String(new byte[4]);
        var command = new UpdatePlantingRowCommand(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Hàng mới",
            CreateValidLineStringDto(),
            fourBytesBase64);

        var result = validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(PlantingRowValidationCodes.RowVersionInvalidFormat);
    }

    [Test]
    public async Task Handler_WhenOrchardNotFound_ShouldReturnNotFound()
    {
        var orchardRepo = new FakeMemberOrchardRepository();
        var zoneRepo = new FakeZoneRepository();
        var rowRepo = new FakePlantingRowRepository();
        var historyRepo = new FakeChangeHistoryRepository();
        var calculator = new FakeGeodeticDistanceCalculator();
        var currentUser = new FakeCurrentUser(Guid.NewGuid());
        var handler = new UpdatePlantingRowCommandHandler(orchardRepo, zoneRepo, rowRepo, historyRepo, calculator, currentUser, TimeProvider.System);

        var command = new UpdatePlantingRowCommand(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Hàng mới", CreateValidLineStringDto(), ValidRowVersion);
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFound(command.OrchardId).Code));
        });
    }

    [Test]
    public async Task Handler_WhenRowNotFound_ShouldReturnNotFound()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("VO-01", "Vườn 1", "Bến Tre");
        orchard.AssignOwner(ownerId);

        var zoneCoords = new[]
        {
            new Coordinate(105.70, 10.00),
            new Coordinate(105.80, 10.00),
            new Coordinate(105.80, 10.10),
            new Coordinate(105.70, 10.10),
            new Coordinate(105.70, 10.00)
        };
        var zonePolygon = GeometryFactory.CreatePolygon(zoneCoords);
        var zone = Zone.Create(orchard.Id, "ZN-01", "Khu A", zonePolygon);

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);

        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Zones.Add(zone);

        var rowRepo = new FakePlantingRowRepository();
        var historyRepo = new FakeChangeHistoryRepository();
        var calculator = new FakeGeodeticDistanceCalculator();
        var currentUser = new FakeCurrentUser(ownerId);
        var handler = new UpdatePlantingRowCommandHandler(orchardRepo, zoneRepo, rowRepo, historyRepo, calculator, currentUser, TimeProvider.System);

        var command = new UpdatePlantingRowCommand(orchard.Id, zone.Id, Guid.NewGuid(), "Hàng mới", CreateValidLineStringDto(), ValidRowVersion);
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(PlantingRowErrors.NotFound(command.RowId).Code));
        });
    }

    [Test]
    public async Task Handler_WhenOrchardExistsWithDifferentOwner_ShouldReturnNotFound()
    {
        var actualOwnerId = Guid.NewGuid();
        var callerUserId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("VO-01", "Vườn 1", "Bến Tre");
        orchard.AssignOwner(actualOwnerId);

        var zoneCoords = new[]
        {
            new Coordinate(105.70, 10.00),
            new Coordinate(105.80, 10.00),
            new Coordinate(105.80, 10.10),
            new Coordinate(105.70, 10.10),
            new Coordinate(105.70, 10.00)
        };
        var zonePolygon = GeometryFactory.CreatePolygon(zoneCoords);
        var zone = Zone.Create(orchard.Id, "ZN-01", "Khu A", zonePolygon);

        var rowLine = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.04)
        ]);
        var row = PlantingRow.Create(zone.Id, "ROW-01", "Hàng cũ", rowLine);

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);

        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Zones.Add(zone);

        var rowRepo = new FakePlantingRowRepository();
        rowRepo.PlantingRows.Add(row);

        var historyRepo = new FakeChangeHistoryRepository();
        var calculator = new FakeGeodeticDistanceCalculator();
        var currentUser = new FakeCurrentUser(callerUserId);
        var handler = new UpdatePlantingRowCommandHandler(orchardRepo, zoneRepo, rowRepo, historyRepo, calculator, currentUser, TimeProvider.System);

        var command = new UpdatePlantingRowCommand(orchard.Id, zone.Id, row.Id, "Hàng mới", CreateValidLineStringDto(), ValidRowVersion);
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFound(command.OrchardId).Code));
            Assert.That(row.RowName, Is.EqualTo("Hàng cũ"));
            Assert.That(historyRepo.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handler_WhenZoneExistsInDifferentOrchard_ShouldReturnNotFound()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("VO-01", "Vườn 1", "Bến Tre");
        orchard.AssignOwner(ownerId);

        var otherOrchard = MemberOrchard.Create("VO-02", "Vườn 2", "Tiền Giang");
        otherOrchard.AssignOwner(ownerId);

        var zoneCoords = new[]
        {
            new Coordinate(105.70, 10.00),
            new Coordinate(105.80, 10.00),
            new Coordinate(105.80, 10.10),
            new Coordinate(105.70, 10.10),
            new Coordinate(105.70, 10.00)
        };
        var zonePolygon = GeometryFactory.CreatePolygon(zoneCoords);
        var zoneInOtherOrchard = Zone.Create(otherOrchard.Id, "ZN-01", "Khu A", zonePolygon);

        var rowLine = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.04)
        ]);
        var row = PlantingRow.Create(zoneInOtherOrchard.Id, "ROW-01", "Hàng cũ", rowLine);

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        orchardRepo.Orchards.Add(otherOrchard);

        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Zones.Add(zoneInOtherOrchard);

        var rowRepo = new FakePlantingRowRepository();
        rowRepo.PlantingRows.Add(row);

        var historyRepo = new FakeChangeHistoryRepository();
        var calculator = new FakeGeodeticDistanceCalculator();
        var currentUser = new FakeCurrentUser(ownerId);
        var handler = new UpdatePlantingRowCommandHandler(orchardRepo, zoneRepo, rowRepo, historyRepo, calculator, currentUser, TimeProvider.System);

        var command = new UpdatePlantingRowCommand(orchard.Id, zoneInOtherOrchard.Id, row.Id, "Hàng mới", CreateValidLineStringDto(), ValidRowVersion);
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(ZoneErrors.NotFound(command.ZoneId).Code));
            Assert.That(row.RowName, Is.EqualTo("Hàng cũ"));
            Assert.That(historyRepo.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handler_WhenRowExistsInDifferentZone_ShouldReturnNotFound()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("VO-01", "Vườn 1", "Bến Tre");
        orchard.AssignOwner(ownerId);

        var zoneCoords = new[]
        {
            new Coordinate(105.70, 10.00),
            new Coordinate(105.80, 10.00),
            new Coordinate(105.80, 10.10),
            new Coordinate(105.70, 10.10),
            new Coordinate(105.70, 10.00)
        };
        var zonePolygon1 = GeometryFactory.CreatePolygon(zoneCoords);
        var zonePolygon2 = GeometryFactory.CreatePolygon(zoneCoords);
        var zone1 = Zone.Create(orchard.Id, "ZN-01", "Khu A", zonePolygon1);
        var zone2 = Zone.Create(orchard.Id, "ZN-02", "Khu B", zonePolygon2);

        var rowLine = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.04)
        ]);
        var rowInOtherZone = PlantingRow.Create(zone2.Id, "ROW-01", "Hàng cũ", rowLine);

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);

        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Zones.Add(zone1);
        zoneRepo.Zones.Add(zone2);

        var rowRepo = new FakePlantingRowRepository();
        rowRepo.PlantingRows.Add(rowInOtherZone);

        var historyRepo = new FakeChangeHistoryRepository();
        var calculator = new FakeGeodeticDistanceCalculator();
        var currentUser = new FakeCurrentUser(ownerId);
        var handler = new UpdatePlantingRowCommandHandler(orchardRepo, zoneRepo, rowRepo, historyRepo, calculator, currentUser, TimeProvider.System);

        var command = new UpdatePlantingRowCommand(orchard.Id, zone1.Id, rowInOtherZone.Id, "Hàng mới", CreateValidLineStringDto(), ValidRowVersion);
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(PlantingRowErrors.NotFound(command.RowId).Code));
            Assert.That(rowInOtherZone.RowName, Is.EqualTo("Hàng cũ"));
            Assert.That(historyRepo.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handler_WhenRowLineOutsideZonePolygon_ShouldReturnNotWithinZonePolygon()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("VO-01", "Vườn 1", "Bến Tre");
        orchard.AssignOwner(ownerId);

        var zoneCoords = new[]
        {
            new Coordinate(105.70, 10.00),
            new Coordinate(105.75, 10.00),
            new Coordinate(105.75, 10.05),
            new Coordinate(105.70, 10.05),
            new Coordinate(105.70, 10.00)
        };
        var zonePolygon = GeometryFactory.CreatePolygon(zoneCoords);
        var zone = Zone.Create(orchard.Id, "ZN-01", "Khu A", zonePolygon);

        var initialRowLine = GeometryFactory.CreateLineString([
            new Coordinate(105.71, 10.01),
            new Coordinate(105.73, 10.03)
        ]);
        var row = PlantingRow.Create(zone.Id, "ROW-01", "Hàng cũ", initialRowLine);

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);

        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Zones.Add(zone);

        var rowRepo = new FakePlantingRowRepository();
        rowRepo.PlantingRows.Add(row);

        var historyRepo = new FakeChangeHistoryRepository();
        var calculator = new FakeGeodeticDistanceCalculator();
        var currentUser = new FakeCurrentUser(ownerId);
        var handler = new UpdatePlantingRowCommandHandler(orchardRepo, zoneRepo, rowRepo, historyRepo, calculator, currentUser, TimeProvider.System);

        // Line extending outside the zone polygon
        var outsideLineDto = new GeoJsonLineStringDto(
            "LineString",
            [
                [105.72, 10.02],
                [105.80, 10.10]
            ]);

        var command = new UpdatePlantingRowCommand(orchard.Id, zone.Id, row.Id, "Hàng mới ngoài zone", outsideLineDto, ValidRowVersion);
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(PlantingRowErrors.NotWithinZonePolygon));
            Assert.That(row.RowName, Is.EqualTo("Hàng cũ"));
            Assert.That(row.RowLineGeometry.Coordinates[0].X, Is.EqualTo(105.71));
            Assert.That(row.RowLineGeometry.Coordinates[0].Y, Is.EqualTo(10.01));
            Assert.That(row.RowLineGeometry.Coordinates[1].X, Is.EqualTo(105.73));
            Assert.That(row.RowLineGeometry.Coordinates[1].Y, Is.EqualTo(10.03));
            Assert.That(historyRepo.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handler_WhenDistanceCalculationFails_ShouldReturnDistanceCalculationFailed()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("VO-01", "Vườn 1", "Bến Tre");
        orchard.AssignOwner(ownerId);

        var zoneCoords = new[]
        {
            new Coordinate(105.70, 10.00),
            new Coordinate(105.80, 10.00),
            new Coordinate(105.80, 10.10),
            new Coordinate(105.70, 10.10),
            new Coordinate(105.70, 10.00)
        };
        var zonePolygon = GeometryFactory.CreatePolygon(zoneCoords);
        var zone = Zone.Create(orchard.Id, "ZN-01", "Khu A", zonePolygon);

        var rowLine = GeometryFactory.CreateLineString([
            new Coordinate(105.71, 10.01),
            new Coordinate(105.73, 10.03)
        ]);
        var row = PlantingRow.Create(zone.Id, "ROW-01", "Hàng cũ", rowLine);

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);

        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Zones.Add(zone);

        var rowRepo = new FakePlantingRowRepository();
        rowRepo.PlantingRows.Add(row);

        var historyRepo = new FakeChangeHistoryRepository();
        var calculator = new FakeGeodeticDistanceCalculator
        {
            Response = Result.Failure<IReadOnlyList<PlantPositionDistanceResult>>(PlantingRowErrors.DistanceCalculationFailed)
        };

        var currentUser = new FakeCurrentUser(ownerId);
        var handler = new UpdatePlantingRowCommandHandler(orchardRepo, zoneRepo, rowRepo, historyRepo, calculator, currentUser, TimeProvider.System);

        var command = new UpdatePlantingRowCommand(orchard.Id, zone.Id, row.Id, "Hàng mới", CreateValidLineStringDto(), ValidRowVersion);
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(PlantingRowErrors.DistanceCalculationFailed));
            // Assert invariant: no entity mutation and no audit history recorded on calculation failure
            Assert.That(row.RowName, Is.EqualTo("Hàng cũ"));
            Assert.That(row.RowLineGeometry.Coordinates[0].X, Is.EqualTo(105.71));
            Assert.That(row.RowLineGeometry.Coordinates[0].Y, Is.EqualTo(10.01));
            Assert.That(row.RowLineGeometry.Coordinates[1].X, Is.EqualTo(105.73));
            Assert.That(row.RowLineGeometry.Coordinates[1].Y, Is.EqualTo(10.03));
            Assert.That(historyRepo.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handler_WhenValid_ShouldUpdateRowAndReturnResponseDtoWithFarPositions()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("VO-01", "Vườn 1", "Bến Tre");
        orchard.AssignOwner(ownerId);

        var zoneCoords = new[]
        {
            new Coordinate(105.70, 10.00),
            new Coordinate(105.80, 10.00),
            new Coordinate(105.80, 10.10),
            new Coordinate(105.70, 10.10),
            new Coordinate(105.70, 10.00)
        };
        var zonePolygon = GeometryFactory.CreatePolygon(zoneCoords);
        var zone = Zone.Create(orchard.Id, "ZN-01", "Khu A", zonePolygon);

        var rowLine = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.04)
        ]);
        var row = PlantingRow.Create(zone.Id, "ROW-01", "Hàng cũ", rowLine);

        var posPoint = GeometryFactory.CreatePoint(new Coordinate(105.73, 10.03));
        var position = PlantPosition.Create(row.Id, 1, posPoint);
        row.AddPosition(position);

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);

        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Zones.Add(zone);

        var rowRepo = new FakePlantingRowRepository();
        rowRepo.PlantingRows.Add(row);

        var historyRepo = new FakeChangeHistoryRepository();
        var calculator = new FakeGeodeticDistanceCalculator
        {
            Response = Result.Success<IReadOnlyList<PlantPositionDistanceResult>>([
                new PlantPositionDistanceResult(position.Id, position.PositionCode, posPoint, 2.54321, true)
            ])
        };

        var currentUser = new FakeCurrentUser(ownerId);
        var handler = new UpdatePlantingRowCommandHandler(orchardRepo, zoneRepo, rowRepo, historyRepo, calculator, currentUser, TimeProvider.System);

        var command = new UpdatePlantingRowCommand(orchard.Id, zone.Id, row.Id, "Hàng cập nhật", CreateValidLineStringDto(), ValidRowVersion);
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.RowName, Is.EqualTo("Hàng cập nhật"));
            Assert.That(result.Value.FarPositions, Has.Count.EqualTo(1));
            Assert.That(result.Value.FarPositions[0].DistanceMeters, Is.EqualTo(2.5432));
            Assert.That(result.Value.FarPositions[0].PositionCode, Is.EqualTo(1));
            Assert.That(rowRepo.OriginalRowVersions.ContainsKey(row.Id), Is.True);
            Assert.That(historyRepo.Histories, Has.Count.EqualTo(1));
            Assert.That(historyRepo.Histories[0].Action, Is.EqualTo("Update"));

            // Assert position ID, coordinates, and membership invariants after row update
            Assert.That(row.Positions, Has.Count.EqualTo(1));
            var updatedPosition = row.Positions.First();
            Assert.That(updatedPosition.Id, Is.EqualTo(position.Id));
            Assert.That(updatedPosition.PositionCode, Is.EqualTo(position.PositionCode));
            Assert.That(updatedPosition.PlantingRowId, Is.EqualTo(row.Id));
            Assert.That(updatedPosition.Coordinates.X, Is.EqualTo(posPoint.X));
            Assert.That(updatedPosition.Coordinates.Y, Is.EqualTo(posPoint.Y));

            // Verify dynamic post-commit rowVersion provider
            Assert.That(result.Value.RowVersion, Is.EqualTo(RowVersionHelper.ToBase64(row.RowVersion)));
            var committedRowVersion = new byte[] { 11, 22, 33, 44, 55, 66, 77, 88 };
            typeof(PlantingRow).GetProperty(nameof(PlantingRow.RowVersion))!
                .SetValue(row, committedRowVersion);
            Assert.That(result.Value.RowVersion, Is.EqualTo(RowVersionHelper.ToBase64(committedRowVersion)));
        });
    }

    [Test]
    public async Task Handler_WhenDistancesAtStrictThresholdBoundaries_ShouldCorrectlyClassifyFarPositions()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("VO-01", "Vườn 1", "Bến Tre");
        orchard.AssignOwner(ownerId);

        var zoneCoords = new[]
        {
            new Coordinate(105.70, 10.00),
            new Coordinate(105.80, 10.00),
            new Coordinate(105.80, 10.10),
            new Coordinate(105.70, 10.10),
            new Coordinate(105.70, 10.00)
        };
        var zonePolygon = GeometryFactory.CreatePolygon(zoneCoords);
        var zone = Zone.Create(orchard.Id, "ZN-01", "Khu A", zonePolygon);

        var rowLine = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.04)
        ]);
        var row = PlantingRow.Create(zone.Id, "ROW-01", "Hàng cũ", rowLine);

        // 4 plant positions: 1.95m, 2.0m, 2.0001m, 2.05m
        var p1 = PlantPosition.Create(row.Id, 1, GeometryFactory.CreatePoint(new Coordinate(105.721, 10.021)));
        var p2 = PlantPosition.Create(row.Id, 2, GeometryFactory.CreatePoint(new Coordinate(105.722, 10.022)));
        var p3 = PlantPosition.Create(row.Id, 3, GeometryFactory.CreatePoint(new Coordinate(105.723, 10.023)));
        var p4 = PlantPosition.Create(row.Id, 4, GeometryFactory.CreatePoint(new Coordinate(105.724, 10.024)));
        row.AddPosition(p1);
        row.AddPosition(p2);
        row.AddPosition(p3);
        row.AddPosition(p4);

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);

        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Zones.Add(zone);

        var rowRepo = new FakePlantingRowRepository();
        rowRepo.PlantingRows.Add(row);

        var historyRepo = new FakeChangeHistoryRepository();
        // Strict comparator: isFar = d > 2.0
        // 1.95m -> false
        // 2.0m  -> false
        // 2.0001m -> true
        // 2.05m -> true
        var calculator = new FakeGeodeticDistanceCalculator
        {
            Response = Result.Success<IReadOnlyList<PlantPositionDistanceResult>>([
                new PlantPositionDistanceResult(p1.Id, p1.PositionCode, p1.Coordinates, 1.95, false),
                new PlantPositionDistanceResult(p2.Id, p2.PositionCode, p2.Coordinates, 2.0, false),
                new PlantPositionDistanceResult(p3.Id, p3.PositionCode, p3.Coordinates, 2.0001, true),
                new PlantPositionDistanceResult(p4.Id, p4.PositionCode, p4.Coordinates, 2.05, true)
            ])
        };

        var currentUser = new FakeCurrentUser(ownerId);
        var handler = new UpdatePlantingRowCommandHandler(orchardRepo, zoneRepo, rowRepo, historyRepo, calculator, currentUser, TimeProvider.System);

        var command = new UpdatePlantingRowCommand(orchard.Id, zone.Id, row.Id, "Hàng cập nhật", CreateValidLineStringDto(), ValidRowVersion);
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            var response = result.Value;
            Assert.That(response.HasFarPositions, Is.True);
            Assert.That(response.FarPositions, Has.Count.EqualTo(2));

            // Verify position 1 (1.95m) and position 2 (2.0m) are NOT in FarPositions
            Assert.That(response.FarPositions.Any(x => x.PositionCode == 1), Is.False);
            Assert.That(response.FarPositions.Any(x => x.PositionCode == 2), Is.False);

            // Verify position 3 (2.0001m) and position 4 (2.05m) ARE in FarPositions
            var far3 = response.FarPositions.FirstOrDefault(x => x.PositionCode == 3);
            Assert.That(far3, Is.Not.Null);
            Assert.That(far3!.DistanceMeters, Is.EqualTo(2.0001));

            var far4 = response.FarPositions.FirstOrDefault(x => x.PositionCode == 4);
            Assert.That(far4, Is.Not.Null);
            Assert.That(far4!.DistanceMeters, Is.EqualTo(2.05));
        });
    }

    [Test]
    public void PlantingRowDto_JsonSerialization_ShouldNotExposeDelegateAndShouldSerializeRowVersionCorrectly()
    {
        var rowVersionBase64 = "AQIDBAUGBwg=";
        var dto = new PlantingRowDto(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "ROW-01",
            "Hàng 1",
            CreateValidLineStringDto(),
            () => rowVersionBase64);

        var json = JsonSerializer.Serialize(dto);

        // Verify delegate field is not exposed in serialized JSON
        Assert.That(json, Does.Not.Contain("_rowVersionProvider"));
        Assert.That(json, Does.Not.Contain("RowVersionProvider"));
        Assert.That(json, Does.Not.Contain("Target"));
        Assert.That(json, Does.Not.Contain("Method"));

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        Assert.That(root.GetProperty("RowVersion").GetString(), Is.EqualTo(rowVersionBase64));
        Assert.That(root.GetProperty("RowCode").GetString(), Is.EqualTo("ROW-01"));
        Assert.That(root.GetProperty("RowName").GetString(), Is.EqualTo("Hàng 1"));
    }

    [Test]
    public void UpdatePlantingRowResponseDto_JsonSerialization_ShouldNotExposeDelegateAndShouldSerializeRowVersionCorrectly()
    {
        var rowVersionBase64 = "AQIDBAUGBwg=";
        var dto = new UpdatePlantingRowResponseDto(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "ROW-01",
            "Hàng 1",
            CreateValidLineStringDto(),
            () => rowVersionBase64,
            false,
            []);

        var json = JsonSerializer.Serialize(dto);

        Assert.That(json, Does.Not.Contain("_rowVersionProvider"));
        Assert.That(json, Does.Not.Contain("RowVersionProvider"));
        Assert.That(json, Does.Not.Contain("Target"));
        Assert.That(json, Does.Not.Contain("Method"));

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        Assert.That(root.GetProperty("RowVersion").GetString(), Is.EqualTo(rowVersionBase64));
        Assert.That(root.GetProperty("HasFarPositions").GetBoolean(), Is.False);
    }

    [Test]
    public void UpdatePlantingRowResponseDto_AllConstructorsAndPropertyGetters_ShouldWork()
    {
        var id = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var posId = Guid.NewGuid();
        var geom = CreateValidLineStringDto();
        var farPositions = new List<FarPlantPositionDto>
        {
            new(posId, 1, new GeoJsonPointDto("Point", [105.73, 10.03]), 2.5)
        };

        // 1. Parameterless constructor with object initializer
        var dto1 = new UpdatePlantingRowResponseDto
        {
            Id = id,
            ZoneId = zoneId,
            RowCode = "ROW-INIT-1",
            RowName = "Hàng Init 1",
            RowLineGeometry = geom,
            RowVersion = "AAAA",
            HasFarPositions = true,
            FarPositions = farPositions
        };

        Assert.Multiple(() =>
        {
            Assert.That(dto1.Id, Is.EqualTo(id));
            Assert.That(dto1.ZoneId, Is.EqualTo(zoneId));
            Assert.That(dto1.RowCode, Is.EqualTo("ROW-INIT-1"));
            Assert.That(dto1.RowName, Is.EqualTo("Hàng Init 1"));
            Assert.That(dto1.RowLineGeometry, Is.EqualTo(geom));
            Assert.That(dto1.RowVersion, Is.EqualTo("AAAA"));
            Assert.That(dto1.HasFarPositions, Is.True);
            Assert.That(dto1.FarPositions, Has.Count.EqualTo(1));
            Assert.That(dto1.FarPositions[0].PositionId, Is.EqualTo(posId));
        });

        // 2. Positional constructor with string rowVersion
        var dto2 = new UpdatePlantingRowResponseDto(
            id,
            zoneId,
            "ROW-POS-2",
            "Hàng Pos 2",
            geom,
            "BBBB",
            true,
            farPositions);

        Assert.Multiple(() =>
        {
            Assert.That(dto2.Id, Is.EqualTo(id));
            Assert.That(dto2.ZoneId, Is.EqualTo(zoneId));
            Assert.That(dto2.RowCode, Is.EqualTo("ROW-POS-2"));
            Assert.That(dto2.RowName, Is.EqualTo("Hàng Pos 2"));
            Assert.That(dto2.RowLineGeometry, Is.EqualTo(geom));
            Assert.That(dto2.RowVersion, Is.EqualTo("BBBB"));
            Assert.That(dto2.HasFarPositions, Is.True);
            Assert.That(dto2.FarPositions, Has.Count.EqualTo(1));
        });

        // 3. Positional constructor with rowVersionProvider delegate
        var dto3 = new UpdatePlantingRowResponseDto(
            id,
            zoneId,
            "ROW-PROV-3",
            "Hàng Prov 3",
            geom,
            () => "CCCC",
            false,
            []);

        Assert.Multiple(() =>
        {
            Assert.That(dto3.Id, Is.EqualTo(id));
            Assert.That(dto3.ZoneId, Is.EqualTo(zoneId));
            Assert.That(dto3.RowCode, Is.EqualTo("ROW-PROV-3"));
            Assert.That(dto3.RowName, Is.EqualTo("Hàng Prov 3"));
            Assert.That(dto3.RowLineGeometry, Is.EqualTo(geom));
            Assert.That(dto3.RowVersion, Is.EqualTo("CCCC"));
            Assert.That(dto3.HasFarPositions, Is.False);
            Assert.That(dto3.FarPositions, Is.Empty);
        });
    }

    [Test]
    public void PlantingRowDto_AllConstructorsAndPropertyGetters_ShouldWork()
    {
        var id = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var geom = CreateValidLineStringDto();

        // 1. Parameterless constructor with object initializer
        var dto1 = new PlantingRowDto
        {
            Id = id,
            ZoneId = zoneId,
            RowCode = "ROW-INIT-1",
            RowName = "Hàng Init 1",
            RowLineGeometry = geom,
            RowVersion = "AAAA"
        };

        Assert.Multiple(() =>
        {
            Assert.That(dto1.Id, Is.EqualTo(id));
            Assert.That(dto1.ZoneId, Is.EqualTo(zoneId));
            Assert.That(dto1.RowCode, Is.EqualTo("ROW-INIT-1"));
            Assert.That(dto1.RowName, Is.EqualTo("Hàng Init 1"));
            Assert.That(dto1.RowLineGeometry, Is.EqualTo(geom));
            Assert.That(dto1.RowVersion, Is.EqualTo("AAAA"));
        });

        // 2. Positional constructor with string rowVersion
        var dto2 = new PlantingRowDto(
            id,
            zoneId,
            "ROW-POS-2",
            "Hàng Pos 2",
            geom,
            "BBBB");

        Assert.Multiple(() =>
        {
            Assert.That(dto2.Id, Is.EqualTo(id));
            Assert.That(dto2.ZoneId, Is.EqualTo(zoneId));
            Assert.That(dto2.RowCode, Is.EqualTo("ROW-POS-2"));
            Assert.That(dto2.RowName, Is.EqualTo("Hàng Pos 2"));
            Assert.That(dto2.RowLineGeometry, Is.EqualTo(geom));
            Assert.That(dto2.RowVersion, Is.EqualTo("BBBB"));
        });

        // 3. Positional constructor with rowVersionProvider delegate
        var dto3 = new PlantingRowDto(
            id,
            zoneId,
            "ROW-PROV-3",
            "Hàng Prov 3",
            geom,
            () => "CCCC");

        Assert.Multiple(() =>
        {
            Assert.That(dto3.Id, Is.EqualTo(id));
            Assert.That(dto3.ZoneId, Is.EqualTo(zoneId));
            Assert.That(dto3.RowCode, Is.EqualTo("ROW-PROV-3"));
            Assert.That(dto3.RowName, Is.EqualTo("Hàng Prov 3"));
            Assert.That(dto3.RowLineGeometry, Is.EqualTo(geom));
            Assert.That(dto3.RowVersion, Is.EqualTo("CCCC"));
        });
    }

    [Test]
    public async Task Handler_WhenRowVersionInvalidFormat_ShouldReturnRowVersionInvalidFormat()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("VO-01", "Vườn 1", "Bến Tre");
        orchard.AssignOwner(ownerId);

        var zoneCoords = new[]
        {
            new Coordinate(105.70, 10.00),
            new Coordinate(105.80, 10.00),
            new Coordinate(105.80, 10.10),
            new Coordinate(105.70, 10.10),
            new Coordinate(105.70, 10.00)
        };
        var zonePolygon = GeometryFactory.CreatePolygon(zoneCoords);
        var zone = Zone.Create(orchard.Id, "ZN-01", "Khu A", zonePolygon);

        var rowLine = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.04)
        ]);
        var row = PlantingRow.Create(zone.Id, "ROW-01", "Hàng cũ", rowLine);

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);

        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Zones.Add(zone);

        var rowRepo = new FakePlantingRowRepository();
        rowRepo.PlantingRows.Add(row);

        var historyRepo = new FakeChangeHistoryRepository();
        var calculator = new FakeGeodeticDistanceCalculator();
        var currentUser = new FakeCurrentUser(ownerId);
        var handler = new UpdatePlantingRowCommandHandler(orchardRepo, zoneRepo, rowRepo, historyRepo, calculator, currentUser, TimeProvider.System);

        var command = new UpdatePlantingRowCommand(orchard.Id, zone.Id, row.Id, "Hàng mới", CreateValidLineStringDto(), "not-base-64!!!");
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(PlantingRowValidationCodes.RowVersionInvalidFormat));
            Assert.That(row.RowName, Is.EqualTo("Hàng cũ"));
            Assert.That(historyRepo.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handler_WhenInvalidGeometry_ShouldReturnInvalidGeometry()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("VO-01", "Vườn 1", "Bến Tre");
        orchard.AssignOwner(ownerId);

        var zoneCoords = new[]
        {
            new Coordinate(105.70, 10.00),
            new Coordinate(105.80, 10.00),
            new Coordinate(105.80, 10.10),
            new Coordinate(105.70, 10.10),
            new Coordinate(105.70, 10.00)
        };
        var zonePolygon = GeometryFactory.CreatePolygon(zoneCoords);
        var zone = Zone.Create(orchard.Id, "ZN-01", "Khu A", zonePolygon);

        var rowLine = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.04)
        ]);
        var row = PlantingRow.Create(zone.Id, "ROW-01", "Hàng cũ", rowLine);

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);

        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Zones.Add(zone);

        var rowRepo = new FakePlantingRowRepository();
        rowRepo.PlantingRows.Add(row);

        var historyRepo = new FakeChangeHistoryRepository();
        var calculator = new FakeGeodeticDistanceCalculator();
        var currentUser = new FakeCurrentUser(ownerId);
        var handler = new UpdatePlantingRowCommandHandler(orchardRepo, zoneRepo, rowRepo, historyRepo, calculator, currentUser, TimeProvider.System);

        // Single-coordinate LineString is invalid geometry
        var invalidLineDto = new GeoJsonLineStringDto(
            "LineString",
            [
                [105.72, 10.02]
            ]);

        var command = new UpdatePlantingRowCommand(orchard.Id, zone.Id, row.Id, "Hàng mới", invalidLineDto, ValidRowVersion);
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(PlantingRowErrors.InvalidGeometry));
            Assert.That(row.RowName, Is.EqualTo("Hàng cũ"));
            Assert.That(historyRepo.Histories, Is.Empty);
        });
    }
}
