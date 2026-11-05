using FluentValidation.TestHelper;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Orchards.Commands.CreatePlantingRow;
using HQSCare.Application.Features.Orchards.DTOs;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Orchards;

[TestFixture]
public class CreatePlantingRowTests
{
    private static readonly GeometryFactory GeometryFactory = new(new PrecisionModel(), 4326);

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
        var validator = new CreatePlantingRowCommandValidator();
        var command = new CreatePlantingRowCommand(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "ROW-01",
            "Hàng 1",
            CreateValidLineStringDto());

        var result = validator.TestValidate(command);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validator_WhenOrchardIdEmpty_ShouldFailWithOrchardIdRequired()
    {
        var validator = new CreatePlantingRowCommandValidator();
        var command = new CreatePlantingRowCommand(
            Guid.Empty,
            Guid.NewGuid(),
            "ROW-01",
            "Hàng 1",
            CreateValidLineStringDto());

        var result = validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.OrchardId)
            .WithErrorCode(PlantingRowValidationCodes.OrchardIdRequired);
    }

    [Test]
    public void Validator_WhenZoneIdEmpty_ShouldFailWithZoneIdRequired()
    {
        var validator = new CreatePlantingRowCommandValidator();
        var command = new CreatePlantingRowCommand(
            Guid.NewGuid(),
            Guid.Empty,
            "ROW-01",
            "Hàng 1",
            CreateValidLineStringDto());

        var result = validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.ZoneId)
            .WithErrorCode(PlantingRowValidationCodes.ZoneIdRequired);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void Validator_WhenRowCodeEmpty_ShouldFailWithRowCodeRequired(string? code)
    {
        var validator = new CreatePlantingRowCommandValidator();
        var command = new CreatePlantingRowCommand(
            Guid.NewGuid(),
            Guid.NewGuid(),
            code!,
            "Hàng 1",
            CreateValidLineStringDto());

        var result = validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.RowCode)
            .WithErrorCode(PlantingRowValidationCodes.RowCodeRequired);
    }

    [Test]
    public void Validator_WhenRowCodeTooLong_ShouldFailWithRowCodeTooLong()
    {
        var validator = new CreatePlantingRowCommandValidator();
        var longCode = new string('A', 51);
        var command = new CreatePlantingRowCommand(
            Guid.NewGuid(),
            Guid.NewGuid(),
            longCode,
            "Hàng 1",
            CreateValidLineStringDto());

        var result = validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.RowCode)
            .WithErrorCode(PlantingRowValidationCodes.RowCodeTooLong);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void Validator_WhenRowNameEmpty_ShouldFailWithRowNameRequired(string? name)
    {
        var validator = new CreatePlantingRowCommandValidator();
        var command = new CreatePlantingRowCommand(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "ROW-01",
            name!,
            CreateValidLineStringDto());

        var result = validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.RowName)
            .WithErrorCode(PlantingRowValidationCodes.RowNameRequired);
    }

    [Test]
    public void Validator_WhenRowNameTooLong_ShouldFailWithRowNameTooLong()
    {
        var validator = new CreatePlantingRowCommandValidator();
        var longName = new string('B', 101);
        var command = new CreatePlantingRowCommand(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "ROW-01",
            longName,
            CreateValidLineStringDto());

        var result = validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.RowName)
            .WithErrorCode(PlantingRowValidationCodes.RowNameTooLong);
    }

    [Test]
    public void Validator_WhenRowLineGeometryNull_ShouldFailWithRowLineGeometryRequired()
    {
        var validator = new CreatePlantingRowCommandValidator();
        var command = new CreatePlantingRowCommand(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "ROW-01",
            "Hàng 1",
            null!);

        var result = validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.RowLineGeometry)
            .WithErrorCode(PlantingRowValidationCodes.RowLineGeometryRequired);
    }

    [Test]
    public void Validator_WhenRowLineGeometryInvalidFormat_ShouldFailWithRowLineGeometryInvalidFormat()
    {
        var validator = new CreatePlantingRowCommandValidator();
        var invalidGeometry = new GeoJsonLineStringDto("NotLineString", []);
        var command = new CreatePlantingRowCommand(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "ROW-01",
            "Hàng 1",
            invalidGeometry);

        var result = validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.RowLineGeometry)
            .WithErrorCode(PlantingRowValidationCodes.RowLineGeometryInvalidFormat);
    }

    [Test]
    public async Task Handler_WhenOrchardNotFound_ShouldReturnNotFound()
    {
        var orchardRepo = new FakeMemberOrchardRepository();
        var zoneRepo = new FakeZoneRepository();
        var rowRepo = new FakePlantingRowRepository();
        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(Guid.NewGuid());
        var handler = new CreatePlantingRowCommandHandler(orchardRepo, zoneRepo, rowRepo, historyRepo, currentUser, TimeProvider.System);

        var command = new CreatePlantingRowCommand(Guid.NewGuid(), Guid.NewGuid(), "ROW-01", "Hàng 1", CreateValidLineStringDto());
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFound(command.OrchardId).Code));
        });
    }

    [Test]
    public async Task Handler_WhenZoneNotFound_ShouldReturnNotFound()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("VO-01", "Vườn 1", "Bến Tre");
        orchard.AssignOwner(ownerId);

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);

        var zoneRepo = new FakeZoneRepository();
        var rowRepo = new FakePlantingRowRepository();
        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(ownerId);
        var handler = new CreatePlantingRowCommandHandler(orchardRepo, zoneRepo, rowRepo, historyRepo, currentUser, TimeProvider.System);

        var command = new CreatePlantingRowCommand(orchard.Id, Guid.NewGuid(), "ROW-01", "Hàng 1", CreateValidLineStringDto());
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(ZoneErrors.NotFound(command.ZoneId).Code));
        });
    }

    [Test]
    public async Task Handler_WhenOrchardExistsWithDifferentOwner_ShouldReturnNotFound()
    {
        var actualOwnerId = Guid.NewGuid();
        var callerUserId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("VO-01", "Vườn 1", "Bến Tre");
        orchard.AssignOwner(actualOwnerId);

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);

        var zoneRepo = new FakeZoneRepository();
        var rowRepo = new FakePlantingRowRepository();
        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(callerUserId);
        var handler = new CreatePlantingRowCommandHandler(orchardRepo, zoneRepo, rowRepo, historyRepo, currentUser, TimeProvider.System);

        var command = new CreatePlantingRowCommand(orchard.Id, Guid.NewGuid(), "ROW-01", "Hàng 1", CreateValidLineStringDto());
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFound(command.OrchardId).Code));
            Assert.That(rowRepo.PlantingRows, Is.Empty);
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

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        orchardRepo.Orchards.Add(otherOrchard);

        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Zones.Add(zoneInOtherOrchard);

        var rowRepo = new FakePlantingRowRepository();
        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(ownerId);
        var handler = new CreatePlantingRowCommandHandler(orchardRepo, zoneRepo, rowRepo, historyRepo, currentUser, TimeProvider.System);

        var command = new CreatePlantingRowCommand(orchard.Id, zoneInOtherOrchard.Id, "ROW-01", "Hàng 1", CreateValidLineStringDto());
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(ZoneErrors.NotFound(command.ZoneId).Code));
            Assert.That(rowRepo.PlantingRows, Is.Empty);
            Assert.That(historyRepo.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handler_WhenRowCodeAlreadyExists_ShouldReturnConflict()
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
        var existingLine = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.04)
        ]);
        var existingRow = PlantingRow.Create(zone.Id, "ROW-01", "Hàng cũ", existingLine);
        rowRepo.PlantingRows.Add(existingRow);

        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(ownerId);
        var handler = new CreatePlantingRowCommandHandler(orchardRepo, zoneRepo, rowRepo, historyRepo, currentUser, TimeProvider.System);

        var command = new CreatePlantingRowCommand(orchard.Id, zone.Id, "ROW-01", "Hàng mới", CreateValidLineStringDto());
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(PlantingRowErrors.RowCodeAlreadyExists));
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

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);

        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Zones.Add(zone);

        var rowRepo = new FakePlantingRowRepository();
        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(ownerId);
        var handler = new CreatePlantingRowCommandHandler(orchardRepo, zoneRepo, rowRepo, historyRepo, currentUser, TimeProvider.System);

        // Line extending outside the zone polygon
        var outsideLineDto = new GeoJsonLineStringDto(
            "LineString",
            [
                [105.72, 10.02],
                [105.80, 10.10]
            ]);

        var command = new CreatePlantingRowCommand(orchard.Id, zone.Id, "ROW-01", "Hàng 1", outsideLineDto);
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(PlantingRowErrors.NotWithinZonePolygon));
        });
    }

    [Test]
    public async Task Handler_WhenValid_ShouldCreateRowAndReturnDto()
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
        var currentUser = new FakeCurrentUser(ownerId);
        var handler = new CreatePlantingRowCommandHandler(orchardRepo, zoneRepo, rowRepo, historyRepo, currentUser, TimeProvider.System);

        var command = new CreatePlantingRowCommand(orchard.Id, zone.Id, "row-01", "Hàng 1", CreateValidLineStringDto());
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.RowCode, Is.EqualTo("ROW-01"));
            Assert.That(result.Value.RowName, Is.EqualTo("Hàng 1"));
            Assert.That(rowRepo.PlantingRows, Has.Count.EqualTo(1));
            Assert.That(historyRepo.Histories, Has.Count.EqualTo(1));
            Assert.That(historyRepo.Histories[0].Action, Is.EqualTo("Create"));
            Assert.That(historyRepo.Histories[0].EntityType, Is.EqualTo("PlantingRow"));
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

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);

        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Zones.Add(zone);

        var rowRepo = new FakePlantingRowRepository();
        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(ownerId);
        var handler = new CreatePlantingRowCommandHandler(orchardRepo, zoneRepo, rowRepo, historyRepo, currentUser, TimeProvider.System);

        // Single-coordinate LineString is invalid geometry
        var invalidLineDto = new GeoJsonLineStringDto(
            "LineString",
            [
                [105.72, 10.02]
            ]);

        var command = new CreatePlantingRowCommand(orchard.Id, zone.Id, "ROW-01", "Hàng 1", invalidLineDto);
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(PlantingRowErrors.InvalidGeometry));
            Assert.That(rowRepo.PlantingRows, Is.Empty);
            Assert.That(historyRepo.Histories, Is.Empty);
        });
    }
}
