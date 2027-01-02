using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.HarvestRecords.Commands.RecordHarvest;
using HQSCare.Application.Features.HarvestRecords.Common;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using Microsoft.Extensions.Time.Testing;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.HarvestRecords;

[TestFixture]
public class RecordHarvestCommandHandlerTests
{
    private static readonly DateTimeOffset FixedClockNow = new(2026, 11, 25, 3, 0, 0, TimeSpan.Zero);
    private static readonly GeometryFactory GeometryFactory = new(new PrecisionModel(), 4326);

    private Guid _ownerId;
    private FakeCurrentUser _currentUser = null!;
    private FakeClientIpProvider _clientIpProvider = null!;
    private FakeTimeProvider _clock = null!;

    private FakeCropSeasonRepository _cropSeasonRepository = null!;
    private FakeZoneRepository _zoneRepository = null!;
    private FakeMemberOrchardRepository _orchardRepository = null!;
    private FakeUnitRepository _unitRepository = null!;
    private FakeHarvestRecordRepository _recordRepository = null!;
    private FakeChangeHistoryRepository _historyRepository = null!;

    private MemberOrchard _orchard = null!;
    private Zone _zone = null!;
    private Guid _varietyId;
    private CropSeason _season = null!;
    private Unit _kg = null!;
    private Unit _ta = null!;
    private Unit _bag = null!;

    private RecordHarvestCommandHandler _handler = null!;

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
        _recordRepository = new FakeHarvestRecordRepository();
        _historyRepository = new FakeChangeHistoryRepository();

        _orchard = MemberOrchard.Create("Main Orchard", "Ben Tre", ownerId: _ownerId);
        _orchardRepository.Orchards.Add(_orchard);

