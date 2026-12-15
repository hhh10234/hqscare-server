using HQSCare.Application.Features.HarvestRecords.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;

namespace HQSCare.Application.Features.DeliveryLots.Common;

internal static class DeliveryPhiPolicy
{
    public static Error HoldError(PhiAssessmentResponse assessment) =>
        assessment.Status == PhiAssessmentStatus.Violation
            ? DeliveryLotErrors.PhiViolation
            : DeliveryLotErrors.PhiEvidenceInsufficient;
}
