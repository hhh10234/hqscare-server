using System.Text.Json;
using HQSCare.Application.Features.CropSeasons;
using HQSCare.Application.Features.CropSeasons.Commands.AdjustCarePlan;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NetTopologySuite.Geometries;
using NUnit.Framework;
using HQSCare.Application.Features.CropSeasons.Common;

namespace HQSCare.Application.UnitTests.Features.CropSeasons.Commands;

[TestFixture]
public sealed class AdjustCarePlanCommandHandlerTests
{
    private static readonly GeometryFactory _geometryFactory = new(new PrecisionModel(), 4326);
    private static readonly DateOnly _seasonStart = new(2026, 11, 1);
    private static readonly DateOnly _seasonEnd = new(2027, 3, 1);
    private static readonly DateTimeOffset _nowUtc = new(2026, 11, 18, 10, 0, 0, TimeSpan.Zero); // 17:00 VN on 2026-11-18
    private static readonly DateOnly _todayVn = new(2026, 11, 18);
    private static readonly byte[] _initialRowVersion = [0, 0, 0, 0, 0, 0, 1, 1];
    private static readonly byte[] _committedRowVersion = [0, 0, 0, 0, 0, 0, 1, 2];

    private FakeAdjustCarePlanContextLoader _contextLoader = null!;
    private FakeChangeHistoryRepository _historyRepo = null!;
    private CountingTimeProvider _timeProvider = null!;
    private FakeClientIpProvider _clientIpProvider = null!;
    private Guid _ownerId;
    private Guid _foreignOwnerId;

    [SetUp]
    public void SetUp()
    {
        _ownerId = Guid.NewGuid();
        _foreignOwnerId = Guid.NewGuid();
        _contextLoader = new FakeAdjustCarePlanContextLoader();
        _historyRepo = new FakeChangeHistoryRepository();
        _timeProvider = new CountingTimeProvider(_nowUtc);
        _clientIpProvider = new FakeClientIpProvider("10.20.30.40");
    }

    private AdjustCarePlanCommandHandler CreateHandler(Guid? actorUserId = null)
    {
        return new AdjustCarePlanCommandHandler(
            _contextLoader,
            _historyRepo,
            new FakeCurrentUser(actorUserId ?? _ownerId),
            _timeProvider,
            _clientIpProvider);
    }

    private static Polygon CreatePolygon()
    {
        return _geometryFactory.CreatePolygon([
            new Coordinate(106.0, 10.0),
            new Coordinate(106.1, 10.0),
            new Coordinate(106.1, 10.1),
            new Coordinate(106.0, 10.1),
            new Coordinate(106.0, 10.0)
        ]);
    }

    private static (CropSeason season, CropSeasonStage activeStage, CareAction recAction, CareAction oneTimeAction) CreateOwnedSeason(
        Guid ownerId,
        bool applyCarePlan = true,
        byte[]? rowVersion = null)
    {
        var orchard = MemberOrchard.Create("Orchard 1", "123 Farm Rd", ownerId: ownerId);
        var varietyId = Guid.NewGuid();
        var baseline = VarietyLifecycle.Create(orchard.Id, varietyId, _seasonStart, 1).Value;
        var lStage = baseline.AddLifecycleStage(10, "Production").Value;
        var sStage1 = lStage.AddSeasonalStage(10, "Flowering").Value;
        var recAction = sStage1.AddCareAction("Watering", CareActionRecurrence.Recurring, 7, null, "Morning drip").Value;
        var oneTimeAction = sStage1.AddCareAction("Pruning", CareActionRecurrence.OneTime, null, "After harvest", "Sanitize shears").Value;

        var zone = Zone.Create(orchard.Id, "Zone 1", CreatePolygon());
        typeof(Zone).GetProperty(nameof(Zone.MemberOrchard))!.SetValue(zone, orchard);

        var season = CropSeason.Create(
            zone.Id,
            varietyId,
            lStage.Id,
            baseline.Id,
            sStage1.Id,
            "Season 2026",
            _seasonStart,
            _seasonEnd,
            baselineLifecycle: baseline,
            zone: zone).Value;

        if (applyCarePlan)
        {
            season.ApplyCarePlan(
                baseline,
                _seasonStart,
                new Dictionary<Guid, DateOnly> { [oneTimeAction.Id] = _seasonStart.AddDays(25) },
                new Dictionary<Guid, DateOnly> { [sStage1.Id] = _seasonStart.AddDays(40) });
        }

        SetRowVersion(season, rowVersion ?? _initialRowVersion);
        var activeStage = season.Stages.FirstOrDefault(s => s.Status == CropSeasonStageStatus.Active)!;
        return (season, activeStage, recAction, oneTimeAction);
    }

