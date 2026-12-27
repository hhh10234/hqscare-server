using HQSCare.Domain.Enums;
using HQSCare.Domain.Services;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Services;

[TestFixture]
public sealed class VietGapGovernanceTests
{
    private static readonly DateOnly Day = new(2026, 12, 23);

    [Test]
    public void Transition_RequiresUnchangedApprovalAndCompleteTaskDisposition()
    {
        var owner = Guid.NewGuid();
        var approver = Guid.NewGuid();
        var snapshot = new SeasonTransitionSnapshot(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            owner, CropSeasonStatus.Active, Day.AddDays(-10), Day, true, "revision");
        var done = Guid.NewGuid();
        var started = Guid.NewGuid();
        var future = Guid.NewGuid();
        var target = Guid.NewGuid();
        var tasks = new Dictionary<Guid, CareTaskStatus>
        {
            [done] = CareTaskStatus.Verified,
            [started] = CareTaskStatus.InProgress,
            [future] = CareTaskStatus.Scheduled
        };
        SeasonTransitionTask[] decisions =
        [
            new(done, tasks[done], null, null),
            new(started, tasks[started], target, null),
            new(future, tasks[future], null, "Replaced by approved plan")
        ];

        bool CanExecute(SeasonTransitionSnapshot current, DateOnly today, Guid actor) =>
            SeasonTransitionPolicy.CanExecute(snapshot, current, today, actor, approver, "Revision",
                tasks, new HashSet<Guid> { target }, decisions);

        Assert.That(CanExecute(snapshot, Day, owner), Is.True);
        Assert.That(CanExecute(snapshot, Day.AddDays(1), owner), Is.False);
        Assert.That(CanExecute(snapshot, Day, Guid.NewGuid()), Is.False);
        Assert.That(CanExecute(snapshot with { Revision = "changed" }, Day, owner), Is.False);
        decisions[1] = decisions[1] with { TargetActionId = null };
        Assert.That(CanExecute(snapshot, Day, owner), Is.False);
        decisions[1] = decisions[0];
        Assert.That(CanExecute(snapshot, Day, owner), Is.False);
    }

    [Test]
    public void Certificate_DoesNotFillGapOrTransferSuspensionBetweenZones()
    {
        var a = new ProductionScope(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null);
        var b = a with { ZoneId = Guid.NewGuid() };
        var lot = Guid.NewGuid();
        var issue = new CertificatePeriod(Guid.NewGuid(), a, Day.AddDays(-4), Day, false, "fixture");
        CertificatePeriod[] periods =
        [
            issue, issue with { Scope = b }, issue with { Suspended = true },
            issue with { CertificateId = Guid.NewGuid(), Scope = b, From = Day.AddDays(2), Through = Day.AddDays(7) }
        ];
        Assert.That(VietGapEvidencePolicy.Assess(b, lot, Day, Day.AddDays(2), periods, null).MayClaim, Is.False);
        var confirmation = new IssuerConfirmation(issue.CertificateId, lot, Day.AddDays(1), "issuer reference");
        Assert.That(VietGapEvidencePolicy.Assess(a, lot, Day, Day, periods, null).MayClaim, Is.False);
        Assert.That(VietGapEvidencePolicy.Assess(b, lot, Day, Day, periods, null).MayClaim, Is.True);
        var gap = VietGapEvidencePolicy.Assess(b, lot, Day, Day.AddDays(1), periods, null);
        Assert.That(gap.CoveredAtHarvest, Is.True);
        Assert.That(gap.CoveredAtDelivery, Is.False);
        Assert.That(gap.MayClaim, Is.False);
        Assert.That(VietGapEvidencePolicy.Assess(b, lot, Day, Day.AddDays(1), periods, confirmation).MayClaim, Is.True);
        Assert.That(VietGapEvidencePolicy.Assess(b, Guid.NewGuid(), Day, Day.AddDays(1), periods, confirmation).MayClaim, Is.False);
    }

    [Test]
    public void Publication_RequiresVerifiedVersionAndEvidenceOrJustification()
    {
        var rule = new CriterionRequirement("fixture", "A", Day, Day, "clause", "source", true);
        var item = new CriterionEvidence("fixture", "A", Guid.NewGuid(), "check", "evidence", null);
        bool Publish(params CriterionEvidence[] items) =>
            VietGapEvidencePolicy.CanPublish("fixture", Day, [rule], items);

        Assert.That(Publish(item), Is.True);
        Assert.That(Publish(item with { Reference = null, NotApplicableReason = "Outside site scope" }), Is.True);
        Assert.That(Publish(), Is.False);
        Assert.That(Publish(item, item), Is.False);
        Assert.That(Publish(item with { Version = "other" }), Is.False);
        Assert.That(Publish(item with { Code = "B" }), Is.False);
        Assert.That(Publish(item with { Reference = null }), Is.False);
        Assert.That(VietGapEvidencePolicy.CanPublish("fixture", Day.AddDays(1), [rule], [item]), Is.False);
        Assert.That(VietGapEvidencePolicy.CanPublish("fixture", Day, [], []), Is.False);
    }

