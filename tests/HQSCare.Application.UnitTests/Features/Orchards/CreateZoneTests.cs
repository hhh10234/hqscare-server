#if NAME_KEY_DROP
using System.Text.Json;
#endif
#if !NAME_KEY_DROP
using System.Text.RegularExpressions;
#endif
using FluentValidation.TestHelper;
#if NAME_KEY_DROP
using HQSCare.Application.Common.Interfaces;
#endif
using HQSCare.Application.Features.Orchards.Commands.CreateZone;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Entities;
#if NAME_KEY_DROP
using HQSCare.Domain.Enums;
#endif
using HQSCare.Domain.Errors;
#if NAME_KEY_DROP
using HQSCare.Domain.Repositories;
#endif
using NetTopologySuite.Geometries;
using NUnit.Framework;
using HQSCare.Application.Features.Orchards.Validation;

namespace HQSCare.Application.UnitTests.Features.Orchards;

[TestFixture]
public class CreateZoneTests
{
    private static readonly GeometryFactory GeometryFactory = new(new PrecisionModel(), 4326);

    private static GeoJsonPolygon CreateValidZoneDto() =>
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
        var command = new CreateZoneCommand(Guid.NewGuid(), "Khu A", CreateValidZoneDto());

        var result = validator.TestValidate(command);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void Validator_WhenZoneNameEmpty_ShouldFailWithZoneNameRequired(string? name)
    {
        var validator = new CreateZoneCommandValidator();
        var command = new CreateZoneCommand(Guid.NewGuid(), name!, CreateValidZoneDto());

        var result = validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.ZoneName)
            .WithErrorCode(ZoneValidationCodes.ZoneNameRequired);
    }

    [Test]
    public void Validator_WhenZonePolygonNull_ShouldFailWithZonePolygonRequired()
    {
        var validator = new CreateZoneCommandValidator();
        var command = new CreateZoneCommand(Guid.NewGuid(), "Khu A", null!);

        var result = validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.ZonePolygon)
            .WithErrorCode(ZoneValidationCodes.ZonePolygonRequired);
    }

    [Test]
    public void Validator_WhenZoneNameWithSurroundingWhitespaceAtMaxLength_ShouldPass()
    {
        var validator = new CreateZoneCommandValidator();
        var nameWithSpaces = "   " + new string('B', 100) + "   ";
        var command = new CreateZoneCommand(Guid.NewGuid(), nameWithSpaces, CreateValidZoneDto());

        var result = validator.TestValidate(command);

        result.ShouldNotHaveValidationErrorFor(x => x.ZoneName);
    }

    [Test]
    public void Validator_WhenSelfIntersectingPolygon_ShouldFailWithZonePolygonInvalid()
    {
        var validator = new CreateZoneCommandValidator();
        var selfIntersecting = new GeoJsonPolygon(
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
        var command = new CreateZoneCommand(Guid.NewGuid(), "Khu A", selfIntersecting);

        var result = validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.ZonePolygon)
            .WithErrorCode(ZoneValidationCodes.ZonePolygonInvalidFormat);
    }

    [TestCase("polygon")]
    [TestCase("")]
    public void Validator_WhenTypeNotExactPolygon_ShouldFailWithZonePolygonInvalid(string type)
    {
        var validator = new CreateZoneCommandValidator();
        var invalidType = new GeoJsonPolygon(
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
        var command = new CreateZoneCommand(Guid.NewGuid(), "Khu A", invalidType);

        var result = validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.ZonePolygon)
            .WithErrorCode(ZoneValidationCodes.ZonePolygonInvalidFormat);
    }

    [Test]
    public void Validator_WhenZonePolygonInvalid_ShouldFailWithZonePolygonInvalid()
    {
        var validator = new CreateZoneCommandValidator();
        var invalidPolygon = new GeoJsonPolygon("NotPolygon", []);
        var command = new CreateZoneCommand(Guid.NewGuid(), "Khu A", invalidPolygon);

        var result = validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.ZonePolygon)
            .WithErrorCode(ZoneValidationCodes.ZonePolygonInvalidFormat);
    }

    private static CreateZoneCommandHandler CreateHandler(
        FakeMemberOrchardRepository orchardRepo,
        FakeZoneRepository zoneRepo,
        FakeChangeHistoryRepository historyRepo,
        FakeCurrentUser currentUser) =>
#if NAME_KEY_DROP
        new(orchardRepo, zoneRepo, historyRepo, currentUser, TimeProvider.System);
#else
        new(orchardRepo, zoneRepo, zoneRepo, historyRepo, currentUser, TimeProvider.System);
