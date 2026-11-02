using FluentValidation.TestHelper;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Orchards.Commands.UpdateZone;
using HQSCare.Application.Features.Orchards.DTOs;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Orchards;

[TestFixture]
public class UpdateZoneTests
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
        var validator = new UpdateZoneCommandValidator();
        var command = new UpdateZoneCommand(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Khu B Updated",
            CreateValidZoneDto(),
            Convert.ToBase64String(new byte[8]));

        var result = validator.TestValidate(command);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void Validator_WhenZoneNameEmpty_ShouldFailWithZoneNameRequired(string? name)
    {
        var validator = new UpdateZoneCommandValidator();
        var command = new UpdateZoneCommand(
            Guid.NewGuid(),
            Guid.NewGuid(),
            name!,
            CreateValidZoneDto(),
            Convert.ToBase64String(new byte[8]));

        var result = validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.ZoneName)
            .WithErrorCode(ZoneValidationCodes.ZoneNameRequired);
    }

    [Test]
    public void Validator_WhenZonePolygonNull_ShouldFailWithZonePolygonRequired()
    {
        var validator = new UpdateZoneCommandValidator();
        var command = new UpdateZoneCommand(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Khu B",
            null!,
            Convert.ToBase64String(new byte[8]));

        var result = validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.ZonePolygon)
            .WithErrorCode(ZoneValidationCodes.ZonePolygonRequired);
    }

    [TestCase(null)]
    [TestCase("")]
    public void Validator_WhenRowVersionNullOrEmpty_ShouldFailWithRowVersionRequired(string? token)
    {
        var validator = new UpdateZoneCommandValidator();
        var command = new UpdateZoneCommand(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Khu B",
            CreateValidZoneDto(),
            token!);

        var result = validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(ZoneValidationCodes.RowVersionRequired);
    }

    [Test]
    public void Validator_WhenZoneNameWithSurroundingWhitespaceAtMaxLength_ShouldPass()
    {
        var validator = new UpdateZoneCommandValidator();
        var nameWithSpaces = "   " + new string('C', 100) + "   ";
        var command = new UpdateZoneCommand(
            Guid.NewGuid(),
            Guid.NewGuid(),
            nameWithSpaces,
            CreateValidZoneDto(),
            Convert.ToBase64String(new byte[8]));

        var result = validator.TestValidate(command);

        result.ShouldNotHaveValidationErrorFor(x => x.ZoneName);
    }

    [Test]
    public void Validator_WhenSelfIntersectingPolygon_ShouldFailWithZonePolygonInvalid()
    {
        var validator = new UpdateZoneCommandValidator();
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
        var command = new UpdateZoneCommand(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Khu B",
            selfIntersecting,
            Convert.ToBase64String(new byte[8]));

        var result = validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.ZonePolygon)
            .WithErrorCode(ZoneValidationCodes.ZonePolygonInvalidFormat);
    }

    [Test]
    public void Validator_WhenRowVersionInvalid_ShouldFailWithRowVersionInvalid()
    {
        var validator = new UpdateZoneCommandValidator();
        var command = new UpdateZoneCommand(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Khu B",
            CreateValidZoneDto(),
            "invalid_token");

        var result = validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(ZoneValidationCodes.RowVersionInvalidFormat);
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
        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(ownerId);
        var handler = new UpdateZoneCommandHandler(orchardRepo, zoneRepo, historyRepo, currentUser, TimeProvider.System);

        var command = new UpdateZoneCommand(
            orchard.Id,
            Guid.NewGuid(), // Non-existent zone
            "Khu B",
            CreateValidZoneDto(),
            Convert.ToBase64String(new byte[8]));

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(ZoneErrors.NotFound(command.ZoneId).Code));
        });
    }

    [Test]
    public async Task Handler_WhenValid_ShouldUpdateZoneAndSetOriginalRowVersion()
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

        var zoneCoords = new[]
        {
            new Coordinate(105.71, 10.01),
            new Coordinate(105.73, 10.01),
            new Coordinate(105.73, 10.03),
            new Coordinate(105.71, 10.03),
            new Coordinate(105.71, 10.01)
        };
        var zone = Zone.Create(orchard.Id, "ZN-01", "Khu Ban Đầu", GeometryFactory.CreatePolygon(zoneCoords));

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);

        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Zones.Add(zone);

        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(ownerId);
        var handler = new UpdateZoneCommandHandler(orchardRepo, zoneRepo, historyRepo, currentUser, TimeProvider.System);

        var rowVersionBytes = new byte[] { 1, 1, 1, 1, 2, 2, 2, 2 };
        var command = new UpdateZoneCommand(
            orchard.Id,
            zone.Id,
            "Khu Đã Đổi Tên",
            CreateValidZoneDto(),
            Convert.ToBase64String(rowVersionBytes));

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.ZoneName, Is.EqualTo("Khu Đã Đổi Tên"));
            Assert.That(zoneRepo.OriginalRowVersions[zone.Id], Is.EqualTo(rowVersionBytes));
            Assert.That(historyRepo.Histories.Count, Is.EqualTo(1));
            Assert.That(historyRepo.Histories[0].Action, Is.EqualTo("Update"));
        });
    }
}
