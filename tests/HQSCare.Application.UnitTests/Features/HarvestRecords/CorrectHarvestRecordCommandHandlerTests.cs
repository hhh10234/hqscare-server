using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.HarvestRecords.Commands;
using HQSCare.Application.Features.HarvestRecords.Commands.CorrectHarvestRecord;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Application.UnitTests.Features.HarvestGrades;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using Microsoft.Extensions.Time.Testing;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.HarvestRecords;

[TestFixture]
public class CorrectHarvestRecordCommandHandlerTests
{
    private static readonly DateTimeOffset FixedClockNow = new(2026, 11, 25, 3, 0, 0, TimeSpan.Zero);
    private static readonly GeometryFactory GeometryFactory = new(new PrecisionModel(), 4326);
    private static readonly byte[] InitialRowVersion = [1, 2, 3, 4, 5, 6, 7, 8];

    private Guid _ownerId;
    private FakeCurrentUser _currentUser = null!;
    private FakeClientIpProvider _clientIpProvider = null!;
    private FakeTimeProvider _clock = null!;

    private FakeCropSeasonRepository _cropSeasonRepository = null!;
    private FakeZoneRepository _zoneRepository = null!;
    private FakeMemberOrchardRepository _orchardRepository = null!;
    private FakeUnitRepository _unitRepository = null!;
    private FakeHarvestGradeRepository _gradeRepository = null!;
    private FakeHarvestRecordRepository _recordRepository = null!;
    private FakeChangeHistoryRepository _historyRepository = null!;
    private FakeHarvestUsageQueries _harvestUsage = null!;

    private MemberOrchard _orchard = null!;
    private Zone _zone = null!;
    private Guid _varietyId;
    private VarietyLifecycle _baseline = null!;
    private LifecycleStage _lStage = null!;
    private SeasonalStage _sStage = null!;
    private CropSeason _season = null!;
    private Unit _kg = null!;
    private Unit _ta = null!;
    private Unit _bag = null!;
    private HarvestGrade _gradeA = null!;
    private HarvestGrade _gradeB = null!;
    private HarvestRecord _record = null!;

    private CorrectHarvestRecordCommandHandler _handler = null!;

    private static Polygon CreatePolygon(double x1, double y1, double x2, double y2)
    {
        return GeometryFactory.CreatePolygon([
            new Coordinate(x1, y1),
            new Coordinate(x2, y1),
            new Coordinate(x2, y2),
            new Coordinate(x1, y2),
            new Coordinate(x1, y1)
        ]);
    }

    [SetUp]
    public void SetUp()
    {
        _ownerId = Guid.NewGuid();
        _currentUser = new FakeCurrentUser(_ownerId);
        _clientIpProvider = new FakeClientIpProvider("192.168.1.100");
        _clock = new FakeTimeProvider(FixedClockNow);

        _cropSeasonRepository = new FakeCropSeasonRepository();
        _zoneRepository = new FakeZoneRepository();
        _orchardRepository = new FakeMemberOrchardRepository();
        _unitRepository = new FakeUnitRepository();
        _gradeRepository = new FakeHarvestGradeRepository();
        _recordRepository = new FakeHarvestRecordRepository();
        _historyRepository = new FakeChangeHistoryRepository();
        _harvestUsage = new FakeHarvestUsageQueries();

        _orchard = MemberOrchard.Create("Main Orchard", "Ben Tre", ownerId: _ownerId);
        _orchardRepository.Orchards.Add(_orchard);

        _zone = Zone.Create(_orchard.Id, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));
        _zoneRepository.Zones.Add(_zone);

        _varietyId = Guid.NewGuid();
        _baseline = VarietyLifecycle.Create(_orchard.Id, _varietyId, new DateOnly(2026, 1, 1), 1).Value;
        _lStage = _baseline.AddLifecycleStage(10, "Kinh doanh").Value;
        _sStage = _lStage.AddSeasonalStage(10, "Ra đọt").Value;

        var seasonResult = CropSeason.Create(
            _zone.Id,
            _varietyId,
            _lStage.Id,
            _baseline.Id,
            _sStage.Id,
            "Season 2026",
            new DateOnly(2026, 1, 1),
            baselineLifecycle: _baseline,
            zone: _zone);
        _season = seasonResult.Value;
        _cropSeasonRepository.Seasons.Add(_season);

