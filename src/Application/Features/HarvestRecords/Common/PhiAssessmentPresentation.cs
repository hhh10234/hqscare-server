using System.Globalization;
using HQSCare.Domain.Enums;

using HQSCare.Application.Features.HarvestRecords.Contracts;

namespace HQSCare.Application.Features.HarvestRecords.Common;

internal static class PhiAssessmentPresentation
{
    public static PhiAssessmentResponse Unavailable { get; } = new(
        PhiAssessmentStatus.InsufficientEvidence, [PhiReasonCode.MissingHarvestEvidence],
        null, null, [], false, false);

    public static string? WarningDetails(PhiAssessmentResponse assessment)
    {
        if (assessment.PermitsDelivery)
        {
            return null;
        }

        if (assessment.Status == PhiAssessmentStatus.Compliant && assessment.HasActiveSafetyHold)
        {
            return "An active safety hold prevents delivery.";
        }

        if (assessment.Status == PhiAssessmentStatus.Violation)
        {
            var safeDate = assessment.EarliestSafeHarvestDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            return safeDate is null
                ? "The harvest was too early under at least one applicable preharvest interval."
                : $"The harvest was too early. The earliest safe harvest date was {safeDate}.";
        }

        return "The lot is held because its preharvest interval evidence is incomplete.";
    }
}
