using FluentValidation.TestHelper;
using HQSCare.Application.Features.Orchards.Commands.ConfigurePlantPositions;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NetTopologySuite.Geometries;
using NUnit.Framework;
using HQSCare.Application.Features.Orchards.Validation;

namespace HQSCare.Application.UnitTests.Features.Orchards;

[TestFixture]
public class ConfigurePlantPositionsCommandTests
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
        var validator = new ConfigurePlantPositionsCommandValidator();
        var token = new string('A', 43);
        var command = new ConfigurePlantPositionsCommand(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Generate", 10, token);
        var result = validator.TestValidate(command);
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void Validator_WhenTokenInvalidFormat_ShouldFail()
    {
        var validator = new ConfigurePlantPositionsCommandValidator();
        var command = new ConfigurePlantPositionsCommand(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Generate", 10, "short-token");
        var result = validator.TestValidate(command);
        result.ShouldHaveValidationErrorFor(x => x.LayoutSnapshotToken)
            .WithErrorCode(PlantPositionValidationCodes.LayoutSnapshotTokenInvalidFormat);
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
        var handler = new ConfigurePlantPositionsCommandHandler(
            orchardRepo, zoneRepo, rowRepo, posRepo, plantRepo, historyRepo, currentUser, TimeProvider.System);

        var token = new string('A', 43);
        var command = new ConfigurePlantPositionsCommand(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Generate", 10, token);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFound(command.OrchardId).Code));
    }

    [Test]
    public async Task Handler_WhenSnapshotTokenMismatch_ShouldReturnLayoutStale()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Vườn 1", "Bến Tre");
        orchard.AssignOwner(ownerId);
        typeof(MemberOrchard).GetProperty(nameof(MemberOrchard.RowVersion))!
            .SetValue(orchard, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });

        var zone = Zone.Create(orchard.Id, "Khu 1", CreateStandardZonePolygon());
        typeof(Zone).GetProperty(nameof(Zone.RowVersion))!
            .SetValue(zone, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });

        var row = PlantingRow.Create(zone.Id, "Hàng 1", CreateStandardRowLine());
        typeof(PlantingRow).GetProperty(nameof(PlantingRow.RowVersion))!
            .SetValue(row, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Zones.Add(zone);
        var rowRepo = new FakePlantingRowRepository();
        rowRepo.PlantingRows.Add(row);
        var posRepo = new FakePlantPositionRepository();
        var plantRepo = new FakePlantRepository();
        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(ownerId);
        var handler = new ConfigurePlantPositionsCommandHandler(
            orchardRepo, zoneRepo, rowRepo, posRepo, plantRepo, historyRepo, currentUser, TimeProvider.System);

        var staleToken = new string('Z', 43);
        var command = new ConfigurePlantPositionsCommand(orchard.Id, zone.Id, row.Id, "Generate", 5, staleToken);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(PlantPositionErrors.LayoutStale));
    }

    [Test]
    public async Task Handler_WhenGenerateInitial_ShouldCreatePositionsAndRecordAudit()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Vườn 1", "Bến Tre");
        orchard.AssignOwner(ownerId);
        typeof(MemberOrchard).GetProperty(nameof(MemberOrchard.RowVersion))!
            .SetValue(orchard, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });

        var zone = Zone.Create(orchard.Id, "Khu 1", CreateStandardZonePolygon());
        typeof(Zone).GetProperty(nameof(Zone.RowVersion))!
            .SetValue(zone, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });

        var row = PlantingRow.Create(zone.Id, "Hàng 1", CreateStandardRowLine());
        typeof(PlantingRow).GetProperty(nameof(PlantingRow.RowVersion))!
            .SetValue(row, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Zones.Add(zone);
        var rowRepo = new FakePlantingRowRepository();
        rowRepo.PlantingRows.Add(row);
        var posRepo = new FakePlantPositionRepository();
        var plantRepo = new FakePlantRepository();
        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(ownerId);
        var handler = new ConfigurePlantPositionsCommandHandler(
            orchardRepo, zoneRepo, rowRepo, posRepo, plantRepo, historyRepo, currentUser, TimeProvider.System);

        var layout = PlantPositionLayoutCalculator.Calculate("Generate", 3, row.RowLineGeometry, zone.ZonePolygon, Array.Empty<PlantPosition>()).Value;
        var token = PlantPositionSnapshotTokenGenerator.GenerateToken(
            orchard.Id, zone.Id, row.Id, "Generate", 3, row.RowLineGeometry, zone.RowVersion, row.RowVersion, [], layout.Positions, layout.SurplusPositionIds);

        var command = new ConfigurePlantPositionsCommand(orchard.Id, zone.Id, row.Id, "Generate", 3, token);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.Positions, Has.Count.EqualTo(3));
        Assert.That(posRepo.Positions, Has.Count.EqualTo(3));
        Assert.That(historyRepo.Histories, Has.Count.EqualTo(3));
        Assert.That(historyRepo.Histories.All(h => h.Action == "Create"), Is.True);
    }

    [Test]
    public async Task Handler_WhenGenerateExactMatch_ShouldReturnNoOpWithoutAudit()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Vườn 1", "Bến Tre");
        orchard.AssignOwner(ownerId);
        typeof(MemberOrchard).GetProperty(nameof(MemberOrchard.RowVersion))!
            .SetValue(orchard, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });

        var zone = Zone.Create(orchard.Id, "Khu 1", CreateStandardZonePolygon());
        typeof(Zone).GetProperty(nameof(Zone.RowVersion))!
            .SetValue(zone, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });

        var row = PlantingRow.Create(zone.Id, "Hàng 1", CreateStandardRowLine());
        typeof(PlantingRow).GetProperty(nameof(PlantingRow.RowVersion))!
            .SetValue(row, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });

        // Existing positions matching exact endpoints and midpoint of line (105.2, 10.2) to (105.8, 10.8)
        var p1 = PlantPosition.Create(row.Id, 1, Factory.CreatePoint(new Coordinate(105.2, 10.2)));
        var p2 = PlantPosition.Create(row.Id, 2, Factory.CreatePoint(new Coordinate(105.5, 10.5)));
        var p3 = PlantPosition.Create(row.Id, 3, Factory.CreatePoint(new Coordinate(105.8, 10.8)));

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Zones.Add(zone);
        var rowRepo = new FakePlantingRowRepository();
        rowRepo.PlantingRows.Add(row);
        var posRepo = new FakePlantPositionRepository();
        posRepo.Positions.AddRange([p1, p2, p3]);
        var plantRepo = new FakePlantRepository();
        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(ownerId);
        var handler = new ConfigurePlantPositionsCommandHandler(
            orchardRepo, zoneRepo, rowRepo, posRepo, plantRepo, historyRepo, currentUser, TimeProvider.System);

        var layout = PlantPositionLayoutCalculator.Calculate("Generate", 3, row.RowLineGeometry, zone.ZonePolygon, posRepo.Positions).Value;
        var token = PlantPositionSnapshotTokenGenerator.GenerateToken(
            orchard.Id, zone.Id, row.Id, "Generate", 3, row.RowLineGeometry, zone.RowVersion, row.RowVersion, posRepo.Positions, layout.Positions, layout.SurplusPositionIds);

        var command = new ConfigurePlantPositionsCommand(orchard.Id, zone.Id, row.Id, "Generate", 3, token);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.Positions.All(p => p.ActionTaken == "Unchanged"), Is.True);
        Assert.That(historyRepo.Histories, Is.Empty);
    }

    [Test]
    public async Task Handler_WhenAppendMode_ShouldAppendNewPositionsWithSequentialCodes()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Vườn 1", "Bến Tre");
        orchard.AssignOwner(ownerId);
        typeof(MemberOrchard).GetProperty(nameof(MemberOrchard.RowVersion))!
            .SetValue(orchard, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });

        var zone = Zone.Create(orchard.Id, "Khu 1", CreateStandardZonePolygon());
        typeof(Zone).GetProperty(nameof(Zone.RowVersion))!
            .SetValue(zone, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });

        var row = PlantingRow.Create(zone.Id, "Hàng 1", CreateStandardRowLine());
        typeof(PlantingRow).GetProperty(nameof(PlantingRow.RowVersion))!
            .SetValue(row, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });

        var p1 = PlantPosition.Create(row.Id, 1, Factory.CreatePoint(new Coordinate(105.2, 10.2)));

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Zones.Add(zone);
        var rowRepo = new FakePlantingRowRepository();
        rowRepo.PlantingRows.Add(row);
        var posRepo = new FakePlantPositionRepository();
        posRepo.Positions.Add(p1);
        var plantRepo = new FakePlantRepository();
        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(ownerId);
        var handler = new ConfigurePlantPositionsCommandHandler(
            orchardRepo, zoneRepo, rowRepo, posRepo, plantRepo, historyRepo, currentUser, TimeProvider.System);

        var layout = PlantPositionLayoutCalculator.Calculate("Append", 2, row.RowLineGeometry, zone.ZonePolygon, posRepo.Positions).Value;
        var token = PlantPositionSnapshotTokenGenerator.GenerateToken(
            orchard.Id, zone.Id, row.Id, "Append", 2, row.RowLineGeometry, zone.RowVersion, row.RowVersion, posRepo.Positions, layout.Positions, layout.SurplusPositionIds);

        var command = new ConfigurePlantPositionsCommand(orchard.Id, zone.Id, row.Id, "Append", 2, token);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(posRepo.Positions, Has.Count.EqualTo(3));
        Assert.That(posRepo.Positions[1].PositionCode, Is.EqualTo(2));
        Assert.That(posRepo.Positions[2].PositionCode, Is.EqualTo(3));
        Assert.That(historyRepo.Histories, Has.Count.EqualTo(2));
    }

    [Test]
    public async Task Handler_WhenGenerateCountLessThanExisting_ShouldHardDeleteCleanSurplusTailPositions()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Vườn 1", "Bến Tre");
        orchard.AssignOwner(ownerId);
        typeof(MemberOrchard).GetProperty(nameof(MemberOrchard.RowVersion))!
            .SetValue(orchard, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });

        var zone = Zone.Create(orchard.Id, "Khu 1", CreateStandardZonePolygon());
        typeof(Zone).GetProperty(nameof(Zone.RowVersion))!
            .SetValue(zone, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });

        var row = PlantingRow.Create(zone.Id, "Hàng 1", CreateStandardRowLine());
        typeof(PlantingRow).GetProperty(nameof(PlantingRow.RowVersion))!
            .SetValue(row, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });

        var p1 = PlantPosition.Create(row.Id, 1, Factory.CreatePoint(new Coordinate(105.2, 10.2)));
        var p2 = PlantPosition.Create(row.Id, 2, Factory.CreatePoint(new Coordinate(105.5, 10.5)));
        var p3 = PlantPosition.Create(row.Id, 3, Factory.CreatePoint(new Coordinate(105.8, 10.8)));

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Zones.Add(zone);
        var rowRepo = new FakePlantingRowRepository();
        rowRepo.PlantingRows.Add(row);
        var posRepo = new FakePlantPositionRepository();
        posRepo.Positions.AddRange([p1, p2, p3]);
        var plantRepo = new FakePlantRepository();
        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(ownerId);
        var handler = new ConfigurePlantPositionsCommandHandler(
            orchardRepo, zoneRepo, rowRepo, posRepo, plantRepo, historyRepo, currentUser, TimeProvider.System);

        var calc = PlantPositionLayoutCalculator.Calculate("Generate", 2, row.RowLineGeometry, zone.ZonePolygon, posRepo.Positions).Value;
        var token = PlantPositionSnapshotTokenGenerator.GenerateToken(
            orchard.Id, zone.Id, row.Id, "Generate", 2, row.RowLineGeometry, zone.RowVersion, row.RowVersion,
            posRepo.Positions, calc.Positions, calc.SurplusPositionIds);

        var command = new ConfigurePlantPositionsCommand(orchard.Id, zone.Id, row.Id, "Generate", 2, token);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.TotalPositions, Is.EqualTo(2));
            Assert.That(posRepo.Positions, Has.Count.EqualTo(2));
            Assert.That(posRepo.Positions.Any(p => p.Id == p3.Id), Is.False, "Clean surplus position must be hard-deleted.");
            Assert.That(p3.IsDeleted, Is.False);
            Assert.That(historyRepo.Histories.Any(h => h.EntityId == p3.Id && h.Action == "Delete"), Is.True);
        });
    }

    [Test]
    public async Task Handler_WhenGenerateCountLessThanExistingAndSurplusHasHistoricalPlant_ShouldSoftDeleteSurplusPosition()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Vườn 1", "Bến Tre");
        orchard.AssignOwner(ownerId);
        typeof(MemberOrchard).GetProperty(nameof(MemberOrchard.RowVersion))!
            .SetValue(orchard, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });

        var zone = Zone.Create(orchard.Id, "Khu 1", CreateStandardZonePolygon());
        typeof(Zone).GetProperty(nameof(Zone.RowVersion))!
            .SetValue(zone, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });

        var row = PlantingRow.Create(zone.Id, "Hàng 1", CreateStandardRowLine());
        typeof(PlantingRow).GetProperty(nameof(PlantingRow.RowVersion))!
            .SetValue(row, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });

        var p1 = PlantPosition.Create(row.Id, 1, Factory.CreatePoint(new Coordinate(105.2, 10.2)));
        var p2 = PlantPosition.Create(row.Id, 2, Factory.CreatePoint(new Coordinate(105.5, 10.5)));
        var p3 = PlantPosition.Create(row.Id, 3, Factory.CreatePoint(new Coordinate(105.8, 10.8)));

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Zones.Add(zone);
        var rowRepo = new FakePlantingRowRepository();
        rowRepo.PlantingRows.Add(row);
        var posRepo = new FakePlantPositionRepository();
        posRepo.Positions.AddRange([p1, p2, p3]);
        var plantRepo = new FakePlantRepository();
        plantRepo.PositionIdsWithPlants.Add(p3.Id);
        plantRepo.HasActivePlantsOnRowResponse = false;
        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(ownerId);
        var handler = new ConfigurePlantPositionsCommandHandler(
            orchardRepo, zoneRepo, rowRepo, posRepo, plantRepo, historyRepo, currentUser, TimeProvider.System);

        var calc = PlantPositionLayoutCalculator.Calculate("Generate", 2, row.RowLineGeometry, zone.ZonePolygon, posRepo.Positions).Value;
        var token = PlantPositionSnapshotTokenGenerator.GenerateToken(
            orchard.Id, zone.Id, row.Id, "Generate", 2, row.RowLineGeometry, zone.RowVersion, row.RowVersion,
            posRepo.Positions, calc.Positions, calc.SurplusPositionIds);

        var command = new ConfigurePlantPositionsCommand(orchard.Id, zone.Id, row.Id, "Generate", 2, token);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.TotalPositions, Is.EqualTo(2));
            Assert.That(p3.IsDeleted, Is.True, "Surplus position with historical plants must be soft-deleted.");
            Assert.That(p3.DeletedAt, Is.Not.Null);
            Assert.That(posRepo.Positions.Count(p => !p.IsDeleted), Is.EqualTo(2));
            Assert.That(historyRepo.Histories.Any(h => h.EntityId == p3.Id && h.Action == "Delete"), Is.True);
        });
    }

    [Test]
    public async Task Handler_WhenRowHasPlantsAndGenerateMode_ReturnsCannotRegenerateWithPlants()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Vườn 1", "Bến Tre");
        orchard.AssignOwner(ownerId);
        typeof(MemberOrchard).GetProperty(nameof(MemberOrchard.RowVersion))!
            .SetValue(orchard, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });

        var zone = Zone.Create(orchard.Id, "Khu 1", CreateStandardZonePolygon());
        typeof(Zone).GetProperty(nameof(Zone.RowVersion))!
            .SetValue(zone, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });

        var row = PlantingRow.Create(zone.Id, "Hàng 1", CreateStandardRowLine());
        typeof(PlantingRow).GetProperty(nameof(PlantingRow.RowVersion))!
            .SetValue(row, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });

        var p1 = PlantPosition.Create(row.Id, 1, Factory.CreatePoint(new Coordinate(105.2, 10.2)));

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Zones.Add(zone);
        var rowRepo = new FakePlantingRowRepository();
        rowRepo.PlantingRows.Add(row);
        var posRepo = new FakePlantPositionRepository();
        posRepo.Positions.Add(p1);
        var plantRepo = new FakePlantRepository
        {
            HasPlantsOnRowResponse = true
        };
        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(ownerId);
        var handler = new ConfigurePlantPositionsCommandHandler(
            orchardRepo, zoneRepo, rowRepo, posRepo, plantRepo, historyRepo, currentUser, TimeProvider.System);

        var command = new ConfigurePlantPositionsCommand(orchard.Id, zone.Id, row.Id, "Generate", 3, new string('A', 43));

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(PlantPositionErrors.CannotRegenerateWithPlants.Code));
    }

    [Test]
    public void Handler_WhenCancellationRequested_ThrowsOperationCanceledException()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Vườn 1", "Bến Tre");
        orchard.AssignOwner(ownerId);
        typeof(MemberOrchard).GetProperty(nameof(MemberOrchard.RowVersion))!
            .SetValue(orchard, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });

        var zone = Zone.Create(orchard.Id, "Khu 1", CreateStandardZonePolygon());
        var row = PlantingRow.Create(zone.Id, "Hàng 1", CreateStandardRowLine());

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Zones.Add(zone);
        var rowRepo = new FakePlantingRowRepository();
        rowRepo.PlantingRows.Add(row);
        var posRepo = new FakePlantPositionRepository();
        var plantRepo = new FakePlantRepository();
        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(ownerId);
        var handler = new ConfigurePlantPositionsCommandHandler(
            orchardRepo, zoneRepo, rowRepo, posRepo, plantRepo, historyRepo, currentUser, TimeProvider.System);

        var cts = new CancellationTokenSource();
        cts.Cancel();

        var command = new ConfigurePlantPositionsCommand(orchard.Id, zone.Id, row.Id, "Generate", 3, new string('A', 43));

        Assert.ThrowsAsync<OperationCanceledException>(async () =>
            await handler.Handle(command, cts.Token));
    }

    private sealed class CancellingTimeProvider(CancellationTokenSource cts) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow()
        {
            cts.Cancel();
            return DateTimeOffset.UtcNow;
        }
    }

    [Test]
    public void Handler_WhenCancellationTriggeredDuringWorkLoop_ThrowsOperationCanceledExceptionAndDoesNotPersist()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Vườn 1", "Bến Tre");
        orchard.AssignOwner(ownerId);
        typeof(MemberOrchard).GetProperty(nameof(MemberOrchard.RowVersion))!
            .SetValue(orchard, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });

        var zone = Zone.Create(orchard.Id, "Khu 1", CreateStandardZonePolygon());
        typeof(Zone).GetProperty(nameof(Zone.RowVersion))!
            .SetValue(zone, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });

        var row = PlantingRow.Create(zone.Id, "Hàng 1", CreateStandardRowLine());
        typeof(PlantingRow).GetProperty(nameof(PlantingRow.RowVersion))!
            .SetValue(row, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Zones.Add(zone);
        var rowRepo = new FakePlantingRowRepository();
        rowRepo.PlantingRows.Add(row);
        var posRepo = new FakePlantPositionRepository();
        var plantRepo = new FakePlantRepository();
        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(ownerId);

        var cts = new CancellationTokenSource();
        var cancellingTimeProvider = new CancellingTimeProvider(cts);

        var handler = new ConfigurePlantPositionsCommandHandler(
            orchardRepo, zoneRepo, rowRepo, posRepo, plantRepo, historyRepo, currentUser, cancellingTimeProvider);

        var layout = PlantPositionLayoutCalculator.Calculate("Generate", 3, row.RowLineGeometry, zone.ZonePolygon, posRepo.Positions).Value;
        var token = PlantPositionSnapshotTokenGenerator.GenerateToken(
            orchard.Id, zone.Id, row.Id, "Generate", 3, row.RowLineGeometry, zone.RowVersion, row.RowVersion, posRepo.Positions, layout.Positions, layout.SurplusPositionIds);

        var command = new ConfigurePlantPositionsCommand(orchard.Id, zone.Id, row.Id, "Generate", 3, token);

        Assert.ThrowsAsync<OperationCanceledException>(async () =>
            await handler.Handle(command, cts.Token));

        Assert.Multiple(() =>
        {
            Assert.That(posRepo.Positions, Is.Empty, "No positions should be added to repository when cancelled in-flight.");
            Assert.That(historyRepo.Histories, Is.Empty, "No change histories should be added when cancelled in-flight.");
        });
    }

    [Test]
    public async Task Handler_WhenGenerateIncreaseCount_ShouldUpdateExistingAndCreateNew()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Vườn 1", "Bến Tre");
        orchard.AssignOwner(ownerId);
        typeof(MemberOrchard).GetProperty(nameof(MemberOrchard.RowVersion))!
            .SetValue(orchard, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });

        var zone = Zone.Create(orchard.Id, "Khu 1", CreateStandardZonePolygon());
        typeof(Zone).GetProperty(nameof(Zone.RowVersion))!
            .SetValue(zone, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });

        var row = PlantingRow.Create(zone.Id, "Hàng 1", CreateStandardRowLine());
        typeof(PlantingRow).GetProperty(nameof(PlantingRow.RowVersion))!
            .SetValue(row, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });

        // Existing positions: 2 positions at coordinates differing from new layout
        var p1 = PlantPosition.Create(row.Id, 1, Factory.CreatePoint(new Coordinate(105.1, 10.1)));
        var p2 = PlantPosition.Create(row.Id, 2, Factory.CreatePoint(new Coordinate(105.9, 10.9)));

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Zones.Add(zone);
        var rowRepo = new FakePlantingRowRepository();
        rowRepo.PlantingRows.Add(row);
        var posRepo = new FakePlantPositionRepository();
        posRepo.Positions.AddRange([p1, p2]);
        var plantRepo = new FakePlantRepository();
        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(ownerId);
        var handler = new ConfigurePlantPositionsCommandHandler(
            orchardRepo, zoneRepo, rowRepo, posRepo, plantRepo, historyRepo, currentUser, TimeProvider.System);

        var layout = PlantPositionLayoutCalculator.Calculate("Generate", 4, row.RowLineGeometry, zone.ZonePolygon, posRepo.Positions).Value;
        var token = PlantPositionSnapshotTokenGenerator.GenerateToken(
            orchard.Id, zone.Id, row.Id, "Generate", 4, row.RowLineGeometry, zone.RowVersion, row.RowVersion, posRepo.Positions, layout.Positions, layout.SurplusPositionIds);

        var command = new ConfigurePlantPositionsCommand(orchard.Id, zone.Id, row.Id, "Generate", 4, token);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.Positions, Has.Count.EqualTo(4));
        Assert.That(posRepo.Positions, Has.Count.EqualTo(4));
        Assert.That(result.Value.Positions[0].ActionTaken, Is.EqualTo("Updated"));
        Assert.That(result.Value.Positions[1].ActionTaken, Is.EqualTo("Updated"));
        Assert.That(result.Value.Positions[2].ActionTaken, Is.EqualTo("Created"));
        Assert.That(result.Value.Positions[3].ActionTaken, Is.EqualTo("Created"));
        Assert.That(historyRepo.Histories, Has.Count.EqualTo(4));
        Assert.That(historyRepo.Histories.Count(h => h.Action == "Update"), Is.EqualTo(2));
        Assert.That(historyRepo.Histories.Count(h => h.Action == "Create"), Is.EqualTo(2));
    }

    [Test]
    public async Task Handler_WhenOrchardInactive_ShouldReturnOrchardInactive()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Vườn 1", "Bến Tre");
        orchard.AssignOwner(ownerId);
        typeof(MemberOrchard).GetProperty(nameof(MemberOrchard.Status))!
            .SetValue(orchard, OrchardStatus.Inactive);

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var zoneRepo = new FakeZoneRepository();
        var rowRepo = new FakePlantingRowRepository();
        var posRepo = new FakePlantPositionRepository();
        var plantRepo = new FakePlantRepository();
        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(ownerId);
        var handler = new ConfigurePlantPositionsCommandHandler(
            orchardRepo, zoneRepo, rowRepo, posRepo, plantRepo, historyRepo, currentUser, TimeProvider.System);

        var command = new ConfigurePlantPositionsCommand(orchard.Id, Guid.NewGuid(), Guid.NewGuid(), "Generate", 4, new string('A', 43));
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.OrchardInactive.Code));
    }

    [Test]
    public async Task Handler_WhenZoneVerticesExceedBudget_ShouldReturnResourceBudgetExceeded()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Vườn 1", "Bến Tre");
        orchard.AssignOwner(ownerId);

        var zone = Zone.Create(orchard.Id, "Khu 1", CreateStandardZonePolygon());

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var zoneRepo = new FakeZoneRepository { CustomVertexCount = 501 };
        zoneRepo.Zones.Add(zone);
        var rowRepo = new FakePlantingRowRepository();
        var posRepo = new FakePlantPositionRepository();
        var plantRepo = new FakePlantRepository();
        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(ownerId);
        var handler = new ConfigurePlantPositionsCommandHandler(
            orchardRepo, zoneRepo, rowRepo, posRepo, plantRepo, historyRepo, currentUser, TimeProvider.System);

        var command = new ConfigurePlantPositionsCommand(orchard.Id, zone.Id, Guid.NewGuid(), "Generate", 4, new string('A', 43));
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(PlantPositionErrors.ResourceBudgetExceeded.Code));
    }

    [Test]
    public async Task Handler_WhenRowVerticesExceedBudget_ShouldReturnResourceBudgetExceeded()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Vườn 1", "Bến Tre");
        orchard.AssignOwner(ownerId);

        var zone = Zone.Create(orchard.Id, "Khu 1", CreateStandardZonePolygon());
        var row = PlantingRow.Create(zone.Id, "Hàng 1", CreateStandardRowLine());

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Zones.Add(zone);
        var rowRepo = new FakePlantingRowRepository { CustomVertexCount = 201 };
        rowRepo.PlantingRows.Add(row);
        var posRepo = new FakePlantPositionRepository();
        var plantRepo = new FakePlantRepository();
        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(ownerId);
        var handler = new ConfigurePlantPositionsCommandHandler(
            orchardRepo, zoneRepo, rowRepo, posRepo, plantRepo, historyRepo, currentUser, TimeProvider.System);

        var command = new ConfigurePlantPositionsCommand(orchard.Id, zone.Id, row.Id, "Generate", 4, new string('A', 43));
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(PlantPositionErrors.ResourceBudgetExceeded.Code));
    }

    [Test]
    public async Task Handler_WhenZoneRowVersionMismatch_ShouldReturnLayoutStale()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Vườn 1", "Bến Tre");
        orchard.AssignOwner(ownerId);

        var zone = Zone.Create(orchard.Id, "Khu 1", CreateStandardZonePolygon());
        typeof(Zone).GetProperty(nameof(Zone.RowVersion))!
            .SetValue(zone, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });

        var row = PlantingRow.Create(zone.Id, "Hàng 1", CreateStandardRowLine());
        typeof(PlantingRow).GetProperty(nameof(PlantingRow.RowVersion))!
            .SetValue(row, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Zones.Add(zone);
        var rowRepo = new FakePlantingRowRepository();
        rowRepo.PlantingRows.Add(row);
        var posRepo = new FakePlantPositionRepository();
        var plantRepo = new FakePlantRepository();
        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(ownerId);
        var handler = new ConfigurePlantPositionsCommandHandler(
            orchardRepo, zoneRepo, rowRepo, posRepo, plantRepo, historyRepo, currentUser, TimeProvider.System);

        var layout = PlantPositionLayoutCalculator.Calculate("Generate", 3, row.RowLineGeometry, zone.ZonePolygon, Array.Empty<PlantPosition>()).Value;
        // Generate token with different zone rowversion { 9, 9, 9, 9, 9, 9, 9, 9 }
        var token = PlantPositionSnapshotTokenGenerator.GenerateToken(
            orchard.Id, zone.Id, row.Id, "Generate", 3, row.RowLineGeometry, [9, 9, 9, 9, 9, 9, 9, 9], row.RowVersion, [], layout.Positions, layout.SurplusPositionIds);

        var command = new ConfigurePlantPositionsCommand(orchard.Id, zone.Id, row.Id, "Generate", 3, token);
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(PlantPositionErrors.LayoutStale.Code));
    }

    [Test]
    public async Task Handler_WhenRowRowVersionMismatch_ShouldReturnLayoutStale()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Vườn 1", "Bến Tre");
        orchard.AssignOwner(ownerId);

        var zone = Zone.Create(orchard.Id, "Khu 1", CreateStandardZonePolygon());
        typeof(Zone).GetProperty(nameof(Zone.RowVersion))!
            .SetValue(zone, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });

        var row = PlantingRow.Create(zone.Id, "Hàng 1", CreateStandardRowLine());
        typeof(PlantingRow).GetProperty(nameof(PlantingRow.RowVersion))!
            .SetValue(row, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Zones.Add(zone);
        var rowRepo = new FakePlantingRowRepository();
        rowRepo.PlantingRows.Add(row);
        var posRepo = new FakePlantPositionRepository();
        var plantRepo = new FakePlantRepository();
        var historyRepo = new FakeChangeHistoryRepository();
        var currentUser = new FakeCurrentUser(ownerId);
        var handler = new ConfigurePlantPositionsCommandHandler(
            orchardRepo, zoneRepo, rowRepo, posRepo, plantRepo, historyRepo, currentUser, TimeProvider.System);

        var layout = PlantPositionLayoutCalculator.Calculate("Generate", 3, row.RowLineGeometry, zone.ZonePolygon, Array.Empty<PlantPosition>()).Value;
        // Generate token with different row rowversion { 8, 8, 8, 8, 8, 8, 8, 8 }
        var token = PlantPositionSnapshotTokenGenerator.GenerateToken(
            orchard.Id, zone.Id, row.Id, "Generate", 3, row.RowLineGeometry, zone.RowVersion, [8, 8, 8, 8, 8, 8, 8, 8], [], layout.Positions, layout.SurplusPositionIds);

        var command = new ConfigurePlantPositionsCommand(orchard.Id, zone.Id, row.Id, "Generate", 3, token);
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(PlantPositionErrors.LayoutStale.Code));
    }
}
