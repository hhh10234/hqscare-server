using System.Globalization;
using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.CropSeasons;
using HQSCare.Application.Features.CropSeasons.Commands.ReviewCropSeasonStage;
using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Application.Features.CropSeasons.Queries.GetCropSeasonsPaged;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using Microsoft.Extensions.Time.Testing;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.CropSeasons;

[TestFixture]
public sealed class ReviewCropSeasonStageCommandHandlerTests
{
    private static readonly GeometryFactory GeometryFactory = new(new PrecisionModel(), 4326);
    private static readonly DateOnly SeasonStart = new(2026, 10, 1);
    private static readonly DateOnly SeasonEnd = new(2027, 2, 28);
    private static readonly DateOnly ReviewDate = new(2026, 11, 10);
    private static readonly DateTimeOffset NowUtcPlus7 = new(2026, 11, 10, 9, 30, 0, TimeSpan.FromHours(7));
    private static readonly byte[] TokenV1 = [1, 0, 0, 0, 0, 0, 0, 1];
    private static readonly byte[] TokenV2 = [1, 0, 0, 0, 0, 0, 0, 2];

    private Guid _ownerId;
    private Guid _foreignOwnerId;
    private Guid _varietyId;

    private MemberOrchard _orchard = null!;
    private Zone _zone = null!;
    private VarietyLifecycle _baselineV1 = null!;
    private LifecycleStage _lifecycleStage = null!;
    private SeasonalStage _seasonalStage1 = null!;
    private SeasonalStage _seasonalStage2 = null!;
    private SeasonalStage _seasonalStage3 = null!;
    private CareAction _stage2RecurringAction = null!;
    private CareAction _stage2OneTimePrune = null!;
    private CareAction _stage2OneTimeSpray = null!;
    private CareAction _stage3RecurringAction = null!;

    private CropSeason _season = null!;
    private CropSeasonStage _stage1 = null!;
    private CropSeasonStage _stage2 = null!;
    private CropSeasonStage _stage3 = null!;

    private FakeReviewCropSeasonRepository _cropSeasonRepo = null!;
    private FakeReviewCropSeasonQueries _cropSeasonQueries = null!;
    private FakeStageLockTransactionManager _stageLockTransactionManager = null!;
    private FakeChangeHistoryRepository _historyRepo = null!;
    private FakeCurrentUser _currentUser = null!;
    private FakeTimeProvider _timeProvider = null!;
    private FakeClientIpProvider _clientIpProvider = null!;

    [SetUp]
    public void SetUp()
    {
        _ownerId = Guid.NewGuid();
        _foreignOwnerId = Guid.NewGuid();
        _varietyId = Guid.NewGuid();

        _orchard = MemberOrchard.Create("Vườn Cam Sành", "Cần Thơ", ownerId: _ownerId);

        _zone = Zone.Create(_orchard.Id, "Khu A", CreatePolygon(105.71, 10.01, 105.73, 10.03));
        SetProperty(_zone, nameof(Zone.MemberOrchard), _orchard);

        _baselineV1 = VarietyLifecycle.Create(_orchard.Id, _varietyId, SeasonStart.AddMonths(-2), 1).Value;
        _lifecycleStage = _baselineV1.AddLifecycleStage(1, "Kinh doanh", "Giai đoạn cho trái").Value;

        _seasonalStage1 = _lifecycleStage.AddSeasonalStage(1, "Ra đọt").Value;
        _ = _seasonalStage1.AddCareAction("Tưới nước", CareActionRecurrence.Recurring, 7, null).Value;

        _seasonalStage2 = _lifecycleStage.AddSeasonalStage(2, "Ra hoa").Value;
        _stage2RecurringAction = _seasonalStage2.AddCareAction("Bón phân thúc hoa", CareActionRecurrence.Recurring, 14, null).Value;
        _stage2OneTimePrune = _seasonalStage2.AddCareAction("Tỉa cành tạo tán", CareActionRecurrence.OneTime, null, "Đầu giai đoạn ra hoa").Value;
        _stage2OneTimeSpray = _seasonalStage2.AddCareAction("Phun phòng nấm", CareActionRecurrence.OneTime, null, "Giữa giai đoạn ra hoa").Value;

        _seasonalStage3 = _lifecycleStage.AddSeasonalStage(3, "Đậu trái").Value;
        _stage3RecurringAction = _seasonalStage3.AddCareAction("Kiểm tra rụng trái", CareActionRecurrence.Recurring, 5, null).Value;

        _season = CropSeason.Create(
            _zone.Id,
            _varietyId,
            _lifecycleStage.Id,
            _baselineV1.Id,
            _seasonalStage1.Id,
            "Vụ Đông Xuân 2026",
            SeasonStart,
            SeasonEnd,
            _baselineV1,
            _zone).Value;

        var expectedReviewDates = new Dictionary<Guid, DateOnly>
        {
            [_seasonalStage1.Id] = new(2026, 11, 10),
            [_seasonalStage2.Id] = new(2026, 12, 20),
            [_seasonalStage3.Id] = new(2027, 2, 1)
        };

        var applyResult = _season.ApplyCarePlan(_baselineV1, SeasonStart, null, expectedReviewDates);
        Assert.That(applyResult.IsSuccess, Is.True);

        SetRowVersion(_season, TokenV1);

        var orderedStages = _season.Stages.OrderBy(s => s.StageOrder).ToList();
        _stage1 = orderedStages[0];
        _stage2 = orderedStages[1];
        _stage3 = orderedStages[2];

        _cropSeasonRepo = new FakeReviewCropSeasonRepository([_season]);
        _cropSeasonQueries = new FakeReviewCropSeasonQueries();
        _stageLockTransactionManager = new FakeStageLockTransactionManager();
        _historyRepo = new FakeChangeHistoryRepository();
        _currentUser = new FakeCurrentUser(_ownerId, roles: [HQSCare.Domain.Constants.Roles.CooperativeRepresentative]);
        _timeProvider = new FakeTimeProvider(NowUtcPlus7);
        _clientIpProvider = new FakeClientIpProvider("10.20.30.40");
    }

    private ReviewCropSeasonStageCommandHandler CreateHandler() =>
        new(
            _cropSeasonRepo,
            _cropSeasonQueries,
            _stageLockTransactionManager,
            _historyRepo,
            _currentUser,
            _timeProvider,
            _clientIpProvider);

    private ReviewCropSeasonStageCommand CreateKeepCommand(
        DateOnly? reviewDate = null,
        DateOnly? nextReviewDate = null,
        string? fieldObservations = "Lá non phát triển tốt, tiếp tục theo dõi.",
        string? reason = "Chưa đạt tỷ lệ phân hóa mầm hoa.",
        IReadOnlyDictionary<Guid, DateOnly>? nextStageOneTimeDates = null,
        byte[]? rowVersion = null) =>
        new(
            Id: _season.Id,
            StageId: _stage1.Id,
            ReviewDate: reviewDate ?? ReviewDate,
            FieldObservations: fieldObservations,
            Decision: "Keep",
            Reason: reason,
            NextReviewDate: nextReviewDate ?? ReviewDate.AddDays(10),
            NextStageOneTimeDates: nextStageOneTimeDates,
            RowVersion: Convert.ToBase64String(rowVersion ?? TokenV1));