        _zone = Zone.Create(_orchard.Id, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));
        _zoneRepository.Zones.Add(_zone);

        _varietyId = Guid.NewGuid();
        var baseline = VarietyLifecycle.Create(_orchard.Id, _varietyId, new DateOnly(2026, 1, 1), 1).Value;
        var lStage = baseline.AddLifecycleStage(10, "Kinh doanh").Value;
        var sStage = lStage.AddSeasonalStage(10, "Ra đọt").Value;

        var seasonResult = CropSeason.Create(
            _zone.Id,
            _varietyId,
            lStage.Id,
            baseline.Id,
            sStage.Id,
            "Season 2026",
            new DateOnly(2026, 1, 1),
            baselineLifecycle: baseline,
            zone: _zone);
        _season = seasonResult.Value;
        _cropSeasonRepository.Seasons.Add(_season);

        _kg = Unit.Create("KG", "Kilogram");
        _ta = Unit.Create("TA", "Ta");
        _bag = Unit.Create("BAG", "Bag");
        _unitRepository.Units.Add(_kg);
        _unitRepository.Units.Add(_ta);
        _unitRepository.Units.Add(_bag);

        _handler = CreateHandler();
    }

    private RecordHarvestCommandHandler CreateHandler(ICurrentUser? currentUser = null) =>
        new(
            _cropSeasonRepository,
            _zoneRepository,
            _orchardRepository,
            _unitRepository,
            _recordRepository,
            _historyRepository,
            currentUser ?? _currentUser,
            _clientIpProvider,
            _clock,
            new FakePhiComplianceQueries());

    private RecordHarvestCommand ValidCommand() =>
        new(
            _season.Id,
            new DateOnly(2026, 11, 20),
            _kg.Id,
            500m,
            20m);

    private void AssertNothingPersisted()
    {
        Assert.Multiple(() =>
        {
            Assert.That(_recordRepository.Added, Is.Empty);
            Assert.That(_historyRepository.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_ValidKgCommand_AddsRecordAndCreateAudit()
    {
        var command = ValidCommand();

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(_recordRepository.Added, Has.Count.EqualTo(1));
        var record = _recordRepository.Added[0];
        Assert.That(result.Value.Id, Is.EqualTo(record.Id));

        Assert.Multiple(() =>
        {
            Assert.That(record.CropSeasonId, Is.EqualTo(_season.Id));
            Assert.That(record.ZoneId, Is.EqualTo(_zone.Id));
            Assert.That(record.MeasurementUnitId, Is.EqualTo(_kg.Id));
            Assert.That(record.TotalHarvestedQuantity, Is.EqualTo(500m));
            Assert.That(record.EstimatedDiscardedQuantity, Is.EqualTo(20m));

            Assert.That(_historyRepository.Histories, Has.Count.EqualTo(1));
        });

        var history = _historyRepository.Histories[0];
        Assert.Multiple(() =>
        {
            Assert.That(history.EntityType, Is.EqualTo("HarvestRecord"));
            Assert.That(history.EntityId, Is.EqualTo(record.Id));
            Assert.That(history.Action, Is.EqualTo("Create"));
            Assert.That(history.ChangedFields, Is.EqualTo(HarvestRecordAuditSnapshot.Fields));
            Assert.That(history.OldValues, Is.Null);
            Assert.That(history.Reason, Is.Null);
            Assert.That(history.ChangedBy, Is.EqualTo(_ownerId));
            Assert.That(history.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(history.ChangedAt, Is.EqualTo(FixedClockNow));
            Assert.That(history.ClientIp, Is.EqualTo("192.168.1.100"));
            Assert.That(history.NewValues, Is.Not.Null);
        });

        using var doc = JsonDocument.Parse(history.NewValues!);
        var root = doc.RootElement;
        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("TotalHarvestedQuantity").GetDecimal(), Is.EqualTo(500m));
            Assert.That(root.TryGetProperty("GradeQuantities", out _), Is.False);
        });
    }

    [Test]
    public async Task Handle_TaUnit_ConvertsEnteredQuantityToKilograms()
    {
        var command = new RecordHarvestCommand(
            _season.Id,
            new DateOnly(2026, 11, 20),
            _ta.Id,
            2.5m,
            null);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(_recordRepository.Added, Has.Count.EqualTo(1));
        var record = _recordRepository.Added[0];
        Assert.Multiple(() =>
        {
            Assert.That(record.TotalHarvestedQuantity, Is.EqualTo(250m));
            Assert.That(record.EnteredQuantity, Is.EqualTo(2.5m));
        });
    }

    [Test]
    public async Task Handle_SeasonNotFound_ReturnsCropSeasonNotFound()
    {
        var command = new RecordHarvestCommand(
            Guid.NewGuid(),
            new DateOnly(2026, 11, 20),
            _kg.Id,
            500m,
            20m);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(CropSeasonErrors.NotFoundCode));
        AssertNothingPersisted();
    }

    [Test]
    public async Task Handle_SeasonOfAnotherOwner_ReturnsCropSeasonNotFound()
    {
        _currentUser = new FakeCurrentUser(Guid.NewGuid());
        var handler = CreateHandler(_currentUser);

        var result = await handler.Handle(ValidCommand(), CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(CropSeasonErrors.NotFoundCode));
        AssertNothingPersisted();
    }

    [Test]
    public async Task Handle_ZoneMissing_ReturnsCropSeasonNotFound()
    {
        _zoneRepository.Zones.Clear();

        var result = await _handler.Handle(ValidCommand(), CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(CropSeasonErrors.NotFoundCode));
        AssertNothingPersisted();
    }

    [Test]
    public async Task Handle_OrchardMissing_ReturnsCropSeasonNotFound()
    {
        _orchardRepository.Orchards.Clear();

        var result = await _handler.Handle(ValidCommand(), CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(CropSeasonErrors.NotFoundCode));
        AssertNothingPersisted();
    }

    [Test]
    public async Task Handle_ClosedSeason_ReturnsSeasonClosed()
    {
        var closeResult = _season.CloseSeason(new DateOnly(2026, 11, 21), allTasksFinishedOrCancelled: true);
        Assert.That(closeResult.IsSuccess, Is.True);

        var result = await _handler.Handle(ValidCommand(), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(HarvestRecordErrors.SeasonClosedCode));
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.Conflict));
        });
        AssertNothingPersisted();
    }

    [Test]
    public async Task Handle_ClosedSeasonAndUnknownUnit_ReturnsSeasonClosedFirst()
    {
        var closeResult = _season.CloseSeason(new DateOnly(2026, 11, 21), allTasksFinishedOrCancelled: true);
        Assert.That(closeResult.IsSuccess, Is.True);

        var command = new RecordHarvestCommand(
            _season.Id,
            new DateOnly(2026, 11, 20),
            Guid.NewGuid(),
            500m,
            20m);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(HarvestRecordErrors.SeasonClosedCode));
        AssertNothingPersisted();
    }

    [Test]
    public async Task Handle_UnitNotFound_ReturnsUnitNotFound()
    {
        var missingUnitId = Guid.NewGuid();
        var command = new RecordHarvestCommand(
            _season.Id,
            new DateOnly(2026, 11, 20),
            missingUnitId,
            500m,
            20m);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(UnitErrors.NotFoundCode));
        AssertNothingPersisted();
    }

    [Test]
    public async Task Handle_InactiveUnit_ReturnsMeasurementUnitInactive()
    {
        var retireResult = _kg.Retire();
        Assert.That(retireResult.IsSuccess, Is.True);

        var result = await _handler.Handle(ValidCommand(), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(HarvestRecordErrors.MeasurementUnitInactiveCode));
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.Conflict));
        });
        AssertNothingPersisted();
    }

    [Test]
    public async Task Handle_NonMassUnit_ReturnsInvalidMassUnit()
    {
        var command = new RecordHarvestCommand(
            _season.Id,
            new DateOnly(2026, 11, 20),
            _bag.Id,
            500m,
            20m);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(HarvestRecordErrors.InvalidMassUnitCode));
        AssertNothingPersisted();
    }

    [Test]
    public async Task Handle_DiscardedAboveTotal_ReturnsExceedsTotalHarvested()
    {
        var command = new RecordHarvestCommand(
            _season.Id,
            new DateOnly(2026, 11, 20),
            _kg.Id,
            100m,
            100.5m);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(HarvestRecordErrors.ExceedsTotalHarvestedCode));
        AssertNothingPersisted();
    }

    [Test]
    public async Task Handle_HarvestDateBeforeSeasonStart_ReturnsHarvestDateBeforeSeasonStart()
    {
        var command = new RecordHarvestCommand(
            _season.Id,
            new DateOnly(2025, 12, 31),
            _kg.Id,
            500m,
            20m);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(HarvestRecordErrors.HarvestDateBeforeSeasonStartCode));
        AssertNothingPersisted();
    }
}
