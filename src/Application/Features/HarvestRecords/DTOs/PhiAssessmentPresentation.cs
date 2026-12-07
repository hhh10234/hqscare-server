using System.Globalization;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.HarvestRecords.DTOs;

internal static class PhiAssessmentPresentation
{
    public static PhiAssessmentDto Unavailable { get; } = new(
        PhiAssessmentStatus.InsufficientEvidence, [PhiReasonCode.MissingHarvestEvidence],
        null, null, [], false, false);

    public static string? WarningDetails(PhiAssessmentDto assessment)
    {
        if (assessment.PermitsDelivery)
        {
            return null;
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