    private static void SetRowVersion(CropSeason season, byte[] rowVersion)
    {
        typeof(CropSeason).GetProperty(nameof(CropSeason.RowVersion))!.SetValue(season, rowVersion);
    }

    private static AdjustCarePlanContext BuildContext(
        CropSeason season,
        Guid ownerId,
        Guid activeStageId,
        Guid careActionId,
        DateOnly effectiveDate,
        DateTimeOffset? latestVerifiedAtUtc = null,
        string? observedOriginalRule = null,
        bool hasDuplicate = false,
        bool hasBlockingFailed = false,
        bool hasAppliedAtOrAfter = false,
        int olderPendingCount = 0,
        int pendingLoadLimit = IAdjustCarePlanContextLoader.BoundedPendingTakeLimit)
    {
        return new AdjustCarePlanContext
        {
            Season = season,
            OwnerId = ownerId,
            ActiveStageId = activeStageId,
            CareActionId = careActionId,
            EffectiveDate = effectiveDate,
            PendingLoadLimit = pendingLoadLimit,
            HasDuplicateForEffectiveDate = hasDuplicate,
            HasBlockingFailedPredecessor = hasBlockingFailed,
            HasAppliedAtOrAfterEffectiveDate = hasAppliedAtOrAfter,
            OlderPendingCount = olderPendingCount,
            LatestVerifiedAtUtc = latestVerifiedAtUtc,
            ObservedOriginalRule = observedOriginalRule
        };
    }

