using System.Text.Json;
using FluentValidation.TestHelper;
using HQSCare.Application.Features.Orchards.Commands.DeletePlantingRow;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NetTopologySuite.Geometries;
using NUnit.Framework;
using HQSCare.Application.Features.Orchards.Validation;

namespace HQSCare.Application.UnitTests.Features.Orchards;

[TestFixture]
public class DeletePlantingRowTests
{
    private static readonly GeometryFactory GeometryFactory = new(new PrecisionModel(), 4326);
    private static readonly string ValidRowVersion = Convert.ToBase64String(new byte[8] { 1, 2, 3, 4, 5, 6, 7, 8 });

    private static DeletePlantingRowCommandHandler CreateHandler(
        FakeMemberOrchardRepository orchardRepo,
        FakeZoneRepository zoneRepo,
        FakePlantingRowRepository rowRepo,
        FakeChangeHistoryRepository historyRepo,
        FakeCurrentUser currentUser,
        FakePlantPositionRepository? posRepo = null) =>
#if NAME_KEY_DROP
        new(orchardRepo, zoneRepo, rowRepo, posRepo ?? new FakePlantPositionRepository(), historyRepo, currentUser, TimeProvider.System);
#else
        new(orchardRepo, zoneRepo, rowRepo, posRepo ?? new FakePlantPositionRepository(), rowRepo, historyRepo, currentUser, TimeProvider.System);
#endif

    [Test]
    public void Validator_WhenValidCommand_ShouldPassValidation()
    {
        var validator = new DeletePlantingRowCommandValidator();
        var command = new DeletePlantingRowCommand(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), ValidRowVersion);

