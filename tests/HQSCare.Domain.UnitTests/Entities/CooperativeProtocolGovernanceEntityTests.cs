using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

[TestFixture]
public class CooperativeProtocolGovernanceEntityTests
{
    private static readonly DateOnly _today = new(2026, 12, 5);
    private static readonly DateTimeOffset _nowUtc = new(2026, 12, 5, 6, 0, 0, TimeSpan.Zero);
    private static readonly GeometryFactory _geometryFactory = new(new PrecisionModel(), 4326);

    private static Zone CreateZone(Guid orchardId) =>
        Zone.Create(
            orchardId,
            "Zone A",
            _geometryFactory.CreatePolygon([
                new Coordinate(106.0, 10.0),
                new Coordinate(106.01, 10.0),
                new Coordinate(106.01, 10.01),
                new Coordinate(106.0, 10.01),
                new Coordinate(106.0, 10.0)
            ]));

    private static VarietyLifecycle CreatePublishedProtocol(
        CareEnforcementLevel enforcementLevel = CareEnforcementLevel.Mandatory,
        int allowedToleranceDays = 2)
    {
        var lifecycle = VarietyLifecycle.CreatePublished(
            Guid.NewGuid(),
            "VG-GOV-01",
            "VietGAP Governance Protocol",
            _today,
            _today,
            Guid.NewGuid(),
            "Dr. Nguyen",
            "Chief Agronomist",
            "AGRO-999",
            _nowUtc).Value;

        var lStage = lifecycle.AddLifecycleStage(1, "Bearing").Value;
        var sStage1 = lStage.AddSeasonalStage(1, "Flowering", expectedDurationDays: 30, vietGapClauseRef: "TCVN-3.2").Value;
        sStage1.AddCareAction(
            "Mandatory Fungicide",
            CareActionRecurrence.Recurring,
            10,
            null,
            enforcementLevel: enforcementLevel,
            vietGapCriterionCode: "TCVN-3.2.2",
            allowedToleranceDays: allowedToleranceDays);
        var sStage2 = lStage.AddSeasonalStage(2, "Fruit Set", expectedDurationDays: 45).Value;
        sStage2.AddCareAction("Fruit Bagging", CareActionRecurrence.OneTime, null, "After fruit set");

        return lifecycle;
    }

    [Test]
    public void VarietyLifecycle_DraftToPublished_RequiresApproverCredentials_AndSetsCurrentStatus()
    {
        var draft = VarietyLifecycle.CreateDraft(
            Guid.NewGuid(),
            "VG-DRAFT-01",
            "Draft Protocol",
            _today,
            scopeType: ProtocolScopeType.DesignatedOrchards).Value;

        var lStage = draft.AddLifecycleStage(1, "Bearing").Value;
        var sStage = lStage.AddSeasonalStage(1, "Budbreak").Value;
        sStage.AddCareAction("Basal Fertilizer", CareActionRecurrence.OneTime, null, "Before flowering");

        Assert.Multiple(() =>
        {
            Assert.That(draft.Status, Is.EqualTo(ProtocolLifecycleStatus.Draft));
            Assert.That(draft.IsCurrent, Is.False);
            Assert.That(draft.ScopeType, Is.EqualTo(ProtocolScopeType.DesignatedOrchards));
        });

        var missingCreds = draft.PublishDraft(_today, Guid.Empty, "", "", "", _nowUtc);
        Assert.That(missingCreds.IsFailure, Is.True);
        Assert.That(missingCreds.Error.Code, Is.EqualTo(VarietyLifecycleErrors.ApproverCredentialsRequiredCode));

        var published = draft.PublishDraft(
            _today,
            Guid.NewGuid(),
            "Coop Rep",
            "Technical Director",
            "CERT-2026-01",
            _nowUtc);

        Assert.Multiple(() =>
        {
            Assert.That(published.IsSuccess, Is.True);
            Assert.That(draft.Status, Is.EqualTo(ProtocolLifecycleStatus.Published));
            Assert.That(draft.IsCurrent, Is.True);
            Assert.That(draft.ApproverCredentialRef, Is.EqualTo("CERT-2026-01"));
        });
    }