    private ReviewCropSeasonStageCommand CreateTransitionCommand(
        Guid? stageId = null,
        DateOnly? reviewDate = null,
        string? fieldObservations = "Đạt chuẩn chuyển sang giai đoạn ra hoa.",
        string? reason = "Đọt già đồng loạt, chuyển giai đoạn.",
        DateOnly? nextReviewDate = null,
        IReadOnlyDictionary<Guid, DateOnly>? nextStageOneTimeDates = null,
        byte[]? rowVersion = null) =>
        new(
            Id: _season.Id,
            StageId: stageId ?? _stage1.Id,
            ReviewDate: reviewDate ?? ReviewDate,
            FieldObservations: fieldObservations,
            Decision: "Transition",
            Reason: reason,
            NextReviewDate: nextReviewDate,
            NextStageOneTimeDates: nextStageOneTimeDates ?? ValidStage2OneTimeDates(),
            RowVersion: Convert.ToBase64String(rowVersion ?? TokenV1));

    private Dictionary<Guid, DateOnly> ValidStage2OneTimeDates() =>
        new()
        {
            [_stage2OneTimePrune.Id] = ReviewDate.AddDays(2),
            [_stage2OneTimeSpray.Id] = ReviewDate.AddDays(7)
        };

    // UT-CSR-010: Existence, Ownership & Stage Membership

