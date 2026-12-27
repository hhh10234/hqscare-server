using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Entities;

public static class ProtocolEligibility
{
    public static Result CheckEffectiveDate(VarietyLifecycle protocol, DateOnly todayInVietnam)
    {
        ArgumentNullException.ThrowIfNull(protocol);

        if (protocol.Status != ProtocolLifecycleStatus.Published)
        {
            return Result.Failure(CropSeasonErrors.ProtocolNotPublished);
        }

        return protocol.EffectiveDate <= todayInVietnam
            && (!protocol.EffectiveTo.HasValue || todayInVietnam <= protocol.EffectiveTo.Value)
            ? Result.Success()
            : Result.Failure(CropSeasonErrors.ProtocolNotEffective);
    }

    public static bool IsDelivered(VarietyLifecycle protocol, ProtocolAdoption? adoption) =>
        adoption is not null && protocol.Id == adoption.VarietyLifecycleId
        && protocol.ApprovedAt == adoption.AssignedAt
        && adoption.AdoptionStatus != ProtocolAdoptionStatus.Superseded;
}
