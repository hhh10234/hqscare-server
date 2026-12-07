using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

[TestFixture]
public class CarePlanAdjustmentSchedulingTests
{
    private static readonly DateOnly _today = new(2026, 11, 17);
    private static readonly DateTimeOffset _nowUtc = new(2026, 11, 17, 7, 0, 0, TimeSpan.Zero);
    private static readonly GeometryFactory _geometryFactory = new(new PrecisionModel(), 4326);

    private static Polygon CreatePolygon(double x1, double y1, double x2, double y2)
    {
        return _geometryFactory.CreatePolygon([
            new Coordinate(x1, y1),
            new Coordinate(x2, y1),
            new Coordinate(x2, y2),
            new Coordinate(x1, y2),
            new Coordinate(x1, y1)
        ]);
    }

    private static (VarietyLifecycle baseline, LifecycleStage lStage, SeasonalStage sStage1, SeasonalStage sStage2, CareAction recAction, CareAction oneTimeAction) CreateTestBaseline(Guid orchardId, Guid varietyId, int? chemicalCutoff = null)
    {
        var baseline = VarietyLifecycle.Create(orchardId, varietyId, _today, 1).Value;
        var lStage = baseline.AddLifecycleStage(10, "Kinh doanh").Value;
        var sStage1 = lStage.AddSeasonalStage(10, "Ra hoa").Value;
        var recAction = sStage1.AddCareAction(chemicalCutoff.HasValue ? "Pest control" : "Tưới nước", CareActionRecurrence.Recurring,
            7, null, preHarvestCutoffDays: chemicalCutoff).Value;
        var oneTimeAction = sStage1.AddCareAction("Tỉa cành", CareActionRecurrence.OneTime, null, "Sau thu hoạch").Value;

        var sStage2 = lStage.AddSeasonalStage(20, "Đậu trái").Value;
        sStage2.AddCareAction("Bón NPK", CareActionRecurrence.Recurring, 14, null);
        sStage2.AddCareAction("Bao trái", CareActionRecurrence.OneTime, null, "Sau đậu trái");

        return (baseline, lStage, sStage1, sStage2, recAction, oneTimeAction);
    }

    private static (CropSeason season, CropSeasonStage activeStage, CareAction recAction, CareAction oneTimeAction, VarietyLifecycle baseline, SeasonalStage sStage2) CreateValidTestSeason(
        DateOnly? startDate = null,
        DateOnly? endDate = null,
        VarietyLifecycle? baseline = null,
        Guid? seasonalStageId = null)
    {
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var baseLc = baseline;
        LifecycleStage lStage;
        SeasonalStage sStage1;
        SeasonalStage sStage2;
        CareAction recAction;
        CareAction oneTimeAction;

        if (baseLc == null)
        {
            var tuple = CreateTestBaseline(orchardId, varietyId);
            baseLc = tuple.baseline;
            lStage = tuple.lStage;
            sStage1 = tuple.sStage1;
            sStage2 = tuple.sStage2;
            recAction = tuple.recAction;
            oneTimeAction = tuple.oneTimeAction;
        }
        else
        {
            lStage = baseLc.Stages.First();
            sStage1 = seasonalStageId.HasValue
                ? lStage.SeasonalStages.First(s => s.Id == seasonalStageId.Value)
                : lStage.SeasonalStages.First();
            sStage2 = lStage.SeasonalStages.Last();
            varietyId = baseLc.VarietyId;
            recAction = sStage1.CareActions.First(a => a.Recurrence == CareActionRecurrence.Recurring);
            oneTimeAction = sStage1.CareActions.First(a => a.Recurrence == CareActionRecurrence.OneTime);
        }

        var zone = Zone.Create(orchardId, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));

        var season = CropSeason.Create(
            zone.Id,
            varietyId,
            lStage.Id,
            baseLc.Id,
            sStage1.Id,
            "Mùa vụ 2026-2027",
            startDate ?? _today,
            endDate,
            baselineLifecycle: baseLc,
            zone: zone).Value;

        season.ApplyCarePlan(
            baseLc,
            startDate ?? _today,
            new Dictionary<Guid, DateOnly> { [oneTimeAction.Id] = (startDate ?? _today).AddDays(20) },
            new Dictionary<Guid, DateOnly> { [sStage1.Id] = (startDate ?? _today).AddDays(30) });
        var activeStage = season.Stages.First(s => s.Status == CropSeasonStageStatus.Active);