        var result = validator.TestValidate(command);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validator_WhenRowVersionInvalid_ShouldFail()
    {
        var validator = new DeletePlantingRowCommandValidator();
        var command = new DeletePlantingRowCommand(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "invalid-b64!");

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
        var currentUser = new FakeCurrentUser(Guid.NewGuid());
        var handler = CreateHandler(orchardRepo, zoneRepo, rowRepo, historyRepo, currentUser);

        var command = new DeletePlantingRowCommand(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), ValidRowVersion);
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFound(command.OrchardId).Code));
        });
    }

    [Test]
    public async Task Handler_WhenOrchardExistsWithDifferentOwner_ShouldReturnNotFound()
    {
        var actualOwnerId = Guid.NewGuid();
        var callerUserId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Vườn 1", "Bến Tre");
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
        var zone = Zone.Create(orchard.Id, "Khu A", zonePolygon);

        var rowLine = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.04)
        ]);
        var row = PlantingRow.Create(zone.Id, "Hàng 1", rowLine);

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);

        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Seed(zone, "ZN-01");

        var rowRepo = new FakePlantingRowRepository();
        rowRepo.Seed(row, "ROW-01");

        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(callerUserId);
        var handler = CreateHandler(orchardRepo, zoneRepo, rowRepo, historyRepo, currentUser);

        var command = new DeletePlantingRowCommand(orchard.Id, zone.Id, row.Id, ValidRowVersion);
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFound(command.OrchardId).Code));
            Assert.That(rowRepo.PlantingRows, Has.Count.EqualTo(1));
            Assert.That(historyRepo.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handler_WhenZoneExistsInDifferentOrchard_ShouldReturnNotFound()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Vườn 1", "Bến Tre");
        orchard.AssignOwner(ownerId);

        var otherOrchard = MemberOrchard.Create("Vườn 2", "Tiền Giang");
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
        var zoneInOtherOrchard = Zone.Create(otherOrchard.Id, "Khu A", zonePolygon);

        var rowLine = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.04)
        ]);
        var row = PlantingRow.Create(zoneInOtherOrchard.Id, "Hàng 1", rowLine);

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        orchardRepo.Orchards.Add(otherOrchard);

        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Seed(zoneInOtherOrchard, "ZN-01");

        var rowRepo = new FakePlantingRowRepository();
        rowRepo.Seed(row, "ROW-01");

        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(ownerId);
        var handler = CreateHandler(orchardRepo, zoneRepo, rowRepo, historyRepo, currentUser);

        var command = new DeletePlantingRowCommand(orchard.Id, zoneInOtherOrchard.Id, row.Id, ValidRowVersion);
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(ZoneErrors.NotFound(command.ZoneId).Code));
            Assert.That(rowRepo.PlantingRows, Has.Count.EqualTo(1));
            Assert.That(historyRepo.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handler_WhenRowExistsInDifferentZone_ShouldReturnNotFound()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Vườn 1", "Bến Tre");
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
        var zone1 = Zone.Create(orchard.Id, "Khu A", zonePolygon1);
        var zone2 = Zone.Create(orchard.Id, "Khu B", zonePolygon2);

        var rowLine = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.04)
        ]);
        var rowInOtherZone = PlantingRow.Create(zone2.Id, "Hàng 1", rowLine);

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);

        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Seed(zone1, "ZN-01");
        zoneRepo.Seed(zone2, "ZN-02");

        var rowRepo = new FakePlantingRowRepository();
        rowRepo.Seed(rowInOtherZone, "ROW-01");

        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(ownerId);
        var handler = CreateHandler(orchardRepo, zoneRepo, rowRepo, historyRepo, currentUser);

        var command = new DeletePlantingRowCommand(orchard.Id, zone1.Id, rowInOtherZone.Id, ValidRowVersion);
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(PlantingRowErrors.NotFound(command.RowId).Code));
            Assert.That(rowRepo.PlantingRows, Has.Count.EqualTo(1));
            Assert.That(historyRepo.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handler_WhenRowContainsPositions_ShouldReturnCannotDeleteWithPositions()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Vườn 1", "Bến Tre");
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
        var zone = Zone.Create(orchard.Id, "Khu A", zonePolygon);

        var rowLine = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.04)
        ]);
        var row = PlantingRow.Create(zone.Id, "Hàng 1", rowLine);
        var point = GeometryFactory.CreatePoint(new Coordinate(105.73, 10.03));
        row.AddPosition(PlantPosition.Create(row.Id, 1, point));

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);

        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Seed(zone, "ZN-01");

        var rowRepo = new FakePlantingRowRepository();
        rowRepo.Seed(row, "ROW-01");

        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(ownerId);
        var handler = CreateHandler(orchardRepo, zoneRepo, rowRepo, historyRepo, currentUser);

        var command = new DeletePlantingRowCommand(orchard.Id, zone.Id, row.Id, ValidRowVersion);
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(PlantingRowErrors.CannotDeleteWithPositions));
        });
    }

    [Test]
    public async Task Handler_WhenRowHasAssociatedHistory_ShouldSoftDeleteAndArchiveRow()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Vườn 1", "Bến Tre");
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
        var zone = Zone.Create(orchard.Id, "Khu A", zonePolygon);

        var rowLine = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.04)
        ]);
        var row = PlantingRow.Create(zone.Id, "Hàng 1", rowLine);

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);

        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Seed(zone, "ZN-01");

        var rowRepo = new FakePlantingRowRepository
        {
            HasHistoryResponse = true
        };
        rowRepo.Seed(row, "ROW-01");

        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(ownerId);
        var handler = CreateHandler(orchardRepo, zoneRepo, rowRepo, historyRepo, currentUser);

        var command = new DeletePlantingRowCommand(orchard.Id, zone.Id, row.Id, ValidRowVersion);
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(row.IsDeleted, Is.True);
            Assert.That(row.DeletedAt, Is.Not.Null);
            Assert.That(row.RowName, Is.EqualTo(PlantingRow.BuildArchivedRowName("Hàng 1", row.Id)));
#if !NAME_KEY_DROP
            Assert.That(rowRepo.LegacyCodes[row.Id], Is.EqualTo($"DEL_{row.Id:N}".ToUpperInvariant()));