    [Test]
    public void Review_AllSitesCoveredDoesNotClearOpenFindingOtherHoldOrPhi()
    {
        var handler = Guid.NewGuid();
        var verifier = Guid.NewGuid();
        var review = new IndependentReview(Guid.NewGuid(), verifier, verifier, handler, "evidence", DateTimeOffset.UnixEpoch);
        var first = new SafetyHold(review.SubjectId, handler, verifier, review);
        var second = new SafetyHold(Guid.NewGuid(), handler, verifier, null);
        var finding = new AssessmentFinding(Guid.NewGuid(), handler, verifier, true, Day.AddDays(-1), "source", null);
        var sites = new HashSet<(Guid, Guid)> { (Guid.NewGuid(), Guid.NewGuid()) };
        Assert.That(VietGapReviewPolicy.Coverage(sites, sites, [finding], Day), Is.EqualTo(new AssessmentCoverage(1, 1, 1, 1)));
        Assert.That(VietGapReviewPolicy.PermitsDelivery(PhiAssessmentStatus.Compliant, [first, second], [], false), Is.False);
        Assert.That(VietGapReviewPolicy.PermitsDelivery(PhiAssessmentStatus.Compliant, [first], [finding], false), Is.False);
        Assert.That(VietGapReviewPolicy.PermitsDelivery(PhiAssessmentStatus.Compliant, [first], [finding with { Closure = review }], false), Is.False);
        var resolved = finding with { Closure = review with { SubjectId = finding.Id } };
        Assert.That(VietGapReviewPolicy.PermitsDelivery(PhiAssessmentStatus.Compliant, [first], [resolved], false), Is.True);
        Assert.That(VietGapReviewPolicy.PermitsDelivery(PhiAssessmentStatus.Violation, [first], [], false), Is.False);
        Assert.That(VietGapReviewPolicy.PermitsDelivery(PhiAssessmentStatus.InsufficientEvidence, [], [], false), Is.False);
        Assert.That(VietGapReviewPolicy.PermitsDelivery(PhiAssessmentStatus.Compliant, [], [], true), Is.False);
        Assert.That((first with { Release = review with { EvidenceReference = " " } }).IsOpen, Is.True);
        Assert.That((first with { AssignedVerifierId = Guid.NewGuid() }).IsOpen, Is.True);
        Assert.That((review with { AssignedVerifierId = handler, VerifierId = handler }).IsValidFor(review.SubjectId, handler), Is.False);
    }

