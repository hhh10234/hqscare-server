using FluentValidation.TestHelper;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Orchards.Commands.DeleteZone;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Orchards;

[TestFixture]
public class DeleteZoneTests
{
    private static readonly GeometryFactory GeometryFactory = new(new PrecisionModel(), 4326);

    [Test]
    public void Validator_WhenValidCommand_ShouldPassValidation()
    {
        var validator = new DeleteZoneCommandValidator();
        var command = new DeleteZoneCommand(Guid.NewGuid(), Guid.NewGuid(), Convert.ToBase64String(new byte[8]));

        var result = validator.TestValidate(command);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [TestCase(null)]
    [TestCase("")]
    public void Validator_WhenRowVersionNullOrEmpty_ShouldFailWithRowVersionRequired(string? token)
    {
        var validator = new DeleteZoneCommandValidator();
        var command = new DeleteZoneCommand(Guid.NewGuid(), Guid.NewGuid(), token!);

        var result = validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(ZoneValidationCodes.RowVersionRequired);
    }

    [Test]
    public void Validator_WhenRowVersionInvalid_ShouldFailWithRowVersionInvalid()
    {
        var validator = new DeleteZoneCommandValidator();
        var command = new DeleteZoneCommand(Guid.NewGuid(), Guid.NewGuid(), "invalid");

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
        var handler = new DeleteZoneCommandHandler(orchardRepo, zoneRepo, historyRepo, currentUser, TimeProvider.System);

        var command = new DeleteZoneCommand(orchard.Id, Guid.NewGuid(), Convert.ToBase64String(new byte[8]));
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(ZoneErrors.NotFound(command.ZoneId).Code));
        });
    }

    [Test]
    public async Task Handler_WhenZoneHasAssociatedHistory_ShouldReturnCannotDeleteWithHistory()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("VO-01", "Vườn 1", "Bến Tre");
        orchard.AssignOwner(ownerId);

        var zoneCoords = new[]
        {
            new Coordinate(105.71, 10.01),
            new Coordinate(105.73, 10.01),
            new Coordinate(105.73, 10.03),
            new Coordinate(105.71, 10.03),
            new Coordinate(105.71, 10.01)
        };
        var zone = Zone.Create(orchard.Id, "ZN-01", "Khu 1", GeometryFactory.CreatePolygon(zoneCoords));

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);

        var zoneRepo = new FakeZoneRepository { HasHistoryResponse = true };
        zoneRepo.Zones.Add(zone);

        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(ownerId);
        var handler = new DeleteZoneCommandHandler(orchardRepo, zoneRepo, historyRepo, currentUser, TimeProvider.System);

        var command = new DeleteZoneCommand(orchard.Id, zone.Id, Convert.ToBase64String(new byte[8]));
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(ZoneErrors.CannotDeleteWithHistory.Code));
        });
    }

    [Test]
    public async Task Handler_WhenValid_ShouldRemoveZoneAndRecordHistory()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("VO-01", "Vườn 1", "Bến Tre");
        orchard.AssignOwner(ownerId);

        var zoneCoords = new[]
        {
            new Coordinate(105.71, 10.01),
            new Coordinate(105.73, 10.01),
            new Coordinate(105.73, 10.03),
            new Coordinate(105.71, 10.03),
            new Coordinate(105.71, 10.01)
        };
        var zone = Zone.Create(orchard.Id, "ZN-01", "Khu 1", GeometryFactory.CreatePolygon(zoneCoords));

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);

        var zoneRepo = new FakeZoneRepository { HasHistoryResponse = false };
        zoneRepo.Zones.Add(zone);

        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(ownerId);
        var handler = new DeleteZoneCommandHandler(orchardRepo, zoneRepo, historyRepo, currentUser, TimeProvider.System);

        var rowVersionBytes = new byte[] { 2, 2, 2, 2, 3, 3, 3, 3 };
        var command = new DeleteZoneCommand(orchard.Id, zone.Id, Convert.ToBase64String(rowVersionBytes));
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(zoneRepo.Zones, Is.Empty);
            Assert.That(zoneRepo.OriginalRowVersions[zone.Id], Is.EqualTo(rowVersionBytes));
            Assert.That(historyRepo.Histories.Count, Is.EqualTo(1));
            Assert.That(historyRepo.Histories[0].Action, Is.EqualTo("Delete"));
        });
    }
}
