using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.ParityGaps;

public sealed partial class SliceU3PlantsLifecycleSeasonDomainParityGapTests
{
    // UT-CSN-005 (trimming, distinct generated stage IDs, default ExpectedReviewDate)
    [Test]
    public void CropSeason_CreateAndApplyCarePlan_TrimsNameGeneratesDistinctStageIdsAndDefaultsExpectedReviewDate()
    {
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var (baseline, lStage, sStage1, sStage2, _, oneTimeAction) = CreateCropSeasonBaseline(orchardId, varietyId);
        var zone = CreateZone(orchardId);
        var startDate = _csnToday;

        var openEndedSeason = CropSeason.Create(
            zone.Id,
            varietyId,
            lStage.Id,
            baseline.Id,
            sStage1.Id,
            "  Spring Mango Season 2026  ",
            startDate,
            endDate: null,
            baselineLifecycle: baseline,
            zone: zone).Value;

        var openEndedPlanResult = openEndedSeason.ApplyCarePlan(
            baseline,
            startDate.AddDays(1),
            new Dictionary<Guid, DateOnly> { [oneTimeAction.Id] = startDate.AddDays(5) });

        var boundedEndDate = startDate.AddDays(120);
        var boundedSeason = CropSeason.Create(
            zone.Id,
            varietyId,
            lStage.Id,
            baseline.Id,
            sStage1.Id,
            "  Bounded Season  ",
            startDate,
            endDate: boundedEndDate,
            baselineLifecycle: baseline,
            zone: zone).Value;

        var boundedPlanResult = boundedSeason.ApplyCarePlan(
            baseline,
            startDate.AddDays(1),
            new Dictionary<Guid, DateOnly> { [oneTimeAction.Id] = startDate.AddDays(5) });

        Assert.That(openEndedPlanResult.IsSuccess, Is.True);
        Assert.That(boundedPlanResult.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(openEndedSeason.SeasonName, Is.EqualTo("Spring Mango Season 2026"));
            Assert.That(openEndedSeason.Status, Is.EqualTo(CropSeasonStatus.Active));
            Assert.That(openEndedSeason.Stages, Has.Count.EqualTo(2));

            var openStage1 = openEndedSeason.Stages.First(s => s.SeasonalStageId == sStage1.Id);
            var openStage2 = openEndedSeason.Stages.First(s => s.SeasonalStageId == sStage2.Id);
            Assert.That(openStage1.Id, Is.Not.EqualTo(sStage1.Id));
            Assert.That(openStage2.Id, Is.Not.EqualTo(sStage2.Id));
            Assert.That(openStage1.Id, Is.Not.EqualTo(openStage2.Id));
            Assert.That(openStage1.ExpectedReviewDate, Is.EqualTo(startDate.AddDays(30)));
            Assert.That(openStage2.ExpectedReviewDate, Is.EqualTo(startDate.AddDays(30)));

            Assert.That(boundedSeason.SeasonName, Is.EqualTo("Bounded Season"));
            var boundedStage1 = boundedSeason.Stages.First(s => s.SeasonalStageId == sStage1.Id);
            var boundedStage2 = boundedSeason.Stages.First(s => s.SeasonalStageId == sStage2.Id);
            Assert.That(boundedStage1.ExpectedReviewDate, Is.EqualTo(boundedEndDate));
            Assert.That(boundedStage2.ExpectedReviewDate, Is.EqualTo(boundedEndDate));
        });
    }

    // UT-CSN-005 (OneTime/review bounds & Closed status precedence)
    [Test]
    public void CropSeason_ApplyCarePlan_EnforcesDateBoundsAndClosedStatusPrecedenceBeforeCarePlanCheck()
    {
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var (baseline, lStage, sStage1, sStage2, _, oneTimeAction) = CreateCropSeasonBaseline(orchardId, varietyId);
        var zone = CreateZone(orchardId);
        var startDate = new DateOnly(2026, 11, 15);
        var endDate = new DateOnly(2027, 5, 15);

        CropSeason CreateBoundedSeason() => CropSeason.Create(
            zone.Id, varietyId, lStage.Id, baseline.Id, sStage1.Id,
            "Mango Season", startDate, endDate, baseline, zone).Value;

        var oneTimeBefore = CreateBoundedSeason();
        var oneTimeBeforeResult = oneTimeBefore.ApplyCarePlan(
            baseline, startDate,
            new Dictionary<Guid, DateOnly> { [oneTimeAction.Id] = startDate.AddDays(-1) });

        var oneTimeAfter = CreateBoundedSeason();
        var oneTimeAfterResult = oneTimeAfter.ApplyCarePlan(
            baseline, startDate,
            new Dictionary<Guid, DateOnly> { [oneTimeAction.Id] = endDate.AddDays(1) });

        var reviewBefore = CreateBoundedSeason();
        var reviewBeforeResult = reviewBefore.ApplyCarePlan(
            baseline, startDate,
            new Dictionary<Guid, DateOnly> { [oneTimeAction.Id] = startDate },
            new Dictionary<Guid, DateOnly> { [sStage1.Id] = startDate.AddDays(-1) });

        var reviewAfter = CreateBoundedSeason();
        var reviewAfterResult = reviewAfter.ApplyCarePlan(
            baseline, startDate,
            new Dictionary<Guid, DateOnly> { [oneTimeAction.Id] = endDate },
            new Dictionary<Guid, DateOnly> { [sStage2.Id] = endDate.AddDays(1) });

        var boundarySeason = CreateBoundedSeason();
        var boundaryResult = boundarySeason.ApplyCarePlan(
            baseline, startDate,
            new Dictionary<Guid, DateOnly> { [oneTimeAction.Id] = startDate },
            new Dictionary<Guid, DateOnly> { [sStage1.Id] = startDate, [sStage2.Id] = endDate });

        // Closed unapplied season returns SeasonNotActive
        var closedUnapplied = CreateBoundedSeason();
        Assert.That(closedUnapplied.CloseSeason(endDate, allTasksFinishedOrCancelled: true).IsSuccess, Is.True);
        var closedUnappliedResult = closedUnapplied.ApplyCarePlan(
            baseline, startDate,
            new Dictionary<Guid, DateOnly> { [oneTimeAction.Id] = startDate });

        // Closed applied season ALSO returns SeasonNotActive (Domain checks Status != Active before CarePlan != null)
        var closedApplied = CreateBoundedSeason();
        Assert.That(closedApplied.ApplyCarePlan(
            baseline, startDate,
            new Dictionary<Guid, DateOnly> { [oneTimeAction.Id] = startDate }).IsSuccess, Is.True);
        Assert.That(closedApplied.CloseSeason(endDate, allTasksFinishedOrCancelled: true).IsSuccess, Is.True);
        var closedAppliedResult = closedApplied.ApplyCarePlan(
            baseline, startDate,
            new Dictionary<Guid, DateOnly> { [oneTimeAction.Id] = startDate });

        Assert.Multiple(() =>
        {
            Assert.That(oneTimeBeforeResult.IsFailure, Is.True);
            Assert.That(oneTimeBeforeResult.Error, Is.EqualTo(CropSeasonErrors.InvalidDates));
            Assert.That(oneTimeBefore.CarePlan, Is.Null);
            Assert.That(oneTimeBefore.Stages, Is.Empty);

            Assert.That(oneTimeAfterResult.IsFailure, Is.True);
            Assert.That(oneTimeAfterResult.Error, Is.EqualTo(CropSeasonErrors.InvalidDates));
            Assert.That(oneTimeAfter.CarePlan, Is.Null);
            Assert.That(oneTimeAfter.Stages, Is.Empty);

            Assert.That(reviewBeforeResult.IsFailure, Is.True);
            Assert.That(reviewBeforeResult.Error, Is.EqualTo(CropSeasonErrors.InvalidDates));
            Assert.That(reviewBefore.CarePlan, Is.Null);
            Assert.That(reviewBefore.Stages, Is.Empty);

            Assert.That(reviewAfterResult.IsFailure, Is.True);
            Assert.That(reviewAfterResult.Error, Is.EqualTo(CropSeasonErrors.InvalidDates));
            Assert.That(reviewAfter.CarePlan, Is.Null);
            Assert.That(reviewAfter.Stages, Is.Empty);

            Assert.That(boundaryResult.IsSuccess, Is.True);

            Assert.That(closedUnappliedResult.IsFailure, Is.True);
            Assert.That(closedUnappliedResult.Error, Is.EqualTo(CropSeasonErrors.SeasonNotActive));
            Assert.That(closedUnapplied.CarePlan, Is.Null);
            Assert.That(closedUnapplied.Stages, Is.Empty);

            Assert.That(closedAppliedResult.IsFailure, Is.True);
            Assert.That(closedAppliedResult.Error, Is.EqualTo(CropSeasonErrors.SeasonNotActive));
        });
    }
}