    [Test]
    public void ProtocolAdoption_AcknowledgeAndSupersede_FollowsExpectedStateMachine()
    {
        var adoption = ProtocolAdoption.Create(Guid.NewGuid(), Guid.NewGuid(), _nowUtc);
        Assert.That(adoption.AdoptionStatus, Is.EqualTo(ProtocolAdoptionStatus.PendingAcknowledgment));

        var ownerId = Guid.NewGuid();
        var ackResult = adoption.Acknowledge(ownerId, _nowUtc.AddHours(1));
        Assert.Multiple(() =>
        {
            Assert.That(ackResult.IsSuccess, Is.True);
            Assert.That(adoption.AdoptionStatus, Is.EqualTo(ProtocolAdoptionStatus.Adopted));
            Assert.That(adoption.AcknowledgedByUserId, Is.EqualTo(ownerId));
        });

        // Idempotent second acknowledge remains Adopted
        Assert.That(adoption.Acknowledge(ownerId, _nowUtc.AddHours(2)).IsSuccess, Is.True);

        var seasonId = Guid.NewGuid();
        var appliedResult = adoption.MarkSeasonApplied(seasonId);
        Assert.Multiple(() =>
        {
            Assert.That(appliedResult.IsSuccess, Is.True);
            Assert.That(adoption.FirstAppliedCropSeasonId, Is.EqualTo(seasonId));
            Assert.That(adoption.AcknowledgmentSource, Is.EqualTo(ProtocolAcknowledgmentSource.Explicit));
        });

        var pendingAdoption = ProtocolAdoption.Create(Guid.NewGuid(), Guid.NewGuid(), _nowUtc);
        pendingAdoption.Supersede();
        var blockedAck = pendingAdoption.Acknowledge(ownerId, _nowUtc.AddMinutes(5));
        Assert.Multiple(() =>
        {
            Assert.That(pendingAdoption.AdoptionStatus, Is.EqualTo(ProtocolAdoptionStatus.Superseded));
            Assert.That(blockedAck.IsFailure, Is.True);
            Assert.That(blockedAck.Error.Code, Is.EqualTo(VarietyLifecycleErrors.AdoptionSupersededCode));
        });
    }

    [Test]
    public void ProtocolAdoption_ApplyBeforeAcknowledging_PreservesFirstSourceAndSeason()
    {
        var adoption = ProtocolAdoption.Create(Guid.NewGuid(), Guid.NewGuid(), _nowUtc);
        var ownerId = Guid.NewGuid();
        var firstSeasonId = Guid.NewGuid();

        Assert.That(adoption.MarkSeasonApplied(firstSeasonId).IsSuccess, Is.True);
        Assert.That(adoption.AdoptionStatus, Is.EqualTo(ProtocolAdoptionStatus.PendingAcknowledgment));
        Assert.That(adoption.AcknowledgedAt, Is.Null);
        Assert.That(adoption.AcknowledgedByUserId, Is.Null);
        Assert.That(adoption.Acknowledge(ownerId, _nowUtc.AddDays(1)).IsSuccess, Is.True);
        Assert.That(adoption.MarkSeasonApplied(Guid.NewGuid()).IsSuccess, Is.True);

        Assert.Multiple(() =>
        {
            Assert.That(adoption.AcknowledgmentSource, Is.EqualTo(ProtocolAcknowledgmentSource.Explicit));
            Assert.That(adoption.AcknowledgedAt, Is.EqualTo(_nowUtc.AddDays(1)));
            Assert.That(adoption.FirstAppliedCropSeasonId, Is.EqualTo(firstSeasonId));
        });
    }

