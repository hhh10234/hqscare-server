using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Entities;

public sealed class ProtocolAdoption : BaseEntity
{
    private ProtocolAdoption()
    {
    }

    private ProtocolAdoption(
        Guid id,
        Guid varietyLifecycleId,
        Guid memberOrchardId,
        ProtocolAdoptionStatus adoptionStatus,
        DateTimeOffset assignedAt)
        : base(id)
    {
        VarietyLifecycleId = varietyLifecycleId;
        MemberOrchardId = memberOrchardId;
        AdoptionStatus = adoptionStatus;
        AssignedAt = assignedAt;
    }

    public Guid VarietyLifecycleId { get; private set; }

    public Guid MemberOrchardId { get; private set; }

    public ProtocolAdoptionStatus AdoptionStatus { get; private set; } = ProtocolAdoptionStatus.PendingAcknowledgment;

    public DateTimeOffset AssignedAt { get; private set; }

    public DateTimeOffset? AcknowledgedAt { get; private set; }

    public Guid? AcknowledgedByUserId { get; private set; }

    public Guid? FirstAppliedCropSeasonId { get; private set; }

    public ProtocolAcknowledgmentSource? AcknowledgmentSource { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public VarietyLifecycle? VarietyLifecycle { get; private set; }

    public MemberOrchard? MemberOrchard { get; private set; }

    public User? AcknowledgedByUser { get; private set; }

    public CropSeason? FirstAppliedCropSeason { get; private set; }

    public static ProtocolAdoption Create(
        Guid varietyLifecycleId,
        Guid memberOrchardId,
        DateTimeOffset assignedAt)
    {
        if (varietyLifecycleId == Guid.Empty)
        {
            throw new ArgumentException("Variety lifecycle identifier cannot be empty.", nameof(varietyLifecycleId));
        }

        if (memberOrchardId == Guid.Empty)
        {
            throw new ArgumentException("Member orchard identifier cannot be empty.", nameof(memberOrchardId));
        }

        return new ProtocolAdoption(
            Guid.NewGuid(),
            varietyLifecycleId,
            memberOrchardId,
            ProtocolAdoptionStatus.PendingAcknowledgment,
            assignedAt.ToUniversalTime());
    }

    public Result Acknowledge(Guid userId, DateTimeOffset acknowledgedAt)
    {
        if (AdoptionStatus == ProtocolAdoptionStatus.Superseded)
        {
            return Result.Failure(VarietyLifecycleErrors.AdoptionSuperseded);
        }

        if (userId == Guid.Empty)
        {
            return Result.Failure(Error.Validation("ProtocolAdoption.UserRequired", "Acknowledging user identifier is required."));
        }

        if (AdoptionStatus == ProtocolAdoptionStatus.Adopted)
        {
            return Result.Success();
        }

        AdoptionStatus = ProtocolAdoptionStatus.Adopted;
        AcknowledgedByUserId = userId;
        AcknowledgedAt = acknowledgedAt.ToUniversalTime();
        AcknowledgmentSource = ProtocolAcknowledgmentSource.Explicit;
        return Result.Success();
    }

    public Result MarkSeasonApplied(Guid cropSeasonId)
    {
        if (cropSeasonId == Guid.Empty)
        {
            return Result.Failure(CropSeasonErrors.NotFound(cropSeasonId));
        }

        if (AdoptionStatus == ProtocolAdoptionStatus.Superseded)
        {
            return Result.Failure(VarietyLifecycleErrors.AdoptionSuperseded);
        }

        FirstAppliedCropSeasonId ??= cropSeasonId;
        return Result.Success();
    }

    public void RequireNewOwnerAcknowledgment()
    {
        if (AdoptionStatus == ProtocolAdoptionStatus.Adopted)
        {
            AdoptionStatus = ProtocolAdoptionStatus.PendingAcknowledgment;
            AcknowledgedByUserId = null;
            AcknowledgedAt = null;
            AcknowledgmentSource = null;
        }
    }

    public void Supersede()
    {
        if (AdoptionStatus == ProtocolAdoptionStatus.PendingAcknowledgment)
        {
            AdoptionStatus = ProtocolAdoptionStatus.Superseded;
        }
    }
}