    [Test]
    public async Task Handle_ForeignOrMissingSeason_ReturnsNotFoundWithoutMutatingOrAuditing()
    {
        var (foreignSeason, activeStage, recAction, _) = CreateOwnedSeason(_foreignOwnerId);
        _contextLoader.NextResult = Result.Failure<AdjustCarePlanContext>(CropSeasonErrors.NotFound(foreignSeason.Id));

        var command = new AdjustCarePlanCommand(
            foreignSeason.Id,
            recAction.Id,
            "Water every 3 days",
            "Dry weather",
            _todayVn,
            3,
            null,
            Convert.ToBase64String(_initialRowVersion));

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.NotFound));
            Assert.That(result.Error.Code, Is.EqualTo(CropSeasonErrors.NotFoundCode));
            Assert.That(_contextLoader.LastOwnerId, Is.EqualTo(_ownerId));
            Assert.That(_contextLoader.ParentMarkedModified, Is.False);
            Assert.That(_historyRepo.Histories, Is.Empty);
            Assert.That(activeStage.ExpectedCares.First(e => e.CareActionId == recAction.Id).ExpectedDate, Is.EqualTo(_seasonStart));
        });
    }

    [Test]
    public async Task Handle_OwnerMismatchInLoadedContext_FailsClosedWithNotFoundWithoutMutating()
    {
        var (foreignSeason, activeStage, recAction, _) = CreateOwnedSeason(_foreignOwnerId);
        _contextLoader.NextResult = Result.Success(BuildContext(
            foreignSeason,
            _foreignOwnerId,
            activeStage.Id,
            recAction.Id,
            _todayVn));

        var command = new AdjustCarePlanCommand(
            foreignSeason.Id,
            recAction.Id,
            "Water every 3 days",
            "Dry weather",
            _todayVn,
            3,
            null,
            Convert.ToBase64String(_initialRowVersion));

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.NotFound));
            Assert.That(result.Error.Code, Is.EqualTo(CropSeasonErrors.NotFoundCode));
            Assert.That(_contextLoader.ParentMarkedModified, Is.False);
            Assert.That(_historyRepo.Histories, Is.Empty);
            Assert.That(foreignSeason.CarePlan!.Adjustments, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_InvalidOrStaleRowVersion_ReturnsConcurrencyConflictWithoutMutating()
    {
        var (season, activeStage, recAction, _) = CreateOwnedSeason(_ownerId, rowVersion: _committedRowVersion);
        _contextLoader.NextResult = Result.Success(BuildContext(
            season,
            _ownerId,
            activeStage.Id,
            recAction.Id,
            _todayVn));

        var invalidTokenCommand = new AdjustCarePlanCommand(
            season.Id,
            recAction.Id,
            "Water every 3 days",
            "Dry weather",
            _todayVn,
            3,
            null,
            "not-valid-base64");

        var invalidResult = await CreateHandler().Handle(invalidTokenCommand, CancellationToken.None);

        var staleTokenCommand = invalidTokenCommand with { RowVersion = Convert.ToBase64String(_initialRowVersion) };
        var staleResult = await CreateHandler().Handle(staleTokenCommand, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(invalidResult.IsFailure, Is.True);
            Assert.That(invalidResult.Error, Is.EqualTo(CommonErrors.ConcurrencyConflict));
            Assert.That(_contextLoader.CallCount, Is.EqualTo(1)); // invalid token rejected before loader
            Assert.That(staleResult.IsFailure, Is.True);
            Assert.That(staleResult.Error, Is.EqualTo(CommonErrors.ConcurrencyConflict));
            Assert.That(_contextLoader.ParentMarkedModified, Is.False);
            Assert.That(_historyRepo.Histories, Is.Empty);
            Assert.That(season.CarePlan!.Adjustments, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_MissingCarePlan_ReturnsNotFoundNoCarePlanWithoutMutating()
    {
        var (season, _, recAction, _) = CreateOwnedSeason(_ownerId, applyCarePlan: false);
        _contextLoader.NextResult = Result.Success(BuildContext(
            season,
            _ownerId,
            Guid.NewGuid(),
            recAction.Id,
            _todayVn));

        var command = new AdjustCarePlanCommand(
            season.Id,
            recAction.Id,
            "Water every 3 days",
            "Dry weather",
            _todayVn,
            3,
            null,
            Convert.ToBase64String(_initialRowVersion));

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.NotFound));
            Assert.That(result.Error.Code, Is.EqualTo("CropSeason.NoCarePlan"));
            Assert.That(_contextLoader.ParentMarkedModified, Is.False);
            Assert.That(_historyRepo.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_ClosedSeason_ReturnsSeasonNotActiveWithoutMutating()
    {
        var (season, activeStage, recAction, _) = CreateOwnedSeason(_ownerId);
        var activeStageId = activeStage.Id;
        Assert.That(season.CloseSeason(_todayVn.AddDays(-1), allTasksFinishedOrCancelled: true).IsSuccess, Is.True);

        _contextLoader.NextResult = Result.Success(BuildContext(
            season,
            _ownerId,
            activeStageId,
            recAction.Id,
            _todayVn));

        var command = new AdjustCarePlanCommand(
            season.Id,
            recAction.Id,
            "Water every 3 days",
            "Dry weather",
            _todayVn,
            3,
            null,
            Convert.ToBase64String(_initialRowVersion));

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(CropSeasonErrors.SeasonNotActive));
            Assert.That(_contextLoader.ParentMarkedModified, Is.False);
            Assert.That(_historyRepo.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_MissingCareActionInActiveStage_ReturnsCareActionNotFoundWithoutMutating()
    {
        var (season, activeStage, _, _) = CreateOwnedSeason(_ownerId);
        var unknownActionId = Guid.NewGuid();
        _contextLoader.NextResult = Result.Success(BuildContext(
            season,
            _ownerId,
            activeStage.Id,
            unknownActionId,
            _todayVn));

        var command = new AdjustCarePlanCommand(
            season.Id,
            unknownActionId,
            "Water every 3 days",
            "Dry weather",
            _todayVn,
            3,
            null,
            Convert.ToBase64String(_initialRowVersion));

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(CropSeasonErrors.CareActionNotFound));
            Assert.That(_contextLoader.ParentMarkedModified, Is.False);
            Assert.That(_historyRepo.Histories, Is.Empty);
        });
    }

    [TestCase(-1L, 0, 14)]
    [TestCase(0L, 0, 15)]
    [TestCase(0L, -5, 15)]
    public async Task Handle_Recurring_Q2_ConvertsLatestVerifiedUtcToVietnamDate_AppliesAndStagesAudit(
        long ticksFromVietnamMidnight, int offsetHours, int expectedDay)
    {
        var (season, activeStage, recAction, _) = CreateOwnedSeason(_ownerId);
        var latestVerifiedUtc = new DateTimeOffset(2026, 11, 14, 17, 0, 0, TimeSpan.Zero)
            .AddTicks(ticksFromVietnamMidnight)
            .ToOffset(TimeSpan.FromHours(offsetHours));
        var expectedAnchorVn = new DateOnly(2026, 11, expectedDay);
        var expectedNextDate = expectedAnchorVn.AddDays(5);

        _contextLoader.NextResult = Result.Success(BuildContext(
            season,
            _ownerId,
            activeStage.Id,
            recAction.Id,
            _todayVn,
            latestVerifiedAtUtc: latestVerifiedUtc));

        var command = new AdjustCarePlanCommand(
            season.Id,
            recAction.Id,
            "Water every 5 days",
            "Adjust irrigation cycle",
            _todayVn,
            5,
            null,
            Convert.ToBase64String(_initialRowVersion));

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_timeProvider.ReadCount, Is.EqualTo(1));
            Assert.That(_contextLoader.ParentMarkedModified, Is.True);

            var dto = result.Value;
            Assert.That(dto.CropSeasonId, Is.EqualTo(season.Id));
            Assert.That(dto.CareActionId, Is.EqualTo(recAction.Id));
            Assert.That(dto.TargetStageId, Is.EqualTo(activeStage.Id));
            Assert.That(dto.OriginalRule, Is.EqualTo("Watering: every 7 day(s) (Morning drip)"));
            Assert.That(dto.AdjustedRule, Is.EqualTo("Water every 5 days"));
            Assert.That(dto.Reason, Is.EqualTo("Adjust irrigation cycle"));
            Assert.That(dto.EffectiveDate, Is.EqualTo(_todayVn));
            Assert.That(dto.NewCycleIntervalDays, Is.EqualTo(5));
            Assert.That(dto.NewOneTimeDate, Is.Null);
            Assert.That(dto.Status, Is.EqualTo("Applied"));
            Assert.That(dto.AppliedAt, Is.EqualTo(_nowUtc));
            Assert.That(dto.AnchorVerifiedDate, Is.EqualTo(expectedAnchorVn));
            Assert.That(dto.AppliedExpectedDate, Is.EqualTo(expectedNextDate));
            Assert.That(activeStage.ExpectedCares.First(e => e.CareActionId == recAction.Id).ExpectedDate, Is.EqualTo(expectedNextDate));

            Assert.That(_historyRepo.Histories, Has.Count.EqualTo(1));
            var audit = _historyRepo.Histories[0];
            Assert.That(audit.EntityType, Is.EqualTo("CropSeason"));
            Assert.That(audit.EntityId, Is.EqualTo(season.Id));
            Assert.That(audit.Action, Is.EqualTo("Update"));
            Assert.That(audit.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(audit.ChangedBy, Is.EqualTo(_ownerId));
            Assert.That(audit.ChangedAt, Is.EqualTo(_nowUtc));
            Assert.That(audit.ClientIp, Is.EqualTo("10.20.30.40"));
            Assert.That(audit.Reason, Is.EqualTo("Adjust irrigation cycle"));
            Assert.That(audit.ChangedFields, Is.EqualTo("CarePlanAdjustments,ExpectedCares"));
        });
    }

    [Test]
    public async Task Handle_Recurring_Q2a_WhenLatestVerifiedUtcIsNull_UsesStageStartAndNullAnchor()
    {
        var (season, activeStage, recAction, _) = CreateOwnedSeason(_ownerId);
        _contextLoader.NextResult = Result.Success(BuildContext(
            season,
            _ownerId,
            activeStage.Id,
            recAction.Id,
            _todayVn,
            latestVerifiedAtUtc: null));

        var command = new AdjustCarePlanCommand(
            season.Id,
            recAction.Id,
            "Water every 4 days",
            "No verified task yet",
            _todayVn,
            4,
            null,
            Convert.ToBase64String(_initialRowVersion));

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.Status, Is.EqualTo("Applied"));
            Assert.That(result.Value.AnchorVerifiedDate, Is.Null);
            Assert.That(result.Value.AppliedExpectedDate, Is.EqualTo(_seasonStart));
            Assert.That(result.Value.AppliedAt, Is.EqualTo(_nowUtc));
            Assert.That(activeStage.ExpectedCares.First(e => e.CareActionId == recAction.Id).ExpectedDate, Is.EqualTo(_seasonStart));
        });
    }

    [Test]
    public async Task Handle_Recurring_Q2b_PreservesOverdueRecalculatedDateWithoutClamp()
    {
        var (season, activeStage, recAction, _) = CreateOwnedSeason(_ownerId);
        // Verified 2026-11-05 VN + 3 days = 2026-11-08 < effectiveDate 2026-11-18
        var latestVerifiedUtc = new DateTimeOffset(2026, 11, 5, 3, 0, 0, TimeSpan.Zero);
        var expectedOverdueDate = new DateOnly(2026, 11, 8);

        _contextLoader.NextResult = Result.Success(BuildContext(
            season,
            _ownerId,
            activeStage.Id,
            recAction.Id,
            _todayVn,
            latestVerifiedAtUtc: latestVerifiedUtc));

        var command = new AdjustCarePlanCommand(
            season.Id,
            recAction.Id,
            "Water every 3 days",
            "Urgent overdue check",
            _todayVn,
            3,
            null,
            Convert.ToBase64String(_initialRowVersion));

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.AppliedExpectedDate, Is.EqualTo(expectedOverdueDate));
            Assert.That(activeStage.ExpectedCares.First(e => e.CareActionId == recAction.Id).ExpectedDate, Is.EqualTo(expectedOverdueDate));
        });
    }

    [Test]
    public async Task Handle_OneTime_ValidDate_UpdatesExpectedCareAndDoesNotTouchCareTasks()
    {
        var (season, activeStage, _, oneTimeAction) = CreateOwnedSeason(_ownerId);
        var newOneTimeDate = _todayVn.AddDays(15);

        _contextLoader.NextResult = Result.Success(BuildContext(
            season,
            _ownerId,
            activeStage.Id,
            oneTimeAction.Id,
            _todayVn));

        var command = new AdjustCarePlanCommand(
            season.Id,
            oneTimeAction.Id,
            "Prune on new milestone date",
            "Weather delay",
            _todayVn,
            null,
            newOneTimeDate,
            Convert.ToBase64String(_initialRowVersion));

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.Status, Is.EqualTo("Applied"));
            Assert.That(result.Value.NewOneTimeDate, Is.EqualTo(newOneTimeDate));
            Assert.That(result.Value.AppliedExpectedDate, Is.EqualTo(newOneTimeDate));
            Assert.That(result.Value.AnchorVerifiedDate, Is.Null);
            Assert.That(result.Value.OriginalRule, Is.EqualTo("Pruning: one-time (After harvest) - Sanitize shears"));
            Assert.That(activeStage.ExpectedCares.First(e => e.CareActionId == oneTimeAction.Id).ExpectedDate, Is.EqualTo(newOneTimeDate));
        });
    }

    [Test]
    public async Task Handle_InstructionsOnly_PreservesExpectedDateAndAppliesReceipt()
    {
        var (season, activeStage, recAction, _) = CreateOwnedSeason(_ownerId);
        var initialExpectedDate = activeStage.ExpectedCares.First(e => e.CareActionId == recAction.Id).ExpectedDate;

        _contextLoader.NextResult = Result.Success(BuildContext(
            season,
            _ownerId,
            activeStage.Id,
            recAction.Id,
            _todayVn));

        var command = new AdjustCarePlanCommand(
            season.Id,
            recAction.Id,
            "Use drip irrigation with organic nutrients",
            "Instructions update only",
            _todayVn,
            null,
            null,
            Convert.ToBase64String(_initialRowVersion));

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.Status, Is.EqualTo("Applied"));
            Assert.That(result.Value.AppliedExpectedDate, Is.EqualTo(initialExpectedDate));
            Assert.That(result.Value.AnchorVerifiedDate, Is.Null);
            Assert.That(activeStage.ExpectedCares.First(e => e.CareActionId == recAction.Id).ExpectedDate, Is.EqualTo(initialExpectedDate));
        });
    }

    [Test]
    public async Task Handle_FutureEffectiveDate_RemainsPendingWithoutMutatingExpectedCare()
    {
        var (season, activeStage, recAction, _) = CreateOwnedSeason(_ownerId);
        var initialExpectedDate = activeStage.ExpectedCares.First(e => e.CareActionId == recAction.Id).ExpectedDate;
        var futureDate = _todayVn.AddDays(10);

        _contextLoader.NextResult = Result.Success(BuildContext(
            season,
            _ownerId,
            activeStage.Id,
            recAction.Id,
            futureDate,
            observedOriginalRule: "Water every 5 days"));

        var command = new AdjustCarePlanCommand(
            season.Id,
            recAction.Id,
            "Water every 3 days",
            "Scheduled future change",
            futureDate,
            3,
            null,
            Convert.ToBase64String(_initialRowVersion));

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.Status, Is.EqualTo("Pending"));
            Assert.That(result.Value.OriginalRule, Is.EqualTo("Water every 5 days"));
            Assert.That(result.Value.AppliedAt, Is.Null);
            Assert.That(result.Value.AppliedExpectedDate, Is.Null);
            Assert.That(result.Value.AnchorVerifiedDate, Is.Null);
            Assert.That(activeStage.ExpectedCares.First(e => e.CareActionId == recAction.Id).ExpectedDate, Is.EqualTo(initialExpectedDate));
            Assert.That(_historyRepo.Histories, Has.Count.EqualTo(1));
            Assert.That(_historyRepo.Histories[0].ChangedFields, Is.EqualTo("CarePlanAdjustments"));
        });
    }

    [Test]
    public async Task Handle_WrongRecurrencePayload_OrOutOfBoundsDate_FailsWithoutMutatingOrAuditing()
    {
        var (season, activeStage, recAction, oneTimeAction) = CreateOwnedSeason(_ownerId);

        _contextLoader.NextResult = Result.Success(BuildContext(
            season,
            _ownerId,
            activeStage.Id,
            recAction.Id,
            _todayVn));

        var wrongRecurring = new AdjustCarePlanCommand(
            season.Id,
            recAction.Id,
            "Invalid one-time date on recurring",
            "Wrong type",
            _todayVn,
            null,
            _todayVn.AddDays(5),
            Convert.ToBase64String(_initialRowVersion));

        var recurringResult = await CreateHandler().Handle(wrongRecurring, CancellationToken.None);

        _contextLoader.NextResult = Result.Success(BuildContext(
            season,
            _ownerId,
            activeStage.Id,
            oneTimeAction.Id,
            _todayVn));

        var wrongOneTime = new AdjustCarePlanCommand(
            season.Id,
            oneTimeAction.Id,
            "Invalid cycle on one-time",
            "Wrong type",
            _todayVn,
            5,
            null,
            Convert.ToBase64String(_initialRowVersion));

        var oneTimeResult = await CreateHandler().Handle(wrongOneTime, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(recurringResult.IsFailure, Is.True);
            Assert.That(recurringResult.Error, Is.EqualTo(CropSeasonErrors.OneTimeDateNotAllowedForRecurring));
            Assert.That(oneTimeResult.IsFailure, Is.True);
            Assert.That(oneTimeResult.Error, Is.EqualTo(CropSeasonErrors.CycleIntervalNotAllowedForOneTime));
            Assert.That(_contextLoader.ParentMarkedModified, Is.False);
            Assert.That(_historyRepo.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_DuplicateSameEffectiveDate_TakesPrecedenceOverBackdateAndFailed()
    {
        var (season, activeStage, recAction, _) = CreateOwnedSeason(_ownerId);
        _contextLoader.NextResult = Result.Success(BuildContext(
            season,
            _ownerId,
            activeStage.Id,
            recAction.Id,
            _todayVn,
            hasDuplicate: true,
            hasAppliedAtOrAfter: true,
            hasBlockingFailed: true));

        var command = new AdjustCarePlanCommand(
            season.Id,
            recAction.Id,
            "Water every 3 days",
            "Duplicate date",
            _todayVn,
            3,
            null,
            Convert.ToBase64String(_initialRowVersion));

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(CropSeasonErrors.AdjustmentAlreadyExistsForDate));
            Assert.That(_contextLoader.ParentMarkedModified, Is.False);
            Assert.That(_historyRepo.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_BackdatedToApplied_ReturnsBackdatedAdjustmentConflict()
    {
        var (season, activeStage, recAction, _) = CreateOwnedSeason(_ownerId);
        _contextLoader.NextResult = Result.Success(BuildContext(
            season,
            _ownerId,
            activeStage.Id,
            recAction.Id,
            _todayVn,
            hasAppliedAtOrAfter: true));

        var command = new AdjustCarePlanCommand(
            season.Id,
            recAction.Id,
            "Water every 3 days",
            "Backdated insert",
            _todayVn,
            3,
            null,
            Convert.ToBase64String(_initialRowVersion));

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(CropSeasonErrors.BackdatedAdjustmentConflict));
            Assert.That(_contextLoader.ParentMarkedModified, Is.False);
            Assert.That(_historyRepo.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_BlockedByFailedPredecessor_ReturnsAdjustmentChainBlocked()
    {
        var (season, activeStage, recAction, _) = CreateOwnedSeason(_ownerId);
        _contextLoader.NextResult = Result.Success(BuildContext(
            season,
            _ownerId,
            activeStage.Id,
            recAction.Id,
            _todayVn,
            hasBlockingFailed: true));

        var command = new AdjustCarePlanCommand(
            season.Id,
            recAction.Id,
            "Water every 3 days",
            "Blocked chain",
            _todayVn,
            3,
            null,
            Convert.ToBase64String(_initialRowVersion));

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(CropSeasonErrors.AdjustmentChainBlocked));
            Assert.That(_contextLoader.ParentMarkedModified, Is.False);
            Assert.That(_historyRepo.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_BacklogExceeds50OlderPending_ReturnsAdjustmentBacklogPending()
    {
        var (season, activeStage, recAction, _) = CreateOwnedSeason(_ownerId);
        _contextLoader.NextResult = Result.Success(BuildContext(
            season,
            _ownerId,
            activeStage.Id,
            recAction.Id,
            _todayVn,
            olderPendingCount: 51));

        var command = new AdjustCarePlanCommand(
            season.Id,
            recAction.Id,
            "Water every 3 days",
            "Backlog overflow",
            _todayVn,
            3,
            null,
            Convert.ToBase64String(_initialRowVersion));

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(CropSeasonErrors.AdjustmentBacklogPending));
            Assert.That(_contextLoader.ParentMarkedModified, Is.False);
            Assert.That(_historyRepo.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_AtomicDrainUpTo50OlderPending_AppliesChronologicallyAndRecordsAudit()
    {
        var (season, activeStage, recAction, _) = CreateOwnedSeason(_ownerId);
        var olderPending = season.AdjustCarePlan(
            recAction.Id,
            "Watering: every 7 day(s) (Morning drip)",
            "Water every 5 days",
            "Older pending",
            _todayVn.AddDays(-3),
            asOfDate: _todayVn.AddDays(-5),
            nowUtc: _nowUtc.AddDays(-5),
            newCycleIntervalDays: 5,
            targetStageId: activeStage.Id).Value;

        var latestVerifiedUtc = new DateTimeOffset(2026, 11, 16, 10, 0, 0, TimeSpan.Zero); // 2026-11-16 VN
        _contextLoader.NextResult = Result.Success(BuildContext(
            season,
            _ownerId,
            activeStage.Id,
            recAction.Id,
            _todayVn,
            latestVerifiedAtUtc: latestVerifiedUtc,
            observedOriginalRule: "Water every 5 days",
            olderPendingCount: 1));

        var command = new AdjustCarePlanCommand(
            season.Id,
            recAction.Id,
            "Water every 3 days",
            "Immediate apply drains older pending",
            _todayVn,
            3,
            null,
            Convert.ToBase64String(_initialRowVersion));

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(olderPending.Status, Is.EqualTo(CarePlanAdjustmentStatus.Applied));
            Assert.That(olderPending.AppliedAt, Is.EqualTo(_nowUtc));
            Assert.That(olderPending.AppliedExpectedDate, Is.EqualTo(new DateOnly(2026, 11, 21)));

            Assert.That(result.Value.Status, Is.EqualTo("Applied"));
            Assert.That(result.Value.OriginalRule, Is.EqualTo("Water every 5 days"));
            Assert.That(result.Value.AppliedExpectedDate, Is.EqualTo(new DateOnly(2026, 11, 19)));
            Assert.That(activeStage.ExpectedCares.First(e => e.CareActionId == recAction.Id).ExpectedDate, Is.EqualTo(new DateOnly(2026, 11, 19)));

            Assert.That(_historyRepo.Histories, Has.Count.EqualTo(1));
            using var doc = JsonDocument.Parse(_historyRepo.Histories[0].NewValues!);
            Assert.That(doc.RootElement.GetProperty("drainedAdjustmentIds").GetArrayLength(), Is.EqualTo(1));
            Assert.That(doc.RootElement.GetProperty("drainedAdjustmentIds")[0].GetGuid(), Is.EqualTo(olderPending.Id));
        });
    }

    [Test]
    public void Handle_CancellationRequested_ThrowsOperationCanceledExceptionWithoutMutating()
    {
        var (season, activeStage, recAction, _) = CreateOwnedSeason(_ownerId);
        _contextLoader.NextResult = Result.Success(BuildContext(
            season,
            _ownerId,
            activeStage.Id,
            recAction.Id,
            _todayVn));

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var command = new AdjustCarePlanCommand(
            season.Id,
            recAction.Id,
            "Water every 3 days",
            "Cancelled request",
            _todayVn,
            3,
            null,
            Convert.ToBase64String(_initialRowVersion));

        Assert.That(
            async () => await CreateHandler().Handle(command, cts.Token),
            Throws.InstanceOf<OperationCanceledException>());
        Assert.That(_contextLoader.ParentMarkedModified, Is.False);
        Assert.That(_historyRepo.Histories, Is.Empty);
    }

    [Test]
    public async Task Handle_LazyNewRowVersionProvider_ReflectsPostCommitRowVersionWithoutCallingSaveChanges()
    {
        var (season, activeStage, recAction, _) = CreateOwnedSeason(_ownerId);
        _contextLoader.NextResult = Result.Success(BuildContext(
            season,
            _ownerId,
            activeStage.Id,
            recAction.Id,
            _todayVn));

        var command = new AdjustCarePlanCommand(
            season.Id,
            recAction.Id,
            "Water every 3 days",
            "Lazy token check",
            _todayVn,
            3,
            null,
            Convert.ToBase64String(_initialRowVersion));

        var result = await CreateHandler().Handle(command, CancellationToken.None);
        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.NewRowVersion, Is.EqualTo(Convert.ToBase64String(_initialRowVersion)));

        // Simulate UnitOfWorkBehaviour SaveChangesAsync updating RowVersion after handler returns
        SetRowVersion(season, _committedRowVersion);
        Assert.That(result.Value.NewRowVersion, Is.EqualTo(Convert.ToBase64String(_committedRowVersion)));
    }

    [Test]
    public async Task Handle_ContextMissingBoundedLoadProof_FailsClosedWithoutMutating()
    {
        var (season, activeStage, recAction, _) = CreateOwnedSeason(_ownerId);
        _contextLoader.NextResult = Result.Success(BuildContext(
            season,
            _ownerId,
            activeStage.Id,
            recAction.Id,
            _todayVn,
            pendingLoadLimit: 10)); // below required 51

        var command = new AdjustCarePlanCommand(
            season.Id,
            recAction.Id,
            "Water every 3 days",
            "Insufficient load proof",
            _todayVn,
            3,
            null,
            Convert.ToBase64String(_initialRowVersion));

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(CropSeasonErrors.InvalidAdjustmentPayload));
            Assert.That(_contextLoader.ParentMarkedModified, Is.False);
            Assert.That(_historyRepo.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_DirectCallWithMissingEffectiveDateOrReason_FailsWithoutCallingLoader()
    {
        var missingDateCommand = new AdjustCarePlanCommand(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Water every 3 days",
            "Valid reason",
            null,
            3,
            null,
            Convert.ToBase64String(_initialRowVersion));

        var missingReasonCommand = missingDateCommand with
        {
            EffectiveDate = _todayVn,
            Reason = "   "
        };

        var dateResult = await CreateHandler().Handle(missingDateCommand, CancellationToken.None);
        var reasonResult = await CreateHandler().Handle(missingReasonCommand, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(dateResult.IsFailure, Is.True);
            Assert.That(dateResult.Error, Is.EqualTo(CropSeasonErrors.InvalidDates));
            Assert.That(reasonResult.IsFailure, Is.True);
            Assert.That(reasonResult.Error, Is.EqualTo(CropSeasonErrors.AdjustmentReasonRequired));
            Assert.That(_contextLoader.CallCount, Is.EqualTo(0));
            Assert.That(_historyRepo.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_ServerDerivesOriginalRule_IgnoresFutureAdjustmentsAndUsesPredecessorOrBaseline()
    {
        var (season, activeStage, recAction, _) = CreateOwnedSeason(_ownerId);
        // Future adjustment after _todayVn must NOT become OriginalRule for _todayVn
        season.AdjustCarePlan(
            recAction.Id,
            "Watering: every 7 day(s) (Morning drip)",
            "Future rule every 2 days",
            "Future scheduled",
            _todayVn.AddDays(15),
            asOfDate: _todayVn,
            nowUtc: _nowUtc,
            newCycleIntervalDays: 2,
            targetStageId: activeStage.Id);

        _contextLoader.NextResult = Result.Success(BuildContext(
            season,
            _ownerId,
            activeStage.Id,
            recAction.Id,
            _todayVn,
            observedOriginalRule: null));

        var command = new AdjustCarePlanCommand(
            season.Id,
            recAction.Id,
            "Water every 4 days",
            "Current adjustment",
            _todayVn,
            4,
            null,
            Convert.ToBase64String(_initialRowVersion));

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.OriginalRule, Is.EqualTo("Watering: every 7 day(s) (Morning drip)"));
        });
    }

    private sealed class FakeAdjustCarePlanContextLoader : IAdjustCarePlanContextLoader
    {
        public Result<AdjustCarePlanContext>? NextResult { get; set; }
        public int CallCount { get; private set; }
        public Guid LastOwnerId { get; private set; }
        public bool ParentMarkedModified { get; private set; }

        public Task<Result<AdjustCarePlanContext>> LoadForAdjustmentAsync(
            Guid cropSeasonId,
            Guid ownerId,
            Guid careActionId,
            DateOnly effectiveDate,
            byte[] originalRowVersion,
            int maxPendingToLoad = IAdjustCarePlanContextLoader.BoundedPendingTakeLimit,
            CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            CallCount++;
            LastOwnerId = ownerId;
            return Task.FromResult(NextResult ?? Result.Failure<AdjustCarePlanContext>(CropSeasonErrors.NotFound(cropSeasonId)));
        }

        public void MarkParentModified(CropSeason season)
        {
            ParentMarkedModified = true;
        }
    }
}
