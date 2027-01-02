using FluentValidation.TestHelper;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Orchards.Commands.ConfigureOrchardBoundary;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Orchards;

[TestFixture]
public class ConfigureOrchardBoundaryTests
{
    private static readonly GeometryFactory GeometryFactory = new(new PrecisionModel(), 4326);

    private static GeoJsonPolygon CreateValidBoundaryDto() =>
        new(
            "Polygon",
            [
                [
                    [105.70, 10.00],
                    [105.80, 10.00],
                    [105.80, 10.10],
                    [105.70, 10.10],
                    [105.70, 10.00]
                ]
            ]);

    [Test]
    public void Validator_WhenValidCommand_ShouldPassValidation()
    {
        var validator = new ConfigureOrchardBoundaryCommandValidator();
        var command = new ConfigureOrchardBoundaryCommand(
            Guid.NewGuid(),
            CreateValidBoundaryDto(),
            Convert.ToBase64String(new byte[8]));

        var result = validator.TestValidate(command);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validator_WhenBoundaryNull_ShouldFailWithBoundaryRequired()
    {
        var validator = new ConfigureOrchardBoundaryCommandValidator();
        var command = new ConfigureOrchardBoundaryCommand(
            Guid.NewGuid(),
            null!,
            Convert.ToBase64String(new byte[8]));

        var result = validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.Boundary)
            .WithErrorCode(MemberOrchardValidationCodes.BoundaryRequired);
    }

    [TestCase(null)]
    [TestCase("")]
    public void Validator_WhenRowVersionNullOrEmpty_ShouldFailWithRowVersionRequired(string? token)
    {
        var validator = new ConfigureOrchardBoundaryCommandValidator();
        var command = new ConfigureOrchardBoundaryCommand(
            Guid.NewGuid(),
            CreateValidBoundaryDto(),
            token!);

        var result = validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(MemberOrchardValidationCodes.RowVersionRequired);
    }

    [Test]
    public void Validator_WhenSelfIntersectingBoundary_ShouldFailWithBoundaryInvalidFormat()
    {
        var validator = new ConfigureOrchardBoundaryCommandValidator();
        var selfIntersectingDto = new GeoJsonPolygon(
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
        var command = new ConfigureOrchardBoundaryCommand(
            Guid.NewGuid(),
            selfIntersectingDto,
            Convert.ToBase64String(new byte[8]));

        var result = validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.Boundary)
            .WithErrorCode(MemberOrchardValidationCodes.BoundaryInvalidFormat);
    }