    [Test]
    public async Task Handle_WhenSeasonMissing_ReturnsCropSeasonNotFoundWithoutLockOrMutation()
    {
        var missingId = Guid.NewGuid();
        var command = CreateKeepCommand() with { Id = missingId };

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CropSeasonErrors.NotFoundCode));
            Assert.That(_stageLockTransactionManager.BeginCalls, Is.Empty);
            Assert.That(_cropSeasonRepo.TrackStageReviewCalls, Is.EqualTo(0));
            Assert.That(_historyRepo.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_WhenForeignOwnerWithStaleTokenAndMissingStage_ReturnsForbiddenFirst()
    {
        _currentUser = new FakeCurrentUser(_foreignOwnerId);
        var command = CreateKeepCommand(rowVersion: TokenV2) with { StageId = Guid.NewGuid() };

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo("Auth.Forbidden"));
            Assert.That(_stageLockTransactionManager.BeginCalls, Is.Empty);
            Assert.That(_cropSeasonRepo.TrackStageReviewCalls, Is.EqualTo(0));
            Assert.That(_historyRepo.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_WhenStageDoesNotBelongToSeason_ReturnsStageNotFoundWithoutMutation()
    {
        var command = CreateKeepCommand() with { StageId = Guid.NewGuid() };

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CropSeasonErrors.StageNotFound.Code));
            Assert.That(_stage1.Status, Is.EqualTo(CropSeasonStageStatus.Active));
            Assert.That(_stage1.Reviews, Is.Empty);
            Assert.That(_cropSeasonRepo.TrackStageReviewCalls, Is.EqualTo(0));
            Assert.That(_historyRepo.Histories, Is.Empty);
        });
    }

    // UT-CSR-011: State & ReviewDate Resource Bounds

    [Test]
    public async Task Handle_WhenSeasonClosed_ReturnsSeasonNotActiveBeforeStageAndDateChecks()
    {
        SetProperty(_season, nameof(CropSeason.Status), CropSeasonStatus.Closed);
        var command = CreateTransitionCommand(stageId: _stage2.Id, reviewDate: SeasonStart.AddDays(-5));

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CropSeasonErrors.SeasonNotActive.Code));
            Assert.That(_cropSeasonRepo.TrackStageReviewCalls, Is.EqualTo(0));
            Assert.That(_historyRepo.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_WhenTargetStageIsClosed_ReturnsInvalidStageTransition()
    {
        SetProperty(_stage1, nameof(CropSeasonStage.Status), CropSeasonStageStatus.Closed);

        var result = await CreateHandler().Handle(CreateKeepCommand(), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CropSeasonErrors.InvalidStageTransition.Code));
            Assert.That(_cropSeasonRepo.TrackStageReviewCalls, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task Handle_WhenTargetStageIsNotStarted_ReturnsInvalidStageTransition()
    {
        var result = await CreateHandler().Handle(
            CreateTransitionCommand(stageId: _stage2.Id),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CropSeasonErrors.InvalidStageTransition.Code));
            Assert.That(_cropSeasonRepo.TrackStageReviewCalls, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task Handle_WhenActiveStageStartDateIsNull_ReturnsInvalidDates()
    {
        SetProperty(_stage1, nameof(CropSeasonStage.StartDate), null);

        var result = await CreateHandler().Handle(CreateKeepCommand(), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CropSeasonErrors.InvalidDates.Code));
            Assert.That(_cropSeasonRepo.TrackStageReviewCalls, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task Handle_WhenReviewDatePrecedesStageStartDate_FailsFastWithInvalidDatesBeforeTaskGate()
    {
        _cropSeasonQueries.HasUnfinishedTasksResult = true;
        var invalidMap = new Dictionary<Guid, DateOnly> { [Guid.NewGuid()] = ReviewDate };

        var beforeStartResult = await CreateHandler().Handle(
            CreateTransitionCommand(reviewDate: SeasonStart.AddDays(-1), nextStageOneTimeDates: invalidMap),
            CancellationToken.None);

        var minValueResult = await CreateHandler().Handle(
            CreateTransitionCommand(reviewDate: DateOnly.MinValue, nextStageOneTimeDates: invalidMap),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(beforeStartResult.IsFailure, Is.True);
            Assert.That(beforeStartResult.Error.Code, Is.EqualTo(CropSeasonErrors.InvalidDates.Code));
            Assert.That(minValueResult.IsFailure, Is.True);
            Assert.That(minValueResult.Error.Code, Is.EqualTo(CropSeasonErrors.InvalidDates.Code));
            Assert.That(_cropSeasonQueries.HasUnfinishedTasksCallCount, Is.EqualTo(0));
            Assert.That(_cropSeasonRepo.TrackStageReviewCalls, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task Handle_WhenReviewDateExceedsSeasonEndDate_ReturnsInvalidDates()
    {
        var result = await CreateHandler().Handle(
            CreateTransitionCommand(reviewDate: SeasonEnd.AddDays(1)),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CropSeasonErrors.InvalidDates.Code));
            Assert.That(_cropSeasonQueries.HasUnfinishedTasksCallCount, Is.EqualTo(0));
            Assert.That(_cropSeasonRepo.TrackStageReviewCalls, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task Handle_WhenReviewDateEqualsLowerAndUpperBoundaries_Succeeds()
    {
        var keepLowerBoundary = await CreateHandler().Handle(
            CreateKeepCommand(reviewDate: SeasonStart, nextReviewDate: SeasonStart.AddDays(1)),
            CancellationToken.None);

        var transitionUpperBoundary = await CreateHandler().Handle(
            CreateTransitionCommand(
                reviewDate: SeasonEnd,
                nextStageOneTimeDates: new Dictionary<Guid, DateOnly>
                {
                    [_stage2OneTimePrune.Id] = SeasonEnd,
                    [_stage2OneTimeSpray.Id] = SeasonEnd
                }),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(keepLowerBoundary.IsSuccess, Is.True);
            Assert.That(transitionUpperBoundary.IsSuccess, Is.True);
            Assert.That(_stage2.Status, Is.EqualTo(CropSeasonStageStatus.Active));
            Assert.That(_stage2.StartDate, Is.EqualTo(SeasonEnd));
        });
    }

    // UT-CSR-012: Next-Stage Selection & Pinned Baseline Integrity

    [Test]
    public async Task Handle_Transition_SkipsIntermediateClosedStageAndActivatesLowestNotStartedByStageOrder()
    {
        SetProperty(_stage2, nameof(CropSeasonStage.Status), CropSeasonStageStatus.Closed);

        var stage4Seasonal = _lifecycleStage.AddSeasonalStage(4, "Thu hoạch").Value;
        _season.AddStage(stage4Seasonal.Id, 4, "Thu hoạch", new DateOnly(2027, 2, 20));

        var command = CreateTransitionCommand() with { NextStageOneTimeDates = null };

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_stage1.Status, Is.EqualTo(CropSeasonStageStatus.Closed));
            Assert.That(_stage2.Status, Is.EqualTo(CropSeasonStageStatus.Closed));
            Assert.That(_stage3.Status, Is.EqualTo(CropSeasonStageStatus.Active));
            Assert.That(result.Value.NextActivatedStage?.StageId, Is.EqualTo(_stage3.Id));
            Assert.That(result.Value.NextActivatedStage?.StageOrder, Is.EqualTo(3));
        });
    }

    [Test]
    public async Task Handle_Transition_WhenBaselineLifecycleIsNull_ReturnsBaselineLifecycleRequired()
    {
        SetProperty(_season, nameof(CropSeason.BaselineLifecycle), null);
        var bogusMap = new Dictionary<Guid, DateOnly> { [Guid.NewGuid()] = ReviewDate.AddDays(1) };

        // Also verifies pinned-baseline validation precedes map validation (h)
        var result = await CreateHandler().Handle(
            CreateTransitionCommand(nextStageOneTimeDates: bogusMap),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CropSeasonErrors.BaselineLifecycleRequired.Code));
            Assert.That(_cropSeasonRepo.TrackStageReviewCalls, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task Handle_Transition_WhenBaselineLifecycleIdMismatches_ReturnsBaselineLifecycleMismatch()
    {
        var otherBaseline = VarietyLifecycle.Create(_orchard.Id, _varietyId, SeasonStart, 2).Value;
        SetProperty(_season, nameof(CropSeason.BaselineLifecycle), otherBaseline);

        var result = await CreateHandler().Handle(CreateTransitionCommand(), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CropSeasonErrors.BaselineLifecycleMismatch.Code));
            Assert.That(_cropSeasonRepo.TrackStageReviewCalls, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task Handle_Transition_WhenCurrentLifecycleStageMissingInBaseline_ReturnsLifecycleStageNotFound()
    {
        SetProperty(_season, nameof(CropSeason.CurrentLifecycleStageId), Guid.NewGuid());

        var result = await CreateHandler().Handle(CreateTransitionCommand(), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CropSeasonErrors.LifecycleStageNotFound.Code));
            Assert.That(_cropSeasonRepo.TrackStageReviewCalls, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task Handle_Transition_WhenNextSeasonalStageMissingInBaseline_ReturnsSeasonalStageNotFound()
    {
        SetProperty(_stage2, nameof(CropSeasonStage.SeasonalStageId), Guid.NewGuid());

        var result = await CreateHandler().Handle(CreateTransitionCommand(), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CropSeasonErrors.SeasonalStageNotFound.Code));
            Assert.That(_cropSeasonRepo.TrackStageReviewCalls, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task Handle_Transition_WhenNewerLifecycleVersionExistsInCatalog_ResolvesPinnedBaselineV1Only()
    {
        // Newer version v2 created independently in catalog (not pinned on _season).
        var baselineV2 = VarietyLifecycle.Create(_orchard.Id, _varietyId, SeasonStart.AddDays(5), 2).Value;
        var lStageV2 = baselineV2.AddLifecycleStage(1, "Kinh doanh v2").Value;
        var sStageV2 = lStageV2.AddSeasonalStage(2, "Ra hoa v2").Value;
        _ = sStageV2.AddCareAction("Hành động mới ở v2", CareActionRecurrence.OneTime, null, "Milestone v2").Value;

        var result = await CreateHandler().Handle(CreateTransitionCommand(), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_stage2.Status, Is.EqualTo(CropSeasonStageStatus.Active));
            Assert.That(_stage2.ExpectedCares, Has.Count.EqualTo(3));
            Assert.That(
                _stage2.ExpectedCares.Select(ec => ec.CareActionId),
                Is.EquivalentTo([_stage2RecurringAction.Id, _stage2OneTimePrune.Id, _stage2OneTimeSpray.Id]));
        });
    }

    [Test]
    public async Task Handle_Transition_OnTerminalActiveStageEvenWhenBaselineNull_ReturnsInvalidStageTransitionFirst()
    {
        SetProperty(_stage1, nameof(CropSeasonStage.Status), CropSeasonStageStatus.Closed);
        SetProperty(_stage2, nameof(CropSeasonStage.Status), CropSeasonStageStatus.Closed);
        SetProperty(_stage3, nameof(CropSeasonStage.Status), CropSeasonStageStatus.Active);
        SetProperty(_stage3, nameof(CropSeasonStage.StartDate), ReviewDate.AddDays(-10));
        SetProperty(_season, nameof(CropSeason.BaselineLifecycle), null);

        var result = await CreateHandler().Handle(
            CreateTransitionCommand(stageId: _stage3.Id, nextStageOneTimeDates: null),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CropSeasonErrors.InvalidStageTransition.Code));
            Assert.That(_season.Status, Is.EqualTo(CropSeasonStatus.Active));
            Assert.That(_stage3.Status, Is.EqualTo(CropSeasonStageStatus.Active));
            Assert.That(_cropSeasonRepo.TrackStageReviewCalls, Is.EqualTo(0));
        });
    }

    // UT-CSR-014: Keep Decision Behavior & Isolation

    [Test]
    public async Task Handle_Keep_WithUnfinishedTasksAndNextStageOneTimeDates_RetainsActiveStageAndTrimsInputs()
    {
        _cropSeasonQueries.HasUnfinishedTasksResult = true;
        var originalExpectedReviewDate = _stage1.ExpectedReviewDate;
        var nextReviewDate = ReviewDate.AddDays(14);
        var ignoredNextStageMap = new Dictionary<Guid, DateOnly>
        {
            [Guid.NewGuid()] = ReviewDate.AddDays(-20)
        };

        var command = CreateKeepCommand(
            fieldObservations: "   Lá non phát triển tốt   ",
            reason: "   Chưa đủ tỷ lệ ra đọt   ",
            nextReviewDate: nextReviewDate,
            nextStageOneTimeDates: ignoredNextStageMap);

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_stage1.Status, Is.EqualTo(CropSeasonStageStatus.Active));
            Assert.That(_stage1.EndDate, Is.Null);
            Assert.That(_stage1.ExpectedReviewDate, Is.EqualTo(originalExpectedReviewDate));
            Assert.That(_stage2.Status, Is.EqualTo(CropSeasonStageStatus.NotStarted));
            Assert.That(_stage1.Reviews, Has.Count.EqualTo(1));

            var review = _stage1.Reviews.Single();
            Assert.That(review.Decision, Is.EqualTo(StageReviewDecision.Keep));
            Assert.That(review.FieldObservations, Is.EqualTo("Lá non phát triển tốt"));
            Assert.That(review.Reason, Is.EqualTo("Chưa đủ tỷ lệ ra đọt"));
            Assert.That(review.NextReviewDate, Is.EqualTo(nextReviewDate));

            Assert.That(_stage1.ExpectedCares, Has.Count.EqualTo(1));
            Assert.That(_stage2.ExpectedCares, Is.Empty);

            Assert.That(result.Value.StageReviewId, Is.EqualTo(review.Id));
            Assert.That(result.Value.CropSeasonId, Is.EqualTo(_season.Id));
            Assert.That(result.Value.CropSeasonStageId, Is.EqualTo(_stage1.Id));
            Assert.That(result.Value.Decision, Is.EqualTo("Keep"));
            Assert.That(result.Value.FieldObservations, Is.EqualTo("Lá non phát triển tốt"));
            Assert.That(result.Value.Reason, Is.EqualTo("Chưa đủ tỷ lệ ra đọt"));
            Assert.That(result.Value.NextReviewDate, Is.EqualTo(nextReviewDate));
            Assert.That(result.Value.CurrentStageStatus, Is.EqualTo("Active"));
            Assert.That(result.Value.NextActivatedStage, Is.Null);
            Assert.That(_cropSeasonRepo.TrackStageReviewCalls, Is.EqualTo(1));
            Assert.That(_historyRepo.Histories, Has.Count.EqualTo(1));
        });
    }

    // UT-CSR-015: Keep NextReviewDate Season Upper Bound

    [Test]
    public async Task Handle_Keep_WhenNextReviewDateEqualsSeasonEndDate_Succeeds()
    {
        var result = await CreateHandler().Handle(
            CreateKeepCommand(nextReviewDate: SeasonEnd),
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.NextReviewDate, Is.EqualTo(SeasonEnd));
    }

    [Test]
    public async Task Handle_Keep_WhenNextReviewDateExceedsSeasonEndDate_FailsWithRootInvalidDates()
    {
        var result = await CreateHandler().Handle(
            CreateKeepCommand(nextReviewDate: SeasonEnd.AddDays(1)),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CropSeasonErrors.InvalidDates.Code));
            Assert.That(_stage1.Reviews, Is.Empty);
            Assert.That(_cropSeasonRepo.TrackStageReviewCalls, Is.EqualTo(0));
            Assert.That(_historyRepo.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_Keep_WhenSeasonEndDateIsNull_AllowsOpenEndedFutureNextReviewDate()
    {
        SetProperty(_season, nameof(CropSeason.EndDate), null);

        var result = await CreateHandler().Handle(
            CreateKeepCommand(nextReviewDate: ReviewDate.AddYears(2)),
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
    }

    // UT-CSR-016: Task Gate Handler Wiring & LINQ Predicate Rules

    [Test]
    public async Task Handle_Transition_WhenHasUnfinishedTasksReturnsTrue_FailsWithUnfinishedTasksRemain()
    {
        _cropSeasonQueries.HasUnfinishedTasksResult = true;

        var result = await CreateHandler().Handle(CreateTransitionCommand(), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CropSeasonErrors.UnfinishedTasksRemain.Code));
            Assert.That(_stage1.Status, Is.EqualTo(CropSeasonStageStatus.Active));
            Assert.That(_stage2.Status, Is.EqualTo(CropSeasonStageStatus.NotStarted));
            Assert.That(_stage1.Reviews, Is.Empty);
            Assert.That(_cropSeasonRepo.TrackStageReviewCalls, Is.EqualTo(0));
            Assert.That(_historyRepo.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_Transition_WhenUnfinishedTaskAppearsWhileWaitingForStageLock_RechecksGatePostLockAndRejects()
    {
        var events = new List<string>();
        _cropSeasonRepo.OnRead = m => events.Add($"Repo:{m}");
        _cropSeasonQueries.OnCheckUnfinished = stageId => events.Add($"Gate:{stageId}");
        _stageLockTransactionManager = new FakeStageLockTransactionManager(stageId =>
        {
            events.Add($"Lock:{stageId}");
            // Simulate concurrent UC-052 CreateRoutineCareTask inserting a task before releasing stage lock.
            _cropSeasonQueries.HasUnfinishedTasksResult = true;
        });

        var result = await CreateHandler().Handle(CreateTransitionCommand(), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CropSeasonErrors.UnfinishedTasksRemain.Code));
            var lockIndex = events.IndexOf($"Lock:{_stage1.Id}");
            var gateIndex = events.IndexOf($"Gate:{_stage1.Id}");
            Assert.That(lockIndex, Is.GreaterThanOrEqualTo(0));
            Assert.That(gateIndex, Is.GreaterThan(lockIndex), "Task gate check must execute after acquiring stage lock.");
            Assert.That(_cropSeasonRepo.TrackStageReviewCalls, Is.EqualTo(0));
            Assert.That(_historyRepo.Histories, Is.Empty);
        });
    }

    [Test]
    public void TaskGatePredicate_EvaluatesAllCareTaskStatesAndStageIsolationCorrectly()
    {
        // Note: EF Core SQL translation is covered by IT-CSR-011; this test verifies the SPEC §9.4 gate predicate logic (a)-(j).
        var expectedCare = _stage1.ExpectedCares.Single();

        CareTask CreateStage1RoutineTask(ExpectedCare? care) =>
            CareTask.CreateRoutine(
                _orchard.Id,
                _season.Id,
                _stage1.Id,
                CareTaskTargetScope.Zone,
                care?.ExpectedDate ?? ReviewDate,
                cropSeason: _season,
                cropSeasonStage: _stage1,
                expectedCareId: care?.Id,
                expectedCare: care,
                targetZoneId: _zone.Id,
                targetZone: _zone).Value;

        // (a) Scheduled routine task -> blocks
        var scheduledTask = CreateStage1RoutineTask(expectedCare);

        // (b) InProgress -> blocks
        var inProgressTask = CreateStage1RoutineTask(expectedCare);
        Assert.That(inProgressTask.Start(NowUtcPlus7).IsSuccess, Is.True);

        // (c) Completed -> blocks
        var completedTask = CreateStage1RoutineTask(expectedCare);
        Assert.That(completedTask.Start(NowUtcPlus7).IsSuccess, Is.True);
        Assert.That(completedTask.ReportCompletion(NowUtcPlus7.AddMinutes(30), [Guid.NewGuid()], "Done").IsSuccess, Is.True);

        // (d) Cancelled with null or whitespace reason (corrupt data check) -> blocks
        var cancelledNullReason = CreateStage1RoutineTask(expectedCare);
        SetProperty(cancelledNullReason, nameof(CareTask.Status), CareTaskStatus.Cancelled);
        SetProperty(cancelledNullReason, nameof(CareTask.CancellationReason), null);

        var cancelledWhitespaceReason = CreateStage1RoutineTask(expectedCare);
        SetProperty(cancelledWhitespaceReason, nameof(CareTask.Status), CareTaskStatus.Cancelled);
        SetProperty(cancelledWhitespaceReason, nameof(CareTask.CancellationReason), "   ");

        // (e) Cancelled with valid non-empty reason -> passes gate
        var cancelledWithReason = CreateStage1RoutineTask(expectedCare);
        Assert.That(cancelledWithReason.Cancel("Hủy do mưa lớn", NowUtcPlus7).IsSuccess, Is.True);

        // (f) Verified -> passes gate
        var verifiedTask = CreateStage1RoutineTask(expectedCare);
        Assert.That(verifiedTask.Start(NowUtcPlus7).IsSuccess, Is.True);
        Assert.That(verifiedTask.ReportCompletion(NowUtcPlus7.AddMinutes(10), [Guid.NewGuid()], "Done").IsSuccess, Is.True);
        Assert.That(verifiedTask.Verify(_ownerId, _ownerId, NowUtcPlus7.AddMinutes(20)).IsSuccess, Is.True);

        // (g) Unlinked ad-hoc routine task (expectedCareId == null) -> blocks (not filtered by mandatory/expectedCare)
        var adHocScheduled = CreateStage1RoutineTask(care: null);

        // (h) Corrective task on stage1 -> blocks
        var finding = Finding.Create(
            _orchard.Id,
            ReviewDate,
            InspectionScope.Zone,
            "Sâu bệnh",
            affectedZoneId: _zone.Id,
            affectedZone: _zone).Value;
        var correctiveTask = CareTask.CreateCorrective(
            _orchard.Id,
            finding.Id,
            "Phun thuốc",
            CareTaskTargetScope.Zone,
            ReviewDate,
            finding: finding,
            cropSeasonId: _season.Id,
            cropSeason: _season,
            cropSeasonStageId: _stage1.Id,
            cropSeasonStage: _stage1,
            targetZoneId: _zone.Id,
            targetZone: _zone).Value;

        // (j) Scheduled task belonging to another stage (_stage2) -> does NOT block _stage1
        SetProperty(_stage2, nameof(CropSeasonStage.Status), CropSeasonStageStatus.Active);
        var otherStageTask = CareTask.CreateRoutine(
            _orchard.Id,
            _season.Id,
            _stage2.Id,
            CareTaskTargetScope.Zone,
            ReviewDate,
            cropSeason: _season,
            cropSeasonStage: _stage2,
            targetZoneId: _zone.Id,
            targetZone: _zone).Value;
        SetProperty(_stage2, nameof(CropSeasonStage.Status), CropSeasonStageStatus.NotStarted);

        static bool HasUnfinished(IEnumerable<CareTask> tasks, Guid stageId) =>
            tasks.Any(t => t.CropSeasonStageId == stageId
                && t.Status != CareTaskStatus.Verified
                && !(t.Status == CareTaskStatus.Cancelled && !string.IsNullOrWhiteSpace(t.CancellationReason)));

        Assert.Multiple(() =>
        {
            Assert.That(HasUnfinished([scheduledTask], _stage1.Id), Is.True, "(a) Scheduled must block.");
            Assert.That(HasUnfinished([inProgressTask], _stage1.Id), Is.True, "(b) InProgress must block.");
            Assert.That(HasUnfinished([completedTask], _stage1.Id), Is.True, "(c) Completed must block.");
            Assert.That(HasUnfinished([cancelledNullReason], _stage1.Id), Is.True, "(d) Cancelled with null reason must block.");
            Assert.That(HasUnfinished([cancelledWhitespaceReason], _stage1.Id), Is.True, "(d) Cancelled with whitespace reason must block.");
            Assert.That(HasUnfinished([cancelledWithReason], _stage1.Id), Is.False, "(e) Cancelled with valid reason must pass.");
            Assert.That(HasUnfinished([verifiedTask], _stage1.Id), Is.False, "(f) Verified must pass.");
            Assert.That(HasUnfinished([adHocScheduled], _stage1.Id), Is.True, "(g) Ad-hoc routine task must block.");
            Assert.That(HasUnfinished([correctiveTask], _stage1.Id), Is.True, "(h) Corrective task on stage must block.");
            Assert.That(HasUnfinished([], _stage1.Id), Is.False, "(i) Empty tasks must pass.");
            Assert.That(HasUnfinished([verifiedTask, otherStageTask], _stage1.Id), Is.False, "(j) Other-stage Scheduled must not block target stage.");
        });
    }

    // UT-CSR-017: Transition Happy Path, ExpectedCare Generation & NextReviewDate Normalization

    [Test]
    public async Task Handle_Transition_WithValidMapAndFinishedTasks_TransitionsStagesGeneratesExpectedCaresAndDeferredRowVersion()
    {
        var pruneDate = ReviewDate.AddDays(3);
        var sprayDate = ReviewDate.AddDays(9);
        var command = CreateTransitionCommand(
            fieldObservations: "   Cây khỏe, đạt tiêu chuẩn chuyển giai đoạn.   ",
            reason: "   Hoàn thành giai đoạn 1   ",
            nextReviewDate: ReviewDate.AddDays(-5), // client noise must be ignored/normalized to null on Transition
            nextStageOneTimeDates: new Dictionary<Guid, DateOnly>
            {
                [_stage2OneTimePrune.Id] = pruneDate,
                [_stage2OneTimeSpray.Id] = sprayDate
            });

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);

            Assert.That(_stage1.Status, Is.EqualTo(CropSeasonStageStatus.Closed));
            Assert.That(_stage1.EndDate, Is.EqualTo(ReviewDate));
            Assert.That(_stage1.Reviews, Has.Count.EqualTo(1));

            var review = _stage1.Reviews.Single();
            Assert.That(review.Decision, Is.EqualTo(StageReviewDecision.Transition));
            Assert.That(review.FieldObservations, Is.EqualTo("Cây khỏe, đạt tiêu chuẩn chuyển giai đoạn."));
            Assert.That(review.Reason, Is.EqualTo("Hoàn thành giai đoạn 1"));
            Assert.That(review.NextReviewDate, Is.Null);

            Assert.That(_stage2.Status, Is.EqualTo(CropSeasonStageStatus.Active));
            Assert.That(_stage2.StartDate, Is.EqualTo(ReviewDate));
            Assert.That(_stage3.Status, Is.EqualTo(CropSeasonStageStatus.NotStarted));

            Assert.That(_stage2.ExpectedCares, Has.Count.EqualTo(3));
            Assert.That(
                _stage2.ExpectedCares.Single(ec => ec.CareActionId == _stage2RecurringAction.Id).ExpectedDate,
                Is.EqualTo(ReviewDate));
            Assert.That(
                _stage2.ExpectedCares.Single(ec => ec.CareActionId == _stage2OneTimePrune.Id).ExpectedDate,
                Is.EqualTo(pruneDate));
            Assert.That(
                _stage2.ExpectedCares.Single(ec => ec.CareActionId == _stage2OneTimeSpray.Id).ExpectedDate,
                Is.EqualTo(sprayDate));
            Assert.That(_stage1.ExpectedCares, Has.Count.EqualTo(1));

            Assert.That(result.Value.CurrentStageStatus, Is.EqualTo("Closed"));
            Assert.That(result.Value.NextReviewDate, Is.Null);
            Assert.That(result.Value.Reason, Is.EqualTo("Hoàn thành giai đoạn 1"));
            Assert.That(result.Value.NextActivatedStage, Is.Not.Null);
            Assert.That(result.Value.NextActivatedStage!.StageId, Is.EqualTo(_stage2.Id));
            Assert.That(result.Value.NextActivatedStage.StageName, Is.EqualTo(_stage2.StageName));
            Assert.That(result.Value.NextActivatedStage.StageOrder, Is.EqualTo(2));
            Assert.That(result.Value.NextActivatedStage.Status, Is.EqualTo("Active"));
            Assert.That(result.Value.NextActivatedStage.StartDate, Is.EqualTo(ReviewDate));
            Assert.That(result.Value.NextActivatedStage.ExpectedReviewDate, Is.EqualTo(_stage2.ExpectedReviewDate));
            Assert.That(result.Value.NextActivatedStage.ExpectedCaresCount, Is.EqualTo(3));

            Assert.That(_cropSeasonRepo.TrackStageReviewCalls, Is.EqualTo(1));
            Assert.That(_cropSeasonRepo.LastTrackedCurrentStage, Is.SameAs(_stage1));
            Assert.That(_cropSeasonRepo.LastTrackedNextActivatedStage, Is.SameAs(_stage2));
            Assert.That(_cropSeasonRepo.LastTrackedNewExpectedCares, Has.Count.EqualTo(3));

            // Deferred RowVersion evaluation post-SaveChanges simulation
            SetRowVersion(_season, TokenV2);
            Assert.That(result.Value.RowVersion, Is.EqualTo(Convert.ToBase64String(TokenV2)));
        });
    }

    // UT-CSR-018: NextStageOneTimeDates Precedence & Boundaries

    [Test]
    public async Task Handle_Transition_OneTimeDatesMembership_ChecksUnknownWrongStageAndRecurringKeysFirst()
    {
        var unknownKeyResult = await CreateHandler().Handle(
            CreateTransitionCommand(nextStageOneTimeDates: new Dictionary<Guid, DateOnly>
            {
                [_stage2OneTimePrune.Id] = ReviewDate,
                [_stage2OneTimeSpray.Id] = ReviewDate,
                [Guid.NewGuid()] = ReviewDate
            }),
            CancellationToken.None);

        var wrongStageKeyResult = await CreateHandler().Handle(
            CreateTransitionCommand(nextStageOneTimeDates: new Dictionary<Guid, DateOnly>
            {
                [_stage2OneTimePrune.Id] = ReviewDate,
                [_stage2OneTimeSpray.Id] = ReviewDate,
                [_stage3RecurringAction.Id] = ReviewDate
            }),
            CancellationToken.None);

        var recurringKeyResult = await CreateHandler().Handle(
            CreateTransitionCommand(nextStageOneTimeDates: new Dictionary<Guid, DateOnly>
            {
                [_stage2OneTimePrune.Id] = ReviewDate,
                [_stage2OneTimeSpray.Id] = ReviewDate,
                [_stage2RecurringAction.Id] = ReviewDate
            }),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(unknownKeyResult.Error.Code, Is.EqualTo(CropSeasonErrors.InvalidCareActionInOneTimeDates.Code));
            Assert.That(wrongStageKeyResult.Error.Code, Is.EqualTo(CropSeasonErrors.InvalidCareActionInOneTimeDates.Code));
            Assert.That(recurringKeyResult.Error.Code, Is.EqualTo(CropSeasonErrors.InvalidCareActionInOneTimeDates.Code));
            Assert.That(_cropSeasonRepo.TrackStageReviewCalls, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task Handle_Transition_OneTimeDatesCoverageAndPrecedence_EnforcesMembershipBeforeCoverageBeforeDateBounds()
    {
        var missingKeyResult = await CreateHandler().Handle(
            CreateTransitionCommand(nextStageOneTimeDates: new Dictionary<Guid, DateOnly>
            {
                [_stage2OneTimePrune.Id] = ReviewDate.AddDays(1)
            }),
            CancellationToken.None);

        // Missing key + invalid date (no extra key) -> coverage precedes dates (d)
        var missingAndInvalidDateResult = await CreateHandler().Handle(
            CreateTransitionCommand(nextStageOneTimeDates: new Dictionary<Guid, DateOnly>
            {
                [_stage2OneTimePrune.Id] = ReviewDate.AddDays(-1)
            }),
            CancellationToken.None);

        // Extra key + missing key + invalid date -> membership precedes coverage and dates (e)
        var extraMissingAndInvalidDateResult = await CreateHandler().Handle(
            CreateTransitionCommand(nextStageOneTimeDates: new Dictionary<Guid, DateOnly>
            {
                [Guid.NewGuid()] = ReviewDate.AddDays(-1)
            }),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(missingKeyResult.Error.Code, Is.EqualTo(CropSeasonErrors.OneTimeExpectedDateRequired.Code));
            Assert.That(missingAndInvalidDateResult.Error.Code, Is.EqualTo(CropSeasonErrors.OneTimeExpectedDateRequired.Code));
            Assert.That(extraMissingAndInvalidDateResult.Error.Code, Is.EqualTo(CropSeasonErrors.InvalidCareActionInOneTimeDates.Code));
            Assert.That(_cropSeasonRepo.TrackStageReviewCalls, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task Handle_Transition_OneTimeDatesBounds_RejectsOutsideRangeAndAllowsExactBoundaries()
    {
        var belowReviewDateResult = await CreateHandler().Handle(
            CreateTransitionCommand(nextStageOneTimeDates: new Dictionary<Guid, DateOnly>
            {
                [_stage2OneTimePrune.Id] = ReviewDate.AddDays(-1),
                [_stage2OneTimeSpray.Id] = ReviewDate
            }),
            CancellationToken.None);

        var aboveEndDateResult = await CreateHandler().Handle(
            CreateTransitionCommand(nextStageOneTimeDates: new Dictionary<Guid, DateOnly>
            {
                [_stage2OneTimePrune.Id] = ReviewDate,
                [_stage2OneTimeSpray.Id] = SeasonEnd.AddDays(1)
            }),
            CancellationToken.None);

        var exactBoundariesResult = await CreateHandler().Handle(
            CreateTransitionCommand(nextStageOneTimeDates: new Dictionary<Guid, DateOnly>
            {
                [_stage2OneTimePrune.Id] = ReviewDate,
                [_stage2OneTimeSpray.Id] = SeasonEnd
            }),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(belowReviewDateResult.Error.Code, Is.EqualTo(CropSeasonErrors.InvalidDates.Code));
            Assert.That(aboveEndDateResult.Error.Code, Is.EqualTo(CropSeasonErrors.InvalidDates.Code));
            Assert.That(exactBoundariesResult.IsSuccess, Is.True);
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Handle_Transition_ToStageWithoutOneTimeActions_AcceptsNullOrEmptyMap(bool useNullMap)
    {
        SetProperty(_stage1, nameof(CropSeasonStage.Status), CropSeasonStageStatus.Closed);
        SetProperty(_stage2, nameof(CropSeasonStage.Status), CropSeasonStageStatus.Active);
        SetProperty(_stage2, nameof(CropSeasonStage.StartDate), ReviewDate.AddDays(-5));

        IReadOnlyDictionary<Guid, DateOnly>? map = useNullMap ? null : new Dictionary<Guid, DateOnly>();

        var result = await CreateHandler().Handle(
            CreateTransitionCommand(stageId: _stage2.Id) with { NextStageOneTimeDates = map },
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_stage3.Status, Is.EqualTo(CropSeasonStageStatus.Active));
            Assert.That(_stage3.ExpectedCares, Has.Count.EqualTo(1));
        });
    }

    // UT-CSR-019: OCC & Repository Tracking Seam

    [Test]
    public async Task Handle_WhenStaleTokenProvided_ReturnsConcurrencyConflictBeforeMissingStageCheck()
    {
        var command = CreateKeepCommand(rowVersion: TokenV2) with { StageId = Guid.NewGuid() };

        var result = await CreateHandler().Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CommonErrors.ConcurrencyConflict.Code));
            Assert.That(_cropSeasonRepo.TrackStageReviewCalls, Is.EqualTo(0));
            Assert.That(_historyRepo.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_WhenTokenChangesWhileWaitingForStageLock_ReloadsPostLockAndReturnsConcurrencyConflictBeforeClosedStage()
    {
        _stageLockTransactionManager = new FakeStageLockTransactionManager(_ =>
        {
            SetRowVersion(_season, TokenV2);
            SetProperty(_stage1, nameof(CropSeasonStage.Status), CropSeasonStageStatus.Closed);
        });

        var result = await CreateHandler().Handle(CreateTransitionCommand(rowVersion: TokenV1), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CommonErrors.ConcurrencyConflict.Code));
            Assert.That(_cropSeasonRepo.LastOriginalRowVersion, Is.EqualTo(TokenV1));
            Assert.That(_cropSeasonRepo.TrackStageReviewCalls, Is.EqualTo(0));
            Assert.That(_historyRepo.Histories, Is.Empty);
        });
    }

    // UT-CSR-020: ChangeHistory Audit Snapshot

    [Test]
    public async Task Handle_Keep_CreatesChangeHistorySnapshotWithExpectedFieldsAndJson()
    {
        var nextReviewDate = ReviewDate.AddDays(12);
        var result = await CreateHandler().Handle(
            CreateKeepCommand(nextReviewDate: nextReviewDate),
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(_historyRepo.Histories, Has.Count.EqualTo(1));

        var history = _historyRepo.Histories[0];
        using var newValuesDoc = JsonDocument.Parse(history.NewValues!);
        var root = newValuesDoc.RootElement;

        Assert.Multiple(() =>
        {
            Assert.That(history.EntityType, Is.EqualTo("CropSeason"));
            Assert.That(history.EntityId, Is.EqualTo(_season.Id));
            Assert.That(history.Action, Is.EqualTo("Update"));
            Assert.That(history.ChangedBy, Is.EqualTo(_ownerId));
            Assert.That(history.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(history.ChangedAt, Is.EqualTo(NowUtcPlus7));
            Assert.That(history.ClientIp, Is.EqualTo("10.20.30.40"));

            Assert.That(root.GetProperty("stageReviewId").GetGuid(), Is.EqualTo(result.Value.StageReviewId));
            Assert.That(root.GetProperty("cropSeasonStageId").GetGuid(), Is.EqualTo(_stage1.Id));
            Assert.That(root.GetProperty("decision").GetString(), Is.EqualTo("Keep"));
            Assert.That(root.GetProperty("reviewDate").GetString(), Is.EqualTo(ReviewDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
            Assert.That(root.GetProperty("nextReviewDate").GetString(), Is.EqualTo(nextReviewDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
            Assert.That(root.GetProperty("previousStageStatus").GetString(), Is.EqualTo("Active"));
            Assert.That(root.GetProperty("newStageStatus").GetString(), Is.EqualTo("Active"));
            Assert.That(root.GetProperty("nextActivatedStageId").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(root.GetProperty("expectedCaresGeneratedCount").GetInt32(), Is.EqualTo(0));
        });
    }

    [Test]
    public async Task Handle_Transition_CreatesChangeHistorySnapshotWithNextActivatedStageAndExpectedCaresCount()
    {
        var result = await CreateHandler().Handle(CreateTransitionCommand(), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(_historyRepo.Histories, Has.Count.EqualTo(1));

        var history = _historyRepo.Histories[0];
        using var newValuesDoc = JsonDocument.Parse(history.NewValues!);
        var root = newValuesDoc.RootElement;

        Assert.Multiple(() =>
        {
            Assert.That(history.EntityType, Is.EqualTo("CropSeason"));
            Assert.That(history.EntityId, Is.EqualTo(_season.Id));
            Assert.That(history.Action, Is.EqualTo("Update"));
            Assert.That(history.ChangedBy, Is.EqualTo(_ownerId));
            Assert.That(history.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(history.ChangedAt, Is.EqualTo(NowUtcPlus7));
            Assert.That(history.ClientIp, Is.EqualTo("10.20.30.40"));

            Assert.That(root.GetProperty("stageReviewId").GetGuid(), Is.EqualTo(result.Value.StageReviewId));
            Assert.That(root.GetProperty("cropSeasonStageId").GetGuid(), Is.EqualTo(_stage1.Id));
            Assert.That(root.GetProperty("decision").GetString(), Is.EqualTo("Transition"));
            Assert.That(root.GetProperty("reviewDate").GetString(), Is.EqualTo(ReviewDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
            Assert.That(root.GetProperty("nextReviewDate").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(root.GetProperty("previousStageStatus").GetString(), Is.EqualTo("Active"));
            Assert.That(root.GetProperty("newStageStatus").GetString(), Is.EqualTo("Closed"));
            Assert.That(root.GetProperty("nextActivatedStageId").GetGuid(), Is.EqualTo(_stage2.Id));
            Assert.That(root.GetProperty("expectedCaresGeneratedCount").GetInt32(), Is.EqualTo(3));
        });
    }

    private static Polygon CreatePolygon(double x1, double y1, double x2, double y2) =>
        GeometryFactory.CreatePolygon([
            new Coordinate(x1, y1),
            new Coordinate(x2, y1),
            new Coordinate(x2, y2),
            new Coordinate(x1, y2),
            new Coordinate(x1, y1)
        ]);

    private static void SetRowVersion(CropSeason season, byte[] rowVersion) =>
        SetProperty(season, nameof(CropSeason.RowVersion), rowVersion);

    private static void SetProperty(object target, string propertyName, object? value) =>
        target.GetType().GetProperty(propertyName)!.SetValue(target, value);

    private sealed class FakeReviewCropSeasonRepository(List<CropSeason> seasons) : ICropSeasonRepository
    {
        public Action<string>? OnRead { get; set; }
        public byte[]? LastOriginalRowVersion { get; private set; }
        public int TrackStageReviewCalls { get; private set; }
        public CropSeasonStage? LastTrackedCurrentStage { get; private set; }
        public CropSeasonStage? LastTrackedNextActivatedStage { get; private set; }
        public IReadOnlyList<ExpectedCare>? LastTrackedNewExpectedCares { get; private set; }

        public Task<CropSeason?> GetByIdAsync(Guid id, CancellationToken ct = default)
        {
            OnRead?.Invoke(nameof(GetByIdAsync));
            return Task.FromResult(seasons.FirstOrDefault(s => s.Id == id));
        }

        public Task<CropSeason?> GetWithPlanAndStagesByIdAsync(Guid id, CancellationToken ct = default)
        {
            OnRead?.Invoke(nameof(GetWithPlanAndStagesByIdAsync));
            return Task.FromResult(seasons.FirstOrDefault(s => s.Id == id));
        }

        public Task<CropSeason?> GetWithPlanAndStagesForUpdateAsync(Guid id, byte[] originalRowVersion, CancellationToken ct = default)
        {
            OnRead?.Invoke(nameof(GetWithPlanAndStagesForUpdateAsync));
            LastOriginalRowVersion = originalRowVersion;
            return Task.FromResult(seasons.FirstOrDefault(s => s.Id == id));
        }

        public Task<CropSeason?> GetActiveByZoneAndVarietyAsync(Guid zoneId, Guid varietyId, CancellationToken ct = default)
            => Task.FromResult(seasons.FirstOrDefault(s => s.ZoneId == zoneId && s.VarietyId == varietyId && s.Status == CropSeasonStatus.Active));

        public Task<bool> HasActiveSeasonAsync(Guid zoneId, Guid varietyId, CancellationToken ct = default)
            => Task.FromResult(seasons.Any(s => s.ZoneId == zoneId && s.VarietyId == varietyId && s.Status == CropSeasonStatus.Active));

        public Task AddAsync(CropSeason cropSeason, CancellationToken ct = default)
        {
            seasons.Add(cropSeason);
            return Task.CompletedTask;
        }

        public void TrackNewCarePlan(CropSeason season, SeasonalCarePlan plan, IReadOnlyList<CropSeasonStage> newStages)
        {
        }

        public void TrackStageReview(
            CropSeason season,
            CropSeasonStage currentStage,
            StageReview review,
            CropSeasonStage? nextActivatedStage,
            IReadOnlyList<ExpectedCare> newExpectedCares)
        {
            TrackStageReviewCalls++;
            LastTrackedCurrentStage = currentStage;
            LastTrackedNextActivatedStage = nextActivatedStage;
            LastTrackedNewExpectedCares = newExpectedCares;
        }
    }

    private sealed class FakeReviewCropSeasonQueries : ICropSeasonQueries
    {
        public bool HasUnfinishedTasksResult { get; set; }
        public int HasUnfinishedTasksCallCount { get; private set; }
        public Action<Guid>? OnCheckUnfinished { get; set; }

        public Task<CropSeasonDetailResponse?> GetByIdAsync(Guid id, Guid ownerId, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<PaginatedList<CropSeasonSummaryResponse>> GetPagedAsync(GetCropSeasonsPagedQuery query, Guid ownerId, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<bool> HasActivePlantsInZoneAsync(Guid zoneId, Guid varietyId, CancellationToken ct = default)
            => throw new NotSupportedException();

        public Task<bool> HasUnfinishedTasksForStageAsync(Guid cropSeasonStageId, CancellationToken ct = default)
        {
            HasUnfinishedTasksCallCount++;
            OnCheckUnfinished?.Invoke(cropSeasonStageId);
            return Task.FromResult(HasUnfinishedTasksResult);
        }

        public Task<Guid?> GetOrchardOwnerIdByZoneAsync(Guid zoneId, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<Guid>> GetSeasonIdsBelongingToZoneAsync(Guid zoneId, IReadOnlyList<Guid> seasonIds, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<CropSeasonComparisonResponse?> CompareSeasonsAsync(Guid zoneId, IReadOnlyList<Guid> seasonIds, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<CropSeasonProductionResultsResponse?> GetResultsAsync(Guid cropSeasonId, DateOnly asOfDate, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<Result<SeasonalCarePlanDetailResponse>> GetCarePlanOverviewAsync(
            Guid cropSeasonId, Guid ownerId, DateOnly todayVn, int maxExpectedCares = ICropSeasonQueries.OverviewExpectedCaresHardLimit, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<Result<PagedAdjustmentsResponse>> GetAdjustmentsHistoryAsync(
            Guid cropSeasonId, Guid ownerId, int limit, AdjustmentHistoryCursor? cursor, CancellationToken ct = default) =>
            throw new NotSupportedException();
    }

    private sealed class FakeStageLockTransactionManager(
        Action<Guid>? onBeginLock = null) : IStageLockTransactionManager
    {
        public List<Guid> BeginCalls { get; } = [];

        public Task<IStageLockTransactionScope> BeginStageLockAsync(Guid cropSeasonStageId, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            BeginCalls.Add(cropSeasonStageId);
            onBeginLock?.Invoke(cropSeasonStageId);
            return Task.FromResult<IStageLockTransactionScope>(new FakeStageLockTransactionScope());
        }
    }

    private sealed class FakeStageLockTransactionScope : IStageLockTransactionScope
    {
        public Task CommitAsync(CancellationToken ct = default) => Task.CompletedTask;

        public Task RollbackAsync(CancellationToken ct = default) => Task.CompletedTask;

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
