using HQSCare.Application.Features.Plants.Commands.RegisterPlants;
using HQSCare.Application.Features.Plants.Contracts;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using Microsoft.Extensions.Time.Testing;
using NetTopologySuite.Geometries;
using NUnit.Framework;
using HQSCare.Application.Features.Plants.Common;

namespace HQSCare.Application.UnitTests.Features.Plants;

[TestFixture]
public sealed class RegisterPlantsCommandHandlerTests
{
    private static readonly DateTimeOffset _fixedNow = new(2026, 11, 6, 10, 0, 0, TimeSpan.FromHours(7));
    private static readonly DateOnly _plantingDate = new(2026, 11, 1);

    private FakeMemberOrchardRepository _memberOrchardRepository = null!;
    private FakeZoneRepository _zoneRepository = null!;
    private FakePlantingRowRepository _plantingRowRepository = null!;
    private FakePlantRepository _plantRepository = null!;
    private FakePlantQueries _plantQueries = null!;
    private FakeChangeHistoryRepository _changeHistoryRepository = null!;
    private FakeTimeProvider _timeProvider = null!;

    private Guid _ownerId;
    private Guid _orchardId;
    private Guid _zoneId;
    private Guid _rowId;
    private Guid _varietyId;

    [SetUp]
    public void SetUp()
    {
        _ownerId = Guid.NewGuid();
        _orchardId = Guid.NewGuid();
        _zoneId = Guid.NewGuid();
        _rowId = Guid.NewGuid();
        _varietyId = Guid.NewGuid();

        _memberOrchardRepository = new FakeMemberOrchardRepository();
        _zoneRepository = new FakeZoneRepository();
        _plantingRowRepository = new FakePlantingRowRepository();
        _plantRepository = new FakePlantRepository();
        _plantQueries = new FakePlantQueries();
        _changeHistoryRepository = new FakeChangeHistoryRepository();
        _timeProvider = new FakeTimeProvider(_fixedNow);

        // Seed valid active orchard owned by _ownerId
        var orchard = MemberOrchard.Create("Orchard 1", "Address 1", ownerId: _ownerId);
        typeof(BaseEntity).GetProperty(nameof(BaseEntity.Id))!.SetValue(orchard, _orchardId);
        _memberOrchardRepository.Orchards.Add(orchard);

        // Seed valid zone
        _zoneRepository.CustomVertexCount = 4;

        // Seed valid variety
        _plantQueries.VarietyStatuses[_varietyId] = MasterDataStatus.Active;
    }

    private RegisterPlantsCommandHandler CreateHandler(Guid? currentUserId = null)
    {
        return new RegisterPlantsCommandHandler(
            _memberOrchardRepository,
            _zoneRepository,
            _plantingRowRepository,
            _plantRepository,
            _plantQueries,
            _changeHistoryRepository,
            new FakeCurrentUser(currentUserId ?? _ownerId),
            _timeProvider);
    }

