using FluentValidation.TestHelper;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Orchards.Commands.CreateZone;
using HQSCare.Application.Features.Orchards.DTOs;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Orchards;

[TestFixture]
public class CreateZoneTests
{
    private static readonly GeometryFactory GeometryFactory = new(new PrecisionModel(), 4326);

    private static GeoJsonPolygonDto CreateValidZoneDto() =>
        new(
            "Polygon",
            [
                [
                    [105.72, 10.02],
                    [105.75, 10.02],
                    [105.75, 10.05],
                    [105.72, 10.05],
                    [105.72, 10.02]
                ]
            ]);

    [Test]
    public void Validator_WhenValidCommand_ShouldPassValidation()
    {
        var validator = new CreateZoneCommandValidator();
        var command = new CreateZoneCommand(Guid.NewGuid(), "ZN-01", "Khu A", CreateValidZoneDto());

        var result = validator.TestValidate(command);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void Validator_WhenZoneCodeEmpty_ShouldFailWithZoneCodeRequired(string? code)
    {
        var validator = new CreateZoneCommandValidator();
        var command = new CreateZoneCommand(Guid.NewGuid(), code!, "Khu A", CreateValidZoneDto());

        var result = validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.ZoneCode)
            .WithErrorCode(ZoneValidationCodes.ZoneCodeRequired);
    }