#endif

    [Test]
    public async Task Handler_WhenOrchardNotFound_ShouldReturnNotFound()
    {
        var orchardRepo = new FakeMemberOrchardRepository();
        var zoneRepo = new FakeZoneRepository();
        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(Guid.NewGuid());
        var handler = CreateHandler(orchardRepo, zoneRepo, historyRepo, currentUser);

        var command = new CreateZoneCommand(Guid.NewGuid(), "Khu A", CreateValidZoneDto());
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
        var orchard = MemberOrchard.Create("Vườn 1", "Bến Tre");
        orchard.AssignOwner(ownerId);

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);

        var zoneRepo = new FakeZoneRepository();
        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(ownerId);
        var handler = CreateHandler(orchardRepo, zoneRepo, historyRepo, currentUser);

        var command = new CreateZoneCommand(orchard.Id, "Khu A", CreateValidZoneDto());
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(ZoneErrors.OrchardBoundaryRequired.Code));
        });
    }

    [Test]
    public async Task Handler_WhenValid_ShouldCreateZoneAndRecordHistory()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Vườn 1", "Bến Tre");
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
        var handler = CreateHandler(orchardRepo, zoneRepo, historyRepo, currentUser);

        var command = new CreateZoneCommand(orchard.Id, "Khu A", CreateValidZoneDto());
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.Id, Is.EqualTo(zoneRepo.Zones.Single().Id));
            Assert.That(result.Value.ZoneName, Is.EqualTo(command.ZoneName));
            Assert.That(zoneRepo.Zones.Count, Is.EqualTo(1));
            Assert.That(historyRepo.Histories.Count, Is.EqualTo(1));
            Assert.That(historyRepo.Histories[0].Action, Is.EqualTo("Create"));
            Assert.That(historyRepo.Histories[0].EntityType, Is.EqualTo("Zone"));
        });
    }

#if NAME_KEY_DROP
    [Test]
    public async Task Handle_WhenLegacyAdapterIsAbsent_StagesZoneAndCodeFreeAudit()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Test orchard", "Test address", ownerId: ownerId);
        orchard.UpdateBoundary(GeometryFactory.CreatePolygon([
            new Coordinate(105.70, 10.00), new Coordinate(105.80, 10.00), new Coordinate(105.80, 10.10),
            new Coordinate(105.70, 10.10), new Coordinate(105.70, 10.00)]));
        var orchards = new FakeMemberOrchardRepository();
        orchards.Orchards.Add(orchard);
        var zones = new FakeZoneRepository();
        var histories = new FakeChangeHistoryRepository();
        var services = new TestServiceProvider()
            .Register<IMemberOrchardRepository>(orchards)
            .Register<IZoneRepository>(zones)
            .Register<IChangeHistoryRepository>(histories)
            .Register<ICurrentUser>(new FakeCurrentUser(ownerId))
            .Register(TimeProvider.System);
        var handler = TestHandlerFactory.Create<CreateZoneCommandHandler>(services);
        var command = new CreateZoneCommand(orchard.Id, "North zone", CreateValidZoneDto());

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        var zone = zones.Zones.Single();
        var history = histories.Histories.Single();
        using var snapshot = JsonDocument.Parse(history.NewValues!);
        var saved = snapshot.RootElement;
        Assert.Multiple(() =>
        {
            Assert.That(result.Value.Id, Is.EqualTo(zone.Id).And.Not.EqualTo(Guid.Empty));
            Assert.That(zone.MemberOrchardId, Is.EqualTo(orchard.Id));
            Assert.That(zone.ZoneName, Is.EqualTo(command.ZoneName));
            Assert.That(zone.ZonePolygon.SRID, Is.EqualTo(4326));
            Assert.That(zones.LegacyCodes, Is.Empty);
            Assert.That(history.EntityId, Is.EqualTo(zone.Id));
            Assert.That(history.EntityType, Is.EqualTo(nameof(Zone)));
            Assert.That(history.ChangedBy, Is.EqualTo(ownerId));
            Assert.That(history.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(history.Action, Is.EqualTo("Create"));
            Assert.That(history.OldValues, Is.Null);
            Assert.That(history.ChangedFields?.Split(','), Does.Not.Contain("ZoneCode"));
            Assert.That(saved.TryGetProperty("ZoneCode", out _), Is.False);
            Assert.That(saved.GetProperty("ZoneName").GetString(), Is.EqualTo(zone.ZoneName));
            Assert.That(saved.GetProperty("ZonePolygon").GetProperty("Type").GetString(), Is.EqualTo("Polygon"));
        });
    }
#endif