    [Test]
    public async Task Handle_WhenOrchardNotFound_ReturnsOrchardNotFound()
    {
        var handler = CreateHandler();
        var command = CreateSelectedCommand() with { OrchardId = Guid.NewGuid() };

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFoundCode));
        });
    }

    [Test]
    public async Task Handle_WhenOrchardOwnedByDifferentUser_ReturnsOrchardNotFound()
    {
        var foreignOwnerId = Guid.NewGuid();
        var handler = CreateHandler(currentUserId: foreignOwnerId);
        var command = CreateSelectedCommand();

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFoundCode));
        });
    }

    [Test]
    public async Task Handle_WhenOrchardInactive_ReturnsOrchardInactive()
    {
        var orchard = _memberOrchardRepository.Orchards.First();
        orchard.Deactivate("Deactivated for test");

        var handler = CreateHandler();
        var command = CreateSelectedCommand();

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.OrchardInactive.Code));
        });
    }

    [Test]
    public async Task Handle_SelectedMode_WhenPositionNotInOrchard_ReturnsPlantPositionNotFound()
    {
        var missingPosId = Guid.NewGuid();
        var handler = CreateHandler();
        var command = CreateSelectedCommand() with { PositionIds = [missingPosId] };

        // PositionsInOrchard is empty
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(PlantPositionErrors.NotFoundCode));
            Assert.That(result.Error.Description, Does.Contain(missingPosId.ToString()));
        });
    }

    [Test]
    public async Task Handle_AllEmptyMode_WhenZoneOrRowHierarchyMismatch_ReturnsPlantingRowNotFound()
    {
        _zoneRepository.CustomVertexCount = null; // Zone not found in orchard
        var handler = CreateHandler();
        var command = CreateAllEmptyCommand();

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(PlantingRowErrors.NotFoundCode));
        });
    }

    [Test]
    public async Task Handle_WhenVarietyNotFound_ReturnsVarietyNotFound()
    {
        var posId = Guid.NewGuid();
        _plantQueries.PositionsInOrchard.Add(new PlantPositionSummaryResponse(posId, _rowId, "POS-01"));
        _plantQueries.VarietyStatuses.Clear(); // Not found

        var handler = CreateHandler();
        var command = CreateSelectedCommand() with { PositionIds = [posId] };

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(VarietyErrors.NotFoundCode));
        });
    }

    [Test]
    public async Task Handle_WhenVarietyInactive_ReturnsVarietyInactive()
    {
        var posId = Guid.NewGuid();
        _plantQueries.PositionsInOrchard.Add(new PlantPositionSummaryResponse(posId, _rowId, "POS-01"));
        _plantQueries.VarietyStatuses[_varietyId] = MasterDataStatus.Inactive;

        var handler = CreateHandler();
        var command = CreateSelectedCommand() with { PositionIds = [posId] };

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(VarietyErrors.Inactive.Code));
        });
    }

    [Test]
    public async Task Handle_SelectedMode_WhenPositionRequiresReplacement_Returns409()
    {
        var posId = Guid.NewGuid();
        _plantQueries.PositionsInOrchard.Add(new PlantPositionSummaryResponse(posId, _rowId, "POS-01"));
        _plantQueries.PositionClassifications.Add(new PositionPlantClassificationResponse(
            posId, "POS-01", IsOccupied: false, ActivePlantId: null, ActivePlantRowVersion: null, HasAnyHistory: true));

        var handler = CreateHandler();
        var command = CreateSelectedCommand() with { PositionIds = [posId] };

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.InstanceOf<PositionRequiresReplacementError>());
            var error = (PositionRequiresReplacementError)result.Error;
            Assert.That(error.Code, Is.EqualTo(PlantErrors.PositionRequiresReplacementCode));
            Assert.That(error.RequiresReplacementPositionIds, Contains.Item(posId));
        });
    }

    [Test]
    public async Task Handle_SelectedMode_WhenAllPositionsOccupied_Returns409AllPositionsOccupied()
    {
        var posId = Guid.NewGuid();
        _plantQueries.PositionsInOrchard.Add(new PlantPositionSummaryResponse(posId, _rowId, "POS-01"));
        _plantQueries.PositionClassifications.Add(new PositionPlantClassificationResponse(
            posId, "POS-01", IsOccupied: true, ActivePlantId: Guid.NewGuid(), ActivePlantRowVersion: [1], HasAnyHistory: true));

        var handler = CreateHandler();
        var command = CreateSelectedCommand() with { PositionIds = [posId] };

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.InstanceOf<AllPositionsOccupiedError>());
            var error = (AllPositionsOccupiedError)result.Error;
            Assert.That(error.Code, Is.EqualTo(PlantErrors.AllPositionsOccupiedCode));
            Assert.That(error.OccupiedCount, Is.EqualTo(1));
            Assert.That(error.OccupiedPositionIds, Contains.Item(posId));
        });
    }

    [Test]
    public async Task Handle_SelectedMode_WhenMixedOccupiedAndNotConfirmed_Returns409ConfirmationRequiredWithToken()
    {
        var occupiedPos = Guid.NewGuid();
        var emptyPos = Guid.NewGuid();
        _plantQueries.PositionsInOrchard.Add(new PlantPositionSummaryResponse(occupiedPos, _rowId, "POS-01"));
        _plantQueries.PositionsInOrchard.Add(new PlantPositionSummaryResponse(emptyPos, _rowId, "POS-02"));

        _plantQueries.PositionClassifications.Add(new PositionPlantClassificationResponse(
            occupiedPos, "POS-01", IsOccupied: true, ActivePlantId: Guid.NewGuid(), ActivePlantRowVersion: [1], HasAnyHistory: true));
        _plantQueries.PositionClassifications.Add(new PositionPlantClassificationResponse(
            emptyPos, "POS-02", IsOccupied: false, ActivePlantId: null, ActivePlantRowVersion: null, HasAnyHistory: false));

        var handler = CreateHandler();
        var command = CreateSelectedCommand() with
        {
            PositionIds = [occupiedPos, emptyPos],
            ConfirmRemaining = false
        };

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.InstanceOf<OccupiedPositionsConfirmationRequiredError>());
            var error = (OccupiedPositionsConfirmationRequiredError)result.Error;
            Assert.That(error.Code, Is.EqualTo(PlantErrors.OccupiedPositionsConfirmationRequiredCode));
            Assert.That(error.OccupiedCount, Is.EqualTo(1));
            Assert.That(error.RemainingEmptyCount, Is.EqualTo(1));
            Assert.That(error.OccupiedPositionIds, Contains.Item(occupiedPos));
            Assert.That(PlantRegistrationSnapshotHelper.IsValidTokenFormat(error.ConfirmationSnapshotToken), Is.True);
        });
    }

    [Test]
    public async Task Handle_SelectedMode_WhenConfirmingWithStaleToken_Returns409StaleSnapshot()
    {
        var occupiedPos = Guid.NewGuid();
        var emptyPos = Guid.NewGuid();
        _plantQueries.PositionsInOrchard.Add(new PlantPositionSummaryResponse(occupiedPos, _rowId, "POS-01"));
        _plantQueries.PositionsInOrchard.Add(new PlantPositionSummaryResponse(emptyPos, _rowId, "POS-02"));

        _plantQueries.PositionClassifications.Add(new PositionPlantClassificationResponse(
            occupiedPos, "POS-01", IsOccupied: true, ActivePlantId: Guid.NewGuid(), ActivePlantRowVersion: [1], HasAnyHistory: true));
        _plantQueries.PositionClassifications.Add(new PositionPlantClassificationResponse(
            emptyPos, "POS-02", IsOccupied: false, ActivePlantId: null, ActivePlantRowVersion: null, HasAnyHistory: false));

        var handler = CreateHandler();
        var command = CreateSelectedCommand() with
        {
            PositionIds = [occupiedPos, emptyPos],
            ConfirmRemaining = true,
            ConfirmationSnapshotToken = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" // Dummy stale token
        };

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.InstanceOf<StaleConfirmationSnapshotError>());
            var error = (StaleConfirmationSnapshotError)result.Error;
            Assert.That(error.Code, Is.EqualTo(PlantErrors.StaleConfirmationSnapshotCode));
            Assert.That(error.StaleSnapshotReason, Is.EqualTo("SnapshotMismatch"));
            Assert.That(_plantRepository.Plants, Is.Empty);
            Assert.That(_changeHistoryRepository.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_SelectedMode_WhenActivePlantIdChanged_Returns409StaleSnapshot_AndPersistsNoWrites()
    {
        var occupiedPos = Guid.NewGuid();
        var emptyPos = Guid.NewGuid();
        _plantQueries.PositionsInOrchard.Add(new PlantPositionSummaryResponse(occupiedPos, _rowId, "POS-01"));
        _plantQueries.PositionsInOrchard.Add(new PlantPositionSummaryResponse(emptyPos, _rowId, "POS-02"));

        var originalPlantId = Guid.NewGuid();
        var originalClassifications = new List<PositionPlantClassificationResponse>
        {
            new(occupiedPos, "POS-01", IsOccupied: true, ActivePlantId: originalPlantId, ActivePlantRowVersion: [1], HasAnyHistory: true),
            new(emptyPos, "POS-02", IsOccupied: false, ActivePlantId: null, ActivePlantRowVersion: null, HasAnyHistory: false)
        };

        var originalToken = PlantRegistrationSnapshotHelper.ComputeToken(
            _orchardId,
            RegisterPlantsRegistrationMode.SelectedPositions,
            null,
            null,
            _varietyId,
            _plantingDate,
            PlantLifecycleStatus.Active,
            _plantingDate,
            null,
            null,
            originalClassifications);

        // Concurrent modification: active plant was replaced with new ID
        var newPlantId = Guid.NewGuid();
        _plantQueries.PositionClassifications.Add(
            new PositionPlantClassificationResponse(occupiedPos, "POS-01", IsOccupied: true, ActivePlantId: newPlantId, ActivePlantRowVersion: [1], HasAnyHistory: true));
        _plantQueries.PositionClassifications.Add(
            new PositionPlantClassificationResponse(emptyPos, "POS-02", IsOccupied: false, ActivePlantId: null, ActivePlantRowVersion: null, HasAnyHistory: false));

        var handler = CreateHandler();
        var command = CreateSelectedCommand() with
        {
            PositionIds = [occupiedPos, emptyPos],
            ConfirmRemaining = true,
            ConfirmationSnapshotToken = originalToken
        };

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.InstanceOf<StaleConfirmationSnapshotError>());
            Assert.That(_plantRepository.Plants, Is.Empty);
            Assert.That(_changeHistoryRepository.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_SelectedMode_WhenActivePlantRowVersionChanged_Returns409StaleSnapshot_AndPersistsNoWrites()
    {
        var occupiedPos = Guid.NewGuid();
        var emptyPos = Guid.NewGuid();
        _plantQueries.PositionsInOrchard.Add(new PlantPositionSummaryResponse(occupiedPos, _rowId, "POS-01"));
        _plantQueries.PositionsInOrchard.Add(new PlantPositionSummaryResponse(emptyPos, _rowId, "POS-02"));

        var activePlantId = Guid.NewGuid();
        var originalClassifications = new List<PositionPlantClassificationResponse>
        {
            new(occupiedPos, "POS-01", IsOccupied: true, ActivePlantId: activePlantId, ActivePlantRowVersion: [1, 0, 0], HasAnyHistory: true),
            new(emptyPos, "POS-02", IsOccupied: false, ActivePlantId: null, ActivePlantRowVersion: null, HasAnyHistory: false)
        };

        var originalToken = PlantRegistrationSnapshotHelper.ComputeToken(
            _orchardId,
            RegisterPlantsRegistrationMode.SelectedPositions,
            null,
            null,
            _varietyId,
            _plantingDate,
            PlantLifecycleStatus.Active,
            _plantingDate,
            null,
            null,
            originalClassifications);

        // Concurrent modification: plant rowversion changed
        _plantQueries.PositionClassifications.Add(
            new PositionPlantClassificationResponse(occupiedPos, "POS-01", IsOccupied: true, ActivePlantId: activePlantId, ActivePlantRowVersion: [2, 0, 0], HasAnyHistory: true));
        _plantQueries.PositionClassifications.Add(
            new PositionPlantClassificationResponse(emptyPos, "POS-02", IsOccupied: false, ActivePlantId: null, ActivePlantRowVersion: null, HasAnyHistory: false));

        var handler = CreateHandler();
        var command = CreateSelectedCommand() with
        {
            PositionIds = [occupiedPos, emptyPos],
            ConfirmRemaining = true,
            ConfirmationSnapshotToken = originalToken
        };

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.InstanceOf<StaleConfirmationSnapshotError>());
            Assert.That(_plantRepository.Plants, Is.Empty);
            Assert.That(_changeHistoryRepository.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_SelectedMode_WhenRequestPayloadChangedSinceToken_Returns409StaleSnapshot_AndPersistsNoWrites()
    {
        var occupiedPos = Guid.NewGuid();
        var emptyPos = Guid.NewGuid();
        _plantQueries.PositionsInOrchard.Add(new PlantPositionSummaryResponse(occupiedPos, _rowId, "POS-01"));
        _plantQueries.PositionsInOrchard.Add(new PlantPositionSummaryResponse(emptyPos, _rowId, "POS-02"));

        var classifications = new List<PositionPlantClassificationResponse>
        {
            new(occupiedPos, "POS-01", IsOccupied: true, ActivePlantId: Guid.NewGuid(), ActivePlantRowVersion: [1], HasAnyHistory: true),
            new(emptyPos, "POS-02", IsOccupied: false, ActivePlantId: null, ActivePlantRowVersion: null, HasAnyHistory: false)
        };
        _plantQueries.PositionClassifications.AddRange(classifications);

        var token = PlantRegistrationSnapshotHelper.ComputeToken(
            _orchardId,
            RegisterPlantsRegistrationMode.SelectedPositions,
            null,
            null,
            _varietyId,
            _plantingDate,
            PlantLifecycleStatus.Active,
            _plantingDate,
            null,
            "Original Note",
            classifications);

        var handler = CreateHandler();
        var command = CreateSelectedCommand() with
        {
            PositionIds = [occupiedPos, emptyPos],
            Notes = "Tampered Note",
            ConfirmRemaining = true,
            ConfirmationSnapshotToken = token
        };

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.InstanceOf<StaleConfirmationSnapshotError>());
            Assert.That(_plantRepository.Plants, Is.Empty);
            Assert.That(_changeHistoryRepository.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_SelectedMode_WhenOccupiedPositionBecameFree_Returns409StaleSnapshot_AndPersistsNoWrites()
    {
        var pos1 = Guid.NewGuid();
        var pos2 = Guid.NewGuid();
        _plantQueries.PositionsInOrchard.Add(new PlantPositionSummaryResponse(pos1, _rowId, "POS-01"));
        _plantQueries.PositionsInOrchard.Add(new PlantPositionSummaryResponse(pos2, _rowId, "POS-02"));

        var initialClassifications = new List<PositionPlantClassificationResponse>
        {
            new(pos1, "POS-01", IsOccupied: true, ActivePlantId: Guid.NewGuid(), ActivePlantRowVersion: [1], HasAnyHistory: false),
            new(pos2, "POS-02", IsOccupied: false, ActivePlantId: null, ActivePlantRowVersion: null, HasAnyHistory: false)
        };

        var token = PlantRegistrationSnapshotHelper.ComputeToken(
            _orchardId,
            RegisterPlantsRegistrationMode.SelectedPositions,
            null,
            null,
            _varietyId,
            _plantingDate,
            PlantLifecycleStatus.Active,
            _plantingDate,
            null,
            null,
            initialClassifications);

        // Live state: pos1 is no longer occupied
        _plantQueries.PositionClassifications.Add(
            new PositionPlantClassificationResponse(pos1, "POS-01", IsOccupied: false, ActivePlantId: null, ActivePlantRowVersion: null, HasAnyHistory: false));
        _plantQueries.PositionClassifications.Add(
            new PositionPlantClassificationResponse(pos2, "POS-02", IsOccupied: false, ActivePlantId: null, ActivePlantRowVersion: null, HasAnyHistory: false));

        var handler = CreateHandler();
        var command = CreateSelectedCommand() with
        {
            PositionIds = [pos1, pos2],
            ConfirmRemaining = true,
            ConfirmationSnapshotToken = token
        };

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.InstanceOf<StaleConfirmationSnapshotError>());
            Assert.That(_plantRepository.Plants, Is.Empty);
            Assert.That(_changeHistoryRepository.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_SelectedMode_WhenConfirmingWithMatchingToken_RegistersRemainingPositions()
    {
        var occupiedPos = Guid.NewGuid();
        var emptyPos = Guid.NewGuid();
        _plantQueries.PositionsInOrchard.Add(new PlantPositionSummaryResponse(occupiedPos, _rowId, "POS-01"));
        _plantQueries.PositionsInOrchard.Add(new PlantPositionSummaryResponse(emptyPos, _rowId, "POS-02"));

        var classifications = new List<PositionPlantClassificationResponse>
        {
            new(occupiedPos, "POS-01", IsOccupied: true, ActivePlantId: Guid.NewGuid(), ActivePlantRowVersion: [1], HasAnyHistory: true),
            new(emptyPos, "POS-02", IsOccupied: false, ActivePlantId: null, ActivePlantRowVersion: null, HasAnyHistory: false)
        };
        _plantQueries.PositionClassifications.AddRange(classifications);

        var token = PlantRegistrationSnapshotHelper.ComputeToken(
            _orchardId,
            RegisterPlantsRegistrationMode.SelectedPositions,
            null,
            null,
            _varietyId,
            _plantingDate,
            PlantLifecycleStatus.Active,
            _plantingDate,
            null,
            null,
            classifications);

        var handler = CreateHandler();
        var command = CreateSelectedCommand() with
        {
            PositionIds = [occupiedPos, emptyPos],
            ConfirmRemaining = true,
            ConfirmationSnapshotToken = token
        };

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            var response = result.Value;
            Assert.That(response.RegisteredCount, Is.EqualTo(1));
            Assert.That(response.RegisteredPositionIds, Contains.Item(emptyPos));
            Assert.That(response.SkippedOccupiedCount, Is.EqualTo(1));
            Assert.That(response.SkippedOccupiedPositionIds, Contains.Item(occupiedPos));
            Assert.That(_plantRepository.Plants.Count, Is.EqualTo(1));
            Assert.That(_changeHistoryRepository.Histories.Count, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task Handle_AllEmptyMode_WhenRowHasNoPositions_ReturnsRowHasNoPositions()
    {
        var lineGeometry = new LineString([new Coordinate(105.0, 10.0), new Coordinate(105.001, 10.001)]) { SRID = 4326 };
        var row = PlantingRow.Create(_zoneId, "Row 1", lineGeometry);
        typeof(BaseEntity).GetProperty(nameof(BaseEntity.Id))!.SetValue(row, _rowId);
        _plantingRowRepository.PlantingRows.Add(row);

        _plantQueries.TotalPositionsCount = 0; // zero positions

        var handler = CreateHandler();
        var command = CreateAllEmptyCommand();

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(PlantErrors.RowHasNoPositionsCode));
        });
    }

    [Test]
    public async Task Handle_AllEmptyMode_WhenCandidateCountExceeds500_ReturnsBatchSizeExceeded()
    {
        var lineGeometry = new LineString([new Coordinate(105.0, 10.0), new Coordinate(105.001, 10.001)]) { SRID = 4326 };
        var row = PlantingRow.Create(_zoneId, "Row 1", lineGeometry);
        typeof(BaseEntity).GetProperty(nameof(BaseEntity.Id))!.SetValue(row, _rowId);
        _plantingRowRepository.PlantingRows.Add(row);

        _plantQueries.TotalPositionsCount = 600;
        _plantQueries.CandidatePositionCountResponse = 501; // exceeds 500

        var handler = CreateHandler();
        var command = CreateAllEmptyCommand();

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(PlantErrors.BatchSizeExceededCode));
        });
    }

    [Test]
    public async Task Handle_AllEmptyMode_WhenScalarCountIs500_ButProbeProjectionReturns501_ReturnsBatchSizeExceeded()
    {
        var lineGeometry = new LineString([new Coordinate(105.0, 10.0), new Coordinate(105.001, 10.001)]) { SRID = 4326 };
        var row = PlantingRow.Create(_zoneId, "Row 1", lineGeometry);
        typeof(BaseEntity).GetProperty(nameof(BaseEntity.Id))!.SetValue(row, _rowId);
        _plantingRowRepository.PlantingRows.Add(row);

        _plantQueries.TotalPositionsCount = 600;
        _plantQueries.CandidatePositionCountResponse = 500; // scalar count passes <= 500 check

        // Non-cooperating writers inserted positions between scalar count and probe projection
        for (var i = 0; i < 501; i++)
        {
            _plantQueries.RowCandidatePositions.Add(
                new RowCandidatePositionsProjectionResponse(Guid.NewGuid(), $"POS-{i:D3}", HasAnyHistory: false));
        }

        var handler = CreateHandler();
        var command = CreateAllEmptyCommand();

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(PlantErrors.BatchSizeExceededCode));
            Assert.That(_plantRepository.Plants, Is.Empty);
            Assert.That(_changeHistoryRepository.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_WhenRegistrationSucceeds_PersistsPlantAndChangeHistoryWithAuditFields()
    {
        var emptyPos = Guid.NewGuid();
        _plantQueries.PositionsInOrchard.Add(new PlantPositionSummaryResponse(emptyPos, _rowId, "POS-01"));
        _plantQueries.PositionClassifications.Add(
            new PositionPlantClassificationResponse(emptyPos, "POS-01", IsOccupied: false, ActivePlantId: null, ActivePlantRowVersion: null, HasAnyHistory: false));

        var handler = CreateHandler(_ownerId);
        var command = CreateSelectedCommand() with
        {
            PositionIds = [emptyPos],
            Notes = "  First sapling in row  ",
            ConfirmRemaining = false
        };

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_plantRepository.Plants, Has.Count.EqualTo(1));
            Assert.That(_changeHistoryRepository.Histories, Has.Count.EqualTo(1));

            var plant = _plantRepository.Plants[0];
            Assert.That(plant.PlantPositionId, Is.EqualTo(emptyPos));
            Assert.That(plant.VarietyId, Is.EqualTo(_varietyId));
            Assert.That(plant.PlantingDate, Is.EqualTo(_plantingDate));
            Assert.That(plant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
            Assert.That(plant.Notes, Is.EqualTo("First sapling in row")); // normalized trim

            var history = _changeHistoryRepository.Histories[0];
            Assert.That(history.EntityType, Is.EqualTo("Plant"));
            Assert.That(history.EntityId, Is.EqualTo(plant.Id));
            Assert.That(history.Action, Is.EqualTo("Create"));
            Assert.That(history.ChangedBy, Is.EqualTo(_ownerId));
            Assert.That(history.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(history.ChangedAt, Is.EqualTo(_fixedNow));
            Assert.That(history.NewValues, Does.Contain(emptyPos.ToString()));
            Assert.That(history.NewValues, Does.Contain(_varietyId.ToString()));
            Assert.That(history.NewValues, Does.Contain("First sapling in row"));
        });
    }

    [Test]
    public async Task Handle_WhenNonActiveHistoricalRegistrationSucceeds_PersistsReasonAndAuditFields()
    {
        var emptyPos = Guid.NewGuid();
        _plantQueries.PositionsInOrchard.Add(new PlantPositionSummaryResponse(emptyPos, _rowId, "POS-01"));
        _plantQueries.PositionClassifications.Add(
            new PositionPlantClassificationResponse(emptyPos, "POS-01", IsOccupied: false, ActivePlantId: null, ActivePlantRowVersion: null, HasAnyHistory: false));

        var handler = CreateHandler(_ownerId);
        var command = CreateSelectedCommand() with
        {
            PositionIds = [emptyPos],
            InitialStatus = PlantLifecycleStatus.Dead,
            StatusEffectiveDate = _plantingDate,
            StatusReason = "  Infected sapling from nursery  ",
            Notes = "Quarantine block",
            ConfirmRemaining = false
        };

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            var plant = _plantRepository.Plants[0];
            Assert.That(plant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Dead));
            Assert.That(plant.StatusReason, Is.EqualTo("Infected sapling from nursery")); // normalized trim
            Assert.That(plant.Notes, Is.EqualTo("Quarantine block"));

            var history = _changeHistoryRepository.Histories[0];
            Assert.That(history.Action, Is.EqualTo("Create"));
            Assert.That(history.Reason, Is.EqualTo("Infected sapling from nursery"));
            Assert.That(history.ChangedBy, Is.EqualTo(_ownerId));
            Assert.That(history.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(history.NewValues, Does.Contain("Dead"));
            Assert.That(history.NewValues, Does.Contain("Infected sapling from nursery"));
        });
    }

    [Test]
    public async Task Handle_AllEmptyMode_WhenValid_RegistersAllEmptySuccessfully()
    {
        var lineGeometry = new LineString([new Coordinate(105.0, 10.0), new Coordinate(105.001, 10.001)]) { SRID = 4326 };
        var row = PlantingRow.Create(_zoneId, "Row 1", lineGeometry);
        typeof(BaseEntity).GetProperty(nameof(BaseEntity.Id))!.SetValue(row, _rowId);
        _plantingRowRepository.PlantingRows.Add(row);

        var posId1 = Guid.NewGuid();
        var posId2 = Guid.NewGuid();

        _plantQueries.TotalPositionsCount = 2;
        _plantQueries.CandidatePositionCountResponse = 2;
        _plantQueries.RowCandidatePositions.Add(new RowCandidatePositionsProjectionResponse(posId1, "POS-01", HasAnyHistory: false));
        _plantQueries.RowCandidatePositions.Add(new RowCandidatePositionsProjectionResponse(posId2, "POS-02", HasAnyHistory: false));

        var handler = CreateHandler();
        var command = CreateAllEmptyCommand();

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            var response = result.Value;
            Assert.That(response.RegisteredCount, Is.EqualTo(2));
            Assert.That(response.RegisteredPositionIds, Contains.Item(posId1));
            Assert.That(response.RegisteredPositionIds, Contains.Item(posId2));
            Assert.That(response.SkippedOccupiedCount, Is.EqualTo(0));
            Assert.That(_plantRepository.Plants.Count, Is.EqualTo(2));
            Assert.That(_changeHistoryRepository.Histories.Count, Is.EqualTo(2));
        });
    }

    [Test]
    public async Task Handle_AllEmptyMode_WhenAllPositionsAreActive_ReturnsBoundedAllPositionsOccupiedConflict()
    {
        var lineGeometry = new LineString([new Coordinate(105.0, 10.0), new Coordinate(105.001, 10.001)]) { SRID = 4326 };
        var row = PlantingRow.Create(_zoneId, "Row 1", lineGeometry);
        typeof(BaseEntity).GetProperty(nameof(BaseEntity.Id))!.SetValue(row, _rowId);
        _plantingRowRepository.PlantingRows.Add(row);

        _plantQueries.TotalPositionsCount = 2000;
        _plantQueries.CandidatePositionCountResponse = 0; // all 2000 positions are occupied

        var handler = CreateHandler();
        var command = CreateAllEmptyCommand();

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.InstanceOf<AllPositionsOccupiedError>());
            var error = (AllPositionsOccupiedError)result.Error;
            Assert.That(error.Code, Is.EqualTo(PlantErrors.AllPositionsOccupiedCode));
            Assert.That(error.RowId, Is.EqualTo(_rowId));
            Assert.That(error.OccupiedCount, Is.EqualTo(2000));
            Assert.That(error.OccupiedPositionIds, Is.Null,
                "AllEmptyInRow all-active conflict must not materialize the entire 2000 position IDs list (bounded extension).");
        });
    }

    [Test]
    public async Task Handle_AllEmptyMode_WhenCandidatePositionHasHistoricalPlant_ReturnsPositionRequiresReplacementConflict()
    {
        var lineGeometry = new LineString([new Coordinate(105.0, 10.0), new Coordinate(105.001, 10.001)]) { SRID = 4326 };
        var row = PlantingRow.Create(_zoneId, "Row 1", lineGeometry);
        typeof(BaseEntity).GetProperty(nameof(BaseEntity.Id))!.SetValue(row, _rowId);
        _plantingRowRepository.PlantingRows.Add(row);

        var historicalPosId = Guid.NewGuid();
        var emptyPosId = Guid.NewGuid();

        _plantQueries.TotalPositionsCount = 2;
        _plantQueries.CandidatePositionCountResponse = 2;
        _plantQueries.RowCandidatePositions.Add(new RowCandidatePositionsProjectionResponse(historicalPosId, "POS-01", HasAnyHistory: true));
        _plantQueries.RowCandidatePositions.Add(new RowCandidatePositionsProjectionResponse(emptyPosId, "POS-02", HasAnyHistory: false));

        var handler = CreateHandler();
        var command = CreateAllEmptyCommand();

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.InstanceOf<PositionRequiresReplacementError>());
            var error = (PositionRequiresReplacementError)result.Error;
            Assert.That(error.Code, Is.EqualTo(PlantErrors.PositionRequiresReplacementCode));
            Assert.That(error.RequiresReplacementPositionIds, Contains.Item(historicalPosId));
            Assert.That(_plantRepository.Plants, Is.Empty);
            Assert.That(_changeHistoryRepository.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_When500PositionsAreRegistered_ResponseDtoAlignsExactlyWithRegisteredCount()
    {
        var lineGeometry = new LineString([new Coordinate(105.0, 10.0), new Coordinate(105.001, 10.001)]) { SRID = 4326 };
        var row = PlantingRow.Create(_zoneId, "Row 1", lineGeometry);
        typeof(BaseEntity).GetProperty(nameof(BaseEntity.Id))!.SetValue(row, _rowId);
        _plantingRowRepository.PlantingRows.Add(row);

        _plantQueries.TotalPositionsCount = 500;
        _plantQueries.CandidatePositionCountResponse = 500;

        var targetIds = new List<Guid>(500);
        for (var i = 0; i < 500; i++)
        {
            var posId = Guid.NewGuid();
            targetIds.Add(posId);
            _plantQueries.RowCandidatePositions.Add(
                new RowCandidatePositionsProjectionResponse(posId, $"POS-{i:D3}", HasAnyHistory: false));
        }

        var handler = CreateHandler();
        var command = CreateAllEmptyCommand();

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            var response = result.Value;
            Assert.That(response.RegisteredCount, Is.EqualTo(500));
            Assert.That(response.RegisteredPlantIds.Count, Is.EqualTo(500));
            Assert.That(response.RegisteredPositionIds.Count, Is.EqualTo(500));
            Assert.That(response.SkippedOccupiedCount, Is.EqualTo(0));
            Assert.That(response.SkippedOccupiedPositionIds, Is.Empty);
            Assert.That(_plantRepository.Plants.Count, Is.EqualTo(500));
            Assert.That(_changeHistoryRepository.Histories.Count, Is.EqualTo(500));

            // Assert that RegisteredPositionIds is strictly sorted by PositionId
            Assert.That(response.RegisteredPositionIds, Is.Ordered, "RegisteredPositionIds must be sorted ascending by PositionId.");

            // Assert 1-to-1 alignment between RegisteredPositionIds, RegisteredPlantIds, persisted Plants, and ChangeHistories
            for (var i = 0; i < 500; i++)
            {
                var expectedPosId = response.RegisteredPositionIds[i];
                var expectedPlantId = response.RegisteredPlantIds[i];

                var plant = _plantRepository.Plants[i];
                var history = _changeHistoryRepository.Histories[i];

                Assert.That(plant.Id, Is.EqualTo(expectedPlantId), $"Plant ID at index {i} must align with RegisteredPlantIds.");
                Assert.That(plant.PlantPositionId, Is.EqualTo(expectedPosId), $"Plant PositionId at index {i} must align with RegisteredPositionIds.");
                Assert.That(history.EntityId, Is.EqualTo(expectedPlantId), $"ChangeHistory EntityId at index {i} must align with RegisteredPlantIds.");
            }
        });
    }

    private RegisterPlantsCommand CreateSelectedCommand() =>
        new(
            OrchardId: _orchardId,
            Mode: RegisterPlantsRegistrationMode.SelectedPositions,
            PositionIds: [Guid.NewGuid()],
            ZoneId: null,
            RowId: null,
            VarietyId: _varietyId,
            PlantingDate: _plantingDate,
            InitialStatus: PlantLifecycleStatus.Active,
            StatusEffectiveDate: null,
            StatusReason: null,
            Notes: null,
            ConfirmRemaining: false,
            ConfirmationSnapshotToken: null);

    private RegisterPlantsCommand CreateAllEmptyCommand() =>
        new(
            OrchardId: _orchardId,
            Mode: RegisterPlantsRegistrationMode.AllEmptyInRow,
            PositionIds: null,
            ZoneId: _zoneId,
            RowId: _rowId,
            VarietyId: _varietyId,
            PlantingDate: _plantingDate,
            InitialStatus: PlantLifecycleStatus.Active,
            StatusEffectiveDate: null,
            StatusReason: null,
            Notes: null,
            ConfirmRemaining: false,
            ConfirmationSnapshotToken: null);
}
