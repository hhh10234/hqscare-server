using HQSCare.Application.Features.HarvestRecords.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;

namespace HQSCare.Application.Features.DeliveryLots.Common;

internal static class DeliveryPhiPolicy
{
    public static Error HoldError(PhiAssessmentResponse assessment) =>
        assessment.Status switch
        {
            PhiAssessmentStatus.Violation => DeliveryLotErrors.PhiViolation,
            PhiAssessmentStatus.Compliant when assessment.HasActiveSafetyHold => DeliveryHoldErrors.Active,
            _ => DeliveryLotErrors.PhiEvidenceInsufficient
        };
}