    [Test]
    public void ExpectedCare_ThreeTierComplianceLifecycle_AndGbr124Revert_BehavesCorrectly()
    {
        var lifecycle = CreatePublishedProtocol();
        var lStage = lifecycle.Stages.Single();
        var sStage1 = lStage.SeasonalStages.First();
        var zone = CreateZone(Guid.NewGuid());
        var season = CropSeason.Create(
            zone.Id,
            lifecycle.VarietyId,
            lStage.Id,
            lifecycle.Id,
            sStage1.Id,
            "Season 2026",
            _today,
            _today.AddDays(90),
            lifecycle,
            zone).Value;
        season.ApplyCarePlan(lifecycle, _today, null, new Dictionary<Guid, DateOnly> { [sStage1.Id] = _today.AddDays(30) });

        var activeStage = season.Stages.Single(s => s.Status == CropSeasonStageStatus.Active);
        var expected = activeStage.ExpectedCares.Single();
        Assert.That(expected.ComplianceStatus, Is.EqualTo(ExpectedCareComplianceStatus.Planned));
        Assert.That(expected.DueWindowEnd, Is.EqualTo(_today.AddDays(2)));
        Assert.That(expected.IsOverdue(_today.AddDays(2)), Is.False);
        Assert.That(expected.IsOverdue(_today.AddDays(3)), Is.True);

        // Task lifecycle & GBR-124 revert on cancellation
        expected.MarkTaskScheduled();
        Assert.That(expected.ComplianceStatus, Is.EqualTo(ExpectedCareComplianceStatus.TaskScheduled));
        expected.MarkInProgress();
        Assert.That(expected.ComplianceStatus, Is.EqualTo(ExpectedCareComplianceStatus.InProgress));
        expected.RevertToPlanned();
        Assert.That(expected.ComplianceStatus, Is.EqualTo(ExpectedCareComplianceStatus.Planned));

        // Transition blocked by unresolved due mandatory obligation
        var blockedTransition = season.ReviewStageTransition(
            activeStage.Id,
            _today.AddDays(5),
            "Ready for next stage",
            StageReviewDecision.Transition,
            reason: null,
            nextReviewDate: null,
            allTasksFinishedOrCancelled: true,
            baselineLifecycle: lifecycle);
        Assert.Multiple(() =>
        {
            Assert.That(blockedTransition.IsFailure, Is.True);
            Assert.That(blockedTransition.Error.Code, Is.EqualTo(CropSeasonErrors.UnresolvedMandatoryObligationsCode));
        });

        // Verify resolves the mandatory obligation and unblocks stage transition
        Assert.That(expected.MarkVerified(Guid.NewGuid(), expected.OccurrenceNumber), Is.True);
        Assert.That(expected.IsOverdue(_today.AddDays(10)), Is.False);

        var nextOneTimeDates = new Dictionary<Guid, DateOnly>
        {
            [lifecycle.Stages.Single().SeasonalStages.Last().CareActions.Single().Id] = _today.AddDays(25)
        };
        var allowedTransition = season.ReviewStageTransition(
            activeStage.Id,
            _today.AddDays(5),
            "Mandatory VietGAP spray verified",
            StageReviewDecision.Transition,
            reason: null,
            nextReviewDate: null,
            allTasksFinishedOrCancelled: true,
            baselineLifecycle: lifecycle,
            nextStageOneTimeDates: nextOneTimeDates);
        Assert.That(allowedTransition.IsSuccess, Is.True, allowedTransition.IsFailure ? allowedTransition.Error.Description : null);
    }