#if !NAME_KEY_DROP
    [Test]
    public async Task Handler_WhenValid_ShouldAllocateInternalUppercaseHexCode()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Vườn 1", "Bến Tre");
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
        var handler = new CreateZoneCommandHandler(orchardRepo, zoneRepo, zoneRepo, historyRepo, currentUser, TimeProvider.System);

        var command = new CreateZoneCommand(orchard.Id, "Khu A", CreateValidZoneDto());
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(zoneRepo.LegacyCodes[result.Value.Id], Has.Length.EqualTo(35));
            Assert.That(Regex.IsMatch(zoneRepo.LegacyCodes[result.Value.Id], "^ZN-[0-9A-F]{32}$"), Is.True);
            Assert.That(zoneRepo.Zones.Count, Is.EqualTo(1));
            Assert.That(historyRepo.Histories.Count, Is.EqualTo(1));
            Assert.That(historyRepo.Histories[0].Action, Is.EqualTo("Create"));
            Assert.That(historyRepo.Histories[0].EntityType, Is.EqualTo("Zone"));
        });
    }

    [Test]
    public async Task Handler_WhenGeneratedZoneCodeCollidesFourTimesAndFifthSucceeds_ShouldCreateZoneOnFifthAttempt()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Vườn 1", "Bến Tre");
        orchard.AssignOwner(ownerId);

        var boundaryCoords = new[]
        {
            new Coordinate(105.70, 10.00),
            new Coordinate(105.80, 10.00),
            new Coordinate(105.80, 10.10),
            new Coordinate(105.70, 10.10),
            new Coordinate(105.70, 10.00)
        };
        var boundary = GeometryFactory.CreatePolygon(boundaryCoords);
        orchard.UpdateBoundary(boundary);

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);

        var zoneRepo = new FakeZoneRepository();
        var collidingGuids = Enumerable.Range(0, 4).Select(_ => Guid.NewGuid()).ToArray();
        for (var i = 0; i < collidingGuids.Length; i++)
        {
            var collidingGuid = collidingGuids[i];
            var code = $"ZN-{collidingGuid:N}".ToUpperInvariant();
            var existingCoords = new[]
            {
                new Coordinate(105.76 + (i * 0.005), 10.06),
                new Coordinate(105.764 + (i * 0.005), 10.06),
                new Coordinate(105.764 + (i * 0.005), 10.07),
                new Coordinate(105.76 + (i * 0.005), 10.07),
                new Coordinate(105.76 + (i * 0.005), 10.06)
            };
            var existingPolygon = GeometryFactory.CreatePolygon(existingCoords);
            zoneRepo.Seed(Zone.Create(orchard.Id, $"Existing {code}", existingPolygon), (code).Trim().ToUpperInvariant());
        }

        var fifthGuid = Guid.NewGuid();
        var sequence = new Queue<Guid>([.. collidingGuids, fifthGuid]);
        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(ownerId);
        var handler = new CreateZoneCommandHandler(
            orchardRepo,
            zoneRepo,
            zoneRepo,
            historyRepo,
            currentUser,
            TimeProvider.System,
            () => sequence.Dequeue());

        var command = new CreateZoneCommand(orchard.Id, "Khu Năm", CreateValidZoneDto());
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(zoneRepo.LegacyCodes[result.Value.Id], Is.EqualTo($"ZN-{fifthGuid:N}".ToUpperInvariant()));
            Assert.That(sequence, Is.Empty);
            Assert.That(zoneRepo.Zones.Count, Is.EqualTo(5));
            Assert.That(historyRepo.Histories.Count, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task Handler_WhenGeneratedZoneCodeCollidesAllFiveAttempts_ShouldReturnZoneCodeAllocationFailedWithoutPersisting()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Vườn 1", "Bến Tre");
        orchard.AssignOwner(ownerId);

        var boundaryCoords = new[]
        {
            new Coordinate(105.70, 10.00),
            new Coordinate(105.80, 10.00),
            new Coordinate(105.80, 10.10),
            new Coordinate(105.70, 10.10),
            new Coordinate(105.70, 10.00)
        };
        var boundary = GeometryFactory.CreatePolygon(boundaryCoords);
        orchard.UpdateBoundary(boundary);

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);

        var zoneRepo = new FakeZoneRepository();
        var collidingGuids = Enumerable.Range(0, 5).Select(_ => Guid.NewGuid()).ToArray();
        foreach (var collidingGuid in collidingGuids)
        {
            var code = $"ZN-{collidingGuid:N}".ToUpperInvariant();
            zoneRepo.Seed(Zone.Create(orchard.Id, $"Existing {code}", boundary), (code).Trim().ToUpperInvariant());
        }

        var sequence = new Queue<Guid>(collidingGuids);
        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(ownerId);
        var handler = new CreateZoneCommandHandler(
            orchardRepo,
            zoneRepo,
            zoneRepo,
            historyRepo,
            currentUser,
            TimeProvider.System,
            () => sequence.Dequeue());

        var command = new CreateZoneCommand(orchard.Id, "Khu Trùng 5 Lần", CreateValidZoneDto());
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(ZoneErrors.ZoneCodeAllocationFailed.Code));
            Assert.That(sequence, Is.Empty);
            Assert.That(zoneRepo.Zones.Count, Is.EqualTo(5));
            Assert.That(historyRepo.Histories, Is.Empty);
        });
    }
#endif
}
