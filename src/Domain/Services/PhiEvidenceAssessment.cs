using HQSCare.Domain.Enums;

namespace HQSCare.Domain.Services;

public sealed record PhiApplicationInterval(DateOnly? ActualApplicationDate, int? PreHarvestIntervalDays)
{
    public DateOnly? SafeFrom => ActualApplicationDate is { } date
        && PreHarvestIntervalDays is { } days
        && days >= 0
        && days <= DateOnly.MaxValue.DayNumber - date.DayNumber
        ? date.AddDays(days)
        : null;
}

public sealed record PhiCoverageInterval(DateOnly From, DateOnly Through, bool DeclaresNonUse);

public sealed record PhiEvidenceDecision(
    PhiAssessmentStatus Status,
    DateOnly? EarliestSafeHarvestDate,
    IReadOnlyList<PhiReasonCode> ReasonCodes);

public static class PhiEvidenceAssessment
{
    public static PhiEvidenceDecision Evaluate(
        DateOnly? requiredCoverageStart,
        DateOnly? harvestDate,
        IReadOnlyCollection<PhiApplicationInterval> applications,
        IReadOnlyCollection<PhiCoverageInterval> coverage,
        IReadOnlyCollection<PhiReasonCode>? evidenceIssues = null)
    {
        ArgumentNullException.ThrowIfNull(applications);
        ArgumentNullException.ThrowIfNull(coverage);

        var reasons = new HashSet<PhiReasonCode>(evidenceIssues ?? []);
        if (harvestDate is not { } harvest)
        {
            reasons.Add(PhiReasonCode.MissingHarvestEvidence);
            return new(PhiAssessmentStatus.InsufficientEvidence, null, reasons.Order().ToArray());
        }

        var applicable = applications.Where(application => application.ActualApplicationDate is null || application.ActualApplicationDate <= harvest).ToArray();
        var nonUse = coverage.Where(interval => interval.DeclaresNonUse).ToArray();
        if (requiredCoverageStart is not { } start
            || !Covers(start, harvest, coverage)
            || (applicable.Length == 0 && !Covers(start, harvest, nonUse)))
        {
            reasons.Add(PhiReasonCode.IncompleteApplicationHistory);
        }

        DateOnly? earliest = null;
        foreach (var application in applicable)
        {
            if (application.ActualApplicationDate is not { } date)
            {
                reasons.Add(PhiReasonCode.MissingApplicationDate);
                continue;
            }

            if (nonUse.Any(interval => interval.From <= date && interval.Through >= date))
            {
                reasons.Add(PhiReasonCode.ConflictingNonUseEvidence);
            }

            if (application.SafeFrom is not { } safeFrom)
            {
                reasons.Add(PhiReasonCode.MissingLabelBasis);
                continue;
            }

            if (safeFrom > harvest)
            {
                reasons.Add(PhiReasonCode.HarvestBeforeSafeDate);
            }

            if (earliest is null || safeFrom > earliest)
            {
                earliest = safeFrom;
            }
        }

        var violation = reasons.Contains(PhiReasonCode.HarvestBeforeSafeDate);
        var hasUnknownThreshold = reasons.Any(reason => reason is
            PhiReasonCode.MissingApplicationDate
            or PhiReasonCode.MissingLabelBasis
            or PhiReasonCode.IncompleteApplicationHistory
            or PhiReasonCode.UnverifiedApplicationEvidence
            or PhiReasonCode.ConflictingLabelBasis);
        var status = violation ? PhiAssessmentStatus.Violation
            : reasons.Count > 0 ? PhiAssessmentStatus.InsufficientEvidence
            : PhiAssessmentStatus.Compliant;
        return new(status, hasUnknownThreshold ? null : earliest, reasons.Order().ToArray());
    }

    private static bool Covers(DateOnly start, DateOnly through, IEnumerable<PhiCoverageInterval> intervals)
    {
        if (start > through)
        {
            return false;
        }

        var nextDay = start.DayNumber;
        foreach (var interval in intervals.OrderBy(x => x.From))
        {
            if (interval.From.DayNumber > nextDay)
            {
                return false;
            }

            nextDay = Math.Max(nextDay, interval.Through.DayNumber + 1);
            if (nextDay > through.DayNumber)
            {
                return true;
            }
        }

        return false;
    }
}