    [Test]
    public void SameDayRevision_LeavesPendingWorkUnchangedUntilCooperativeApproval()
    {
        var protocol = CreatePublishedProtocol(CareEnforcementLevel.Mandatory, allowedToleranceDays: 2);
        var lifecycle = protocol.Stages.Single();
        var phase = lifecycle.SeasonalStages.First();
        var action = phase.CareActions.Single();
        var zone = CreateZone(Guid.NewGuid());
        var season = CropSeason.Create(zone.Id, protocol.VarietyId, lifecycle.Id, protocol.Id, phase.Id,
            "Early season", _today, _today.AddDays(90), protocol, zone).Value;
        season.ApplyCarePlan(protocol, _today, null, new Dictionary<Guid, DateOnly> { [phase.Id] = _today.AddDays(30) });
        var stage = season.Stages.Single(s => s.Status == CropSeasonStageStatus.Active);
        var expected = stage.ExpectedCares.Single();
        var first = season.AdjustCarePlan(action.Id, "10 days", "11 days", "Cooler weather",
            _today, _today, _nowUtc, 11, null, _today, stage.Id, protocol);
        Assert.That(first.IsSuccess, Is.True);
        var previous = expected.ExpectedDate;
        var pending = season.AdjustCarePlan(action.Id, "11 days", "16 days", "Heavy rain",
            _today, _today, _nowUtc.AddMinutes(1), 16, null, _today, stage.Id, protocol);
        Assert.That(pending.IsSuccess, Is.True);
        Assert.That(pending.Value.ApprovalStatus, Is.EqualTo(CarePlanAdjustmentApprovalStatus.PendingExceptionReview));
        Assert.That(expected.ExpectedDate, Is.EqualTo(previous));
        var duplicate = season.AdjustCarePlan(action.Id, "11 days", "17 days", "More rain",
            _today, _today, _nowUtc.AddMinutes(2), 17, null, _today, stage.Id, protocol);
        Assert.That(duplicate.Error, Is.EqualTo(CropSeasonErrors.PendingExceptionAlreadyExists));

        var result = season.ReviewExceptionRequest(pending.Value.Id, true, Guid.NewGuid(), "AGRO-CERT-1",
            "Rain confirmed", _today.AddDays(1), _nowUtc.AddDays(1), _today, protocol);
        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(pending.Value.EffectiveDate, Is.EqualTo(_today.AddDays(1)));
            Assert.That(first.Value.EffectiveDate, Is.EqualTo(_today));
            Assert.That(pending.Value.Status, Is.EqualTo(CarePlanAdjustmentStatus.Applied));
            Assert.That(expected.ExpectedDate, Is.EqualTo(_today.AddDays(16)));
            Assert.That(season.CarePlan!.Adjustments, Has.Count.EqualTo(2));
        });
    }

    [Test]
    public void CarePlanAdjustment_MajorExceptionApprovalAndRejection_RespectsComplianceAndGbr77()
    {
        var lifecycle = CreatePublishedProtocol(CareEnforcementLevel.Mandatory, allowedToleranceDays: 2);
        var lStage = lifecycle.Stages.Single();
        var sStage1 = lStage.SeasonalStages.First();
        var action = sStage1.CareActions.Single();
        var zone = CreateZone(Guid.NewGuid());

        var season = CropSeason.Create(
            zone.Id,
            lifecycle.VarietyId,
            lStage.Id,
            lifecycle.Id,
            sStage1.Id,
            "Season Exception",
            _today,
            _today.AddDays(90),
            lifecycle,
            zone).Value;
        season.ApplyCarePlan(lifecycle, _today, null, new Dictionary<Guid, DateOnly> { [sStage1.Id] = _today.AddDays(30) });

        var activeStage = season.Stages.Single(s => s.Status == CropSeasonStageStatus.Active);
        var expected = activeStage.ExpectedCares.Single();

        // Deviation beyond tolerance (10d -> 16d with tolerance 2d) creates PendingExceptionReview
        var adjustmentResult = season.AdjustCarePlan(
            action.Id,
            "Every 10 days",
            "Every 16 days",
            "Heavy monsoon rain",
            effectiveDate: _today.AddDays(5),
            asOfDate: _today,
            nowUtc: _nowUtc,
            newCycleIntervalDays: 16,
            newOneTimeDate: null,
            lastTaskVerifiedDate: _today,
            targetStageId: activeStage.Id,
            baselineLifecycle: lifecycle);

        Assert.That(adjustmentResult.IsSuccess, Is.True);
        var adjustment = adjustmentResult.Value;
        Assert.Multiple(() =>
        {
            Assert.That(adjustment.DeviationClassification, Is.EqualTo(CarePlanDeviationClassification.MajorExceptionRequired));
            Assert.That(adjustment.ApprovalStatus, Is.EqualTo(CarePlanAdjustmentApprovalStatus.PendingExceptionReview));
            Assert.That(adjustment.Status, Is.EqualTo(CarePlanAdjustmentStatus.Pending));
            Assert.That(expected.ComplianceStatus, Is.EqualTo(ExpectedCareComplianceStatus.ExceptionPending));
        });

        // Approve exception
        var approveResult = adjustment.ApproveException(Guid.NewGuid(), "AGRO-CERT-1", "Rain justification accepted", _nowUtc.AddHours(2));
        Assert.Multiple(() =>
        {
            Assert.That(approveResult.IsSuccess, Is.True);
            Assert.That(adjustment.ApprovalStatus, Is.EqualTo(CarePlanAdjustmentApprovalStatus.ApprovedException));
            Assert.That(adjustment.Status, Is.EqualTo(CarePlanAdjustmentStatus.Pending));
        });

        expected.MarkExceptionApproved();
        Assert.That(expected.ComplianceStatus, Is.EqualTo(ExpectedCareComplianceStatus.ExceptionApproved));

        // Transition now unblocked for ExceptionApproved mandatory obligation
        var nextOneTimeDates = new Dictionary<Guid, DateOnly>
        {
            [lStage.SeasonalStages.Last().CareActions.Single().Id] = _today.AddDays(25)
        };
        var transitionAfterApproval = season.ReviewStageTransition(
            activeStage.Id,
            _today.AddDays(5),
            "Approved exception meets stage readiness",
            StageReviewDecision.Transition,
            reason: null,
            nextReviewDate: null,
            allTasksFinishedOrCancelled: true,
            baselineLifecycle: lifecycle,
            nextStageOneTimeDates: nextOneTimeDates);
        Assert.That(transitionAfterApproval.IsSuccess, Is.True, transitionAfterApproval.IsFailure ? transitionAfterApproval.Error.Description : null);

        // Second scenario: RejectException transitions to Superseded / Rejected
        var season2 = CropSeason.Create(
            zone.Id,
            lifecycle.VarietyId,
            lStage.Id,
            lifecycle.Id,
            sStage1.Id,
            "Season Reject",
            _today,
            _today.AddDays(90),
            lifecycle,
            zone).Value;
        season2.ApplyCarePlan(lifecycle, _today, null, new Dictionary<Guid, DateOnly> { [sStage1.Id] = _today.AddDays(30) });
        var stage2 = season2.Stages.Single(s => s.Status == CropSeasonStageStatus.Active);
        var adj2 = season2.AdjustCarePlan(
            action.Id,
            "Every 10 days",
            "Every 20 days",
            "Skipping spray",
            effectiveDate: _today.AddDays(4),
            asOfDate: _today,
            nowUtc: _nowUtc,
            newCycleIntervalDays: 20,
            newOneTimeDate: null,
            lastTaskVerifiedDate: _today,
            targetStageId: stage2.Id,
            baselineLifecycle: lifecycle).Value;

        var rejectResult = adj2.RejectException(Guid.NewGuid(), "AGRO-CERT-2", "Exceeds safe pest threshold", _nowUtc.AddHours(4));
        Assert.Multiple(() =>
        {
            Assert.That(rejectResult.IsSuccess, Is.True);
            Assert.That(adj2.ApprovalStatus, Is.EqualTo(CarePlanAdjustmentApprovalStatus.Rejected));
            Assert.That(adj2.Status, Is.EqualTo(CarePlanAdjustmentStatus.Superseded));
        });
    }
}