#endif
            Assert.That(rowRepo.PlantingRows, Has.Count.EqualTo(1));
            Assert.That(historyRepo.Histories, Has.Count.EqualTo(1));
            Assert.That(historyRepo.Histories[0].Action, Is.EqualTo("Delete"));
        });
    }

    [Test]
    public async Task Handler_WhenRowHasSoftDeletedPositions_ShouldSoftDeleteRow()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Vườn 1", "Bến Tre");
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
        var zone = Zone.Create(orchard.Id, "Khu A", zonePolygon);

        var rowLine = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.04)
        ]);
        var row = PlantingRow.Create(zone.Id, "Hàng 2", rowLine);

        var softDeletedPos = PlantPosition.Create(row.Id, 1, GeometryFactory.CreatePoint(new Coordinate(105.73, 10.03)));
        softDeletedPos.SoftDelete(DateTimeOffset.UtcNow);

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);

        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Seed(zone, "ZN-01");

        var rowRepo = new FakePlantingRowRepository();
        rowRepo.Seed(row, "ROW-02");

        var posRepo = new FakePlantPositionRepository();
        posRepo.Positions.Add(softDeletedPos);

        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(ownerId);
        var handler = CreateHandler(orchardRepo, zoneRepo, rowRepo, historyRepo, currentUser, posRepo);

        var command = new DeletePlantingRowCommand(orchard.Id, zone.Id, row.Id, ValidRowVersion);
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(row.IsDeleted, Is.True);
            Assert.That(row.DeletedAt, Is.Not.Null);
            Assert.That(row.RowName, Does.Contain($"~del~{row.Id:N}"));
        });
    }

    [Test]
    public async Task Handler_WhenValid_ShouldRemoveRowAndRecordDeleteAudit()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Vườn 1", "Bến Tre");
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
        var zone = Zone.Create(orchard.Id, "Khu A", zonePolygon);

        var rowLine = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.04)
        ]);
        var row = PlantingRow.Create(zone.Id, "Hàng 1", rowLine);

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);

        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Seed(zone, "ZN-01");

        var rowRepo = new FakePlantingRowRepository();
        rowRepo.Seed(row, "ROW-01");

        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(ownerId);
        var handler = CreateHandler(orchardRepo, zoneRepo, rowRepo, historyRepo, currentUser);

        var command = new DeletePlantingRowCommand(orchard.Id, zone.Id, row.Id, ValidRowVersion);
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(rowRepo.PlantingRows, Is.Empty);
            Assert.That(rowRepo.OriginalRowVersions.ContainsKey(row.Id), Is.True);
            Assert.That(historyRepo.Histories, Has.Count.EqualTo(1));
            var audit = historyRepo.Histories[0];
            Assert.That(audit.Action, Is.EqualTo("Delete"));
            Assert.That(audit.EntityType, Is.EqualTo("PlantingRow"));
#if NAME_KEY_DROP
            Assert.That(audit.ChangedFields, Is.EqualTo("RowName,RowLineGeometry"));
#else
            Assert.That(audit.ChangedFields, Is.EqualTo("RowCode,RowName,RowLineGeometry"));
#endif
            Assert.That(audit.NewValues, Is.Null);
            Assert.That(audit.OldValues, Is.Not.Null);

            using var doc = JsonDocument.Parse(audit.OldValues!);
            var root = doc.RootElement;
#if NAME_KEY_DROP
            Assert.That(root.TryGetProperty("RowCode", out _), Is.False);
#else
            Assert.That(root.GetProperty("RowCode").GetString(), Is.EqualTo("ROW-01"));
#endif
            Assert.That(root.GetProperty("RowName").GetString(), Is.EqualTo("Hàng 1"));
            var geom = root.GetProperty("RowLineGeometry");
            var typeVal = geom.TryGetProperty("Type", out var tProp) ? tProp.GetString() : geom.GetProperty("type").GetString();
            Assert.That(typeVal, Is.EqualTo("LineString"));
        });
    }

    [Test]
    public async Task Handler_WhenRowVersionInvalidFormat_ShouldReturnRowVersionInvalidFormat()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Vườn 1", "Bến Tre");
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
        var zone = Zone.Create(orchard.Id, "Khu A", zonePolygon);

        var rowLine = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.04)
        ]);
        var row = PlantingRow.Create(zone.Id, "Hàng 1", rowLine);

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);

        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Seed(zone, "ZN-01");

        var rowRepo = new FakePlantingRowRepository();
        rowRepo.Seed(row, "ROW-01");

        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(ownerId);
        var handler = CreateHandler(orchardRepo, zoneRepo, rowRepo, historyRepo, currentUser);

        var command = new DeletePlantingRowCommand(orchard.Id, zone.Id, row.Id, "invalid-base64!!!");
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(PlantingRowValidationCodes.RowVersionInvalidFormat));
            Assert.That(rowRepo.PlantingRows, Has.Count.EqualTo(1));
            Assert.That(historyRepo.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handler_WhenLegacyRowWithoutPriorAudit_ShouldDeleteAndRecordPreDeleteSnapshot()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Vườn 1", "Bến Tre");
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
        var zone = Zone.Create(orchard.Id, "Khu A", zonePolygon);

        var rowLine = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.04)
        ]);
        var legacyRow = PlantingRow.Create(zone.Id, "Luống cổ", rowLine);

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);

        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Seed(zone, "ZN-01");

        var rowRepo = new FakePlantingRowRepository();
        rowRepo.Seed(legacyRow, "LEGACY-01");

        var historyRepo = new FakeChangeHistoryRepository();
        // Assert no prior audit records exist
        Assert.That(historyRepo.Histories, Is.Empty);

        var currentUser = new FakeCurrentUser(ownerId);
        var handler = CreateHandler(orchardRepo, zoneRepo, rowRepo, historyRepo, currentUser);

        var command = new DeletePlantingRowCommand(orchard.Id, zone.Id, legacyRow.Id, ValidRowVersion);
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(rowRepo.PlantingRows, Is.Empty);
            Assert.That(historyRepo.Histories, Has.Count.EqualTo(1));
            var audit = historyRepo.Histories[0];
            Assert.That(audit.Action, Is.EqualTo("Delete"));