    [TestCase("polygon")]
    [TestCase("")]
    [TestCase("POLYGON")]
    public void Validator_WhenTypeNotExactPolygon_ShouldFailWithBoundaryInvalidFormat(string type)
    {
        var validator = new ConfigureOrchardBoundaryCommandValidator();
        var dto = new GeoJsonPolygon(
            type,
            [
                [
                    [105.70, 10.00],
                    [105.80, 10.00],
                    [105.80, 10.10],
                    [105.70, 10.10],
                    [105.70, 10.00]
                ]
            ]);
        var command = new ConfigureOrchardBoundaryCommand(
            Guid.NewGuid(),
            dto,
            Convert.ToBase64String(new byte[8]));

        var result = validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.Boundary)
            .WithErrorCode(MemberOrchardValidationCodes.BoundaryInvalidFormat);
    }

    [Test]
    public void Validator_WhenInvalidRowVersion_ShouldFailWithRowVersionInvalid()
    {
        var validator = new ConfigureOrchardBoundaryCommandValidator();
        var command = new ConfigureOrchardBoundaryCommand(
            Guid.NewGuid(),
            CreateValidBoundaryDto(),
            "invalid_token");

        var result = validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.RowVersion)
            .WithErrorCode(MemberOrchardValidationCodes.RowVersionInvalidFormat);
    }

    [Test]
    public void Validator_WhenInvalidBoundary_ShouldFailWithBoundaryPolygonInvalid()
    {
        var validator = new ConfigureOrchardBoundaryCommandValidator();
        var invalidDto = new GeoJsonPolygon("NotPolygon", []);
        var command = new ConfigureOrchardBoundaryCommand(
            Guid.NewGuid(),
            invalidDto,
            Convert.ToBase64String(new byte[8]));

        var result = validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.Boundary)
            .WithErrorCode(MemberOrchardValidationCodes.BoundaryInvalidFormat);
    }

    [Test]
    public async Task Handler_WhenOrchardNotFound_ShouldReturnNotFound()
    {
        var orchardRepo = new FakeMemberOrchardRepository();
        var zoneRepo = new FakeZoneRepository();
        var historyRepo = new FakeChangeHistoryRepository();
        var ownerId = Guid.NewGuid();
        var currentUser = new FakeCurrentUser(ownerId);
        var handler = new ConfigureOrchardBoundaryCommandHandler(orchardRepo, zoneRepo, historyRepo, currentUser, TimeProvider.System);

        var command = new ConfigureOrchardBoundaryCommand(
            Guid.NewGuid(),
            CreateValidBoundaryDto(),
            Convert.ToBase64String(new byte[8]));

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFound(command.OrchardId).Code));
        });
    }

    [Test]
    public async Task Handler_WhenOrchardBelongsToDifferentOwner_ShouldReturnNotFound()
    {
        var orchard = MemberOrchard.Create("Vườn 1", "Bến Tre");
        orchard.AssignOwner(Guid.NewGuid()); // Other owner

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);

        var zoneRepo = new FakeZoneRepository();
        var historyRepo = new FakeChangeHistoryRepository();
        var currentUserId = Guid.NewGuid();
        var currentUser = new FakeCurrentUser(currentUserId);
        var handler = new ConfigureOrchardBoundaryCommandHandler(orchardRepo, zoneRepo, historyRepo, currentUser, TimeProvider.System);

        var command = new ConfigureOrchardBoundaryCommand(
            orchard.Id,
            CreateValidBoundaryDto(),
            Convert.ToBase64String(new byte[8]));

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFound(orchard.Id).Code));
        });
    }

    [Test]
    public async Task Handler_WhenOrchardInactive_ShouldReturnBoundaryRequiresActiveOrchard()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Vườn 1", "Bến Tre");
        orchard.AssignOwner(ownerId);
        orchard.Deactivate("Tạm ngưng");

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);

        var zoneRepo = new FakeZoneRepository();
        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(ownerId);
        var handler = new ConfigureOrchardBoundaryCommandHandler(orchardRepo, zoneRepo, historyRepo, currentUser, TimeProvider.System);

        var command = new ConfigureOrchardBoundaryCommand(
            orchard.Id,
            CreateValidBoundaryDto(),
            Convert.ToBase64String(new byte[8]));

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.BoundaryRequiresActiveOrchard.Code));
        });
    }

    [Test]
    public async Task Handler_WhenBoundaryDoesNotCoverExistingZones_ShouldReturnZonesOutsideCorrectedBoundary()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Vườn 1", "Bến Tre");
        orchard.AssignOwner(ownerId);

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);

        // Add a zone that extends to 105.85 (outside the command boundary of 105.70 - 105.80)
        var zoneCoords = new[]
        {
            new Coordinate(105.75, 10.02),
            new Coordinate(105.85, 10.02),
            new Coordinate(105.85, 10.05),
            new Coordinate(105.75, 10.05),
            new Coordinate(105.75, 10.02)
        };
        var zone = Zone.Create(orchard.Id, "Khu 1", GeometryFactory.CreatePolygon(zoneCoords));

        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Zones.Add(zone);

        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(ownerId);
        var handler = new ConfigureOrchardBoundaryCommandHandler(orchardRepo, zoneRepo, historyRepo, currentUser, TimeProvider.System);

        var command = new ConfigureOrchardBoundaryCommand(
            orchard.Id,
            CreateValidBoundaryDto(),
            Convert.ToBase64String(new byte[8]));

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.ZonesOutsideCorrectedBoundary.Code));
        });
    }

    [TestCase(105.75, 10.02, 105.85, 10.08, true, false, TestName = "Boundary_PartialOverlap_IsRejected")]
    [TestCase(105.799999999, 10.02, 105.85, 10.08, true, false, TestName = "Boundary_TinyOverlap_IsRejected")]
    [TestCase(105.71, 10.01, 105.79, 10.09, true, false, TestName = "Boundary_ContainsOther_IsRejected")]
    [TestCase(105.69, 9.99, 105.81, 10.11, true, false, TestName = "Boundary_InsideOther_IsRejected")]
    [TestCase(105.70, 10.00, 105.80, 10.10, true, false, TestName = "Boundary_EqualOther_IsRejected")]
    [TestCase(105.75, 10.02, 105.85, 10.08, true, true, TestName = "Boundary_InactiveOther_IsRejected")]
    [TestCase(105.80, 10.00, 105.90, 10.10, false, false, TestName = "Boundary_SharedEdge_IsAllowed")]
    [TestCase(105.80, 10.10, 105.90, 10.20, false, false, TestName = "Boundary_SharedVertex_IsAllowed")]
    [TestCase(105.81, 10.00, 105.90, 10.10, false, false, TestName = "Boundary_Disjoint_IsAllowed")]
    public async Task Handler_ChecksOtherOrchardsBeforeMutation(
        double minX, double minY, double maxX, double maxY, bool conflict, bool inactive)
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Target orchard", "Target address");
        orchard.AssignOwner(ownerId);
        var original = GeometryFactory.CreatePolygon(
        [
            new(105.72, 10.02), new(105.78, 10.02), new(105.78, 10.08),
            new(105.72, 10.08), new(105.72, 10.02)
        ]);
        orchard.UpdateBoundary(original);
        var other = MemberOrchard.Create("Other orchard", "Other address");
        other.AssignOwner(Guid.NewGuid());
        other.UpdateBoundary(GeometryFactory.CreatePolygon(
        [
            new(minX, minY), new(maxX, minY), new(maxX, maxY), new(minX, maxY), new(minX, minY)
        ]));
        if (inactive)
        {
            other.Deactivate("Season paused");
        }

        var repository = new FakeMemberOrchardRepository();
        repository.Orchards.AddRange([orchard, other]);
        var history = new FakeChangeHistoryRepository();
        var handler = new ConfigureOrchardBoundaryCommandHandler(
            repository, new FakeZoneRepository(), history, new FakeCurrentUser(ownerId), TimeProvider.System);

        var result = await handler.Handle(new ConfigureOrchardBoundaryCommand(
            orchard.Id, CreateValidBoundaryDto(), Convert.ToBase64String(new byte[8])), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.EqualTo(conflict));
            Assert.That(history.Histories.Count, Is.EqualTo(conflict ? 0 : 1));
            if (conflict)
            {
                Assert.That(result.Error, Is.EqualTo(MemberOrchardErrors.BoundaryOverlapsAnotherOrchard));
                Assert.That(orchard.Boundary, Is.SameAs(original));
            }
        });
    }

    [Test]
    public async Task Handler_WhenValid_ShouldConfigureBoundaryAndSetOriginalRowVersion()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Vườn 1", "Bến Tre");
        orchard.AssignOwner(ownerId);

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);

        var zoneRepo = new FakeZoneRepository();
        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(ownerId);
        var handler = new ConfigureOrchardBoundaryCommandHandler(orchardRepo, zoneRepo, historyRepo, currentUser, TimeProvider.System);

        var rowVersionBytes = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 };
        var rowVersionBase64 = Convert.ToBase64String(rowVersionBytes);

        var command = new ConfigureOrchardBoundaryCommand(
            orchard.Id,
            CreateValidBoundaryDto(),
            rowVersionBase64);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.OrchardId, Is.EqualTo(orchard.Id));
            Assert.That(result.Value.Boundary, Is.Not.Null);
            Assert.That(orchardRepo.OriginalRowVersions.ContainsKey(orchard.Id), Is.True);
            Assert.That(orchardRepo.OriginalRowVersions[orchard.Id], Is.EqualTo(rowVersionBytes));
            Assert.That(historyRepo.Histories.Count, Is.EqualTo(1));
            Assert.That(historyRepo.Histories[0].Action, Is.EqualTo("Update"));
        });
    }
}