    [Test]
    public void Validator_WhenZoneCodeTooLong_ShouldFailWithZoneCodeTooLong()
    {
        var validator = new CreateZoneCommandValidator();
        var longCode = new string('A', 51);
        var command = new CreateZoneCommand(Guid.NewGuid(), longCode, "Khu A", CreateValidZoneDto());

        var result = validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.ZoneCode)
            .WithErrorCode(ZoneValidationCodes.ZoneCodeTooLong);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void Validator_WhenZoneNameEmpty_ShouldFailWithZoneNameRequired(string? name)
    {
        var validator = new CreateZoneCommandValidator();
        var command = new CreateZoneCommand(Guid.NewGuid(), "ZN-01", name!, CreateValidZoneDto());

        var result = validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.ZoneName)
            .WithErrorCode(ZoneValidationCodes.ZoneNameRequired);
    }

    [Test]
    public void Validator_WhenZonePolygonNull_ShouldFailWithZonePolygonRequired()
    {
        var validator = new CreateZoneCommandValidator();
        var command = new CreateZoneCommand(Guid.NewGuid(), "ZN-01", "Khu A", null!);

        var result = validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.ZonePolygon)
            .WithErrorCode(ZoneValidationCodes.ZonePolygonRequired);
    }

    [Test]
    public void Validator_WhenZoneCodeWithSurroundingWhitespaceAtMaxLength_ShouldPass()
    {
        var validator = new CreateZoneCommandValidator();
        var codeWithSpaces = "   " + new string('A', 50) + "   ";
        var command = new CreateZoneCommand(Guid.NewGuid(), codeWithSpaces, "Khu A", CreateValidZoneDto());

        var result = validator.TestValidate(command);

        result.ShouldNotHaveValidationErrorFor(x => x.ZoneCode);
    }

    [Test]
    public void Validator_WhenZoneNameWithSurroundingWhitespaceAtMaxLength_ShouldPass()
    {
        var validator = new CreateZoneCommandValidator();
        var nameWithSpaces = "   " + new string('B', 100) + "   ";
        var command = new CreateZoneCommand(Guid.NewGuid(), "ZN-01", nameWithSpaces, CreateValidZoneDto());

        var result = validator.TestValidate(command);

        result.ShouldNotHaveValidationErrorFor(x => x.ZoneName);
    }

    [Test]
    public void Validator_WhenSelfIntersectingPolygon_ShouldFailWithZonePolygonInvalid()
    {
        var validator = new CreateZoneCommandValidator();
        var selfIntersecting = new GeoJsonPolygonDto(
            "Polygon",
            [
                [
                    [0.0, 0.0],
                    [1.0, 1.0],
                    [0.0, 1.0],
                    [1.0, 0.0],
                    [0.0, 0.0]
                ]
            ]);
        var command = new CreateZoneCommand(Guid.NewGuid(), "ZN-01", "Khu A", selfIntersecting);

        var result = validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.ZonePolygon)
            .WithErrorCode(ZoneValidationCodes.ZonePolygonInvalidFormat);
    }

    [TestCase("polygon")]
    [TestCase("")]
    public void Validator_WhenTypeNotExactPolygon_ShouldFailWithZonePolygonInvalid(string type)
    {
        var validator = new CreateZoneCommandValidator();
        var invalidType = new GeoJsonPolygonDto(
            type,
            [
                [
                    [105.72, 10.02],
                    [105.75, 10.02],
                    [105.75, 10.05],
                    [105.72, 10.05],
                    [105.72, 10.02]
                ]
            ]);
        var command = new CreateZoneCommand(Guid.NewGuid(), "ZN-01", "Khu A", invalidType);

        var result = validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.ZonePolygon)
            .WithErrorCode(ZoneValidationCodes.ZonePolygonInvalidFormat);
    }

    [Test]
    public void Validator_WhenZonePolygonInvalid_ShouldFailWithZonePolygonInvalid()
    {
        var validator = new CreateZoneCommandValidator();
        var invalidPolygon = new GeoJsonPolygonDto("NotPolygon", []);
        var command = new CreateZoneCommand(Guid.NewGuid(), "ZN-01", "Khu A", invalidPolygon);

        var result = validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.ZonePolygon)
            .WithErrorCode(ZoneValidationCodes.ZonePolygonInvalidFormat);
    }

    [Test]
    public async Task Handler_WhenOrchardNotFound_ShouldReturnNotFound()
    {
        var orchardRepo = new FakeMemberOrchardRepository();
        var zoneRepo = new FakeZoneRepository();
        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(Guid.NewGuid());
        var handler = new CreateZoneCommandHandler(orchardRepo, zoneRepo, historyRepo, currentUser, TimeProvider.System);

        var command = new CreateZoneCommand(Guid.NewGuid(), "ZN-01", "Khu A", CreateValidZoneDto());
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFound(command.OrchardId).Code));
        });
    }

    [Test]
    public async Task Handler_WhenOrchardHasNoBoundary_ShouldReturnOrchardBoundaryRequired()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("VO-01", "Vườn 1", "Bến Tre");
        orchard.AssignOwner(ownerId);

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);

        var zoneRepo = new FakeZoneRepository();
        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(ownerId);
        var handler = new CreateZoneCommandHandler(orchardRepo, zoneRepo, historyRepo, currentUser, TimeProvider.System);

        var command = new CreateZoneCommand(orchard.Id, "ZN-01", "Khu A", CreateValidZoneDto());
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(ZoneErrors.OrchardBoundaryRequired.Code));
        });
    }

    [Test]
    public async Task Handler_WhenZoneCodeAlreadyExists_ShouldReturnZoneCodeAlreadyExists()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("VO-01", "Vườn 1", "Bến Tre");
        orchard.AssignOwner(ownerId);

        var boundaryCoords = new[]
        {
            new Coordinate(105.70, 10.00),
            new Coordinate(105.80, 10.00),
            new Coordinate(105.80, 10.10),
            new Coordinate(105.70, 10.10),
            new Coordinate(105.70, 10.00)
        };
        orchard.UpdateBoundary(GeometryFactory.CreatePolygon(boundaryCoords));

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);

        var zoneRepo = new FakeZoneRepository();
        var existingZone = Zone.Create(orchard.Id, "ZN-01", "Khu 1", GeometryFactory.CreatePolygon(boundaryCoords));
        zoneRepo.Zones.Add(existingZone);

        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(ownerId);
        var handler = new CreateZoneCommandHandler(orchardRepo, zoneRepo, historyRepo, currentUser, TimeProvider.System);

        var command = new CreateZoneCommand(orchard.Id, "ZN-01", "Khu A Mới", CreateValidZoneDto());
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(ZoneErrors.ZoneCodeAlreadyExists.Code));
        });
    }

    [Test]
    public async Task Handler_WhenValid_ShouldCreateZoneAndRecordHistory()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("VO-01", "Vườn 1", "Bến Tre");
        orchard.AssignOwner(ownerId);

        var boundaryCoords = new[]
        {
            new Coordinate(105.70, 10.00),
            new Coordinate(105.80, 10.00),
            new Coordinate(105.80, 10.10),
            new Coordinate(105.70, 10.10),
            new Coordinate(105.70, 10.00)
        };
        orchard.UpdateBoundary(GeometryFactory.CreatePolygon(boundaryCoords));

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);

        var zoneRepo = new FakeZoneRepository();
        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(ownerId);
        var handler = new CreateZoneCommandHandler(orchardRepo, zoneRepo, historyRepo, currentUser, TimeProvider.System);

        var command = new CreateZoneCommand(orchard.Id, "ZN-01", "Khu A", CreateValidZoneDto());
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.ZoneCode, Is.EqualTo("ZN-01"));
            Assert.That(zoneRepo.Zones.Count, Is.EqualTo(1));
            Assert.That(historyRepo.Histories.Count, Is.EqualTo(1));
            Assert.That(historyRepo.Histories[0].Action, Is.EqualTo("Create"));
            Assert.That(historyRepo.Histories[0].EntityType, Is.EqualTo("Zone"));
        });
    }
}