#if NAME_KEY_DROP
            Assert.That(audit.ChangedFields, Is.EqualTo("RowName,RowLineGeometry"));
#else
            Assert.That(audit.ChangedFields, Is.EqualTo("RowCode,RowName,RowLineGeometry"));
#endif
            Assert.That(audit.NewValues, Is.Null);

            using var doc = JsonDocument.Parse(audit.OldValues!);
#if NAME_KEY_DROP
            Assert.That(doc.RootElement.TryGetProperty("RowCode", out _), Is.False);
#else
            Assert.That(doc.RootElement.GetProperty("RowCode").GetString(), Is.EqualTo("LEGACY-01"));
#endif
            Assert.That(doc.RootElement.GetProperty("RowName").GetString(), Is.EqualTo("Luống cổ"));
            var legacyGeom = doc.RootElement.GetProperty("RowLineGeometry");
            var legacyTypeVal = legacyGeom.TryGetProperty("Type", out var ltProp) ? ltProp.GetString() : legacyGeom.GetProperty("type").GetString();
            Assert.That(legacyTypeVal, Is.EqualTo("LineString"));
        });
    }

    [Test]
    public async Task Handler_WhenRowHasPriorCreateOrUpdateAudit_ShouldPreservePriorAuditAndAppendDeleteSnapshot()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Vườn 1", "Bến Tre");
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
        var zone = Zone.Create(orchard.Id, "Khu A", zonePolygon);

        var rowLine = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.04)
        ]);
        var row = PlantingRow.Create(zone.Id, "Hàng 2", rowLine);

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);

        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Seed(zone, "ZN-01");

        var rowRepo = new FakePlantingRowRepository();
        rowRepo.Seed(row, "ROW-02");

        var historyRepo = new FakeChangeHistoryRepository();
        // Add prior Create and Update audit records
        var createHistory = ChangeHistory.Create(
            "PlantingRow", row.Id, "Create", "RowCode,RowName,RowLineGeometry", null, "{\"RowCode\":\"ROW-02\"}", null, ownerId, ActorType.User, DateTimeOffset.UtcNow.AddDays(-2));
        var updateHistory = ChangeHistory.Create(
            "PlantingRow", row.Id, "Update", "RowName", "{\"RowName\":\"Cũ\"}", "{\"RowName\":\"Hàng 2\"}", null, ownerId, ActorType.User, DateTimeOffset.UtcNow.AddDays(-1));
        historyRepo.Histories.Add(createHistory);
        historyRepo.Histories.Add(updateHistory);

        var currentUser = new FakeCurrentUser(ownerId);
        var handler = CreateHandler(orchardRepo, zoneRepo, rowRepo, historyRepo, currentUser);

        var command = new DeletePlantingRowCommand(orchard.Id, zone.Id, row.Id, ValidRowVersion);
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(rowRepo.PlantingRows, Is.Empty);
            Assert.That(historyRepo.Histories, Has.Count.EqualTo(3));
            Assert.That(historyRepo.Histories[0].Action, Is.EqualTo("Create"));
            Assert.That(historyRepo.Histories[1].Action, Is.EqualTo("Update"));
            Assert.That(historyRepo.Histories[2].Action, Is.EqualTo("Delete"));
#if NAME_KEY_DROP
            Assert.That(historyRepo.Histories[2].ChangedFields, Is.EqualTo("RowName,RowLineGeometry"));
#else
            Assert.That(historyRepo.Histories[2].ChangedFields, Is.EqualTo("RowCode,RowName,RowLineGeometry"));
#endif
            Assert.That(historyRepo.Histories[2].OldValues, Is.Not.Null);

            using var doc = JsonDocument.Parse(historyRepo.Histories[2].OldValues!);
#if NAME_KEY_DROP
            Assert.That(doc.RootElement.TryGetProperty("RowCode", out _), Is.False);
#else
            Assert.That(doc.RootElement.GetProperty("RowCode").GetString(), Is.EqualTo("ROW-02"));
#endif
        });
    }
}
