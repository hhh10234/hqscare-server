using HQSCare.Application.Features.HarvestRecords.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;

namespace HQSCare.Application.Features.DeliveryLots;

internal static class DeliveryPhiPolicy
{
    public static Error HoldError(PhiAssessmentDto assessment) =>
        assessment.Status == PhiAssessmentStatus.Violation
            ? DeliveryLotErrors.PhiViolation
            : DeliveryLotErrors.PhiEvidenceInsufficient;
}