    [Test]
    public void Recall_ReplaysEachEventOnceAndCannotOffsetMissingReturnsAcrossDeliveries()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var verifier = Guid.NewGuid();
        var review = new IndependentReview(Guid.NewGuid(), verifier, verifier, Guid.NewGuid(), "inspection", DateTimeOffset.UnixEpoch);
        var ledger = new RecallLedger(review.SubjectId, review.HandlerId, verifier,
            new Dictionary<Guid, decimal> { [first] = 5m, [second] = 2m });
        var contact = new RecallContact(Guid.NewGuid(), first, "contact record");
        var receipt = new RecallReceipt(Guid.NewGuid(), first, 3.5m, "receipt");
        Assert.That(ledger.TryRecordContact(contact), Is.True);
        Assert.That(ledger.TryRecordContact(contact), Is.True);
        Assert.That(ledger.TryRecordContact(contact with { DeliveryId = second }), Is.False);
        Assert.That(ledger.TryReceive(receipt with { EventId = contact.EventId }), Is.False);
        Assert.That(ledger.TryReceive(receipt), Is.True);
        Assert.That(ledger.TryReceive(receipt), Is.True);
        Assert.That(ledger.TryReceive(receipt with { Kilograms = 1m }), Is.False);
        Assert.That(ledger.Balance(first)?.RemainingKg, Is.EqualTo(1.5m));
        Assert.That(ledger.TryReceive(new(Guid.NewGuid(), first, 3.5m, "over")), Is.False);
        Assert.That(ledger.TryReceive(new(Guid.NewGuid(), first, 1.5m, "remainder")), Is.True);
        Assert.That(ledger.TryClose(review), Is.False);
        Assert.That(ledger.TryReceive(new(Guid.NewGuid(), second, 2m, "second receipt")), Is.True);
        Assert.That(ledger.TryClose(review with { SubjectId = Guid.NewGuid() }), Is.False);
        Assert.That(ledger.TryClose(review with { VerifierId = review.HandlerId }), Is.False);
        Assert.That(ledger.TryClose(review), Is.True);
        Assert.That(ledger.TryClose(review), Is.True);
        Assert.That(ledger.TryClose(review with { EvidenceReference = "changed" }), Is.False);
        Assert.That(ledger.TryReceive(receipt), Is.True);
        Assert.That(ledger.TryRecordContact(contact with { EventId = Guid.NewGuid() }), Is.False);
    }

    [Test]
    public void MixedLots_RequireExplicitOriginsForPartialTransfersAndConserveReturnedMass()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var mixed = Guid.NewGuid();
        var part = Guid.NewGuid();
        var graph = new LotTraceability(new Dictionary<Guid, decimal> { [a] = 10, [b] = 4 });
        Assert.That(graph.TryRecord(new(Guid.NewGuid(), a, mixed, 7)), Is.True);
        Assert.That(graph.TryRecord(new(Guid.NewGuid(), b, mixed, 4)), Is.True);
        var split = new LotMovement(Guid.NewGuid(), mixed, part, 5);
        Assert.That(graph.TryRecord(split), Is.False);
        Assert.That(graph.TryRecord(split, b), Is.False);
        Assert.That(graph.TryRecord(split, a), Is.True);
        Assert.That(graph.TryRecord(split, a), Is.True);
        Assert.That(graph.TryRecord(split, b), Is.False);
        var retired = new HashSet<Guid>();
        Assert.That(graph.AffectedQuantities(part, retired), Is.EquivalentTo(new Dictionary<Guid, decimal> { [a] = 5 }));
        Assert.That(graph.AffectedQuantities(mixed, retired), Is.EquivalentTo(new Dictionary<Guid, decimal> { [a] = 7, [b] = 4 }));
        retired.Add(part);
        Assert.That(graph.AffectedQuantities(a, retired), Is.EquivalentTo(new Dictionary<Guid, decimal> { [a] = 5, [b] = 4 }));
    }

    [Test]
    public void Trace_SplitMergeAndReplayConserveMassAndRequireFullIndependentRecall()
    {
        var source = Guid.NewGuid();
        var other = Guid.NewGuid();
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var merged = Guid.NewGuid();
        var trace = new LotTraceability(new Dictionary<Guid, decimal> { [source] = 10m, [other] = 2m });
        var split = new LotMovement(Guid.NewGuid(), source, a, 4m);
        Assert.That(trace.TryRecord(split), Is.True);
        Assert.That(trace.TryRecord(split), Is.True);
        Assert.That(trace.TryRecord(split with { Kilograms = 1m }), Is.False);
        Assert.That(trace.AvailableKg(source), Is.EqualTo(6m));
        Assert.That(trace.TryRecord(new(Guid.NewGuid(), source, b, 7m)), Is.False);
        Assert.That(trace.TryRecord(new(Guid.NewGuid(), source, b, 6m)), Is.True);
        Assert.That(trace.TryRecord(new(Guid.NewGuid(), a, merged, 4m)), Is.True);
        Assert.That(trace.TryRecord(new(Guid.NewGuid(), b, merged, 6m)), Is.True);
        Assert.That(trace.TryRecord(new(Guid.NewGuid(), other, merged, 2m)), Is.True);
        Assert.That(trace.TryRecord(new(Guid.NewGuid(), merged, a, 1m)), Is.False);
        Assert.That(trace.AvailableKg(merged), Is.EqualTo(12m));
        Assert.That(trace.Sources(merged), Is.EquivalentTo([source, other, a, b]));
        Assert.That(trace.AffectedLots(source), Is.EquivalentTo([a, b, merged]));
        var handler = Guid.NewGuid();
        var verifier = Guid.NewGuid();
        var review = new IndependentReview(Guid.NewGuid(), verifier, verifier, handler, "return receipt", DateTimeOffset.UnixEpoch);
        Assert.That(LotTraceability.CanCloseRecall(review.SubjectId, [new(12m, 11m)], handler, verifier, review), Is.False);
        Assert.That(LotTraceability.CanCloseRecall(review.SubjectId, [new(12m, 12m)], handler, verifier, null), Is.False);
        Assert.That(LotTraceability.CanCloseRecall(review.SubjectId, [new(12m, 12m)], handler, verifier, review), Is.True);
    }
}
