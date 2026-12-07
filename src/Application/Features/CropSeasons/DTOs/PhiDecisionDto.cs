using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;

namespace HQSCare.Application.Features.CropSeasons.DTOs;

public enum PhiDecisionReasonCode
{
    PhiShorteningForbidden = 1,
    PhiEvidenceInsufficient = 2
}

public sealed record PhiDecisionDto(bool CanSubmit, bool CanApprove, IReadOnlyList<PhiDecisionReasonCode> ReasonCodes)
{
    public static PhiDecisionDto From(Error error, bool canApprove) => error == CropSeasonErrors.PhiShorteningForbidden
        ? new(false, false, [PhiDecisionReasonCode.PhiShorteningForbidden])
        : error == CropSeasonErrors.PhiEvidenceInsufficient
            ? new(false, false, [PhiDecisionReasonCode.PhiEvidenceInsufficient])
            : new(true, canApprove, []);
}
