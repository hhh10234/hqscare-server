using HQSCare.Domain.Enums;

namespace HQSCare.Domain.Services;

public sealed record IndependentReview(
    Guid SubjectId, Guid AssignedVerifierId, Guid VerifierId, Guid HandlerId, string EvidenceReference, DateTimeOffset VerifiedAt)
{
    public bool IsValidFor(Guid subjectId, Guid handlerId) =>
        subjectId != Guid.Empty && SubjectId == subjectId &&
        handlerId != Guid.Empty && HandlerId == handlerId && VerifierId != Guid.Empty
        && AssignedVerifierId == VerifierId && VerifierId != handlerId
        && VerifiedAt != default && VerifiedAt.Offset == TimeSpan.Zero
        && !string.IsNullOrWhiteSpace(EvidenceReference);
}

public sealed record SafetyHold(Guid ReasonId, Guid HandlerId, Guid AssignedVerifierId, IndependentReview? Release)
{
    public bool IsOpen => Release is null || Release.AssignedVerifierId != AssignedVerifierId || !Release.IsValidFor(ReasonId, HandlerId);
}

public sealed record AssessmentFinding(
    Guid Id, Guid HandlerId, Guid AssignedVerifierId, bool BlocksDelivery, DateOnly? DueDate,
    string? DeadlineSource, IndependentReview? Closure)
{
    public bool IsOpen => Closure is null || Closure.AssignedVerifierId != AssignedVerifierId || !Closure.IsValidFor(Id, HandlerId);
}

public sealed record AssessmentCoverage(int RequiredSites, int InspectedSites, int OpenFindings, int OverdueFindings);

public static class VietGapReviewPolicy
{
    public static AssessmentCoverage Coverage(
        IReadOnlySet<(Guid MemberId, Guid SiteId)> snapshot, IReadOnlySet<(Guid MemberId, Guid SiteId)> inspected,
        IReadOnlyCollection<AssessmentFinding> findings, DateOnly today)
    {
        var open = findings.Where(f => f.IsOpen).ToArray();
        return new(snapshot.Count, snapshot.Count(inspected.Contains), open.Length,
            open.Count(f => f.DueDate < today && !string.IsNullOrWhiteSpace(f.DeadlineSource)));
    }

    public static bool PermitsDelivery(PhiAssessmentStatus phi, IEnumerable<SafetyHold> holds,
        IEnumerable<AssessmentFinding> findings, bool recalled) =>
        phi == PhiAssessmentStatus.Compliant && !recalled && !holds.Any(h => h.IsOpen)
            && !findings.Any(f => f.BlocksDelivery && f.IsOpen);
}