        _kg = Unit.Create("KG", "Kilogram");
        _ta = Unit.Create("TA", "Ta");
        _bag = Unit.Create("BAG", "Bag");
        _unitRepository.Units.Add(_kg);
        _unitRepository.Units.Add(_ta);
        _unitRepository.Units.Add(_bag);

        _gradeA = HarvestGrade.Create(_orchard.Id, _varietyId, "Grade A", 1).Value;
        _gradeB = HarvestGrade.Create(_orchard.Id, _varietyId, "Grade B", 2).Value;
        _gradeRepository.Grades.Add(_gradeA);
        _gradeRepository.Grades.Add(_gradeB);

        var recordResult = HarvestRecord.Create(
            _season.Id,
            _zone.Id,
            _kg.Id,
            "KG",
            new DateOnly(2026, 11, 20),
            500m,
            _season,
            20m,
            [(_gradeA, 300m), (_gradeB, 180m)]);
        Assert.That(recordResult.IsSuccess, Is.True);
        _record = recordResult.Value;
        FakeHarvestRecordRepository.SetRowVersion(_record, InitialRowVersion);
        _recordRepository.Records.Add(_record);

        _handler = CreateHandler();
    }

    private CorrectHarvestRecordCommandHandler CreateHandler(ICurrentUser? currentUser = null) =>
        new(
            _cropSeasonRepository,
            _zoneRepository,
            _orchardRepository,
            _recordRepository,
            _unitRepository,
            _gradeRepository,
            _historyRepository,
            currentUser ?? _currentUser,
            _clientIpProvider,
            _clock,
            new FakePhiComplianceQueries(),
            _harvestUsage);

    private CorrectHarvestRecordCommand ValidCommand() =>
        new(
            _season.Id,
            _record.Id,
            _kg.Id,
            520m,
            10m,
            [new(_gradeA.Id, 320m), new(_gradeB.Id, 180m)],
            "Re-weighed",
            InitialRowVersion.ToArray());

    private void AssertNothingChanged()
    {
        Assert.Multiple(() =>
        {
            Assert.That(_historyRepository.Histories, Is.Empty);
            Assert.That(_recordRepository.TrackCorrectionCallCount, Is.EqualTo(0));
            Assert.That(_record.EnteredQuantity, Is.EqualTo(500m));
            Assert.That(_record.CorrectionReason, Is.Null);
        });
    }

    private void AssertGradeQuantitiesUnchanged()
    {
        Assert.Multiple(() =>
        {
            Assert.That(_record.GradeQuantities, Has.Count.EqualTo(2));
            var lineA = _record.GradeQuantities.FirstOrDefault(g => g.HarvestGradeId == _gradeA.Id);
            var lineB = _record.GradeQuantities.FirstOrDefault(g => g.HarvestGradeId == _gradeB.Id);
            Assert.That(lineA, Is.Not.Null);
            Assert.That(lineA!.Quantity, Is.EqualTo(300m));
            Assert.That(lineB, Is.Not.Null);
            Assert.That(lineB!.Quantity, Is.EqualTo(180m));
        });
    }

    [Test]
    public async Task Handle_ValidCorrection_UpdatesRecordTracksAndAudits()
    {
        var command = ValidCommand();

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(_record.EnteredQuantity, Is.EqualTo(520m));
            Assert.That(_record.TotalHarvestedQuantity, Is.EqualTo(520m));
            Assert.That(_record.EstimatedDiscardedQuantity, Is.EqualTo(10m));
            Assert.That(_record.CorrectionReason, Is.EqualTo("Re-weighed"));
            Assert.That(_recordRepository.LastOriginalRowVersion, Is.EqualTo(InitialRowVersion));
            Assert.That(_recordRepository.TrackCorrectionCallCount, Is.EqualTo(1));
            Assert.That(_recordRepository.TrackedRecord, Is.SameAs(_record));
            Assert.That(_recordRepository.TrackedAddedGradeIds, Is.Empty);
            Assert.That(_historyRepository.Histories, Has.Count.EqualTo(1));
        });

        var history = _historyRepository.Histories[0];
        Assert.Multiple(() =>
        {
            Assert.That(history.EntityType, Is.EqualTo("HarvestRecord"));
            Assert.That(history.EntityId, Is.EqualTo(_record.Id));
            Assert.That(history.Action, Is.EqualTo("Update"));
            Assert.That(history.ChangedFields, Is.EqualTo(HarvestRecordAuditSnapshot.Fields));
            Assert.That(history.Reason, Is.EqualTo("Re-weighed"));
            Assert.That(history.ChangedBy, Is.EqualTo(_ownerId));
            Assert.That(history.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(history.ChangedAt, Is.EqualTo(FixedClockNow));
            Assert.That(history.ClientIp, Is.EqualTo("192.168.1.100"));
            Assert.That(history.OldValues, Is.Not.Null);
            Assert.That(history.NewValues, Is.Not.Null);
        });

        using var oldDoc = JsonDocument.Parse(history.OldValues!);
        using var newDoc = JsonDocument.Parse(history.NewValues!);
        Assert.Multiple(() =>
        {
            Assert.That(oldDoc.RootElement.GetProperty("EnteredQuantity").GetDecimal(), Is.EqualTo(500m));
            Assert.That(newDoc.RootElement.GetProperty("EnteredQuantity").GetDecimal(), Is.EqualTo(520m));
        });
    }

    [Test]
    public async Task Handle_ClosedSeason_StillCorrects()
    {
        var closeResult = _season.CloseSeason(new DateOnly(2026, 11, 21), allTasksFinishedOrCancelled: true);
        Assert.That(closeResult.IsSuccess, Is.True);

        var result = await _handler.Handle(ValidCommand(), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_historyRepository.Histories, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task Handle_AddGradeAndRemoveGrade_TracksAddedGradeIds()
    {
        var gradeCResult = HarvestGrade.Create(_orchard.Id, _varietyId, "Grade C", 3);
        Assert.That(gradeCResult.IsSuccess, Is.True);
        var gradeC = gradeCResult.Value;
        _gradeRepository.Grades.Add(gradeC);

        var command = new CorrectHarvestRecordCommand(
            _season.Id,
            _record.Id,
            _kg.Id,
            500m,
            null,
            [new(_gradeA.Id, 300m), new(gradeC.Id, 100m)],
            "Add C remove B",
            InitialRowVersion.ToArray());

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(_recordRepository.TrackedAddedGradeIds, Is.EquivalentTo([gradeC.Id]));
            Assert.That(_record.GradeQuantities, Has.Count.EqualTo(2));
            Assert.That(_record.GradeQuantities.Any(g => g.HarvestGradeId == _gradeA.Id), Is.True);
            Assert.That(_record.GradeQuantities.Any(g => g.HarvestGradeId == gradeC.Id), Is.True);
            Assert.That(_record.GradeQuantities.Any(g => g.HarvestGradeId == _gradeB.Id), Is.False);
        });
    }

    [Test]
    public async Task Handle_KeepExistingRetiredGrade_Succeeds()
    {
        var retireResult = _gradeB.Retire();
        Assert.That(retireResult.IsSuccess, Is.True);

        var result = await _handler.Handle(ValidCommand(), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
    }

    [Test]
    public async Task Handle_AddNewRetiredGrade_ReturnsRetiredGradeNotAllowed()
    {
        var gradeCResult = HarvestGrade.Create(_orchard.Id, _varietyId, "Grade C", 3);
        Assert.That(gradeCResult.IsSuccess, Is.True);
        var gradeC = gradeCResult.Value;
        var retireResult = gradeC.Retire();
        Assert.That(retireResult.IsSuccess, Is.True);
        _gradeRepository.Grades.Add(gradeC);

        var command = new CorrectHarvestRecordCommand(
            _season.Id,
            _record.Id,
            _kg.Id,
            500m,
            null,
            [new(_gradeA.Id, 300m), new(gradeC.Id, 50m)],
            "Add retired C",
            InitialRowVersion.ToArray());

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(HarvestRecordErrors.RetiredGradeNotAllowedForNewSelectionCode));
        });
        AssertNothingChanged();
        AssertGradeQuantitiesUnchanged();
    }

    [Test]
    public async Task Handle_KeepInactiveCurrentUnit_Succeeds()
    {
        var retireResult = _kg.Retire();
        Assert.That(retireResult.IsSuccess, Is.True);

        var result = await _handler.Handle(ValidCommand(), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
    }

    [Test]
    public async Task Handle_ChangeToInactiveUnit_ReturnsMeasurementUnitInactive()
    {
        var retireResult = _ta.Retire();
        Assert.That(retireResult.IsSuccess, Is.True);

        var command = new CorrectHarvestRecordCommand(
            _season.Id,
            _record.Id,
            _ta.Id,
            5.2m,
            10m,
            [new(_gradeA.Id, 320m), new(_gradeB.Id, 180m)],
            "Change to inactive unit",
            InitialRowVersion.ToArray());

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(HarvestRecordErrors.MeasurementUnitInactiveCode));
        });
        AssertNothingChanged();
    }

    [Test]
    public async Task Handle_ChangeToTaUnit_ConvertsToKilograms()
    {
        var command = new CorrectHarvestRecordCommand(
            _season.Id,
            _record.Id,
            _ta.Id,
            5.2m,
            10m,
            [new(_gradeA.Id, 320m), new(_gradeB.Id, 180m)],
            "Change to TA unit",
            InitialRowVersion.ToArray());

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(_record.MeasurementUnitId, Is.EqualTo(_ta.Id));
            Assert.That(_record.TotalHarvestedQuantity, Is.EqualTo(520m));
            Assert.That(_record.EnteredQuantity, Is.EqualTo(5.2m));
        });
    }

    [Test]
    public async Task Handle_SeasonNotFound_ReturnsCropSeasonNotFound()
    {
        var missingSeasonId = Guid.NewGuid();
        var command = new CorrectHarvestRecordCommand(
            missingSeasonId,
            _record.Id,
            _kg.Id,
            520m,
            10m,
            [new(_gradeA.Id, 320m), new(_gradeB.Id, 180m)],
            "Re-weighed",
            InitialRowVersion.ToArray());

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CropSeasonErrors.NotFoundCode));
        });
        AssertNothingChanged();
    }

    [Test]
    public async Task Handle_SeasonOfAnotherOwner_ReturnsCropSeasonNotFound()
    {
        var handler = CreateHandler(new FakeCurrentUser(Guid.NewGuid()));

        var result = await handler.Handle(ValidCommand(), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CropSeasonErrors.NotFoundCode));
        });
        AssertNothingChanged();
    }

    [Test]
    public async Task Handle_RecordNotFound_ReturnsHarvestRecordNotFound()
    {
        var missingRecordId = Guid.NewGuid();
        var command = new CorrectHarvestRecordCommand(
            _season.Id,
            missingRecordId,
            _kg.Id,
            520m,
            10m,
            [new(_gradeA.Id, 320m), new(_gradeB.Id, 180m)],
            "Re-weighed",
            InitialRowVersion.ToArray());

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(HarvestRecordErrors.NotFoundCode));
        });
        AssertNothingChanged();
    }

    [Test]
    public async Task Handle_RecordOfAnotherSeason_ReturnsHarvestRecordNotFound()
    {
        var zone2 = Zone.Create(_orchard.Id, "Khu 2", CreatePolygon(106.2, 10.2, 106.3, 10.3));
        _zoneRepository.Zones.Add(zone2);

        var otherSeasonResult = CropSeason.Create(
            zone2.Id,
            _varietyId,
            _lStage.Id,
            _baseline.Id,
            _sStage.Id,
            "Season 2026-2",
            new DateOnly(2026, 1, 1),
            baselineLifecycle: _baseline,
            zone: zone2);
        Assert.That(otherSeasonResult.IsSuccess, Is.True);
        var otherSeason = otherSeasonResult.Value;
        _cropSeasonRepository.Seasons.Add(otherSeason);

        var command = new CorrectHarvestRecordCommand(
            otherSeason.Id,
            _record.Id,
            _kg.Id,
            520m,
            10m,
            [new(_gradeA.Id, 320m), new(_gradeB.Id, 180m)],
            "Re-weighed",
            InitialRowVersion.ToArray());

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(HarvestRecordErrors.NotFoundCode));
        });
        AssertNothingChanged();
    }

    [Test]
    public async Task Handle_StaleRowVersion_ReturnsConcurrencyConflict()
    {
        byte[] staleRowVersion = [9, 9, 9, 9, 9, 9, 9, 9];
        var command = new CorrectHarvestRecordCommand(
            _season.Id,
            _record.Id,
            _kg.Id,
            520m,
            10m,
            [new(_gradeA.Id, 320m), new(_gradeB.Id, 180m)],
            "Re-weighed",
            staleRowVersion);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo("Common.ConcurrencyConflict"));
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.Conflict));
        });
        AssertNothingChanged();
    }

    [Test]
    public async Task Handle_UnitNotFound_ReturnsUnitNotFound()
    {
        var missingUnitId = Guid.NewGuid();
        var command = new CorrectHarvestRecordCommand(
            _season.Id,
            _record.Id,
            missingUnitId,
            520m,
            10m,
            [new(_gradeA.Id, 320m), new(_gradeB.Id, 180m)],
            "Re-weighed",
            InitialRowVersion.ToArray());

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(UnitErrors.NotFoundCode));
        });
        AssertNothingChanged();
    }

    // GBR-134: the corrected total (520 kg) may equal but not fall below what delivery lots already use.
    [TestCase(520, true)]
    [TestCase(520.0001, false)]
    public async Task Handle_TotalAgainstDeliveredKg_RejectsOnlyBelow(decimal usedKg, bool succeeds)
    {
        _harvestUsage.UsedKg = usedKg;

        var result = await _handler.Handle(ValidCommand(), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.EqualTo(succeeds));
            Assert.That(result.IsSuccess ? null : result.Error.Code, Is.EqualTo(succeeds ? null : HarvestRecordErrors.BelowDeliveredQuantityCode));
            Assert.That(_historyRepository.Histories, Has.Count.EqualTo(succeeds ? 1 : 0));
            Assert.That(_recordRepository.TrackCorrectionCallCount, Is.EqualTo(succeeds ? 1 : 0));
        });
    }

    [Test]
    public async Task Handle_NonMassUnit_ReturnsInvalidMassUnit()
    {
        var command = new CorrectHarvestRecordCommand(
            _season.Id,
            _record.Id,
            _bag.Id,
            520m,
            10m,
            [new(_gradeA.Id, 320m), new(_gradeB.Id, 180m)],
            "Re-weighed",
            InitialRowVersion.ToArray());

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(HarvestRecordErrors.InvalidMassUnitCode));
        });
        AssertNothingChanged();
        AssertGradeQuantitiesUnchanged();
    }

    [Test]
    public async Task Handle_GradeOfAnotherOrchard_ReturnsGradeNotFound()
    {
        var foreignOrchardId = Guid.NewGuid();
        var foreignGrade = HarvestGrade.Create(foreignOrchardId, _varietyId, "Grade Foreign", 3).Value;
        _gradeRepository.Grades.Add(foreignGrade);

        var command = new CorrectHarvestRecordCommand(
            _season.Id,
            _record.Id,
            _kg.Id,
            520m,
            10m,
            [new(_gradeA.Id, 320m), new(foreignGrade.Id, 180m)],
            "Re-weighed",
            InitialRowVersion.ToArray());

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(HarvestGradeErrors.NotFoundCode));
        });
        AssertNothingChanged();
    }

    [Test]
    public async Task Handle_UnknownGrade_ReturnsGradeNotFound()
    {
        var missingGradeId = Guid.NewGuid();
        var command = new CorrectHarvestRecordCommand(
            _season.Id,
            _record.Id,
            _kg.Id,
            520m,
            10m,
            [new(_gradeA.Id, 320m), new(missingGradeId, 180m)],
            "Re-weighed",
            InitialRowVersion.ToArray());

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(HarvestGradeErrors.NotFoundCode));
        });
        AssertNothingChanged();
    }

    [Test]
    public async Task Handle_GradedAboveTotal_ReturnsExceedsTotalHarvested()
    {
        var command = new CorrectHarvestRecordCommand(
            _season.Id,
            _record.Id,
            _kg.Id,
            100m,
            null,
            [new(_gradeA.Id, 150m)],
            "Re-weighed",
            InitialRowVersion.ToArray());

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(HarvestRecordErrors.ExceedsTotalHarvestedCode));
        });
        AssertNothingChanged();
        AssertGradeQuantitiesUnchanged();
    }
}