        return (season, activeStage, recAction, oneTimeAction, baseLc, sStage2);
    }

    [Test]
    public void Phi5_LegacyImmediateSchedulingCannotMoveChemicalApplicationWithoutEvidence()
    {
        var baseline = CreateTestBaseline(Guid.NewGuid(), Guid.NewGuid(), chemicalCutoff: 7).baseline;
        var (season, activeStage, action, _, _, _) = CreateValidTestSeason(baseline: baseline);
        var care = activeStage.ExpectedCares.Single(expected => expected.CareActionId == action.Id);
        var original = care.ExpectedDate;

        var result = season.AdjustCarePlan(action.Id, "Every 7 days", "Every 8 days", "Weather change", _today,
            newCycleIntervalDays: 8, lastTaskVerifiedDate: _today, asOfDate: _today);

        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(CropSeasonErrors.PhiEvidenceInsufficient));
            Assert.That(care.ExpectedDate, Is.EqualTo(original));
            Assert.That(season.CarePlan!.Adjustments, Is.Empty);
        });
    }

    [Test]
    public void AdjustCarePlan_Recurring_Q2_RecalculatesFromVerifiedDatePlusInterval_AndGeneratesAppliedReceipt()
    {
        var (season, activeStage, recAction, _, _, _) = CreateValidTestSeason(startDate: _today, endDate: _today.AddDays(100));

        var verifiedDate = _today.AddDays(5);
        var effectiveDate = _today.AddDays(8);
        var newInterval = 10;

        var result = season.AdjustCarePlan(
            recAction.Id,
            originalRule: "Every 7 days",
            adjustedRule: "Every 10 days",
            reason: "Favorable weather",
            effectiveDate: effectiveDate,
            newCycleIntervalDays: newInterval,
            newOneTimeDate: null,
            targetStageId: activeStage.Id,
            lastTaskVerifiedDate: verifiedDate,
            asOfDate: effectiveDate,
            nowUtc: _nowUtc);

        Assert.That(result.IsSuccess, Is.True);
        var adjustment = result.Value;
        Assert.That(adjustment.Status, Is.EqualTo(CarePlanAdjustmentStatus.Applied));
        Assert.That(adjustment.TargetCropSeasonStageId, Is.EqualTo(activeStage.Id));
        Assert.That(adjustment.AnchorVerifiedDate, Is.EqualTo(verifiedDate));
        Assert.That(adjustment.AppliedExpectedDate, Is.EqualTo(verifiedDate.AddDays(newInterval)));
        Assert.That(adjustment.AppliedAt, Is.EqualTo(_nowUtc));

        var expectedCare = activeStage.ExpectedCares.First(e => e.CareActionId == recAction.Id);
        Assert.That(expectedCare.ExpectedDate, Is.EqualTo(verifiedDate.AddDays(newInterval)));
    }

    [Test]
    public void AdjustCarePlan_Recurring_Q2a_RetainsInitialStartDateWhenNoPriorVerification()
    {
        var (season, activeStage, recAction, _, _, _) = CreateValidTestSeason(startDate: _today, endDate: _today.AddDays(100));

        var effectiveDate = _today.AddDays(10);
        var newInterval = 5;

        var result = season.AdjustCarePlan(
            recAction.Id,
            originalRule: "Every 7 days",
            adjustedRule: "Every 5 days",
            reason: "Hot weather",
            effectiveDate: effectiveDate,
            newCycleIntervalDays: newInterval,
            newOneTimeDate: null,
            targetStageId: activeStage.Id,
            lastTaskVerifiedDate: null,
            asOfDate: effectiveDate,
            nowUtc: _nowUtc);

        Assert.That(result.IsSuccess, Is.True);
        var adjustment = result.Value;
        Assert.That(adjustment.Status, Is.EqualTo(CarePlanAdjustmentStatus.Applied));
        Assert.That(adjustment.AppliedAt, Is.EqualTo(_nowUtc));
        Assert.That(adjustment.AnchorVerifiedDate, Is.Null);
        Assert.That(adjustment.AppliedExpectedDate, Is.EqualTo(activeStage.StartDate!.Value));

        var expectedCare = activeStage.ExpectedCares.First(e => e.CareActionId == recAction.Id);
        Assert.That(expectedCare.ExpectedDate, Is.EqualTo(activeStage.StartDate!.Value));
    }

    [Test]
    public void AdjustCarePlan_Recurring_Q2b_PreservesRecalculatedDatePrecedingEffectiveDate()
    {
        var (season, activeStage, recAction, _, _, _) = CreateValidTestSeason(startDate: _today, endDate: _today.AddDays(100));

        var verifiedDate = _today.AddDays(2);
        var effectiveDate = _today.AddDays(15);
        var newInterval = 3;

        var result = season.AdjustCarePlan(
            recAction.Id,
            originalRule: "Every 7 days",
            adjustedRule: "Every 3 days",
            reason: "Urgent care needed",
            effectiveDate: effectiveDate,
            newCycleIntervalDays: newInterval,
            newOneTimeDate: null,
            targetStageId: activeStage.Id,
            lastTaskVerifiedDate: verifiedDate,
            asOfDate: effectiveDate,
            nowUtc: _nowUtc);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.Status, Is.EqualTo(CarePlanAdjustmentStatus.Applied));
        Assert.That(result.Value.AppliedAt, Is.EqualTo(_nowUtc));
        var expectedCare = activeStage.ExpectedCares.First(e => e.CareActionId == recAction.Id);
        Assert.That(expectedCare.ExpectedDate, Is.EqualTo(verifiedDate.AddDays(newInterval)));
        Assert.That(result.Value.AppliedExpectedDate, Is.EqualTo(verifiedDate.AddDays(newInterval)));
    }

    [Test]
    public void AdjustCarePlan_OneTime_ValidDate_UpdatesExpectedCareDate_AndReceiptHasNullAnchor()
    {
        var (season, activeStage, _, oneTimeAction, _, _) = CreateValidTestSeason(startDate: _today, endDate: _today.AddDays(60));

        var newDate = _today.AddDays(25);
        var effectiveDate = _today.AddDays(5);

        var result = season.AdjustCarePlan(
            oneTimeAction.Id,
            originalRule: "After harvest",
            adjustedRule: "Execute on day 25",
            reason: "Reschedule pruning",
            effectiveDate: effectiveDate,
            newCycleIntervalDays: null,
            newOneTimeDate: newDate,
            targetStageId: activeStage.Id,
            asOfDate: effectiveDate,
            nowUtc: _nowUtc);

        Assert.That(result.IsSuccess, Is.True);
        var adjustment = result.Value;
        Assert.That(adjustment.Status, Is.EqualTo(CarePlanAdjustmentStatus.Applied));
        Assert.That(adjustment.AppliedAt, Is.EqualTo(_nowUtc));
        Assert.That(adjustment.NewOneTimeDate, Is.EqualTo(newDate));
        Assert.That(adjustment.AppliedExpectedDate, Is.EqualTo(newDate));
        Assert.That(adjustment.AnchorVerifiedDate, Is.Null);

        var expectedCare = activeStage.ExpectedCares.First(e => e.CareActionId == oneTimeAction.Id);
        Assert.That(expectedCare.ExpectedDate, Is.EqualTo(newDate));
    }

    [Test]
    public void AdjustCarePlan_OneTime_BoundaryDates_InclusiveStageStartAndSeasonEnd_ShouldSucceed()
    {
        var endDate = _today.AddDays(50);
        var (season, activeStage, _, oneTimeAction, _, _) = CreateValidTestSeason(startDate: _today, endDate: endDate);

        var startResult = season.AdjustCarePlan(
            oneTimeAction.Id,
            originalRule: "Rule 1",
            adjustedRule: "Rule 1b",
            reason: "Move to stage start",
            effectiveDate: _today,
            newCycleIntervalDays: null,
            newOneTimeDate: activeStage.StartDate!.Value,
            targetStageId: activeStage.Id,
            asOfDate: _today,
            nowUtc: _nowUtc);

        Assert.That(startResult.IsSuccess, Is.True);
        Assert.That(startResult.Value.AppliedExpectedDate, Is.EqualTo(activeStage.StartDate!.Value));
        Assert.That(startResult.Value.AppliedAt, Is.EqualTo(_nowUtc));

        var endResult = season.AdjustCarePlan(
            oneTimeAction.Id,
            originalRule: "Rule 1b",
            adjustedRule: "Rule 1c",
            reason: "Move to season end",
            effectiveDate: _today.AddDays(1),
            newCycleIntervalDays: null,
            newOneTimeDate: endDate,
            targetStageId: activeStage.Id,
            asOfDate: _today.AddDays(1),
            nowUtc: _nowUtc.AddDays(1));

        Assert.That(endResult.IsSuccess, Is.True);
        Assert.That(endResult.Value.AppliedExpectedDate, Is.EqualTo(endDate));
        Assert.That(endResult.Value.AppliedAt, Is.EqualTo(_nowUtc.AddDays(1)));
    }

    [Test]
    public void AdjustCarePlan_OneTime_ExceedingExpectedReviewDate_IsAllowed()
    {
        var (season, activeStage, _, oneTimeAction, _, _) = CreateValidTestSeason(startDate: _today, endDate: _today.AddDays(100));

        var reviewDate = activeStage.ExpectedReviewDate;
        var dateBeyondReview = reviewDate.AddDays(5);

        var result = season.AdjustCarePlan(
            oneTimeAction.Id,
            originalRule: "Rule",
            adjustedRule: "Rule beyond review date",
            reason: "Task allowed after review reminder",
            effectiveDate: _today,
            newCycleIntervalDays: null,
            newOneTimeDate: dateBeyondReview,
            targetStageId: activeStage.Id,
            asOfDate: _today,
            nowUtc: _nowUtc);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.AppliedExpectedDate, Is.EqualTo(dateBeyondReview));
        Assert.That(result.Value.AppliedAt, Is.EqualTo(_nowUtc));
    }

    [Test]
    public void AdjustCarePlan_InstructionsOnly_OnRecurringAndOneTime_PreservesExpectedDateAndGeneratesReceipt()
    {
        var (season, activeStage, recAction, oneTimeAction, _, _) = CreateValidTestSeason(startDate: _today, endDate: _today.AddDays(100));
        var initialRecDate = activeStage.ExpectedCares.First(e => e.CareActionId == recAction.Id).ExpectedDate;
        var initialOneTimeDate = activeStage.ExpectedCares.First(e => e.CareActionId == oneTimeAction.Id).ExpectedDate;

        var recResult = season.AdjustCarePlan(
            recAction.Id,
            originalRule: "Normal watering",
            adjustedRule: "Drip irrigation with soluble fertilizer",
            reason: "Update watering instructions only",
            effectiveDate: _today.AddDays(3),
            newCycleIntervalDays: null,
            newOneTimeDate: null,
            targetStageId: activeStage.Id,
            asOfDate: _today.AddDays(3),
            nowUtc: _nowUtc);

        Assert.That(recResult.IsSuccess, Is.True);
        Assert.That(recResult.Value.Status, Is.EqualTo(CarePlanAdjustmentStatus.Applied));
        Assert.That(recResult.Value.AppliedAt, Is.EqualTo(_nowUtc));
        Assert.That(recResult.Value.AppliedExpectedDate, Is.EqualTo(initialRecDate));
        Assert.That(recResult.Value.AnchorVerifiedDate, Is.Null);
        Assert.That(activeStage.ExpectedCares.First(e => e.CareActionId == recAction.Id).ExpectedDate, Is.EqualTo(initialRecDate));

        var oneTimeResult = season.AdjustCarePlan(
            oneTimeAction.Id,
            originalRule: "Standard pruning",
            adjustedRule: "Sanitize tools before pruning",
            reason: "Update pruning instructions only",
            effectiveDate: _today.AddDays(4),
            newCycleIntervalDays: null,
            newOneTimeDate: null,
            targetStageId: activeStage.Id,
            asOfDate: _today.AddDays(4),
            nowUtc: _nowUtc.AddDays(1));

        Assert.That(oneTimeResult.IsSuccess, Is.True);
        Assert.That(oneTimeResult.Value.Status, Is.EqualTo(CarePlanAdjustmentStatus.Applied));
        Assert.That(oneTimeResult.Value.AppliedAt, Is.EqualTo(_nowUtc.AddDays(1)));
        Assert.That(oneTimeResult.Value.AppliedExpectedDate, Is.EqualTo(initialOneTimeDate));
        Assert.That(oneTimeResult.Value.AnchorVerifiedDate, Is.Null);
        Assert.That(activeStage.ExpectedCares.First(e => e.CareActionId == oneTimeAction.Id).ExpectedDate, Is.EqualTo(initialOneTimeDate));
    }

    [Test]
    public void AdjustCarePlan_FutureEffectiveDate_RemainsPendingWithoutMutatingSchedule()
    {
        var (season, activeStage, recAction, _, _, _) = CreateValidTestSeason(startDate: _today, endDate: _today.AddDays(100));
        var initialExpectedDate = activeStage.ExpectedCares.First(e => e.CareActionId == recAction.Id).ExpectedDate;

        var futureEffectiveDate = _today.AddDays(20);

        var result = season.AdjustCarePlan(
            recAction.Id,
            originalRule: "Every 7 days",
            adjustedRule: "Every 3 days",
            reason: "Future adjustment",
            effectiveDate: futureEffectiveDate,
            newCycleIntervalDays: 3,
            newOneTimeDate: null,
            targetStageId: activeStage.Id,
            asOfDate: _today,
            nowUtc: _nowUtc);

        Assert.That(result.IsSuccess, Is.True);
        var adjustment = result.Value;
        Assert.That(adjustment.Status, Is.EqualTo(CarePlanAdjustmentStatus.Pending));
        Assert.That(adjustment.AppliedAt, Is.Null);
        Assert.That(adjustment.AppliedExpectedDate, Is.Null);

        var expectedCare = activeStage.ExpectedCares.First(e => e.CareActionId == recAction.Id);
        Assert.That(expectedCare.ExpectedDate, Is.EqualTo(initialExpectedDate));
    }

    [Test]
    public void ApplyEffectiveAdjustment_AppliedRecord_IsIdempotentAndDoesNotReplay()
    {
        var (season, activeStage, recAction, _, _, _) = CreateValidTestSeason(startDate: _today, endDate: _today.AddDays(100));

        var verifiedDate1 = _today.AddDays(2);
        var effectiveDate = _today.AddDays(5);
        var adjustResult = season.AdjustCarePlan(
            recAction.Id,
            originalRule: "Rule",
            adjustedRule: "Rule new",
            reason: "Reason",
            effectiveDate: effectiveDate,
            newCycleIntervalDays: 5,
            newOneTimeDate: null,
            targetStageId: activeStage.Id,
            lastTaskVerifiedDate: verifiedDate1,
            asOfDate: effectiveDate,
            nowUtc: _nowUtc);

        var adjustment = adjustResult.Value;
        var appliedExpected = adjustment.AppliedExpectedDate;

        var newerVerifiedDate = _today.AddDays(10);
        var reapplyResult = season.ApplyEffectiveAdjustment(adjustment.Id, _today.AddDays(12), _nowUtc.AddDays(7), newerVerifiedDate);

        Assert.That(reapplyResult.IsSuccess, Is.True);
        Assert.That(adjustment.Status, Is.EqualTo(CarePlanAdjustmentStatus.Applied));
        Assert.That(adjustment.AppliedExpectedDate, Is.EqualTo(appliedExpected));
        Assert.That(adjustment.AnchorVerifiedDate, Is.EqualTo(verifiedDate1));
        Assert.That(adjustment.AppliedAt, Is.EqualTo(_nowUtc));
    }

    [Test]
    public void AdjustCarePlan_DuplicateEffectiveDateOnSameTarget_ReturnsAdjustmentAlreadyExistsForDate()
    {
        var (season, activeStage, recAction, _, _, _) = CreateValidTestSeason(startDate: _today, endDate: _today.AddDays(100));
        var effectiveDate = _today.AddDays(10);

        var first = season.AdjustCarePlan(
            recAction.Id,
            originalRule: "Rule 1",
            adjustedRule: "Rule 1 adjusted",
            reason: "Reason 1",
            effectiveDate: effectiveDate,
            newCycleIntervalDays: 4,
            newOneTimeDate: null,
            targetStageId: activeStage.Id,
            asOfDate: _today,
            nowUtc: _nowUtc);
        Assert.That(first.IsSuccess, Is.True);

        var second = season.AdjustCarePlan(
            recAction.Id,
            originalRule: "Rule 1 adjusted",
            adjustedRule: "Rule 1 adjusted again",
            reason: "Reason 2",
            effectiveDate: effectiveDate,
            newCycleIntervalDays: 5,
            newOneTimeDate: null,
            targetStageId: activeStage.Id,
            asOfDate: _today,
            nowUtc: _nowUtc);

        Assert.That(second.IsFailure, Is.True);
        Assert.That(second.Error, Is.EqualTo(CropSeasonErrors.AdjustmentAlreadyExistsForDate));
    }

    [Test]
    public void AdjustCarePlan_BackdatedToAlreadyAppliedAdjustment_ReturnsBackdatedAdjustmentConflict()
    {
        var (season, activeStage, recAction, _, _, _) = CreateValidTestSeason(startDate: _today, endDate: _today.AddDays(100));

        var appliedDate = _today.AddDays(10);
        var first = season.AdjustCarePlan(
            recAction.Id,
            originalRule: "Rule",
            adjustedRule: "Rule applied",
            reason: "Reason",
            effectiveDate: appliedDate,
            newCycleIntervalDays: 5,
            newOneTimeDate: null,
            targetStageId: activeStage.Id,
            asOfDate: appliedDate,
            nowUtc: _nowUtc);
        Assert.That(first.IsSuccess, Is.True);
        Assert.That(first.Value.Status, Is.EqualTo(CarePlanAdjustmentStatus.Applied));

        var backdated = season.AdjustCarePlan(
            recAction.Id,
            originalRule: "Rule",
            adjustedRule: "Rule backdated",
            reason: "Reason backdated",
            effectiveDate: _today.AddDays(5),
            newCycleIntervalDays: 3,
            newOneTimeDate: null,
            targetStageId: activeStage.Id,
            asOfDate: _today,
            nowUtc: _nowUtc);

        Assert.That(backdated.IsFailure, Is.True);
        Assert.That(backdated.Error, Is.EqualTo(CropSeasonErrors.BackdatedAdjustmentConflict));
    }

    [Test]
    public void AdjustCarePlan_MutuallyExclusivePayload_BothIntervalAndOneTimeDate_ReturnsError()
    {
        var (season, activeStage, recAction, _, _, _) = CreateValidTestSeason(startDate: _today, endDate: _today.AddDays(100));

        var result = season.AdjustCarePlan(
            recAction.Id,
            originalRule: "Rule",
            adjustedRule: "Rule",
            reason: "Reason",
            effectiveDate: _today.AddDays(5),
            newCycleIntervalDays: 5,
            newOneTimeDate: _today.AddDays(15),
            targetStageId: activeStage.Id,
            asOfDate: _today,
            nowUtc: _nowUtc);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CropSeasonErrors.InvalidAdjustmentPayload));
    }

    [Test]
    public void AdjustmentReceipt_Transitions_MarkFailedAndMarkSuperseded_UpdatePendingStateCorrectly()
    {
        var (season, activeStage, recAction, oneTimeAction, _, _) = CreateValidTestSeason(startDate: _today, endDate: _today.AddDays(100));

        var result1 = season.AdjustCarePlan(
            recAction.Id,
            originalRule: "Rule",
            adjustedRule: "Rule",
            reason: "Reason 1",
            effectiveDate: _today.AddDays(20),
            newCycleIntervalDays: 4,
            newOneTimeDate: null,
            targetStageId: activeStage.Id,
            asOfDate: _today,
            nowUtc: _nowUtc);

        var adj1 = result1.Value;
        Assert.That(adj1.Status, Is.EqualTo(CarePlanAdjustmentStatus.Pending));

        var nextAttempt = _nowUtc.AddMinutes(30);
        adj1.MarkFailed("TransientDatabaseError", nextAttempt);

        Assert.That(adj1.FailureCount, Is.EqualTo(1));
        Assert.That(adj1.ErrorMessage, Is.EqualTo("TransientDatabaseError"));
        Assert.That(adj1.NextAttemptAt, Is.EqualTo(nextAttempt));
        Assert.That(adj1.Status, Is.EqualTo(CarePlanAdjustmentStatus.Pending));

        adj1.MarkFailed("TransientTimeout", nextAttempt.AddMinutes(30));
        adj1.MarkFailed("TransientTimeout", nextAttempt.AddMinutes(60));
        Assert.That(adj1.Status, Is.EqualTo(CarePlanAdjustmentStatus.Failed));
        Assert.That(adj1.FailureCount, Is.EqualTo(3));

        var result2 = season.AdjustCarePlan(
            oneTimeAction.Id,
            originalRule: "Rule",
            adjustedRule: "Rule 2",
            reason: "Reason 2",
            effectiveDate: _today.AddDays(25),
            newCycleIntervalDays: null,
            newOneTimeDate: _today.AddDays(35),
            targetStageId: activeStage.Id,
            asOfDate: _today,
            nowUtc: _nowUtc);

        var adj2 = result2.Value;
        adj2.MarkSuperseded("Target stage is no longer active");
        Assert.That(adj2.Status, Is.EqualTo(CarePlanAdjustmentStatus.Superseded));
        Assert.That(adj2.ErrorMessage, Is.EqualTo("Target stage is no longer active"));
    }

    // --- D1 Regressions ---

    [Test]
    public void AdjustCarePlan_ImmediateApply_WhenNowUtcMissing_FailsWithoutMutatingScheduleOrAddingAdjustment()
    {
        var (season, activeStage, recAction, _, _, _) = CreateValidTestSeason(startDate: _today, endDate: _today.AddDays(100));
        var initialExpectedDate = activeStage.ExpectedCares.First(e => e.CareActionId == recAction.Id).ExpectedDate;

        var result = season.AdjustCarePlan(
            recAction.Id,
            originalRule: "Every 7 days",
            adjustedRule: "Every 3 days",
            reason: "Missing timestamp test",
            effectiveDate: _today,
            newCycleIntervalDays: 3,
            newOneTimeDate: null,
            targetStageId: activeStage.Id,
            lastTaskVerifiedDate: _today.AddDays(-2),
            asOfDate: _today,
            nowUtc: null);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(season.CarePlan!.Adjustments, Is.Empty);
        Assert.That(activeStage.ExpectedCares.First(e => e.CareActionId == recAction.Id).ExpectedDate, Is.EqualTo(initialExpectedDate));
    }

    [Test]
    public void ApplyEffectiveAdjustment_WhenNowUtcMissing_FailsWithoutMutatingScheduleOrReceipt()
    {
        var (season, activeStage, recAction, _, _, _) = CreateValidTestSeason(startDate: _today, endDate: _today.AddDays(100));
        var initialExpectedDate = activeStage.ExpectedCares.First(e => e.CareActionId == recAction.Id).ExpectedDate;
        var effectiveDate = _today.AddDays(5);

        var createResult = season.AdjustCarePlan(
            recAction.Id,
            originalRule: "Every 7 days",
            adjustedRule: "Every 3 days",
            reason: "Future adjustment",
            effectiveDate: effectiveDate,
            newCycleIntervalDays: 3,
            newOneTimeDate: null,
            targetStageId: activeStage.Id,
            lastTaskVerifiedDate: _today.AddDays(1),
            asOfDate: _today,
            nowUtc: _nowUtc);
        Assert.That(createResult.IsSuccess, Is.True);
        var adjustment = createResult.Value;

        var applyResult = season.ApplyEffectiveAdjustment(adjustment.Id, effectiveDate, nowUtc: null);

        Assert.That(applyResult.IsFailure, Is.True);
        Assert.That(adjustment.Status, Is.EqualTo(CarePlanAdjustmentStatus.Pending));
        Assert.That(adjustment.AppliedAt, Is.Null);
        Assert.That(adjustment.AppliedExpectedDate, Is.Null);
        Assert.That(activeStage.ExpectedCares.First(e => e.CareActionId == recAction.Id).ExpectedDate, Is.EqualTo(initialExpectedDate));
    }

    [Test]
    public void ApplyEffectiveAdjustments_WhenNowUtcMissing_FailsWithoutMutatingScheduleOrReceipt()
    {
        var (season, activeStage, recAction, _, _, _) = CreateValidTestSeason(startDate: _today, endDate: _today.AddDays(100));
        var initialExpectedDate = activeStage.ExpectedCares.First(e => e.CareActionId == recAction.Id).ExpectedDate;
        var effectiveDate = _today.AddDays(5);

        var createResult = season.AdjustCarePlan(
            recAction.Id,
            originalRule: "Every 7 days",
            adjustedRule: "Every 3 days",
            reason: "Future adjustment",
            effectiveDate: effectiveDate,
            newCycleIntervalDays: 3,
            newOneTimeDate: null,
            targetStageId: activeStage.Id,
            lastTaskVerifiedDate: _today.AddDays(1),
            asOfDate: _today,
            nowUtc: _nowUtc);
        Assert.That(createResult.IsSuccess, Is.True);
        var adjustment = createResult.Value;

        var applyResult = season.ApplyEffectiveAdjustments(effectiveDate, nowUtc: null);

        Assert.That(applyResult.IsFailure, Is.True);
        Assert.That(adjustment.Status, Is.EqualTo(CarePlanAdjustmentStatus.Pending));
        Assert.That(adjustment.AppliedAt, Is.Null);
        Assert.That(adjustment.AppliedExpectedDate, Is.Null);
        Assert.That(activeStage.ExpectedCares.First(e => e.CareActionId == recAction.Id).ExpectedDate, Is.EqualTo(initialExpectedDate));
    }

    [Test]
    public void ApplyEffectiveAdjustment_WhenAdjustmentIsFailed_DoesNotApplyAndReturnsFailure()
    {
        var (season, activeStage, recAction, _, _, _) = CreateValidTestSeason(startDate: _today, endDate: _today.AddDays(100));
        var initialExpectedDate = activeStage.ExpectedCares.First(e => e.CareActionId == recAction.Id).ExpectedDate;
        var effectiveDate = _today.AddDays(5);

        var adjustment = season.AdjustCarePlan(
            recAction.Id,
            originalRule: "Every 7 days",
            adjustedRule: "Every 3 days",
            reason: "Future adjustment",
            effectiveDate: effectiveDate,
            newCycleIntervalDays: 3,
            newOneTimeDate: null,
            targetStageId: activeStage.Id,
            lastTaskVerifiedDate: _today.AddDays(1),
            asOfDate: _today,
            nowUtc: _nowUtc).Value;

        adjustment.MarkFailed("TransientDatabaseError", _nowUtc.AddMinutes(30));
        adjustment.MarkFailed("TransientDatabaseError", _nowUtc.AddMinutes(60));
        adjustment.MarkFailed("TransientDatabaseError", _nowUtc.AddMinutes(90));
        Assert.That(adjustment.Status, Is.EqualTo(CarePlanAdjustmentStatus.Failed));

        var applyResult = season.ApplyEffectiveAdjustment(adjustment.Id, effectiveDate, nowUtc: _nowUtc.AddDays(5));

        Assert.That(applyResult.IsFailure, Is.True);
        Assert.That(adjustment.Status, Is.EqualTo(CarePlanAdjustmentStatus.Failed));
        Assert.That(adjustment.AppliedAt, Is.Null);
        Assert.That(adjustment.AppliedExpectedDate, Is.Null);
        Assert.That(activeStage.ExpectedCares.First(e => e.CareActionId == recAction.Id).ExpectedDate, Is.EqualTo(initialExpectedDate));
    }

    [Test]
    public void TerminalReceipts_AppliedAndSuperseded_AreImmutableAgainstMarkFailedAndMarkSuperseded()
    {
        var (season, activeStage, recAction, oneTimeAction, _, _) = CreateValidTestSeason(startDate: _today, endDate: _today.AddDays(100));

        var applied = season.AdjustCarePlan(
            recAction.Id,
            originalRule: "Every 7 days",
            adjustedRule: "Every 4 days",
            reason: "Immediate apply",
            effectiveDate: _today,
            newCycleIntervalDays: 4,
            newOneTimeDate: null,
            targetStageId: activeStage.Id,
            lastTaskVerifiedDate: _today.AddDays(1),
            asOfDate: _today,
            nowUtc: _nowUtc).Value;

        var expectedAppliedDate = applied.AppliedExpectedDate;
        applied.MarkFailed("TransientDatabaseError", _nowUtc.AddMinutes(30));
        applied.MarkSuperseded("Target stage is no longer active");

        Assert.That(applied.Status, Is.EqualTo(CarePlanAdjustmentStatus.Applied));
        Assert.That(applied.FailureCount, Is.EqualTo(0));
        Assert.That(applied.ErrorMessage, Is.Null);
        Assert.That(applied.NextAttemptAt, Is.Null);
        Assert.That(applied.AppliedAt, Is.EqualTo(_nowUtc));
        Assert.That(applied.AppliedExpectedDate, Is.EqualTo(expectedAppliedDate));

        var superseded = season.AdjustCarePlan(
            oneTimeAction.Id,
            originalRule: "Rule",
            adjustedRule: "Rule 2",
            reason: "Future one-time",
            effectiveDate: _today.AddDays(10),
            newCycleIntervalDays: null,
            newOneTimeDate: _today.AddDays(25),
            targetStageId: activeStage.Id,
            asOfDate: _today,
            nowUtc: _nowUtc).Value;

        superseded.MarkSuperseded("Target stage is no longer active");
        superseded.MarkFailed("TransientDatabaseError", _nowUtc.AddMinutes(30));

        Assert.That(superseded.Status, Is.EqualTo(CarePlanAdjustmentStatus.Superseded));
        Assert.That(superseded.FailureCount, Is.EqualTo(0));
        Assert.That(superseded.ErrorMessage, Is.EqualTo("Target stage is no longer active"));
        Assert.That(superseded.NextAttemptAt, Is.Null);
    }

    // --- D2 Regressions ---

    [Test]
    public void ApplyEffectiveAdjustments_Bulk_WhenPendingTargetsClosedStage_MarksSupersededWithoutMutatingActiveStage()
    {
        var (season, stage1, recAction1, _, baseline, sStage2) = CreateValidTestSeason(startDate: _today, endDate: _today.AddDays(100));
        var oneTimeAction2 = sStage2.CareActions.First(a => a.Recurrence == CareActionRecurrence.OneTime);
        var recAction2 = sStage2.CareActions.First(a => a.Recurrence == CareActionRecurrence.Recurring);

        var pendingStage1 = season.AdjustCarePlan(
            recAction1.Id,
            originalRule: "Every 7 days",
            adjustedRule: "Every 3 days",
            reason: "Future adjustment for stage 1",
            effectiveDate: _today.AddDays(40),
            newCycleIntervalDays: 3,
            newOneTimeDate: null,
            targetStageId: stage1.Id,
            asOfDate: _today,
            nowUtc: _nowUtc).Value;

        var transitionDate = _today.AddDays(30);
        var stage2OneTimeDate = transitionDate.AddDays(15);
        var transitionResult = season.ReviewStageTransition(
            stage1.Id,
            transitionDate,
            observations: "Stage 1 complete",
            decision: StageReviewDecision.Transition,
            reason: null,
            nextReviewDate: null,
            allTasksFinishedOrCancelled: true,
            baselineLifecycle: baseline,
            nextStageOneTimeDates: new Dictionary<Guid, DateOnly> { [oneTimeAction2.Id] = stage2OneTimeDate });
        Assert.That(transitionResult.IsSuccess, Is.True);

        var stage2 = season.Stages.First(s => s.Status == CropSeasonStageStatus.Active);
        var bulkResult = season.ApplyEffectiveAdjustments(_today.AddDays(45), nowUtc: _nowUtc.AddDays(45));

        Assert.That(bulkResult.IsSuccess, Is.True);
        Assert.That(pendingStage1.Status, Is.EqualTo(CarePlanAdjustmentStatus.Superseded));
        Assert.That(pendingStage1.ErrorMessage, Is.EqualTo("Target stage is no longer active"));
        Assert.That(stage2.ExpectedCares.First(e => e.CareActionId == recAction2.Id).ExpectedDate, Is.EqualTo(transitionDate));
        Assert.That(stage2.ExpectedCares.First(e => e.CareActionId == oneTimeAction2.Id).ExpectedDate, Is.EqualTo(stage2OneTimeDate));
    }

    [Test]
    public void ApplyEffectiveAdjustments_Bulk_WhenFailedPredecessorExistsOnSameTarget_BlocksNewerPendingWithoutStarvingOtherTarget()
    {
        var (season, activeStage, recAction, oneTimeAction, _, _) = CreateValidTestSeason(startDate: _today, endDate: _today.AddDays(100));
        var initialRecDate = activeStage.ExpectedCares.First(e => e.CareActionId == recAction.Id).ExpectedDate;

        var failedPredecessor = season.AdjustCarePlan(
            recAction.Id,
            originalRule: "Every 7 days",
            adjustedRule: "Every 4 days",
            reason: "First adjustment",
            effectiveDate: _today.AddDays(5),
            newCycleIntervalDays: 4,
            newOneTimeDate: null,
            targetStageId: activeStage.Id,
            asOfDate: _today,
            nowUtc: _nowUtc).Value;

        var newerPendingSameTarget = season.AdjustCarePlan(
            recAction.Id,
            originalRule: "Every 4 days",
            adjustedRule: "Every 2 days",
            reason: "Second adjustment",
            effectiveDate: _today.AddDays(10),
            newCycleIntervalDays: 2,
            newOneTimeDate: null,
            targetStageId: activeStage.Id,
            asOfDate: _today,
            nowUtc: _nowUtc).Value;

        var newOneTimeDate = _today.AddDays(35);
        var otherTargetPending = season.AdjustCarePlan(
            oneTimeAction.Id,
            originalRule: "After harvest",
            adjustedRule: "Day 35",
            reason: "Independent target",
            effectiveDate: _today.AddDays(10),
            newCycleIntervalDays: null,
            newOneTimeDate: newOneTimeDate,
            targetStageId: activeStage.Id,
            asOfDate: _today,
            nowUtc: _nowUtc).Value;

        failedPredecessor.MarkFailed("TransientDatabaseError", _nowUtc.AddMinutes(30));
        failedPredecessor.MarkFailed("TransientDatabaseError", _nowUtc.AddMinutes(60));
        failedPredecessor.MarkFailed("TransientDatabaseError", _nowUtc.AddMinutes(90));
        Assert.That(failedPredecessor.Status, Is.EqualTo(CarePlanAdjustmentStatus.Failed));

        var bulkResult = season.ApplyEffectiveAdjustments(_today.AddDays(12), nowUtc: _nowUtc.AddDays(12));

        Assert.That(bulkResult.IsSuccess, Is.True);
        Assert.That(newerPendingSameTarget.Status, Is.EqualTo(CarePlanAdjustmentStatus.Pending));
        Assert.That(newerPendingSameTarget.AppliedAt, Is.Null);
        Assert.That(activeStage.ExpectedCares.First(e => e.CareActionId == recAction.Id).ExpectedDate, Is.EqualTo(initialRecDate));

        Assert.That(otherTargetPending.Status, Is.EqualTo(CarePlanAdjustmentStatus.Applied));
        Assert.That(otherTargetPending.AppliedAt, Is.EqualTo(_nowUtc.AddDays(12)));
        Assert.That(activeStage.ExpectedCares.First(e => e.CareActionId == oneTimeAction.Id).ExpectedDate, Is.EqualTo(newOneTimeDate));
    }

    [Test]
    public void ApplyEffectiveAdjustment_Single_WhenOlderDuePendingExistsOnSameTarget_RejectsOutOfOrderApplication()
    {
        var (season, activeStage, recAction, _, _, _) = CreateValidTestSeason(startDate: _today, endDate: _today.AddDays(100));
        var initialRecDate = activeStage.ExpectedCares.First(e => e.CareActionId == recAction.Id).ExpectedDate;

        var olderPending = season.AdjustCarePlan(
            recAction.Id,
            originalRule: "Every 7 days",
            adjustedRule: "Every 5 days",
            reason: "Older pending",
            effectiveDate: _today.AddDays(5),
            newCycleIntervalDays: 5,
            newOneTimeDate: null,
            targetStageId: activeStage.Id,
            asOfDate: _today,
            nowUtc: _nowUtc).Value;

        var newerPending = season.AdjustCarePlan(
            recAction.Id,
            originalRule: "Every 5 days",
            adjustedRule: "Every 2 days",
            reason: "Newer pending",
            effectiveDate: _today.AddDays(10),
            newCycleIntervalDays: 2,
            newOneTimeDate: null,
            targetStageId: activeStage.Id,
            asOfDate: _today,
            nowUtc: _nowUtc).Value;

        var result = season.ApplyEffectiveAdjustment(newerPending.Id, _today.AddDays(12), nowUtc: _nowUtc.AddDays(12));

        Assert.That(result.IsFailure, Is.True);
        Assert.That(olderPending.Status, Is.EqualTo(CarePlanAdjustmentStatus.Pending));
        Assert.That(newerPending.Status, Is.EqualTo(CarePlanAdjustmentStatus.Pending));
        Assert.That(newerPending.AppliedAt, Is.Null);
        Assert.That(activeStage.ExpectedCares.First(e => e.CareActionId == recAction.Id).ExpectedDate, Is.EqualTo(initialRecDate));
    }

    [Test]
    public void ApplyEffectiveAdjustments_Bulk_WhenUnscopedScalarAnchorPassed_RejectsWithoutMutating()
    {
        var (season, activeStage, recAction, _, _, _) = CreateValidTestSeason(startDate: _today, endDate: _today.AddDays(100));
        var initialRecDate = activeStage.ExpectedCares.First(e => e.CareActionId == recAction.Id).ExpectedDate;

        var pending = season.AdjustCarePlan(
            recAction.Id,
            originalRule: "Every 7 days",
            adjustedRule: "Every 3 days",
            reason: "Future adjustment",
            effectiveDate: _today.AddDays(5),
            newCycleIntervalDays: 3,
            newOneTimeDate: null,
            targetStageId: activeStage.Id,
            asOfDate: _today,
            nowUtc: _nowUtc).Value;

        var result = season.ApplyEffectiveAdjustments(
            _today.AddDays(10),
            lastTaskVerifiedDate: _today.AddDays(2),
            careActionId: null,
            nowUtc: _nowUtc.AddDays(10));

        Assert.That(result.IsFailure, Is.True);
        Assert.That(pending.Status, Is.EqualTo(CarePlanAdjustmentStatus.Pending));
        Assert.That(pending.AppliedAt, Is.Null);
        Assert.That(activeStage.ExpectedCares.First(e => e.CareActionId == recAction.Id).ExpectedDate, Is.EqualTo(initialRecDate));
    }

    // --- D3 Regressions ---

    [Test]
    public void AdjustCarePlan_RecurringActionWithNewOneTimeDate_ReturnsFailureWithoutMutating()
    {
        var (season, activeStage, recAction, _, _, _) = CreateValidTestSeason(startDate: _today, endDate: _today.AddDays(100));
        var initialRecDate = activeStage.ExpectedCares.First(e => e.CareActionId == recAction.Id).ExpectedDate;

        var result = season.AdjustCarePlan(
            recAction.Id,
            originalRule: "Every 7 days",
            adjustedRule: "Invalid one-time date on recurring",
            reason: "Wrong payload type",
            effectiveDate: _today,
            newCycleIntervalDays: null,
            newOneTimeDate: _today.AddDays(15),
            targetStageId: activeStage.Id,
            asOfDate: _today,
            nowUtc: _nowUtc);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(season.CarePlan!.Adjustments, Is.Empty);
        Assert.That(activeStage.ExpectedCares.First(e => e.CareActionId == recAction.Id).ExpectedDate, Is.EqualTo(initialRecDate));
    }

    [Test]
    public void AdjustCarePlan_OneTimeActionWithNewCycleIntervalDays_ReturnsFailureWithoutMutating()
    {
        var (season, activeStage, _, oneTimeAction, _, _) = CreateValidTestSeason(startDate: _today, endDate: _today.AddDays(100));
        var initialOneTimeDate = activeStage.ExpectedCares.First(e => e.CareActionId == oneTimeAction.Id).ExpectedDate;

        var result = season.AdjustCarePlan(
            oneTimeAction.Id,
            originalRule: "After harvest",
            adjustedRule: "Invalid cycle on one-time",
            reason: "Wrong payload type",
            effectiveDate: _today,
            newCycleIntervalDays: 5,
            newOneTimeDate: null,
            targetStageId: activeStage.Id,
            asOfDate: _today,
            nowUtc: _nowUtc);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(season.CarePlan!.Adjustments, Is.Empty);
        Assert.That(activeStage.ExpectedCares.First(e => e.CareActionId == oneTimeAction.Id).ExpectedDate, Is.EqualTo(initialOneTimeDate));
    }

    [Test]
    public void MarkFailed_WithUnapprovedOrRawExceptionErrorCode_ReturnsFailureWithoutMutating()
    {
        var (season, activeStage, recAction, _, _, _) = CreateValidTestSeason(startDate: _today, endDate: _today.AddDays(100));

        var adjustment = season.AdjustCarePlan(
            recAction.Id,
            originalRule: "Every 7 days",
            adjustedRule: "Every 3 days",
            reason: "Future adjustment",
            effectiveDate: _today.AddDays(10),
            newCycleIntervalDays: 3,
            newOneTimeDate: null,
            targetStageId: activeStage.Id,
            asOfDate: _today,
            nowUtc: _nowUtc).Value;

        var rawResult = adjustment.MarkFailed("System.InvalidOperationException: stacktrace\nPassword=secret", _nowUtc.AddMinutes(30));

        Assert.That(rawResult.IsFailure, Is.True);
        Assert.That(rawResult.Error, Is.EqualTo(CropSeasonErrors.InvalidFailureErrorCode));
        Assert.That(adjustment.Status, Is.EqualTo(CarePlanAdjustmentStatus.Pending));
        Assert.That(adjustment.FailureCount, Is.EqualTo(0));
        Assert.That(adjustment.ErrorMessage, Is.Null);
        Assert.That(adjustment.NextAttemptAt, Is.Null);
    }

    [Test]
    public void TerminalReceipt_Failed_IsImmutableAgainstMarkFailedAndMarkSuperseded()
    {
        var (season, activeStage, recAction, _, _, _) = CreateValidTestSeason(startDate: _today, endDate: _today.AddDays(100));

        var adjustment = season.AdjustCarePlan(
            recAction.Id,
            originalRule: "Every 7 days",
            adjustedRule: "Every 3 days",
            reason: "Future adjustment",
            effectiveDate: _today.AddDays(10),
            newCycleIntervalDays: 3,
            newOneTimeDate: null,
            targetStageId: activeStage.Id,
            asOfDate: _today,
            nowUtc: _nowUtc).Value;

        Assert.That(adjustment.MarkFailed(CarePlanAdjustment.SafeFailureCodes.TransientDatabaseError, _nowUtc.AddMinutes(30)).IsSuccess, Is.True);
        Assert.That(adjustment.MarkFailed(CarePlanAdjustment.SafeFailureCodes.TransientDatabaseError, _nowUtc.AddMinutes(60)).IsSuccess, Is.True);
        Assert.That(adjustment.MarkFailed(CarePlanAdjustment.SafeFailureCodes.TransientTimeout, _nowUtc.AddMinutes(90)).IsSuccess, Is.True);
        Assert.That(adjustment.Status, Is.EqualTo(CarePlanAdjustmentStatus.Failed));

        var extraFail = adjustment.MarkFailed(CarePlanAdjustment.SafeFailureCodes.UnexpectedProcessingError, _nowUtc.AddMinutes(120));
        var supersedeAfterFail = adjustment.MarkSuperseded("Target stage is no longer active");

        Assert.That(extraFail.IsFailure, Is.True);
        Assert.That(supersedeAfterFail.IsFailure, Is.True);
        Assert.That(adjustment.Status, Is.EqualTo(CarePlanAdjustmentStatus.Failed));
        Assert.That(adjustment.FailureCount, Is.EqualTo(3));
        Assert.That(adjustment.ErrorMessage, Is.EqualTo(CarePlanAdjustment.SafeFailureCodes.TransientTimeout));
        Assert.That(adjustment.NextAttemptAt, Is.EqualTo(_nowUtc.AddMinutes(90)));
    }

    [Test]
    public void ApplyEffectiveAdjustments_Bulk_WithPerActionAnchorDictionary_AppliesDistinctAnchorsWithoutCrossActionLeak()
    {
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var baseline = VarietyLifecycle.Create(orchardId, varietyId, _today, 1).Value;
        var lStage = baseline.AddLifecycleStage(10, "Kinh doanh").Value;
        var sStage1 = lStage.AddSeasonalStage(10, "Ra hoa").Value;
        var recAction1 = sStage1.AddCareAction("Tưới nước", CareActionRecurrence.Recurring, 7, null).Value;
        var recAction2 = sStage1.AddCareAction("Bón phân", CareActionRecurrence.Recurring, 14, null).Value;
        var oneTimeAction = sStage1.AddCareAction("Tỉa cành", CareActionRecurrence.OneTime, null, "Sau thu hoạch").Value;

        var zone = Zone.Create(orchardId, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));
        var season = CropSeason.Create(
            zone.Id,
            varietyId,
            lStage.Id,
            baseline.Id,
            sStage1.Id,
            "Mùa vụ 2026",
            _today,
            _today.AddDays(100),
            baselineLifecycle: baseline,
            zone: zone).Value;
        season.ApplyCarePlan(baseline, _today, new Dictionary<Guid, DateOnly> { [oneTimeAction.Id] = _today.AddDays(20) });
        var activeStage = season.Stages.First(s => s.Status == CropSeasonStageStatus.Active);

        var adj1 = season.AdjustCarePlan(
            recAction1.Id,
            originalRule: "Every 7 days",
            adjustedRule: "Every 4 days",
            reason: "Action 1 adjustment",
            effectiveDate: _today.AddDays(5),
            newCycleIntervalDays: 4,
            newOneTimeDate: null,
            targetStageId: activeStage.Id,
            asOfDate: _today,
            nowUtc: _nowUtc).Value;

        var adj2 = season.AdjustCarePlan(
            recAction2.Id,
            originalRule: "Every 14 days",
            adjustedRule: "Every 10 days",
            reason: "Action 2 adjustment",
            effectiveDate: _today.AddDays(5),
            newCycleIntervalDays: 10,
            newOneTimeDate: null,
            targetStageId: activeStage.Id,
            asOfDate: _today,
            nowUtc: _nowUtc).Value;

        var verifiedDate1 = _today.AddDays(3);
        var anchors = new Dictionary<Guid, DateOnly>
        {
            [recAction1.Id] = verifiedDate1
        };

        var applyTime = _nowUtc.AddDays(6);
        var result = season.ApplyEffectiveAdjustments(_today.AddDays(6), applyTime, anchors);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(adj1.Status, Is.EqualTo(CarePlanAdjustmentStatus.Applied));
        Assert.That(adj1.AnchorVerifiedDate, Is.EqualTo(verifiedDate1));
        Assert.That(adj1.AppliedExpectedDate, Is.EqualTo(verifiedDate1.AddDays(4)));
        Assert.That(adj1.AppliedAt, Is.EqualTo(applyTime));

        Assert.That(adj2.Status, Is.EqualTo(CarePlanAdjustmentStatus.Applied));
        Assert.That(adj2.AnchorVerifiedDate, Is.Null);
        Assert.That(adj2.AppliedExpectedDate, Is.EqualTo(activeStage.StartDate!.Value));
        Assert.That(adj2.AppliedAt, Is.EqualTo(applyTime));
    }

    [Test]
    public void SupersedePendingAdjustment_WhenSeasonClosed_MarksSupersededOnceAndIsIdempotent()
    {
        var (season, activeStage, recAction, _, _, _) = CreateValidTestSeason(startDate: _today, endDate: _today.AddDays(100));

        var pending = season.AdjustCarePlan(
            recAction.Id,
            originalRule: "Every 7 days",
            adjustedRule: "Every 3 days",
            reason: "Future adjustment",
            effectiveDate: _today.AddDays(20),
            newCycleIntervalDays: 3,
            newOneTimeDate: null,
            targetStageId: activeStage.Id,
            asOfDate: _today,
            nowUtc: _nowUtc).Value;

        Assert.That(season.CloseSeason(_today.AddDays(15), allTasksFinishedOrCancelled: true).IsSuccess, Is.True);

        var first = season.SupersedePendingAdjustment(pending.Id, "Crop season is closed");
        var second = season.SupersedePendingAdjustment(pending.Id, "Crop season is closed");

        Assert.That(first.IsSuccess, Is.True);
        Assert.That(second.IsSuccess, Is.True);
        Assert.That(pending.Status, Is.EqualTo(CarePlanAdjustmentStatus.Superseded));
        Assert.That(pending.ErrorMessage, Is.EqualTo("Crop season is closed"));
        Assert.That(pending.AppliedAt, Is.Null);
    }

    [Test]
    public void AdjustCarePlan_ImmediateApply_DrainsOlderDuePendingInChronologicalOrder()
    {
        var (season, activeStage, recAction, _, _, _) = CreateValidTestSeason(startDate: _today, endDate: _today.AddDays(100));

        var olderPending = season.AdjustCarePlan(
            recAction.Id,
            originalRule: "Every 7 days",
            adjustedRule: "Every 5 days",
            reason: "Older pending",
            effectiveDate: _today.AddDays(5),
            newCycleIntervalDays: 5,
            newOneTimeDate: null,
            targetStageId: activeStage.Id,
            asOfDate: _today,
            nowUtc: _nowUtc).Value;

        var applyTime = _nowUtc.AddDays(10);
        var verifiedDate = _today.AddDays(8);
        var immediateResult = season.AdjustCarePlan(
            recAction.Id,
            originalRule: "Every 5 days",
            adjustedRule: "Every 3 days",
            reason: "Immediate apply drains older pending",
            effectiveDate: _today.AddDays(10),
            newCycleIntervalDays: 3,
            newOneTimeDate: null,
            targetStageId: activeStage.Id,
            lastTaskVerifiedDate: verifiedDate,
            asOfDate: _today.AddDays(10),
            nowUtc: applyTime);

        Assert.That(immediateResult.IsSuccess, Is.True);
        Assert.That(olderPending.Status, Is.EqualTo(CarePlanAdjustmentStatus.Applied));
        Assert.That(olderPending.AppliedAt, Is.EqualTo(applyTime));
        Assert.That(olderPending.AppliedExpectedDate, Is.EqualTo(verifiedDate.AddDays(5)));

        var current = immediateResult.Value;
        Assert.That(current.Status, Is.EqualTo(CarePlanAdjustmentStatus.Applied));
        Assert.That(current.AppliedAt, Is.EqualTo(applyTime));
        Assert.That(current.AppliedExpectedDate, Is.EqualTo(verifiedDate.AddDays(3)));
        Assert.That(activeStage.ExpectedCares.First(e => e.CareActionId == recAction.Id).ExpectedDate, Is.EqualTo(verifiedDate.AddDays(3)));
    }

    [Test]
    public void AdjustCarePlan_WithMismatchedBaselineLifecycle_FailsClosedWithoutMutating()
    {
        var (season, activeStage, recAction, _, _, _) = CreateValidTestSeason(startDate: _today, endDate: _today.AddDays(100));
        var initialExpectedDate = activeStage.ExpectedCares.First(e => e.CareActionId == recAction.Id).ExpectedDate;
        var (otherBaseline, _, _, _, _, _) = CreateTestBaseline(Guid.NewGuid(), Guid.NewGuid());

        var result = season.AdjustCarePlan(
            recAction.Id,
            originalRule: "Every 7 days",
            adjustedRule: "Every 3 days",
            reason: "Mismatched baseline",
            effectiveDate: _today,
            asOfDate: _today,
            nowUtc: _nowUtc,
            newCycleIntervalDays: 3,
            newOneTimeDate: null,
            lastTaskVerifiedDate: null,
            targetStageId: activeStage.Id,
            baselineLifecycle: otherBaseline);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo("CropSeason.BaselineLifecycleMismatch"));
        Assert.That(season.CarePlan!.Adjustments, Is.Empty);
        Assert.That(activeStage.ExpectedCares.First(e => e.CareActionId == recAction.Id).ExpectedDate, Is.EqualTo(initialExpectedDate));
    }

    [Test]
    public void LegacyNonReceipt_AdjustCarePlan_DoesNotFabricateAppliedReceiptAndCannotReplay()
    {
        var (season, activeStage, recAction, _, _, _) = CreateValidTestSeason(startDate: _today, endDate: _today.AddDays(100));
        var verifiedDate = _today.AddDays(2);

        var legacyResult = season.AdjustCarePlan(
            recAction.Id,
            originalRule: "Every 7 days",
            adjustedRule: "Every 4 days",
            reason: "Legacy caller without nowUtc",
            effectiveDate: _today.AddDays(5),
            newCycleIntervalDays: 4,
            lastTaskVerifiedDate: verifiedDate,
            asOfDate: _today.AddDays(5));

        Assert.That(legacyResult.IsSuccess, Is.True);
        var adjustment = legacyResult.Value;
        Assert.That(adjustment.Status, Is.EqualTo(CarePlanAdjustmentStatus.Pending));
        Assert.That(adjustment.AppliedAt, Is.Null);
        Assert.That(adjustment.AppliedExpectedDate, Is.Null);
        Assert.That(activeStage.ExpectedCares.First(e => e.CareActionId == recAction.Id).ExpectedDate, Is.EqualTo(verifiedDate.AddDays(4)));

        // Cannot be replayed via UC-049 or legacy apply
        var replayUc049 = season.ApplyEffectiveAdjustment(adjustment.Id, _today.AddDays(10), _nowUtc.AddDays(10), _today.AddDays(9));
        Assert.That(replayUc049.IsFailure, Is.True);
        Assert.That(adjustment.AppliedAt, Is.Null);
        Assert.That(activeStage.ExpectedCares.First(e => e.CareActionId == recAction.Id).ExpectedDate, Is.EqualTo(verifiedDate.AddDays(4)));
    }

    [Test]
    public void AdjustCarePlan_FuturePending_WhenNowUtcMissing_FailsWithoutAddingPendingAdjustment()
    {
        var (season, activeStage, recAction, _, _, _) = CreateValidTestSeason(startDate: _today, endDate: _today.AddDays(100));
        var initialExpectedDate = activeStage.ExpectedCares.First(e => e.CareActionId == recAction.Id).ExpectedDate;

        var result = season.AdjustCarePlan(
            recAction.Id,
            originalRule: "Every 7 days",
            adjustedRule: "Every 3 days",
            reason: "Future pending missing timestamp",
            effectiveDate: _today.AddDays(10),
            newCycleIntervalDays: 3,
            newOneTimeDate: null,
            targetStageId: activeStage.Id,
            asOfDate: _today,
            nowUtc: null);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CropSeasonErrors.AppliedTimestampRequired));
        Assert.That(season.CarePlan!.Adjustments, Is.Empty);
        Assert.That(activeStage.ExpectedCares.First(e => e.CareActionId == recAction.Id).ExpectedDate, Is.EqualTo(initialExpectedDate));
    }

    [Test]
    public void AdjustCarePlan_OneTime_OutOfBounds_BeforeStageStartOrAfterSeasonEnd_ReturnsInvalidDatesWithoutMutating()
    {
        var endDate = _today.AddDays(50);
        var (season, activeStage, _, oneTimeAction, _, _) = CreateValidTestSeason(startDate: _today, endDate: endDate);
        var initialOneTimeDate = activeStage.ExpectedCares.First(e => e.CareActionId == oneTimeAction.Id).ExpectedDate;

        var beforeStart = season.AdjustCarePlan(
            oneTimeAction.Id,
            originalRule: "After harvest",
            adjustedRule: "Before stage start",
            reason: "Invalid early date",
            effectiveDate: _today,
            newCycleIntervalDays: null,
            newOneTimeDate: activeStage.StartDate!.Value.AddDays(-1),
            targetStageId: activeStage.Id,
            asOfDate: _today,
            nowUtc: _nowUtc);

        var afterEnd = season.AdjustCarePlan(
            oneTimeAction.Id,
            originalRule: "After harvest",
            adjustedRule: "After season end",
            reason: "Invalid late date",
            effectiveDate: _today,
            newCycleIntervalDays: null,
            newOneTimeDate: endDate.AddDays(1),
            targetStageId: activeStage.Id,
            asOfDate: _today,
            nowUtc: _nowUtc);

        Assert.That(beforeStart.IsFailure, Is.True);
        Assert.That(beforeStart.Error, Is.EqualTo(CropSeasonErrors.InvalidDates));
        Assert.That(afterEnd.IsFailure, Is.True);
        Assert.That(afterEnd.Error, Is.EqualTo(CropSeasonErrors.InvalidDates));
        Assert.That(season.CarePlan!.Adjustments, Is.Empty);
        Assert.That(activeStage.ExpectedCares.First(e => e.CareActionId == oneTimeAction.Id).ExpectedDate, Is.EqualTo(initialOneTimeDate));
    }

    [Test]
    public void AdjustCarePlan_WhenOlderPendingExceeds50_ReturnsAdjustmentBacklogPendingWithoutMutating()
    {
        var (season, activeStage, recAction, _, _, _) = CreateValidTestSeason(startDate: _today, endDate: _today.AddDays(100));
        var initialExpectedDate = activeStage.ExpectedCares.First(e => e.CareActionId == recAction.Id).ExpectedDate;

        for (var i = 1; i <= 51; i++)
        {
            var pendingResult = season.AdjustCarePlan(
                recAction.Id,
                originalRule: "Every 7 days",
                adjustedRule: $"Every {i + 1} days",
                reason: $"Pending {i}",
                effectiveDate: _today.AddDays(i),
                newCycleIntervalDays: i + 1,
                newOneTimeDate: null,
                targetStageId: activeStage.Id,
                asOfDate: _today,
                nowUtc: _nowUtc);
            Assert.That(pendingResult.IsSuccess, Is.True);
        }

        var overflowResult = season.AdjustCarePlan(
            recAction.Id,
            originalRule: "Every 52 days",
            adjustedRule: "Every 3 days",
            reason: "Immediate apply with 51 older pending",
            effectiveDate: _today.AddDays(60),
            newCycleIntervalDays: 3,
            newOneTimeDate: null,
            targetStageId: activeStage.Id,
            asOfDate: _today.AddDays(60),
            nowUtc: _nowUtc.AddDays(60));

        Assert.That(overflowResult.IsFailure, Is.True);
        Assert.That(overflowResult.Error, Is.EqualTo(CropSeasonErrors.AdjustmentBacklogPending));
        Assert.That(season.CarePlan!.Adjustments, Has.Count.EqualTo(51));
        Assert.That(season.CarePlan.Adjustments.All(a => a.Status == CarePlanAdjustmentStatus.Pending), Is.True);
        Assert.That(activeStage.ExpectedCares.First(e => e.CareActionId == recAction.Id).ExpectedDate, Is.EqualTo(initialExpectedDate));
    }

    // --- R2 Anchor Regressions ---

    [Test]
    public void ApplyEffectiveAdjustment_Single_WhenStoredSnapshotExistsButExecutionAnchorIsNull_UsesStageStartQ2aAndNullAnchor()
    {
        var (season, activeStage, recAction, _, _, _) = CreateValidTestSeason(startDate: _today, endDate: _today.AddDays(100));
        var storedSnapshotDate = _today.AddDays(2);
        var effectiveDate = _today.AddDays(10);

        var pending = season.AdjustCarePlan(
            recAction.Id,
            originalRule: "Every 7 days",
            adjustedRule: "Every 5 days",
            reason: "Future adjustment with submission snapshot",
            effectiveDate: effectiveDate,
            newCycleIntervalDays: 5,
            newOneTimeDate: null,
            targetStageId: activeStage.Id,
            lastTaskVerifiedDate: storedSnapshotDate,
            asOfDate: _today,
            nowUtc: _nowUtc).Value;

        Assert.That(pending.LastTaskVerifiedDate, Is.EqualTo(storedSnapshotDate));

        var applyTime = _nowUtc.AddDays(10);
        var applyResult = season.ApplyEffectiveAdjustment(pending.Id, effectiveDate, applyTime, lastTaskVerifiedDate: null);

        Assert.That(applyResult.IsSuccess, Is.True);
        Assert.That(pending.Status, Is.EqualTo(CarePlanAdjustmentStatus.Applied));
        Assert.That(pending.AppliedAt, Is.EqualTo(applyTime));
        Assert.That(pending.AnchorVerifiedDate, Is.Null);
        Assert.That(pending.AppliedExpectedDate, Is.EqualTo(activeStage.StartDate!.Value));
        Assert.That(activeStage.ExpectedCares.First(e => e.CareActionId == recAction.Id).ExpectedDate, Is.EqualTo(activeStage.StartDate!.Value));
    }

    [Test]
    public void AdjustCarePlan_AtomicDrain_WhenOlderPendingHasStoredSnapshotButExecutionAnchorIsNull_UsesStageStartQ2aAndNullAnchor()
    {
        var (season, activeStage, recAction, _, _, _) = CreateValidTestSeason(startDate: _today, endDate: _today.AddDays(100));
        var storedSnapshotDate = _today.AddDays(2);

        var olderPending = season.AdjustCarePlan(
            recAction.Id,
            originalRule: "Every 7 days",
            adjustedRule: "Every 5 days",
            reason: "Older pending with submission snapshot",
            effectiveDate: _today.AddDays(5),
            newCycleIntervalDays: 5,
            newOneTimeDate: null,
            targetStageId: activeStage.Id,
            lastTaskVerifiedDate: storedSnapshotDate,
            asOfDate: _today,
            nowUtc: _nowUtc).Value;

        var applyTime = _nowUtc.AddDays(10);
        var drainResult = season.AdjustCarePlan(
            recAction.Id,
            originalRule: "Every 5 days",
            adjustedRule: "Every 3 days",
            reason: "Immediate apply with null execution anchor",
            effectiveDate: _today.AddDays(10),
            newCycleIntervalDays: 3,
            newOneTimeDate: null,
            targetStageId: activeStage.Id,
            lastTaskVerifiedDate: null,
            asOfDate: _today.AddDays(10),
            nowUtc: applyTime);

        Assert.That(drainResult.IsSuccess, Is.True);
        Assert.That(olderPending.Status, Is.EqualTo(CarePlanAdjustmentStatus.Applied));
        Assert.That(olderPending.AppliedAt, Is.EqualTo(applyTime));
        Assert.That(olderPending.AnchorVerifiedDate, Is.Null);
        Assert.That(olderPending.AppliedExpectedDate, Is.EqualTo(activeStage.StartDate!.Value));

        var current = drainResult.Value;
        Assert.That(current.Status, Is.EqualTo(CarePlanAdjustmentStatus.Applied));
        Assert.That(current.AppliedAt, Is.EqualTo(applyTime));
        Assert.That(current.AnchorVerifiedDate, Is.Null);
        Assert.That(current.AppliedExpectedDate, Is.EqualTo(activeStage.StartDate!.Value));
        Assert.That(activeStage.ExpectedCares.First(e => e.CareActionId == recAction.Id).ExpectedDate, Is.EqualTo(activeStage.StartDate!.Value));
    }

    [Test]
    public void ApplyEffectiveAdjustments_Bulk_WhenStoredSnapshotExistsAndMapEmptyOrNull_UsesStageStartQ2aConsistentWithSingleAndDrain()
    {
        var (season1, activeStage1, recAction1, _, _, _) = CreateValidTestSeason(startDate: _today, endDate: _today.AddDays(100));
        var (season2, activeStage2, recAction2, _, _, _) = CreateValidTestSeason(startDate: _today, endDate: _today.AddDays(100));
        var storedSnapshotDate = _today.AddDays(2);
        var effectiveDate = _today.AddDays(10);
        var applyTime = _nowUtc.AddDays(10);

        var pending1 = season1.AdjustCarePlan(
            recAction1.Id,
            originalRule: "Every 7 days",
            adjustedRule: "Every 5 days",
            reason: "Future pending 1",
            effectiveDate: effectiveDate,
            newCycleIntervalDays: 5,
            newOneTimeDate: null,
            targetStageId: activeStage1.Id,
            lastTaskVerifiedDate: storedSnapshotDate,
            asOfDate: _today,
            nowUtc: _nowUtc).Value;

        var pending2 = season2.AdjustCarePlan(
            recAction2.Id,
            originalRule: "Every 7 days",
            adjustedRule: "Every 5 days",
            reason: "Future pending 2",
            effectiveDate: effectiveDate,
            newCycleIntervalDays: 5,
            newOneTimeDate: null,
            targetStageId: activeStage2.Id,
            lastTaskVerifiedDate: storedSnapshotDate,
            asOfDate: _today,
            nowUtc: _nowUtc).Value;

        var emptyMapResult = season1.ApplyEffectiveAdjustments(effectiveDate, applyTime, new Dictionary<Guid, DateOnly>());
        var nullMapResult = season2.ApplyEffectiveAdjustments(effectiveDate, applyTime, lastTaskVerifiedDatesByAction: null);

        Assert.That(emptyMapResult.IsSuccess, Is.True);
        Assert.That(pending1.Status, Is.EqualTo(CarePlanAdjustmentStatus.Applied));
        Assert.That(pending1.AppliedAt, Is.EqualTo(applyTime));
        Assert.That(pending1.AnchorVerifiedDate, Is.Null);
        Assert.That(pending1.AppliedExpectedDate, Is.EqualTo(activeStage1.StartDate!.Value));
        Assert.That(activeStage1.ExpectedCares.First(e => e.CareActionId == recAction1.Id).ExpectedDate, Is.EqualTo(activeStage1.StartDate!.Value));

        Assert.That(nullMapResult.IsSuccess, Is.True);
        Assert.That(pending2.Status, Is.EqualTo(CarePlanAdjustmentStatus.Applied));
        Assert.That(pending2.AppliedAt, Is.EqualTo(applyTime));
        Assert.That(pending2.AnchorVerifiedDate, Is.Null);
        Assert.That(pending2.AppliedExpectedDate, Is.EqualTo(activeStage2.StartDate!.Value));
        Assert.That(activeStage2.ExpectedCares.First(e => e.CareActionId == recAction2.Id).ExpectedDate, Is.EqualTo(activeStage2.StartDate!.Value));
    }

    [Test]
    public void ApplyEffectiveAdjustment_SingleAndBulk_WhenFreshNonNullAnchorProvided_OverridesStoredSnapshot()
    {
        var (season1, activeStage1, recAction1, _, _, _) = CreateValidTestSeason(startDate: _today, endDate: _today.AddDays(100));
        var (season2, activeStage2, recAction2, _, _, _) = CreateValidTestSeason(startDate: _today, endDate: _today.AddDays(100));
        var storedSnapshotDate = _today.AddDays(2);
        var freshAnchorDate = _today.AddDays(7);
        var effectiveDate = _today.AddDays(10);
        var applyTime = _nowUtc.AddDays(10);

        var pending1 = season1.AdjustCarePlan(
            recAction1.Id,
            originalRule: "Every 7 days",
            adjustedRule: "Every 5 days",
            reason: "Single fresh anchor",
            effectiveDate: effectiveDate,
            newCycleIntervalDays: 5,
            newOneTimeDate: null,
            targetStageId: activeStage1.Id,
            lastTaskVerifiedDate: storedSnapshotDate,
            asOfDate: _today,
            nowUtc: _nowUtc).Value;

        var pending2 = season2.AdjustCarePlan(
            recAction2.Id,
            originalRule: "Every 7 days",
            adjustedRule: "Every 5 days",
            reason: "Bulk fresh anchor",
            effectiveDate: effectiveDate,
            newCycleIntervalDays: 5,
            newOneTimeDate: null,
            targetStageId: activeStage2.Id,
            lastTaskVerifiedDate: storedSnapshotDate,
            asOfDate: _today,
            nowUtc: _nowUtc).Value;

        var singleResult = season1.ApplyEffectiveAdjustment(pending1.Id, effectiveDate, applyTime, freshAnchorDate);
        var bulkResult = season2.ApplyEffectiveAdjustments(effectiveDate, applyTime, new Dictionary<Guid, DateOnly> { [recAction2.Id] = freshAnchorDate });

        Assert.That(singleResult.IsSuccess, Is.True);
        Assert.That(pending1.Status, Is.EqualTo(CarePlanAdjustmentStatus.Applied));
        Assert.That(pending1.AppliedAt, Is.EqualTo(applyTime));
        Assert.That(pending1.AnchorVerifiedDate, Is.EqualTo(freshAnchorDate));
        Assert.That(pending1.AppliedExpectedDate, Is.EqualTo(freshAnchorDate.AddDays(5)));
        Assert.That(activeStage1.ExpectedCares.First(e => e.CareActionId == recAction1.Id).ExpectedDate, Is.EqualTo(freshAnchorDate.AddDays(5)));

        Assert.That(bulkResult.IsSuccess, Is.True);
        Assert.That(pending2.Status, Is.EqualTo(CarePlanAdjustmentStatus.Applied));
        Assert.That(pending2.AppliedAt, Is.EqualTo(applyTime));
        Assert.That(pending2.AnchorVerifiedDate, Is.EqualTo(freshAnchorDate));
        Assert.That(pending2.AppliedExpectedDate, Is.EqualTo(freshAnchorDate.AddDays(5)));
        Assert.That(activeStage2.ExpectedCares.First(e => e.CareActionId == recAction2.Id).ExpectedDate, Is.EqualTo(freshAnchorDate.AddDays(5)));
    }
}
